using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class PanelWebKit {
 const string Prefix="PanelWeb.";
 internal static void InstallResolver(){
  AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
   string n=new AssemblyName(e.Name).Name;
   if(n!="Microsoft.Web.WebView2.Core"&&n!="Microsoft.Web.WebView2.WinForms")return null;
   using(var f=typeof(PanelWebKit).Assembly.GetManifestResourceStream(Prefix+n+".dll")){
    if(f==null)return null;
    using(var m=new MemoryStream()){f.CopyTo(m);return Assembly.Load(m.ToArray());}
   }
  };
 }
 internal static string ReadPage(){
  using(var f=typeof(PanelWebKit).Assembly.GetManifestResourceStream(Prefix+"page"))
   using(var r=new StreamReader(f,Encoding.UTF8))return r.ReadToEnd();
 }
 static void SecureDirectory(string path){
  Directory.CreateDirectory(path);
  if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Перенаправленная папка интерфейса.");
 }
 static string Hash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes));}
 internal static string SetupLoader(){
  if(!Environment.Is64BitProcess)throw new PlatformNotSupportedException();
  string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  if(String.IsNullOrEmpty(local))throw new IOException("Не найдена папка приложения.");
  string root=AppStorage.Root;
  SecureDirectory(local);SecureDirectory(root);
  var dir=Path.Combine(root,"WebView2Sdk-1.0.4022.49");
  SecureDirectory(dir);
  string dest=Path.Combine(dir,"WebView2Loader.dll");
  byte[] bytes;
  using(var f=typeof(PanelWebKit).Assembly.GetManifestResourceStream(Prefix+"Loader.dll"))
   using(var m=new MemoryStream()){f.CopyTo(m);bytes=m.ToArray();}
  if(!File.Exists(dest)){
   string pending=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
   try{File.WriteAllBytes(pending,bytes);try{File.Move(pending,dest);}catch(IOException){if(!File.Exists(dest))throw;}}
   finally{if(File.Exists(pending))File.Delete(pending);}
  }
  if((File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0||new FileInfo(dest).Length!=bytes.Length||Hash(File.ReadAllBytes(dest))!=Hash(bytes))
   throw new IOException("Компонент веб-интерфейса не прошёл проверку.");
  return dir;
 }
 [MethodImpl(MethodImplOptions.NoInlining)]
 internal static async Task Smoke(string folder){
  using(var f=new PanelApp(true){ShowInTaskbar=false,Opacity=0,Size=new Size(1200,820)}){
   f.Show();await f.VerifyWebShell(folder);
  }
 }
}
internal sealed class PanelWebHost : Panel {
 readonly Control zapret;
 readonly Func<object> state;
 readonly Func<string,object,Task> dispatch;
 readonly Panel startup=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(9,9,11)};
 readonly Label message=new Label{Text="Открываю Zapret Panel…",ForeColor=Color.FromArgb(238,237,244),Font=new Font("Segoe UI",13),TextAlign=ContentAlignment.MiddleCenter,Dock=DockStyle.Fill};
 readonly FlowLayoutPanel fix=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=54,Visible=false,Padding=new Padding(12,5,12,4)};
 WebView2 web;
 const string UiAddress="https://zapret-panel.invalid/index.html";
 bool starting,ready,active;
 internal Exception LastFailure;
 internal bool Active {get{return active;}}
 internal bool StartupOnly {get{return (zapret==null||!zapret.Visible)&&startup.Visible!=active;}}
 readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2*1024*1024,RecursionLimit=10};
 internal PanelWebHost(Control zapret,Func<object> state,Func<string,object,Task> dispatch){
  this.zapret=zapret;this.state=state;this.dispatch=dispatch;Dock=DockStyle.Fill;
  // The old views supply state only. They are never presented or used as fallback.
  zapret.Visible=false;Controls.Add(zapret);
  var retry=StartupButton("Повторить");var runtime=StartupButton("Microsoft WebView2");
  retry.Click+=async(s,e)=>await Start();
  runtime.Click+=(s,e)=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://developer.microsoft.com/microsoft-edge/webview2/"){UseShellExecute=true});}catch{}};
  fix.Controls.Add(retry);fix.Controls.Add(runtime);
  startup.Controls.Add(message);startup.Controls.Add(fix);Controls.Add(startup);startup.BringToFront();
 }
 static Button StartupButton(string text){
  var b=new Button{Text=text,AutoSize=true,MinimumSize=new Size(100,33),FlatStyle=FlatStyle.Flat,ForeColor=Color.FromArgb(238,237,244),BackColor=Color.FromArgb(34,36,45)};
  b.FlatAppearance.BorderColor=Color.FromArgb(61,62,81);return b;
 }
 internal void Push(){SendState();}
 [MethodImpl(MethodImplOptions.NoInlining)]
 internal async Task Start(){
  if(starting||active||IsDisposed)return;starting=true;
  startup.Show();startup.BringToFront();fix.Hide();message.Text="Открываю Zapret Panel…";
  try{
   string dir=PanelWebKit.SetupLoader();
   CoreWebView2Environment.SetLoaderDllFolderPath(dir);
   CoreWebView2Environment.GetAvailableBrowserVersionString();
   string mode=StartupBridge.IsAdmin()?"Elevated":"User";
   for(int attempt=0;attempt<2;attempt++){
    try{await StartOnce(dir,mode+(attempt==0?"":"-Recovery"));return;}
    catch(Exception e){LastFailure=e;Discard();if(IsDisposed)return;}
   }
   Fail("Не удалось открыть интерфейс. Повтори запуск или проверь WebView2 Runtime.");
  }catch(WebView2RuntimeNotFoundException e){LastFailure=e;Fail("Для запуска нужен Microsoft Edge WebView2 Runtime. Установи его и нажми «Повторить».");}
   catch(Exception e){LastFailure=e;Fail("Не удалось открыть интерфейс. Повтори запуск или проверь WebView2 Runtime.");}
  finally{starting=false;}
 }
 async Task StartOnce(string dir,string profile){
  if(IsDisposed)return;
  var loaded=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
  var view=new WebView2{Dock=DockStyle.Fill,Visible=true,DefaultBackgroundColor=Color.FromArgb(9,9,11)};
  web=view;Controls.Add(view);startup.BringToFront();
  var data=Path.Combine(Path.GetDirectoryName(dir),"WebUiData-"+profile);
  Directory.CreateDirectory(data);
  if((File.GetAttributes(data)&FileAttributes.ReparsePoint)!=0)throw new IOException("Перенаправленная папка интерфейса.");
  var env=await CoreWebView2Environment.CreateAsync(null,data);
  if(IsDisposed||view.IsDisposed)return;
  await view.EnsureCoreWebView2Async(env);
  if(IsDisposed||view.IsDisposed)return;
  var core=view.CoreWebView2;
  core.Settings.AreDevToolsEnabled=false;
  core.Settings.AreHostObjectsAllowed=false;
  core.Settings.AreDefaultContextMenusEnabled=false;
  core.Settings.IsStatusBarEnabled=false;
  core.Settings.AreDefaultScriptDialogsEnabled=false;
  core.NavigationStarting+=(s,e)=>{if(e.Uri!=UiAddress||active)e.Cancel=true;};
  core.NewWindowRequested+=(s,e)=>e.Handled=true;
  core.DownloadStarting+=(s,e)=>e.Cancel=true;
  core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
  byte[] html=Encoding.UTF8.GetBytes(PanelWebKit.ReadPage());
  core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
  core.WebResourceRequested+=(s,e)=>{
   if(e.Request.Uri==UiAddress&&e.Request.Method=="GET")e.Response=env.CreateWebResourceResponse(new MemoryStream(html,false),200,"OK","Content-Type: text/html; charset=utf-8");
   else if(!e.Request.Uri.StartsWith("data:",StringComparison.Ordinal))
    e.Response=env.CreateWebResourceResponse(null,403,"Blocked","Content-Type: text/plain");
  };
  core.NavigationCompleted+=(s,e)=>{if(!e.IsSuccess)loaded.TrySetException(new IOException("WebView navigation: "+e.WebErrorStatus));};
  core.WebMessageReceived+=(s,e)=>{if(web==view)Receive(e,loaded);};
  core.ProcessFailed+=(s,e)=>{
   if(IsDisposed||web!=view)return;
   var error=new IOException("WebView process: "+e.ProcessFailedKind);
   if(!active){loaded.TrySetException(error);return;}
   if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.GpuProcessExited||e.ProcessFailedKind==CoreWebView2ProcessFailedKind.UtilityProcessExited)return;
   BeginInvoke(new Action(()=>{if(web!=view||IsDisposed)return;LastFailure=error;Discard();Fail("Интерфейс остановился. Нажми «Повторить», чтобы открыть его снова.");}));
  };
  core.Navigate(UiAddress);
  if(await Task.WhenAny(loaded.Task,Task.Delay(16000))!=loaded.Task)throw new IOException("Не удалось открыть интерфейс.");
  await loaded.Task;
  if(IsDisposed||view.IsDisposed)return;
  active=true;startup.Hide();view.BringToFront();SendState();
 }
 void Discard(){
  active=ready=false;
  var old=web;web=null;
  if(old!=null&&!old.IsDisposed){Controls.Remove(old);old.Dispose();}
 }
 void Fail(string detail){
  if(IsDisposed)return;
  startup.Show();startup.BringToFront();message.Text=detail;fix.Show();
 }
 async void Receive(CoreWebView2WebMessageReceivedEventArgs e,TaskCompletionSource<bool> loaded){
  if(e.Source!=UiAddress||IsDisposed)return;
  try{
   var raw=e.TryGetWebMessageAsString();if(raw==null||raw.Length>30000)return;
   var m=json.Deserialize<Dictionary<string,object>>(raw);object op,val;
   if(m==null||!m.TryGetValue("op",out op)||!(op is string))return;
   m.TryGetValue("value",out val);
   if((string)op=="ready"){ready=true;SendState();loaded.TrySetResult(true);return;}
   if(!active)return;
   if(dispatch!=null)await dispatch((string)op,val);
   SendState();
  }catch{if(!IsDisposed)SendState();}
 }
 void SendState(){
  if(!CanSend())return;
  try{SendMessage(state());}catch{}
 }
 bool CanSend(){return ready&&!IsDisposed&&web!=null&&!web.IsDisposed&&web.CoreWebView2!=null;}
 void SendMessage(object message){
  if(!CanSend())return;
  try{web.CoreWebView2.PostWebMessageAsJson(json.Serialize(message));}catch{}
 }
 internal Task<string> Script(string js){return web.CoreWebView2.ExecuteScriptAsync(js);}
 internal async Task AssertUi(string expression,string message){
  for(int n=0;n<40;n++){if(await Script(expression)=="true")return;await Task.Delay(75);}
  throw new IOException(message+"; DOM: "+await Script("document.body.innerText"));
 }
 internal async Task ClickUi(string label){
  string js="Array.from(document.querySelectorAll(document.querySelector('[role=dialog]')?'[role=dialog] button':'button')).find(b=>!b.disabled&&b.getClientRects().length&&(b.textContent.trim()==="+json.Serialize(label)+"||b.getAttribute('aria-label')==="+json.Serialize(label)+"))";
  await AssertUi("!!("+js+")","Button not found: "+label);
  await Script("var button=("+js+");if(button.getAttribute('aria-haspopup')==='menu'){button.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}));}else{button.click();}true");
 }
 internal async Task SavePreview(string path){
  await Script("document.querySelector('main')?.scrollTo(0,0);document.querySelectorAll('[data-close-button]').forEach(button=>button.click())");
  await Task.Delay(250);
  using(var f=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None))
   await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,f);
 }
}
