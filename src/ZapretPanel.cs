using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Program {
 [STAThread] static void Main(string[] args) {
  if(args.Any(x=>!new[]{"--verify-web-ui","--verify-startup","--self-test","--export-ui","--verify-download","--verify-telegram","--no-admin","--wait-instance"}.Contains(x))){Environment.ExitCode=2;return;}
  ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
  if(args.Any(x=>x=="--verify-web-ui"||x=="--verify-startup"||x=="--self-test"||x=="--export-ui"))AppStorage.TestRoot=Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),".test-data");
  PanelWebKit.InstallResolver();
  if(args.Contains("--verify-web-ui")){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   string folder=Path.GetDirectoryName(Application.ExecutablePath);
   using(var f=new Form{Opacity=0,ShowInTaskbar=false}){
    f.Shown+=async(s,e)=>{
     try{await PanelWebKit.Smoke(folder);}
     catch(Exception ex){File.WriteAllText(Path.Combine(folder,"web-ui-smoke.txt"),ex.ToString());Environment.ExitCode=1;}
     finally{f.Close();}
    };
    Application.Run(f);
   }
   return;
  }
  Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);

  if(args.Length==1&&args[0]=="--export-ui"){
   var dir=Path.GetDirectoryName(Application.ExecutablePath);
   File.WriteAllText(Path.Combine(dir,"panel-export.html"),PanelWebKit.ReadPage(),new UTF8Encoding(false));
   using(var f=new PanelApp(true))f.ExportState(dir);
   return;
  }
  if(args.Contains("--self-test")) {
   try{PanelApp.SelfTest();}
   catch(Exception e){
    Environment.ExitCode=1;
    try{File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"self-test-error.txt"),e.ToString());}
    catch(IOException){}catch(UnauthorizedAccessException){}
   }
   return;
  }
  if(args.Contains("--verify-download")) {
   string folder=Path.GetDirectoryName(Application.ExecutablePath);
   Engine.Cache=Path.Combine(folder,"verify-flowseal");
   try {
    var result=Engine.Fetch();
    foreach(var name in result.Profiles())Engine.QuietProfile(File.ReadAllText(Path.Combine(result.Root,name)));
    File.WriteAllText(Path.Combine(folder,"verify-result.txt"),result.Tag+" | quiet profiles: "+result.Profiles().Length);
   }catch(Exception e){File.WriteAllText(Path.Combine(folder,"verify-result.txt"),e.ToString());Environment.ExitCode=1;}
   return;
  }
  if(args.Contains("--verify-telegram")) {
   string folder=Path.GetDirectoryName(Application.ExecutablePath);
   Engine.Cache=Path.Combine(folder,"verify-flowseal");
   try{var path=TelegramApp.GetVerified();File.WriteAllText(Path.Combine(folder,"verify-telegram.txt"),Path.GetFileName(path)+" | "+new FileInfo(path).Length);}
   catch(Exception e){File.WriteAllText(Path.Combine(folder,"verify-telegram.txt"),e.ToString());Environment.ExitCode=1;}
   return;
  }

  bool fixture=args.Length==1&&args[0]=="--verify-startup";
  var scope=AppStorage.InstanceScope;
  if(fixture){
   string folder=Path.GetDirectoryName(Application.ExecutablePath);
   string testScope="fixture-"+System.Diagnostics.Process.GetCurrentProcess().SessionId+"-"+folder.ToUpperInvariant().GetHashCode().ToString("x8");
   using(var primary=new PanelInstance(testScope,0)){
    if(!primary.IsOwner){File.WriteAllText(Path.Combine(folder,"second-start.txt"),"duplicate: no window created");return;}
    var app=new PanelApp(true){Opacity=0,ShowInTaskbar=false};app.BindInstance(primary,false);
    app.Shown+=async(s,e)=>{
     try{
      await app.VerifyCleanStart();
      File.WriteAllText(Path.Combine(folder,"first-start.txt"),"WebView2 visible; classic never mounted");
      for(int i=0;i<120&&!app.WasActivated;i++)await Task.Delay(100);
      if(!app.WasActivated)throw new IOException("Secondary launch did not signal the original instance.");
      File.WriteAllText(Path.Combine(folder,"activated.txt"),"existing window received activation");
     }catch(Exception ex){File.WriteAllText(Path.Combine(folder,"startup-error.txt"),ex.ToString());Environment.ExitCode=1;}
     finally{app.Close();}
    };
    Application.Run(app);
   }
   return;
  }
  bool switching=args.Contains("--wait-instance");
  bool ordinary=!switching;
  if(ordinary&&PanelInstance.RequestActivation(scope))return;
  if(!args.Contains("--no-admin")&&!StartupBridge.IsAdmin()){
   using(var launch=PanelInstance.Gate(scope,"launch")){
    if(!PanelInstance.Acquire(launch,ordinary?0:15000))return;
    try{if((!ordinary||!PanelInstance.RequestActivation(scope))&&StartupBridge.TryElevated(switching))return;}
    finally{launch.ReleaseMutex();}
   }
  }
  using(var only=new PanelInstance(scope,ordinary?0:15000)){
   if(!only.IsOwner)return;
   EmbeddedNotices.Export();
   var app=new PanelApp();
   app.BindInstance(only);Application.Run(app);
  }
 }
}
static class EmbeddedNotices {
 internal static void Export(){
  try{
   var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"licenses");
   Directory.CreateDirectory(dir);
   if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
   var asm=typeof(EmbeddedNotices).Assembly;
   foreach(string name in asm.GetManifestResourceNames().Where(n=>n.StartsWith("FlowLink.License.",StringComparison.Ordinal))){
    var file=Path.Combine(dir,name.Substring("FlowLink.License.".Length));
    if(File.Exists(file))continue;
    using(var src=asm.GetManifestResourceStream(name))
    using(var dst=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))src.CopyTo(dst);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
}
static class StartupBridge {
 internal static bool IsAdmin() {
  using(var identity=WindowsIdentity.GetCurrent())
   return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
 }
 internal static bool TryElevated(bool switching=false){
  try{
   using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,switching?"--wait-instance":""){
     UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath)})){
    if(child==null)return false;
    for(int i=0;i<30&&!PanelInstance.HasActivationHandle(AppStorage.InstanceScope)&&!child.WaitForExit(50);i++){}
    return true;
   }
  }catch(System.ComponentModel.Win32Exception){return false;}
 }
}
sealed class Job : IDisposable {
 [DllImport("kernel32", SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr a,string n);
 [DllImport("kernel32", SetLastError=true)] static extern bool SetInformationJobObject(IntPtr j,int c,IntPtr p,uint length);
 [DllImport("kernel32", SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr j,IntPtr p);
 [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
 [StructLayout(LayoutKind.Sequential)] struct Basic {
  public long a,b; public uint flags; public UIntPtr c,d; public uint e; public UIntPtr f; public uint g,h;
 }
 [StructLayout(LayoutKind.Sequential)] struct Extended {
  public Basic basic; public ulong a,b,c,d,e,f; public UIntPtr g,h,i,k;
 }
 IntPtr h;
 public string Runner;
 public Job() {
  h=CreateJobObject(IntPtr.Zero,null);
  if(h==IntPtr.Zero) throw new InvalidOperationException("Не удалось создать группу процессов.");
  var x=new Extended(); x.basic.flags=0x2000;
  int n=Marshal.SizeOf(x); var p=Marshal.AllocHGlobal(n);
  try { Marshal.StructureToPtr(x,p,false); if(!SetInformationJobObject(h,9,p,(uint)n)) { Dispose(); throw new InvalidOperationException("Не удалось настроить остановку профиля."); } }
  finally { Marshal.FreeHGlobal(p); }
 }
 public void Add(Process p) {
  if(!AssignProcessToJobObject(h,p.Handle)) throw new InvalidOperationException("Windows не разрешила отслеживать дочерний процесс.");
 }
 public void Dispose() { if(h!=IntPtr.Zero) { CloseHandle(h); h=IntPtr.Zero; } if(Runner!=null){try{File.Delete(Runner);}catch(IOException){}catch(UnauthorizedAccessException){}} }
}
sealed class Engine {
 public string Root, Tag;
 static readonly Regex TagPattern=new Regex(@"^2\.\d{1,4}\.\d{1,4}$");
 static readonly Regex ProfilePattern=new Regex(@"^general(?: \([A-Za-z0-9 _.-]{1,60}\))?\.bat$",RegexOptions.IgnoreCase);
 public static string Cache=Path.Combine(AppStorage.Root,"Flowseal");
 public static readonly string ReleasePage="https://github.com/Flowseal/zapret-discord-youtube/releases";
 public string[] Profiles() { return Directory.GetFiles(Root,"*.bat").Select(Path.GetFileName).Where(x=>ProfilePattern.IsMatch(x)).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray(); }
 static bool Valid(string d) {
  return File.Exists(Path.Combine(d,"service.bat")) && File.Exists(Path.Combine(d,@"bin\winws2.exe")) &&
   File.Exists(Path.Combine(d,@"lua\zapret-lib.lua")) && Directory.Exists(Path.Combine(d,"lists")) &&
   Directory.GetFiles(d,"*.bat").Select(Path.GetFileName).Any(x=>ProfilePattern.IsMatch(x));
 }
 public static Engine ReadCache() {
  if(!Directory.Exists(Cache)) return null;
  return Directory.GetDirectories(Cache).Select(x=>Path.GetFileName(x)).Where(x=>TagPattern.IsMatch(x))
   .OrderByDescending(x=>new Version(x)).Select(x=>new Engine {Root=Path.Combine(Cache,x),Tag=x})
   .FirstOrDefault(x=>File.Exists(x.Root+".verified") && Valid(x.Root));
 }
 internal static WebClient Client() {
  var w=new LimitedWebClient(); w.Headers[HttpRequestHeader.UserAgent]="FlowLink/1.1.3";
  return w;
 }
 sealed class LimitedWebClient : WebClient {
  protected override WebRequest GetWebRequest(Uri address) { var w=base.GetWebRequest(address); w.Timeout=12000; var h=w as HttpWebRequest; if(h!=null)h.ReadWriteTimeout=12000; return w; }
 }
 internal static Dictionary<string,object> FindAsset(Dictionary<string,object> release,string name) {
  return ((System.Collections.IEnumerable)release["assets"]).Cast<object>().OfType<Dictionary<string,object>>().Single(x=>(string)x["name"]==name);
 }
 public static Engine Fetch() {
  string api="https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest";
  Dictionary<string,object> release;
  using(var w=Client()) release=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(w.DownloadString(api));
  var tag=(string)release["tag_name"];
  if(!TagPattern.IsMatch(tag) || (bool)release["prerelease"] || (bool)release["draft"]) throw new InvalidOperationException("У последнего релиза формат, который эта версия панели не поддерживает.");
  var old=ReadCache(); if(old!=null && new Version(old.Tag)>=new Version(tag)) return old;
  var name="zapret-discord-youtube-"+tag+".zip";
  var asset=FindAsset(release,name);
  string url="https://github.com/Flowseal/zapret-discord-youtube/releases/download/"+tag+"/"+name;
  if((string)asset["browser_download_url"]!=url) throw new InvalidDataException("Ссылка на архив не совпала с официальной.");
  object sha;
  var hash=asset.TryGetValue("digest",out sha) ? sha as string : null;
  if(hash==null || !Regex.IsMatch(hash,@"^sha256:[a-f0-9]{64}$",RegexOptions.IgnoreCase)) throw new InvalidDataException("GitHub не предоставил SHA-256 архива.");
  var size=Convert.ToInt64(asset["size"]);
  if(size<1 || size>30*1024*1024) throw new InvalidDataException("Неожиданный размер архива.");
  Directory.CreateDirectory(Cache);
  string stage=Path.Combine(Cache,"pending-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(stage);
  string zip=Path.Combine(stage,"payload.zip");
  try {
   using(var w=Client()) w.DownloadFile(url,zip);
   if(new FileInfo(zip).Length!=size) throw new InvalidDataException("Размер загруженного архива не совпал.");
   using(var s=File.OpenRead(zip)) using(var h=SHA256.Create())
    if(!String.Equals("sha256:"+BitConverter.ToString(h.ComputeHash(s)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Контрольная сумма архива не совпала.");
   var payload=Path.Combine(stage,"files");
   Extract(zip,payload);
   var root=Valid(payload)?payload:Directory.GetDirectories(payload).SingleOrDefault(Valid);
   if(root==null) throw new InvalidDataException("В архиве отсутствуют обязательные файлы Flowseal 2.x.");
   var dest=Path.Combine(Cache,tag);
   if(Directory.Exists(dest)) {
    if(File.Exists(dest+".verified") && Valid(dest)) return new Engine {Root=dest,Tag=tag};
    throw new IOException("Версия уже есть в папке, но не отмечена как проверенная.");
   }
   Directory.Move(root,dest);
   File.WriteAllText(dest+".verified",hash);
   return new Engine { Root=dest,Tag=tag };
  } finally { if(Directory.Exists(stage)) Directory.Delete(stage,true); }
 }
 internal static void Extract(string zip,string dir) {
  Directory.CreateDirectory(dir);
  string prefix=Path.GetFullPath(dir)+Path.DirectorySeparatorChar;
  using(var stream=File.OpenRead(zip)) using(var z=new ZipArchive(stream,ZipArchiveMode.Read)) {
   if(z.Entries.Count>2500 || z.Entries.Sum(e=>e.Length)>100*1024*1024) throw new InvalidDataException("Архив слишком большой.");
   foreach(var e in z.Entries) {
    var parts=e.FullName.Split(new[]{'/','\\'},StringSplitOptions.RemoveEmptyEntries);
    if(parts.Length==0 || e.FullName.StartsWith("/") || e.FullName.StartsWith("\\") || parts.Any(x=>x==".." || x=="." || x.EndsWith(".") || x.EndsWith(" ") || x.IndexOf(':')>=0)) throw new InvalidDataException("Небезопасный путь в архиве.");
    var p=Path.GetFullPath(Path.Combine(dir,Path.Combine(parts)));
    if(!p.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Файл выходит за папку распаковки.");
    if(e.Name.Length==0) Directory.CreateDirectory(p);
    else { Directory.CreateDirectory(Path.GetDirectoryName(p)); using(var src=e.Open()) using(var dst=new FileStream(p,FileMode.CreateNew)) src.CopyTo(dst); }
   }
  }
 }
 public static bool ExternalRunning() {
  return Process.GetProcessesByName("winws").Concat(Process.GetProcessesByName("winws2")).Any(p=>{using(p)return !p.HasExited;});
 }
 static readonly Regex StartLine = new Regex(@"(?im)^([ \t]*)start[ \t]+""[^""\r\n]*""[ \t]+/min[ \t]+(?=""%BIN%winws2\.exe"")");
 internal static string QuietProfile(string original) {
  if(StartLine.Matches(original).Count!=1)throw new InvalidDataException("Профиль имеет неизвестный формат тихого запуска.");
  return StartLine.Replace(original,"$1start \"\" /b ",1);
 }
 public Job Start(string profile) {
  if(!Profiles().Contains(profile,StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Профиль отсутствует.");
  if(ExternalRunning()) throw new InvalidOperationException("Уже работает другая копия Zapret. Панель её не останавливает.");
  var job=new Job(); Process p=null;
  try {
   var actual=profile;
   var source=File.ReadAllText(Path.Combine(Root,profile));
   if(File.Exists(Path.Combine(Root,@"bin\winws2.exe"))){
    actual=".panel-"+Guid.NewGuid().ToString("N")+".cmd";
    job.Runner=Path.Combine(Root,actual);
    File.WriteAllText(job.Runner,QuietProfile(source),new UTF8Encoding(false));
   }
   var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /q /c \"set /p ZP_GATE= & call \"%ZP_PROFILE%\"\"") {
    UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true, WorkingDirectory=Root
   };
   info.EnvironmentVariables["ZP_PROFILE"]=actual;
   info.EnvironmentVariables["NO_UPDATE_CHECK"]="1";
   p=Process.Start(info);
   try {job.Add(p);} catch {if(!p.HasExited)p.Kill(); throw;}
   p.StandardInput.WriteLine("go"); p.StandardInput.Close();
   return job;
  } catch {job.Dispose(); throw;} finally {if(p!=null)p.Dispose();}
 }
 public bool Running() {
  string exe=Path.Combine(Root,@"bin\winws2.exe");
  return Process.GetProcessesByName("winws2").Any(p=>{using(p){try{return String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase);}catch{return false;}}});
 }
 public async Task<bool> WaitReady(CancellationToken token) {
  for(int n=0;n<40;n++) {await Task.Delay(100,token);if(Running()){await Task.Delay(150,token);return Running();}}
  return false;
 }
}


static class TelegramApp {
 internal const string Repo="https://github.com/Flowseal/tg-ws-proxy";
 internal static string AssetName(string architecture) {
  return architecture=="ARM64"?"TgWsProxy_windows_arm64.exe":(architecture=="AMD64"?"TgWsProxy_windows.exe":null);
 }

 internal const string Version="v1.12.0";
 const string Hash="sha256:859575ced24c65fadfa189bef8c75611f3f0a149633e553320434625fa84d67a";
 const long Size=21843941;
 internal const int Port=1443;
 internal static string EnsureBundled() {
  var name=AssetName(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432")??Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"));
  if(name!="TgWsProxy_windows.exe")throw new InvalidOperationException("Требуется Windows x64.");
  var folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Telegram");
  var bundled=Path.Combine(folder,name);
  var cached=Path.Combine(Path.GetDirectoryName(Engine.Cache),"TelegramPanel",Version,name);
  InstallVerified(bundled,Hash,Size,stage=>{
   if(Verify(cached,Hash,Size))File.Copy(cached,stage);
   else DownloadOfficial(Repo+"/releases/download/"+Version+"/"+name,stage);
  });
  return bundled;
 }
 // Never execute or replace an unverified file. Failed transfers stay out of the final path.
 internal static void InstallVerified(string dest,string hash,long size,Action<string> acquire) {
  var dir=Path.GetDirectoryName(dest);
  Directory.CreateDirectory(dir);
  if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Папка Telegram перенаправлена.");
  if(File.Exists(dest)){
   if(!Verify(dest,hash,size))throw new InvalidDataException("Файл Telegram не прошёл проверку. Удалите неподходящий файл и повторите.");
   return;
  }
  var stage=Path.Combine(dir,Guid.NewGuid().ToString("N")+".part");
  try{
   acquire(stage);
   if(!Verify(stage,hash,size))throw new InvalidDataException("Загруженный Telegram-прокси не прошёл проверку SHA-256.");
   try{File.Move(stage,dest);}
   catch(IOException){if(!Verify(dest,hash,size))throw;}
   if(!Verify(dest,hash,size))throw new InvalidDataException("Файл Telegram не прошёл итоговую проверку.");
  }finally{if(File.Exists(stage))File.Delete(stage);}
 }
 internal static bool ReleaseUriAllowed(Uri uri){
  return uri!=null&&uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.IsDefaultPort&&String.IsNullOrEmpty(uri.UserInfo)&&
   (uri.Host=="github.com"||uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com");
 }
 static void DownloadOfficial(string url,string stage){
  Uri uri=new Uri(url);
  using(var deadline=new CancellationTokenSource(120000)){
   for(int redirect=0;redirect<=4;redirect++){
    if(!ReleaseUriAllowed(uri))throw new InvalidDataException("Недопустимый адрес загрузки Telegram.");
    deadline.Token.ThrowIfCancellationRequested();
    var req=(HttpWebRequest)WebRequest.Create(uri);
    req.UserAgent="FlowLink/1.1.3";req.Timeout=15000;req.ReadWriteTimeout=15000;req.AllowAutoRedirect=false;
    using(deadline.Token.Register(()=>req.Abort()))
    using(var response=(HttpWebResponse)req.GetResponse()){
     var code=(int)response.StatusCode;
     if(code==301||code==302||code==303||code==307||code==308){
      var location=response.Headers[HttpResponseHeader.Location];Uri next;
      if(String.IsNullOrEmpty(location)||!Uri.TryCreate(uri,location,out next)||!ReleaseUriAllowed(next))
       throw new InvalidDataException("Недопустимое перенаправление Telegram.");
      uri=next;continue;
     }
     if(code!=200||response.ContentLength>=0&&response.ContentLength!=Size)throw new InvalidDataException("Размер файла Telegram не совпал.");
     using(var src=response.GetResponseStream())
     using(var dst=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
      var bytes=new byte[65536];long total=0;int read;
      while((read=src.Read(bytes,0,bytes.Length))>0){
       deadline.Token.ThrowIfCancellationRequested();total+=read;
       if(total>Size)throw new InvalidDataException("Файл Telegram превышает ожидаемый размер.");
       dst.Write(bytes,0,read);
      }
      if(total!=Size)throw new InvalidDataException("Загрузка Telegram неполная.");
     }
     return;
    }
   }
   throw new InvalidDataException("Слишком много перенаправлений Telegram.");
  }
 }
 internal static string GetVerified() {
  var bundled=EnsureBundled();
  var dir=Path.Combine(Path.GetDirectoryName(Engine.Cache),"TelegramPanel",Version);
  var dest=Path.Combine(dir,Path.GetFileName(bundled));
  InstallVerified(dest,Hash,Size,stage=>File.Copy(bundled,stage));
  return dest;
 }
 internal static string Setup(string exe) {
  var dir=Path.Combine(Path.GetDirectoryName(exe),"TgWsProxy_data");
  Directory.CreateDirectory(dir);
  var path=Path.Combine(dir,"config.json");
  var json=new JavaScriptSerializer();
  if(!File.Exists(path)){
   var bytes=new byte[16];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
   string key=BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
   var cfg=new Dictionary<string,object>{{"host","127.0.0.1"},{"port",Port},{"secret",key},{"check_updates",false}};
   using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
    using(var writer=new StreamWriter(f,new UTF8Encoding(false)))writer.Write(json.Serialize(cfg));
  }
  var values=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
  var secret=Convert.ToString(values["secret"]);
  if(Convert.ToString(values["host"])!="127.0.0.1"||Convert.ToInt32(values["port"])!=Port||
   !Regex.IsMatch(secret,@"\A[0-9a-fA-F]{32}\z"))throw new InvalidDataException("Внешние настройки прокси не совпадают с настройками панели.");
  var marker=Path.Combine(dir,".first_run_done_mtproto");
  if(!File.Exists(marker))using(File.Create(marker)){}
  return "tg://proxy?server=127.0.0.1&port="+Port+"&secret=dd"+secret;
 }
 internal static bool PortListening() {
  return System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
    .Any(e=>e.Port==Port&&(e.Address.Equals(IPAddress.Loopback)||e.Address.Equals(IPAddress.Any)||e.Address.Equals(IPAddress.IPv6Any)));
 }
 internal static bool ExistingProxy() {
  return Process.GetProcesses().Any(p=>{using(p){return p.ProcessName.StartsWith("TgWsProxy",StringComparison.OrdinalIgnoreCase);}});
 }
 static bool Verify(string f,string hash,long size) {
  if(!File.Exists(f)||(File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0||new FileInfo(f).Length!=size)return false;
  using(var stream=File.OpenRead(f))using(var sha=SHA256.Create())
   return String.Equals("sha256:"+BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase);
 }
}
sealed class FailureGate {
 bool good; int failed;
 internal bool SeenHealthy {get{return good;}}
 internal bool Sample(int mask) {
  if(mask==0){good=true;failed=0;return false;}
  if(!good)return false;
  bool again=(failed&mask)!=0;failed=mask;return again;
 }
 internal void Reset(){good=false;failed=0;}
}
sealed class PowerButton : Button {
 public Color FillColor=Color.Teal, RingColor=Color.Silver, GlyphColor=Color.White;
 public PowerButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);Cursor=Cursors.Hand;}
 protected override void OnPaint(PaintEventArgs e) {
  e.Graphics.Clear(Parent.BackColor);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
  float n=Math.Min(Width,Height)-5,x=(Width-n)/2,y=(Height-n)/2,w=n*.30f,cx=Width/2f,cy=Height/2f;
  using(var b=new SolidBrush(RingColor)) e.Graphics.FillEllipse(b,x,y,n,n);
  float inset=n*.08f;using(var b=new SolidBrush(FillColor))e.Graphics.FillEllipse(b,x+inset,y+inset,n-2*inset,n-2*inset);
  using(var p=new Pen(GlyphColor,Math.Max(2,n*.039f))){
   p.StartCap=System.Drawing.Drawing2D.LineCap.Round;p.EndCap=p.StartCap;
   e.Graphics.DrawArc(p,cx-w/2,cy-w/2,w,w,303,294);
   e.Graphics.DrawLine(p,cx,cy-w*.70f,cx,cy-w*.05f);
  }
  if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(1,1,Width-2,Height-2),GlyphColor,Parent.BackColor);
 }
}


sealed class QuietButton : Button {
 public Color DisabledText, DisabledBack, Edge;
 protected override void OnPaint(PaintEventArgs e) {
  if(Enabled||DisabledBack.IsEmpty){base.OnPaint(e);return;}
  e.Graphics.Clear(DisabledBack);
  using(var pen=new Pen(Edge))e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,ClientSize.Width-1),Math.Max(0,ClientSize.Height-1));
  TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,DisabledText,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
 }
}
sealed class RoundedCard : TableLayoutPanel {
 protected override void OnSizeChanged(EventArgs e){
  base.OnSizeChanged(e);
  if(Width<24||Height<24)return;
  using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
   int d=20;
   path.AddArc(0,0,d,d,180,90);path.AddArc(Width-d,0,d,d,270,90);
   path.AddArc(Width-d,Height-d,d,d,0,90);path.AddArc(0,Height-d,d,d,90,90);path.CloseFigure();
   Region=new Region(path);
  }
 }
}
sealed partial class PanelApp : Form {
 Color background=Color.FromArgb(17,21,32), surface=Color.FromArgb(27,34,49), muted=Color.FromArgb(163,176,197), mint=Color.FromArgb(99,230,190);
 readonly DataGridView grid=new DataGridView();
 readonly Label status=new Label(), ver=new Label();
 DateTime lastNetworkCheck;
 
 ToolStripMenuItem trayState, trayNetwork, trayProxy;
 readonly Button check=new QuietButton(), start=new QuietButton(), stop=new QuietButton(), download=new QuietButton(), admin=new QuietButton();
 readonly CheckBox automatic=new CheckBox();
 readonly System.Windows.Forms.Timer updates=new System.Windows.Forms.Timer(), heartbeat=new System.Windows.Forms.Timer();
 Engine engine, pending; Job live; CancellationTokenSource cancel; bool working, updating, closing;
 static string LastProfile {get{return Path.Combine(Path.GetDirectoryName(Engine.Cache),"last-profile");}}
 static string Preference {get{return Path.Combine(AppStorage.Root,"flowseal-auto.txt");}}
 static string AutoProfilePreference {get{return Path.Combine(AppStorage.Root,"flowseal-start-profile.txt");}}
 static bool IsAdmin(){return StartupBridge.IsAdmin();}
 static void SetupButton(Button b,string text,Color color,Color foreground) {
  b.Text=text;b.AutoSize=true;b.MinimumSize=new Size(76,32);b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
  b.BackColor=color;b.ForeColor=foreground;b.Margin=new Padding(0,0,9,6);
 }
 Label Line(string name,float size,Color color) {return new Label{Text=name,AutoSize=true,Font=new Font("Segoe UI",size),ForeColor=color,Margin=new Padding(0,4,0,6)};}

 readonly Label headline=new Label(), subtitle=new Label(), themeCaption=new Label(), heroMode=new Label();
 readonly ComboBox theme=new ComboBox();
 readonly PowerButton primary=new PowerButton();
 readonly Button details=new QuietButton(), again=new QuietButton(), fastAll=new QuietButton(), refresh=new QuietButton(), telegram=new QuietButton();
 readonly CheckBox autoSwitch=new CheckBox();
 readonly System.Windows.Forms.Timer monitor=new System.Windows.Forms.Timer();
 readonly FailureGate gate=new FailureGate();
 bool recovering, abortRecovery, telegramBusy, telegramInstalling, proxyReady;
 Process proxyProcess; Job proxyJob; string proxyLink;
 readonly Label proxyTitle=new Label(), proxyNote=new Label();
 readonly Button connectTelegram=new QuietButton(), copyReport=new QuietButton();
 readonly TableLayoutPanel proxyCard=new RoundedCard();
 readonly System.Windows.Forms.Timer proxyWatch=new System.Windows.Forms.Timer();
 DateTime retryAfter;
 readonly Label actionHint=new Label(), discordChip=new Label(), youtubeChip=new Label();
 readonly ComboBox profiles=new ComboBox();
 readonly FlowLayoutPanel chips=new FlowLayoutPanel();
 readonly ToolTip tip=new ToolTip();
 string[] liveReadings;
 DateTime refreshedAt;
 bool refreshing;
 sealed class Entry {public string File;public override string ToString(){return NameOf(File);}}
 readonly TableLayoutPanel page=new TableLayoutPanel(), drawer=new TableLayoutPanel(), header=new TableLayoutPanel(), hero=new RoundedCard();
 readonly FlowLayoutPanel mainActions=new FlowLayoutPanel(), tools=new FlowLayoutPanel();
 readonly ProgressBar progress=new ProgressBar();
 readonly Panel viewport=new Panel();
 readonly Panel deck=new Panel{Dock=DockStyle.Fill};
 async Task StartWebUi(){
  try{await webHost.Start();}
  finally{
   if(!IsDisposed&&!closing){
    Opacity=1;
   }
  }
 }
 internal void ExportState(string dir){
  foreach(int index in new[]{1,2}){
   theme.SelectedIndex=index;
   File.WriteAllText(Path.Combine(dir,"state"+index+".json"),new JavaScriptSerializer().Serialize(PanelState()),new UTF8Encoding(false));
  }
 }
 object PanelState(){
  return new{kind="shell",theme=dark?"dark":"light",themeMode=theme.SelectedIndex,version=typeof(PanelApp).Assembly.GetName().Version.ToString(3),fixture=preview,localBuild=true,
   zapret=new{diagnosticOnly=DiagnosticOnly(),repairChoices=RepairChoices(),selectedId,repairText,repairAdapter,repairEnabled,repairBusy,repairBackup,systemDns,controlDns,releaseText=release.Text,releaseBusy,showRelease,releaseTag=release.Tag,desktopNote,
    measureTime,measureSource,directTime,baseD=Direct(directReadings,0),baseY=Direct(directReadings,1),completed,total,scanStep,
    headline=headline.Text,subtitle=subtitle.Text,primary=primary.Text,canPower=primary.Enabled,
    online=live!=null,testing=cancel!=null,canStop=stop.Enabled,canSearch=again.Enabled,canQuick=fastAll.Enabled,canFull=check.Enabled,
    probing=singleProbe!=null,canProbe=refresh.Enabled,canPick=profiles.Enabled,canTelegram=telegram.Enabled,telegram=telegram.Text,proxy=proxyNote.Text,proxyReady=proxyReady,
    canTelegramOpen=connectTelegram.Enabled,autoAlt=autoSwitch.Checked,autoUpdates=automatic.Checked,autoStart=!preview&&startupEnabled,autoProfile=autoProfile,
    discord=discordChip.Text,youtube=youtubeChip.Text,engine=ver.Text,selected=profiles.SelectedIndex,
    active=NameOf(activeProfile),recommended=NameOf(recommendation),status=status.Text,
    canUpdateEngine=download.Enabled,
    items=grid.Rows.Cast<DataGridViewRow>().Select((r,i)=>new{id=i,name=NameOf(Convert.ToString(r.Cells[0].Value)),at=Convert.ToString(r.Tag),discord=Cell(r,1),youtube=Cell(r,2),result=Convert.ToString(r.Cells[3].Value)}).ToArray()}};
 }
 async Task PanelWebAction(string op,object value){
  if(closing||IsDisposed)return;
  if(op=="theme"&&value is int&&(int)value>=0&&(int)value<=2){theme.SelectedIndex=(int)value;return;}
  if(!op.StartsWith("panel:",StringComparison.Ordinal))return;
  if(preview)return;
  switch(op){
  case "panel:dns-retry":await RepairAction("retry");break;
  case "panel:dns-pick":PickAdapter(value as string);break;
  case "panel:dns-enable":await RepairAction("on");break;
  case "panel:dns-disable":await RepairAction("off");break;
  case "panel:release-check":await CheckRelease(true);break;
  case "panel:release-hide":showRelease=false;break;
  case "panel:release-open":DesktopAction("release");break;
  case "panel:folder":DesktopAction("folder");break;
  case "panel:shortcut":DesktopAction("shortcut");break;
  case "panel:profile":
   if(profiles.Enabled&&value is int&&(int)value>=0&&(int)value<profiles.Items.Count){int i=(int)value;showDirect=false;recommendation=null;recommendationBrowserOnly=false;profiles.SelectedIndex=i;Remember(((Entry)profiles.Items[i]).File);RefreshButtons();}break;
  case "panel:power":if(primary.Enabled)await PrimaryAction();break;
  case "panel:elevate":if(!IsAdmin())Elevate();break;
  case "panel:stop":if(stop.Enabled)StopAction();break;
  case "panel:search":if(again.Enabled)await Scan(true);break;
  case "panel:quick":if(fastAll.Enabled)await Scan(true,true);break;
  case "panel:full":if(check.Enabled)await Scan(false);break;
  case "panel:probe":if(singleProbe!=null){singleProbe.Cancel();break;}if(refresh.Enabled){if(live==null)await ProbeWithoutZapret();else await RefreshNetwork();}break;
  case "panel:alt":if(value is bool&&SaveSwitch(Path.Combine(AppStorage.Root,"flowseal-auto-strategy.txt"),(bool)value))autoSwitch.Checked=(bool)value;break;
  case "panel:auto-start":if(value is bool)SetStartup((bool)value);break;
  case "panel:auto-profile":if(value is bool&&SaveSwitch(AutoProfilePreference,(bool)value))autoProfile=(bool)value;break;
  case "panel:auto-updates":if(value is bool)automatic.Checked=(bool)value;break;
  case "panel:telegram":if(telegram.Enabled)await ToggleTelegram();break;
  case "panel:open-telegram":if(connectTelegram.Enabled)OpenTelegram();break;
  case "panel:copy":CopyDiagnostics();break;
  case "panel:update-flowseal":if(download.Enabled)await Download(true);break;
  }
 }
 bool startupEnabled,autoProfile,recommendationBrowserOnly;
 static bool ReadSwitch(string file){
  try{return File.Exists(file)&&new FileInfo(file).Length<=8&&File.ReadAllText(file)=="on";}
  catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 bool SaveSwitch(string file,bool enabled){
  try{Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,enabled?"on":"off");return true;}
  catch(IOException){status.Text="Не удалось сохранить настройку.";}
  catch(UnauthorizedAccessException){status.Text="Нет доступа к настройкам приложения.";}
  RefreshButtons();return false;
 }
 async Task StartPreferredProfile(){
  if(!autoProfile||engine==null)return;
  string preferred=Preferred();
  if(!engine.Profiles().Contains(preferred,StringComparer.OrdinalIgnoreCase))return;
  if(!IsAdmin()){status.Text="Для автоматического запуска стратегии нужны права администратора.";RefreshButtons();return;}
  await StartProfile(preferred);
 }
 void SetStartup(bool enabled){
  try{WinAutoStart.Set(Application.ExecutablePath,enabled);startupEnabled=enabled;status.Text=enabled?"Автозапуск включён.":"Автозапуск выключен.";}
  catch(Exception e){if(!(e is UnauthorizedAccessException)&&!(e is System.Security.SecurityException)&&!(e is IOException))throw;status.Text="Не удалось изменить автозапуск.";}
  RefreshButtons();
 }
 async Task PrimaryAction(){
  if(cancel!=null||live!=null){StopAction();return;}
  if(engine==null){await Download(true);return;}
  if(!IsAdmin()){Elevate();return;}
  if(recommendation!=null){await StartProfile(recommendation);return;}
  var selected=profiles.SelectedItem as Entry;
  if(selected!=null){await StartProfile(selected.File);return;}
  await Scan(true);
 }
 void OpenTelegram(){
  if(proxyReady&&proxyLink!=null)try{Process.Start(new ProcessStartInfo(proxyLink){UseShellExecute=true});}
  catch{proxyNote.Text="Telegram Desktop не открылся";}
 }
 void SizeCommonWindow(){
  var room=Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
  ClientSize=new Size(Math.Min(Px(944),Math.Max(Px(420),room.Width-50)),Math.Min(Px(622),Math.Max(Px(420),room.Height-70)));
  Location=new Point(room.Left+Math.Max(0,(room.Width-Width)/2),room.Top+Math.Max(0,(room.Height-Height)/2));
 }
 PanelWebHost webHost;
 readonly bool preview;
 NotifyIcon tray;
 ContextMenuStrip trayMenu;
 Icon ownIcon;
 bool exitRequested;
 internal bool WasActivated {get;private set;}
 internal void BindInstance(PanelInstance lease,bool restore=true){
  var timer=new System.Windows.Forms.Timer{Interval=140};
  timer.Tick+=(s,e)=>{if(lease.Activated()){WasActivated=true;if(restore)RestoreWindow();}};
  FormClosed+=(s,e)=>timer.Dispose();timer.Start();
 }
 void RestoreWindow(){
  if(!Visible)Show();
  if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
  Activate();
 }
 void CloseWindow(){exitRequested=true;Close();}
 void InitTray(){
  ownIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  if(ownIcon!=null)Icon=ownIcon;
  trayMenu=new ContextMenuStrip();
  trayMenu.Items.Add("Открыть FlowLink",null,(s,e)=>RestoreWindow());
  trayMenu.Items.Add(new ToolStripSeparator());
  trayState=(ToolStripMenuItem)trayMenu.Items.Add("");
  trayNetwork=(ToolStripMenuItem)trayMenu.Items.Add("");
  trayProxy=(ToolStripMenuItem)trayMenu.Items.Add("");
  trayState.Enabled=trayNetwork.Enabled=trayProxy.Enabled=false;
  trayMenu.Items.Add(new ToolStripSeparator());
  trayMenu.Items.Add("Выход",null,async(s,e)=>{
   if(exitRequested){RestoreWindow();return;}
   exitRequested=true;
   if(working||recovering){RestoreWindow();StopAction();while((working||recovering)&&!IsDisposed)await Task.Delay(150);}
   if(!IsDisposed)Close();
  });
  tray=new NotifyIcon{Icon=Icon??SystemIcons.Application,Text="FlowLink",ContextMenuStrip=trayMenu,Visible=true};
  trayMenu.Opening+=(s,e)=>UpdateTray();
  tray.MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Left)RestoreWindow();};
  FormClosed+=(s,e)=>{
   if(tray!=null){tray.Visible=false;tray.Dispose();}
   if(trayMenu!=null)trayMenu.Dispose();
   if(ownIcon!=null)ownIcon.Dispose();
  };
 }
 void UpdateTray(){
  if(tray==null)return;
  string profile=live==null?"Профиль выключен":"Активен "+NameOf(activeProfile);
  string network=lastNetworkCheck==default(DateTime)?"HTTPS: не проверялся":"Последний HTTPS: "+lastNetworkCheck.ToString("g");
  string proxy=telegramBusy?(telegramInstalling?"Загрузка прокси":"Прокси запускается"):proxyReady?"Локальный прокси запущен":"Прокси выключен";
  trayState.Text=cancel!=null?"Идёт проверка":profile;
  trayNetwork.Text=network;trayProxy.Text=proxy;
  string tipText=trayState.Text+"\n"+(lastNetworkCheck==default(DateTime)?"Не проверялся":lastNetworkCheck.ToString("HH:mm"))+" · "+(proxyReady?"Прокси вкл.":"Прокси выкл.");
  tray.Text=tipText.Length<=63?tipText:"FlowLink · "+(live==null?"Выключено":"Профиль активен");
 }
 static string ShortTrayName(string text){var name=(text??"").Replace("&","&&");return name.Length>46?name.Substring(0,45)+"…":name;}
 bool expanded, dark;
 string recommendation, activeProfile;
 Color ink, selection, accentInk, border, healthy, error;
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 void CaptionTheme() {
  if(!IsHandleCreated)return;
  int enabled=dark?1:0;
  try{
   DwmSetWindowAttribute(Handle,20,ref enabled,4);
   int caption=ColorTranslator.ToWin32(dark?Color.FromArgb(17,17,19):Color.FromArgb(238,238,244));
   int foreground=ColorTranslator.ToWin32(dark?Color.FromArgb(250,250,250):Color.FromArgb(25,25,35));
   DwmSetWindowAttribute(Handle,35,ref caption,4);DwmSetWindowAttribute(Handle,36,ref foreground,4);
  }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
 }
 protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);CaptionTheme();}
 static string ThemePreference {get{return Path.Combine(Path.GetDirectoryName(Engine.Cache),"theme.txt");}}
 static bool SystemDark() {
  try {return (int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;}
  catch{return false;}
 }
 static int ReadTheme() {
  try {var t=File.ReadAllText(ThemePreference).Trim();return t=="light"?1:t=="dark"?2:0;}catch{return 2;}
 }
 void ThemeButton(Button b, bool major) {
  b.UseVisualStyleBackColor=false;
  b.BackColor=major?mint:surface;b.ForeColor=major?accentInk:ink;
  b.FlatAppearance.BorderColor=major?mint:border;
  b.FlatAppearance.BorderSize=major?0:1;
  b.FlatAppearance.MouseOverBackColor=major?(dark?Color.FromArgb(158,183,218):Color.FromArgb(54,77,109)):selection;
  b.FlatAppearance.MouseDownBackColor=selection;
  var q=b as QuietButton;
  if(q!=null){q.DisabledBack=background;q.DisabledText=muted;q.Edge=border;q.Invalidate();}
 }
 void ApplyTheme() {
  dark=theme.SelectedIndex==2||(theme.SelectedIndex==0&&SystemDark());
  background=dark?Color.FromArgb(9,9,11):Color.FromArgb(248,248,251);
  surface=dark?Color.FromArgb(24,24,27):Color.FromArgb(255,255,255);
  ink=dark?Color.FromArgb(250,250,250):Color.FromArgb(25,25,35);
  muted=dark?Color.FromArgb(161,161,170):Color.FromArgb(88,88,102);
  mint=dark?Color.FromArgb(165,180,252):Color.FromArgb(66,57,187);
  accentInk=dark?Color.FromArgb(22,31,60):Color.White;
  selection=dark?Color.FromArgb(37,36,65):Color.FromArgb(232,231,255);
  border=dark?Color.FromArgb(39,39,42):Color.FromArgb(220,220,231);
  healthy=dark?Color.FromArgb(157,186,165):Color.FromArgb(55,102,77);
  error=dark?Color.FromArgb(227,173,158):Color.FromArgb(136,67,51);
  BackColor=background;ForeColor=ink;hero.BackColor=surface;
  headline.ForeColor=proxyTitle.ForeColor=ink;CaptionTheme();proxyCard.BackColor=surface;proxyNote.ForeColor=muted;subtitle.ForeColor=themeCaption.ForeColor=ver.ForeColor=status.ForeColor=heroMode.ForeColor=muted;
  automatic.ForeColor=autoSwitch.ForeColor=ink;theme.BackColor=surface;theme.ForeColor=ink;
  foreach(Button b in new[]{details,again,fastAll,refresh,telegram,connectTelegram,copyReport,check,start,stop,download,admin})ThemeButton(b,b==fastAll||(b==telegram&&proxyReady));
  profiles.BackColor=surface;profiles.ForeColor=ink;actionHint.ForeColor=healthy;
  UpdateChips();
  grid.BackgroundColor=surface;grid.GridColor=background;grid.DefaultCellStyle.BackColor=surface;
  grid.DefaultCellStyle.ForeColor=ink;grid.DefaultCellStyle.SelectionBackColor=selection;grid.DefaultCellStyle.SelectionForeColor=ink;
  grid.ColumnHeadersDefaultCellStyle.BackColor=background;grid.ColumnHeadersDefaultCellStyle.ForeColor=muted;
  foreach(DataGridViewRow n in grid.Rows)for(int c=1;c<=3;c++)n.Cells[c].Style.ForeColor=
   (Convert.ToString(n.Cells[c].Value).StartsWith("ОК")||Convert.ToString(n.Cells[c].Value)=="Оба доступны")?healthy:Color.Empty;
  if(trayMenu!=null){trayMenu.Renderer=new ToolStripProfessionalRenderer(new PanelMenuColors(surface,selection,border)){RoundedEdges=false};trayMenu.ForeColor=ink;trayMenu.BackColor=surface;}
  theme.Invalidate();Invalidate(true);if(webHost!=null)webHost.Push();
 }
 int Px(int n) {return (int)Math.Round(CurrentAutoScaleDimensions.Width*n/96f);}
 void SetDetails(bool show) {
  expanded=show;viewport.AutoScroll=true;page.AutoSize=true;page.Dock=DockStyle.Top;
  page.RowStyles[5].SizeType=show?SizeType.Absolute:SizeType.AutoSize;
  page.RowStyles[5].Height=show?Px(296):0;
  drawer.Visible=show;details.Text=show?"Скрыть результаты":"Результаты";
  if(show&&viewport.Visible){viewport.PerformLayout();viewport.ScrollControlIntoView(drawer);}
 }
 internal async Task VerifyCleanStart(){
  if(!webHost.StartupOnly)throw new IOException("Legacy layout was visible before WebView initialization.");
  await webHost.Start();
  if(!webHost.Active||!webHost.StartupOnly)throw new IOException("WebView did not replace startup screen.",webHost.LastFailure);
  await webHost.AssertUi("document.querySelector('h1')?.textContent==='FlowLink' && document.querySelectorAll('nav button').length===4","Wrong initial screen");
 }
 internal async Task VerifyWebShell(string directory){
  await VerifyCleanStart();
  foreach(int t in new[]{1,2}){
   theme.SelectedIndex=t;webHost.Push();
   await webHost.AssertUi("document.documentElement.dataset.theme==='"+(t==1?"light":"dark")+"'","Wrong theme");
   await webHost.SavePreview(Path.Combine(directory,t==1?"Light.png":"Dark.png"));
  }
  await webHost.ClickUi("Диагностика");await webHost.AssertUi("!!document.querySelector('table')","Missing table");
  await webHost.ClickUi("Журнал");await webHost.ClickUi("Настройки");
  File.WriteAllText(Path.Combine(directory,"web-ui-smoke.txt"),"Shell OK");
 }
 public PanelApp(bool demo=false) {
  preview=demo;
  if(!preview)Opacity=0;
  Text="FlowLink · "+typeof(PanelApp).Assembly.GetName().Version.ToString(3);StartPosition=FormStartPosition.Manual;
  AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;Font=new Font("Segoe UI",10);
  MinimumSize=new Size(420,420);
  page.Dock=DockStyle.Fill;page.Padding=new Padding(16,12,16,12);page.ColumnCount=1;page.RowCount=6;
  page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  for(int i=0;i<6;i++)page.RowStyles.Add(new RowStyle(i==5?SizeType.Percent:SizeType.AutoSize,i==5?100:0));
  viewport.Dock=DockStyle.Fill;viewport.Controls.Add(page);
  webHost=new PanelWebHost(viewport,PanelState,PanelWebAction);
  deck.Controls.Add(webHost);
  foreach(var c in new Control[]{status,proxyNote})c.TextChanged+=(sender,args)=>webHost.Push();
  foreach(var c in new[]{autoSwitch,automatic})c.CheckedChanged+=(sender,args)=>webHost.Push();
  Controls.Add(deck);
  header.Dock=DockStyle.Fill;header.AutoSize=true;header.ColumnCount=3;
  header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
  var title=Line("FlowLink",18,Color.Empty);title.Font=new Font("Segoe UI Semibold",18);title.Margin=new Padding(0,0,0,2);header.Controls.Add(title,0,0);
  themeCaption.Text="Тема";themeCaption.AutoSize=true;themeCaption.Anchor=AnchorStyles.Left;themeCaption.Margin=new Padding(0,0,8,0);
  theme.FlatStyle=FlatStyle.Flat;theme.DropDownStyle=ComboBoxStyle.DropDownList;theme.Width=148;theme.Anchor=AnchorStyles.Right;theme.DrawMode=DrawMode.OwnerDrawFixed;theme.ItemHeight=20;theme.DropDownWidth=150;
  theme.DrawItem+=(sender,e)=>{
   if(e.Index<0)return;
   bool selected=(e.State&DrawItemState.Selected)!=0&&(e.State&DrawItemState.ComboBoxEdit)==0;using(var b=new SolidBrush(selected?selection:surface))e.Graphics.FillRectangle(b,e.Bounds);
   TextRenderer.DrawText(e.Graphics,Convert.ToString(theme.Items[e.Index]),theme.Font,e.Bounds,ink,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
   e.DrawFocusRectangle();
  };
  theme.Items.AddRange(new object[]{"Системная","Светлая","Тёмная"});theme.SelectedIndex=preview?0:ReadTheme();
  page.Controls.Add(header,0,0);
  hero.Dock=DockStyle.Fill;hero.AutoSize=true;hero.Padding=new Padding(16,12,16,12);hero.Margin=new Padding(0,9,0,5);
  hero.ColumnCount=1;hero.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  heroMode.Text="ПРОФИЛЬ ПОДКЛЮЧЕНИЯ";heroMode.AutoSize=true;heroMode.Anchor=AnchorStyles.None;heroMode.Font=new Font("Segoe UI Semibold",8);
  heroMode.Margin=new Padding(0,0,0,5);hero.Controls.Add(heroMode,0,0);
  headline.Font=new Font("Segoe UI",17,FontStyle.Bold);headline.Anchor=AnchorStyles.None;headline.AutoSize=true;headline.Margin=new Padding(0,0,0,4);hero.Controls.Add(headline,0,2);
  subtitle.AutoSize=true;subtitle.Anchor=AnchorStyles.None;subtitle.MaximumSize=new Size(385,0);subtitle.TextAlign=ContentAlignment.MiddleCenter;subtitle.Margin=new Padding(0,0,0,2);hero.Controls.Add(subtitle,0,3);
  progress.Style=ProgressBarStyle.Marquee;progress.MarqueeAnimationSpeed=25;progress.Height=6;progress.Dock=DockStyle.Fill;
  progress.Margin=new Padding(0,6,0,0);progress.Visible=false;hero.Controls.Add(progress,0,6);
  primary.Size=new Size(82,82);primary.Anchor=AnchorStyles.None;primary.Margin=new Padding(0,0,0,5);hero.Controls.Add(primary,0,1);
  actionHint.Font=new Font("Segoe UI Semibold",11);actionHint.AutoSize=true;actionHint.Anchor=AnchorStyles.None;actionHint.Margin=new Padding(0,5,0,5);hero.Controls.Add(actionHint,0,4);
  chips.AutoSize=true;chips.Anchor=AnchorStyles.None;chips.WrapContents=false;chips.Margin=new Padding(0,1,0,0);
  foreach(var label in new[]{discordChip,youtubeChip}){label.AutoSize=true;label.Padding=new Padding(7,5,7,5);label.Margin=new Padding(2,2,4,0);chips.Controls.Add(label);}
  SetupButton(refresh,"Проверить HTTPS",surface,ink);refresh.Margin=new Padding(3,0,0,1);chips.Controls.Add(refresh);hero.Controls.Add(chips,0,5);
  page.Controls.Add(hero,0,1);
  SetupButton(details,"Результаты",surface,ink);SetupButton(again,"Найти ALT",surface,ink);SetupButton(fastAll,"Быстрая проверка",mint,background);
  profiles.FlatStyle=FlatStyle.Flat;profiles.DropDownStyle=ComboBoxStyle.DropDownList;profiles.Width=166;profiles.Margin=new Padding(0,3,7,0);
  profiles.AccessibleName="Выбранный профиль";
  mainActions.Dock=DockStyle.Fill;mainActions.AutoSize=true;mainActions.Margin=new Padding(0,5,0,0);
  mainActions.Controls.AddRange(new Control[]{profiles,again,fastAll,details});
  page.Controls.Add(mainActions,0,2);

  autoSwitch.AutoSize=true;autoSwitch.Text="Автосмена ALT";autoSwitch.Margin=new Padding(0,4,0,7);
  var extras=new TableLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,ColumnCount=1,Margin=new Padding(0)};
  extras.Controls.Add(autoSwitch,0,0);
  proxyCard.AutoSize=true;proxyCard.Dock=DockStyle.Fill;proxyCard.Padding=new Padding(12,9,10,7);proxyCard.Margin=new Padding(0,2,0,7);
  proxyCard.ColumnCount=2;proxyCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));proxyCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
  proxyTitle.Text="Telegram Desktop";proxyTitle.AutoSize=true;proxyTitle.Font=new Font("Segoe UI Semibold",11);proxyTitle.Margin=new Padding(0,4,8,2);
  proxyNote.AutoSize=true;proxyNote.Margin=new Padding(0,0,4,3);
  proxyNote.Text=preview||File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Telegram","TgWsProxy_windows.exe"))?"Прокси выключен":"Telegram-прокси будет загружен автоматически";
  proxyCard.Controls.Add(proxyTitle,0,0);proxyCard.Controls.Add(proxyNote,0,1);
  SetupButton(telegram,"Включить",surface,ink);SetupButton(connectTelegram,"Подключить Telegram",surface,ink);
  telegram.Margin=new Padding(0,0,0,2);connectTelegram.Margin=new Padding(0,0,0,2);
  telegram.Anchor=connectTelegram.Anchor=AnchorStyles.Right;
  proxyCard.Controls.Add(telegram,1,0);proxyCard.Controls.Add(connectTelegram,1,1);
  extras.Controls.Add(proxyCard,0,1);page.Controls.Add(extras,0,3);
  tip.SetToolTip(autoSwitch,"После двух сбоев подряд попробует другой ALT. Во время поиска связь может кратко прерваться.");
  telegram.Click+=async(s,e)=>await ToggleTelegram();
  connectTelegram.Click+=(s,e)=>OpenTelegram();
  autoSwitch.CheckedChanged+=(s,e)=>{if(!autoSwitch.Checked){gate.Reset();if(recovering)StopAction();}};
  tip.SetToolTip(fastAll,"Один проход по всем профилям. Discord и YouTube проверяются параллельно для каждого профиля.");
  tip.SetToolTip(discordChip,"Время до ответа HTTPS; не голосовой пинг.");
  tip.SetToolTip(youtubeChip,"Время до ответа HTTPS; не проверка воспроизведения видео.");
  var footer=new TableLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=new Padding(0)};
  footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
  status.AutoSize=true;status.Margin=new Padding(0,5,0,5);status.Anchor=AnchorStyles.Left;footer.Controls.Add(status,0,0);footer.SetColumnSpan(status,2);
  page.Controls.Add(footer,0,4);
  Resize+=(sender,args)=>status.MaximumSize=new Size(Math.Max(Px(170),ClientSize.Width-Px(38)),0);
  drawer.Dock=DockStyle.Fill;drawer.ColumnCount=1;drawer.RowCount=4;drawer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
  drawer.RowStyles.Add(new RowStyle(SizeType.AutoSize));drawer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  drawer.RowStyles.Add(new RowStyle(SizeType.AutoSize));drawer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
  tools.Dock=DockStyle.Fill;tools.AutoSize=true;tools.Margin=new Padding(0,2,0,0);
  SetupButton(check,"Проверить все",surface,ink);SetupButton(start,"Включить выбранный",surface,ink);
  SetupButton(stop,"Остановить",surface,ink);SetupButton(download,"Обновить Flowseal",surface,ink);SetupButton(admin,"От администратора",surface,ink);
  SetupButton(copyReport,"Скопировать диагностику",surface,ink);
  copyReport.Click+=(s,e)=>CopyDiagnostics();
  tools.Controls.AddRange(new Control[]{check,start,stop,download,admin,copyReport});drawer.Controls.Add(tools,0,0);
  grid.Dock=DockStyle.Fill;grid.RowHeadersVisible=false;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
  grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;grid.MultiSelect=false;
  grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.EnableHeadersVisualStyles=false;grid.RowTemplate.Height=Px(26);
  grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.ColumnHeadersHeight=Px(30);
  grid.BorderStyle=BorderStyle.None;
  foreach(string c in new[]{"Профиль","Discord","YouTube","Итог"})grid.Columns.Add(c,c);
  grid.Columns[0].FillWeight=205;grid.Columns[3].FillWeight=125;drawer.Controls.Add(grid,0,1);
  automatic.AutoSize=true;automatic.Text="Загружать стабильные обновления автоматически";
  if(!preview){automatic.Checked=ReadSwitch(Preference);autoProfile=ReadSwitch(AutoProfilePreference);autoSwitch.Checked=ReadSwitch(Path.Combine(AppStorage.Root,"flowseal-auto-strategy.txt"));}
  automatic.Margin=new Padding(0,5,0,2);drawer.Controls.Add(automatic,0,2);
  ver.AutoSize=true;ver.Margin=new Padding(0,1,0,0);drawer.Controls.Add(ver,0,3);page.Controls.Add(drawer,0,5);
  details.Click+=(s,e)=>SetDetails(!expanded);
  again.Click+=async(s,e)=>await Scan(true);
  fastAll.Click+=async(s,e)=>await Scan(true,true);
  refresh.Click+=async(s,e)=>await RefreshNetwork();
  profiles.SelectedIndexChanged+=(s,e)=>{UpdateChips();RefreshButtons();};
  primary.Click+=async(s,e)=>await PrimaryAction();
  theme.SelectedIndexChanged+=(s,e)=>{
   ApplyTheme();
   if(!preview)try{Directory.CreateDirectory(Path.GetDirectoryName(ThemePreference));File.WriteAllText(ThemePreference,new[]{"system","light","dark"}[theme.SelectedIndex]);}catch(IOException){}catch(UnauthorizedAccessException){}
  };
  ApplyTheme();SetDetails(false);if(preview)SizeCommonWindow();
  check.Click+=async(s,e)=>await Scan(false);start.Click+=async(s,e)=>await StartSelected();
  stop.Click+=(s,e)=>StopAction();
  download.Click+=async(s,e)=>await Download(true);
  admin.Click+=(s,e)=>Elevate();
  automatic.CheckedChanged+=async(s,e)=>{if(!preview&&SaveSwitch(Preference,automatic.Checked)&&automatic.Checked)await Download(false);};
  grid.SelectionChanged+=(s,e)=>RefreshButtons();
  engine=preview?null:Engine.ReadCache();Populate();
  status.Text=engine==null?"Выберите профиль или загрузите Flowseal.": "Выбери профиль или запусти проверку.";
  if(!preview){startupEnabled=WinAutoStart.Enabled();InitTray();ApplyTheme();}
  Shown+=async(s,e)=>{
   SetDetails(false);
   if(!preview){SizeCommonWindow();await StartWebUi();if(IsDisposed||closing)return;InitReleases();BeginInvoke(new Action(async()=>await CheckRelease(false)));}
   if(!preview){BeginInvoke(new Action(async()=>await PrepareTelegram()));}
   if(!preview&&(engine==null||automatic.Checked))await Download(false);
   if(!preview){await StartPreferredProfile();if(!closing&&!IsDisposed)StartRepair();}
  };
  updates.Interval=6*60*60*1000;updates.Tick+=async(s,e)=>{if(automatic.Checked)await Download(false);};if(!preview)updates.Start();
  heartbeat.Interval=1200;heartbeat.Tick+=(s,e)=>{if(live!=null&&!working&&!recovering&&engine!=null&&!engine.Running()){if(autoSwitch.Checked&&gate.SeenHealthy&&DateTime.UtcNow>=retryAfter){BeginInvoke(new Action(async()=>await Recover()));}else{StopLive();status.Text="Процесс профиля завершился.";RefreshButtons();}}};if(!preview)heartbeat.Start();
  monitor.Interval=30000;monitor.Tick+=async(s,e)=>{if(autoSwitch.Checked)await RefreshNetwork(true);};if(!preview)monitor.Start();
  proxyWatch.Interval=1000;proxyWatch.Tick+=(s,e)=>{if(!telegramBusy&&proxyReady&&!ProxyAlive()){StopProxy();proxyNote.Text="Прокси завершился";RefreshButtons();}};if(!preview)proxyWatch.Start();
  FormClosing+=(s,e)=>{
   if(!preview&&!exitRequested&&e.CloseReason==CloseReason.UserClosing&&tray!=null){
    e.Cancel=true;Hide();
    return;
   }
   if(e.CloseReason==CloseReason.UserClosing&&(working||recovering)){
    e.Cancel=true;if(recovering)abortRecovery=true;if(cancel!=null)cancel.Cancel();return;
   }
   if(repairBusy&&e.CloseReason==CloseReason.UserClosing){stopRepair=true;e.Cancel=true;return;}
   repairTimer.Stop();closing=true;if(singleProbe!=null)singleProbe.Cancel();StopProxy();StopLive();
  };
  Activated+=(s,e)=>{if(theme.SelectedIndex==0&&dark!=SystemDark())ApplyTheme();};
  RefreshButtons();
 }
 static string NameOf(string profile) {
  if(String.IsNullOrEmpty(profile))return "";
  string p=Path.GetFileNameWithoutExtension(profile);
  if(p.StartsWith("general (",StringComparison.OrdinalIgnoreCase)&&p.EndsWith(")"))p=p.Substring(9,p.Length-10);
  return p=="general"?"General":p;
 }
 void Elevate() {
  try {
   if(proxyReady||telegramBusy||working||recovering){status.Text="Останови подключение или дождись завершения операции перед перезапуском.";RefreshButtons();return;}
   using(var elevated=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--wait-instance"){
    UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath)})){
    if(elevated!=null)CloseWindow();
   }
  }
  catch(System.ComponentModel.Win32Exception){status.Text="Windows не дала права администратора. Подтверди запрос UAC и повтори.";RefreshButtons();}
 }
 void StopAction() {
  if(recovering)abortRecovery=true;
  if(cancel!=null){status.Text="Останавливаю проверку…";cancel.Cancel();}
  else if(live!=null&&!working){StopLive();status.Text="Профиль остановлен.";}
  RefreshButtons();
 }
 void RefreshButtons() {
  bool enabled=engine!=null&&IsAdmin()&&!working&&!refreshing&&!recovering;
  check.Enabled=enabled&&live==null;start.Enabled=enabled&&live==null&&grid.CurrentRow!=null;
  stop.Enabled=live!=null||cancel!=null;download.Enabled=!updating;admin.Visible=!IsAdmin();admin.Enabled=!working&&live==null;

  progress.Visible=working||updating;
  again.Enabled=fastAll.Enabled=enabled&&live==null;
  profiles.Enabled=!working&&!recovering&&live==null;
  telegram.Enabled=!telegramBusy&&!preview;
  telegram.Text=telegramBusy?(telegramInstalling?"Загрузка…":"Запуск…"):proxyReady?"Выключить":"Включить";
  connectTelegram.Enabled=proxyReady&&!telegramBusy;ThemeButton(telegram,proxyReady);
  refresh.Enabled=!preview&&!working&&!refreshing&&!recovering;
  primary.Enabled=!preview&&(!refreshing||live!=null)&&(!recovering||cancel!=null)&&(!working||cancel!=null)&&!(updating&&engine==null);
  if(cancel!=null){headline.Text="Идёт проверка";subtitle.Text="Профили проверяются по одному. Ничего не включится само.";primary.Text="Отменить проверку";}
  else if(working){headline.Text="Запуск профиля…";subtitle.Text="Жду запуска Flowseal.";primary.Text="Запуск…";}
  else if(live!=null){headline.Text="Активен "+NameOf(activeProfile);subtitle.Text="При закрытии окна профиль продолжит работать в трее.";primary.Text="Остановить";}
  else if(engine==null){headline.Text="Flowseal не загружен";subtitle.Text="Движок скачивается из официального релиза Flowseal.";primary.Text=updating?"Загрузка…":"Загрузить Flowseal";}
  else if(!IsAdmin()&&!preview){headline.Text="Выключено";subtitle.Text="Для поиска и запуска Windows запросит права администратора.";primary.Text="Разрешить запуск";}
  else if(recommendation!=null){headline.Text="Найден "+NameOf(recommendation);subtitle.Text=recommendationBrowserOnly?"Discord подтверждён дважды. YouTube панелью не подтверждён; проверь в браузере. Профиль пока выключен.":"Оба HTTPS-адреса ответили дважды. Профиль пока выключен.";primary.Text="Включить "+NameOf(recommendation);}
  else {headline.Text="Выключено";subtitle.Text="Выбери профиль или запусти поиск.";primary.Text="Найти рабочий ALT";}
  var chosen=profiles.SelectedItem as Entry;if(chosen!=null&&!working&&live==null&&(IsAdmin()||preview))primary.Text="Включить "+NameOf(chosen.File);
  actionHint.Text=primary.Text;primary.AccessibleName=primary.Text;tip.SetToolTip(primary,primary.Text);
  primary.FillColor=live!=null?mint:selection;primary.RingColor=live!=null?selection:background;primary.GlyphColor=live!=null?accentInk:ink;primary.Invalidate();UpdateChips();
  UpdateTray();
  ver.Text=engine==null?"Движок не загружен":("Flowseal  "+engine.Tag+(pending==null?"":"   ·   Готово обновление "+pending.Tag));
  if(webHost!=null)webHost.Push();
 }
 void Populate() {
  grid.Rows.Clear();profiles.Items.Clear(); recommendation=null;recommendationBrowserOnly=false;scanStep="";completed=total=0;
  if(engine!=null)foreach(string x in engine.Profiles()){grid.Rows.Add(x,"—","—","Не проверен");profiles.Items.Add(new Entry{File=x});}
  if(!preview&&engine!=null){
   var pref=Preferred();profiles.SelectedItem=profiles.Items.Cast<Entry>().FirstOrDefault(x=>x.File==pref);
   showDirect=profiles.SelectedIndex<0;
  }
  RefreshButtons();
 }
 void Adopt() {if(pending!=null&&!working&&!recovering&&live==null){engine=pending;pending=null;Populate();}}
 void StopLive() {if(singleProbe!=null)singleProbe.Cancel();if(live!=null){live.Dispose();live=null;}activeProfile=null;liveReadings=null;Adopt();}
 async Task Download(bool manual) {
  if(updating||closing)return;
  updating=true;RefreshButtons();
  if(manual||engine==null)status.Text="Проверяю стабильный релиз на GitHub…";
  try {
   var disk=await Task.Run(()=>Engine.Fetch());
   if(closing||IsDisposed)return;
   if(engine==null||disk.Tag!=engine.Tag){pending=disk;Adopt();status.Text=pending==null?"Официальный релиз готов.":"Обновление загружено. Сменится после остановки профиля.";}
   else if(manual)status.Text="Уже установлена актуальная поддерживаемая версия.";
  }catch(Exception e){if(!closing&&(manual||engine==null))status.Text="Не удалось обновить: "+e.Message;}
  finally{updating=false;if(!closing&&!IsDisposed)RefreshButtons();}
 }
 async Task StartSelected() {if(grid.CurrentRow!=null)await StartProfile((string)grid.CurrentRow.Cells[0].Value);}
 async Task StartProfile(string profile) {
  if(engine==null||working||live!=null||!IsAdmin())return;
  working=true;RefreshButtons();
  try{live=engine.Start(profile);if(!await engine.WaitReady(CancellationToken.None))throw new InvalidOperationException("Процесс Flowseal не запустился или сразу завершился.");
   activeProfile=profile;Remember(profile);liveReadings=null;liveTime="";showDirect=false;gate.Reset();status.Text="Профиль запущен. Проверяю HTTPS.";
   BeginInvoke(new Action(async()=>await RefreshNetwork()));
  }catch(Exception e){StopLive();status.Text=e.Message;}
  finally{working=false;Adopt();RefreshButtons();}
 }
 static string Probe(string url,CancellationToken cancel,int timeout) {
  if(cancel.IsCancellationRequested)return "Отменено";
  var elapsed=Stopwatch.StartNew();
  try {
   var req=(HttpWebRequest)WebRequest.Create(url);req.Timeout=timeout;req.ReadWriteTimeout=timeout;
   req.Proxy=null;req.KeepAlive=false;req.AllowAutoRedirect=false;req.UserAgent="FlowLink/1.1.3";
   using(cancel.Register(()=>req.Abort()))using(var r=(HttpWebResponse)req.GetResponse()) return (int)r.StatusCode==200||(int)r.StatusCode==204?"HTTP "+(int)r.StatusCode+" | "+elapsed.ElapsedMilliseconds:"HTTP "+(int)r.StatusCode;
  }catch(WebException e){using(var r=e.Response as HttpWebResponse){if(r!=null)return "HTTP "+(int)r.StatusCode;}return cancel.IsCancellationRequested?"Отменено":e.Status==WebExceptionStatus.Timeout?"Тайм-аут":"Нет связи";}
 }
 CancellationTokenSource singleProbe;
 static Task<string> Request(string url,CancellationToken t,int timeout){
  return Task.Run(()=>Probe(url,t,timeout),t);
 }
 async Task<string[]> Pair(CancellationToken t,int timeout,string dns) {
  t.ThrowIfCancellationRequested();
  var discord=Request("https://discord.com/api/v10/gateway",t,timeout);
  var youtube=diagnosticAddress!=null?DiagnosticDns.Measure(diagnosticAddress,t,timeout):dns==null?Request(YouTubeDns.Url,t,timeout):Task.FromResult(dns);
  var pair=await Task.WhenAll(discord,youtube);
  t.ThrowIfCancellationRequested();
  if(pair[1]=="Нет связи")pair[1]="Сбой HTTPS";
  return pair;
 }
 static bool YouOk(string s) {return s.StartsWith("HTTP 204 | ",StringComparison.Ordinal);}
 static bool DiscordOk(string s) {return s.StartsWith("HTTP 200 | ",StringComparison.Ordinal);}
 static int DelayOf(string s) {
  var p=s.LastIndexOf(" | ",StringComparison.Ordinal);int ms;
  return p>=0&&int.TryParse(s.Substring(p+3),out ms)?ms:Int32.MaxValue;
 }
 static string ResultText(string s,bool ok) {return ok?"ОК · "+DelayOf(s)+" мс":s.Split('|')[0].Trim();}
 static string ChipText(string service,string s,bool active) {
  if(s==null||s=="—")return service+" · Не проверено";
  return service+" · "+s.Replace("ОК · ","");
 }
 string[] directReadings;
 void UpdateChips() {
  string d,y;var picked=profiles.SelectedItem as Entry;
  if(live!=null){
   measureSource="Активный профиль · "+NameOf(activeProfile);measureTime=liveTime;
   d=Direct(liveReadings,0);y=Direct(liveReadings,1);
  }else if(!showDirect&&picked!=null){
   var row=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>Convert.ToString(r.Cells[0].Value)==picked.File);
   measureSource="Профиль · "+NameOf(picked.File);measureTime=row==null?"":Convert.ToString(row.Tag);
   d=Cell(row,1);y=Cell(row,2);
  }else{
   measureSource="Без Zapret";measureTime=directTime;
   d=Direct(directReadings,0);y=Direct(directReadings,1);
  }
  discordChip.Text=ChipText("Discord",d,live!=null);youtubeChip.Text=ChipText("YouTube",y,live!=null);
  foreach(var x in new[]{discordChip,youtubeChip})x.BackColor=background;
  discordChip.ForeColor=ChipColor(d);youtubeChip.ForeColor=ChipColor(y);
 }
 Color ChipColor(string reading){
  if(String.IsNullOrEmpty(reading)||reading=="—")return muted;
  return reading.StartsWith("ОК")?healthy:error;
 }
 async Task ProbeWithoutZapret(){
  if(working||refreshing||recovering)return;
  if(Engine.ExternalRunning()){status.Text="Обнаружена другая копия Zapret. Проверка без профиля недоступна.";return;}
  refreshing=true;singleProbe=new CancellationTokenSource();status.Text="Проверяю DNS YouTube…";RefreshButtons();
  try{
   var t=singleProbe.Token;var dns=await PrepareDns(t);
   var results=await InitialPair(t,3500,dns);
   if(closing||IsDisposed)return;
   showDirect=true;directTime=Stamp();directReadings=results;lastNetworkCheck=DateTime.Now;
   status.Text=dns??("HTTPS без Zapret проверен в "+lastNetworkCheck.ToString("HH:mm:ss")+".");
  }catch(OperationCanceledException){if(!closing&&!IsDisposed)status.Text="Проверка отменена";}
  finally{singleProbe.Dispose();singleProbe=null;refreshing=false;if(!closing&&!IsDisposed)RefreshButtons();}
 }
 internal static int FailureMask(string[] pair){return DiscordOk(pair[0])?0:1;}
 async Task RefreshNetwork(bool watch=false) {
  if(live==null||working||refreshing||recovering)return;
  var running=live;bool switchNow=false;refreshing=true;singleProbe=new CancellationTokenSource();RefreshButtons();
  try {
   var t=singleProbe.Token;var dns=await PrepareDns(t);
   var res=await InitialPair(t,3500,dns);
   if(IsDisposed||closing||live!=running)return;
   liveTime=Stamp();liveReadings=res;lastNetworkCheck=refreshedAt=DateTime.Now;
   if(dns!=null){status.Text=dns;return;}
   int failed=FailureMask(res);
   if(watch||failed==0)switchNow=gate.Sample(failed)&&watch&&autoSwitch.Checked&&DateTime.UtcNow>=retryAfter;
   if(!YouOk(res[1])&&DiscordOk(res[0]))status.Text="Discord доступен; YouTube панелью не подтверждён. Проверь YouTube в браузере.";
   else if(!watch)status.Text="HTTPS проверен в "+refreshedAt.ToString("HH:mm:ss")+". Это не пинг голосового чата.";
   else if(failed!=0&&gate.SeenHealthy&&!switchNow) status.Text="Один из HTTPS-адресов не отвечает. Перепроверю.";
  }catch(OperationCanceledException){if(!closing&&!IsDisposed)status.Text="Проверка отменена";}
  finally{singleProbe.Dispose();singleProbe=null;refreshing=false;if(!closing&&!IsDisposed)RefreshButtons();}
  if(switchNow&&!closing&&live==running)await Recover();
 }
 static string Preferred() {try{return File.Exists(LastProfile)?File.ReadAllText(LastProfile).Trim():"";}catch{return "";}}
 static void Remember(string profile) {try{Directory.CreateDirectory(Path.GetDirectoryName(LastProfile));File.WriteAllText(LastProfile,profile);}catch(IOException){}catch(UnauthorizedAccessException){}}
 static string SpeedLabel(int tested,int total,bool quick) {return (quick?"Быстрый поиск":"Полная проверка")+"  "+tested+"/"+total;}


 string BuildReport(){
  var report=new StringBuilder("FlowLink · "+typeof(PanelApp).Assembly.GetName().Version.ToString(3)).AppendLine()
   .AppendLine("Последняя проверка DNS Windows · "+systemDns+" | Контроль · "+controlDns)
   .AppendLine("Задержка HTTPS | Discord | YouTube")
   .AppendLine("Без Zapret "+directTime+" | "+Anonymous(Direct(directReadings,0))+" | "+Anonymous(Direct(directReadings,1)));
  if(live!=null)report.AppendLine("Активный профиль "+liveTime+" | "+Anonymous(Direct(liveReadings,0))+" | "+Anonymous(Direct(liveReadings,1)));
  foreach(DataGridViewRow row in grid.Rows)
   report.AppendLine("Профиль №"+(row.Index+1)+" "+Convert.ToString(row.Tag)+" | "+Anonymous(Cell(row,1))+" | "+Anonymous(Cell(row,2)));
  return report.ToString();
 }
 void CopyDiagnostics(){
  try{Clipboard.SetText(BuildReport());status.Text="Отчёт скопирован без имён профилей и личных данных.";}
  catch{status.Text="Буфер обмена занят. Попробуйте ещё раз.";}
 }
 bool ProxyAlive() {try{return proxyProcess!=null&&!proxyProcess.HasExited;}catch{return false;}}
 void StopProxy() {
  proxyReady=false;proxyLink=null;
  if(proxyJob!=null){proxyJob.Dispose();proxyJob=null;}
  if(proxyProcess!=null){proxyProcess.Dispose();proxyProcess=null;}
 }
 async Task PrepareTelegram(){
  if(telegramBusy||proxyReady||preview||closing)return;
  telegramBusy=true;telegramInstalling=true;proxyNote.Text="Проверяю и загружаю Telegram-прокси…";RefreshButtons();
  try{
   await Task.Run(()=>TelegramApp.EnsureBundled());
   if(!closing&&!IsDisposed)proxyNote.Text="Прокси выключен";
  }catch(Exception){
   if(!closing&&!IsDisposed)proxyNote.Text="Не удалось подготовить прокси. Нажмите «Включить» для повтора.";
  }finally{telegramBusy=false;telegramInstalling=false;if(!closing&&!IsDisposed)RefreshButtons();}
 }
 async Task ToggleTelegram() {
  if(telegramBusy||preview)return;
  if(proxyReady){StopProxy();proxyNote.Text=preview||File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Telegram","TgWsProxy_windows.exe"))?"Прокси выключен":"Telegram-прокси будет загружен автоматически";RefreshButtons();return;}
  telegramBusy=true;RefreshButtons();proxyNote.Text="Проверяю и при необходимости загружаю Telegram…";
  try{
   var exe=await Task.Run(()=>TelegramApp.GetVerified());
   if(closing||IsDisposed)return;
   if(TelegramApp.ExistingProxy()){
    
    throw new InvalidOperationException("Другая копия TG WS Proxy уже запущена. Закрой её в трее и повтори.");
   }
   if(TelegramApp.PortListening()){
    
    throw new InvalidOperationException("Локальный порт 1443 занят. Освободи порт или останови программу, которая его использует, и повтори.");
   }
   proxyLink=TelegramApp.Setup(exe);
   proxyJob=new Job();
   proxyProcess=Process.Start(new ProcessStartInfo(exe,"--portable"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(exe)});
   try{proxyJob.Add(proxyProcess);}catch{if(ProxyAlive())proxyProcess.Kill();throw;}
   for(int n=0;n<60;n++){
    await Task.Delay(250);
    if(closing||IsDisposed)return;
    if(!ProxyAlive())throw new InvalidOperationException("Компонент завершился при запуске.");
    if(TelegramApp.PortListening()){proxyReady=true;proxyNote.Text="Локальный прокси запущен";return;}
   }
   throw new TimeoutException("Нет ответа на локальном порту 1443.");
  }catch(Exception e){
   StopProxy();
   if(!closing&&!IsDisposed){proxyNote.Text="Не удалось запустить прокси";status.Text=e.Message;}
  }finally{telegramBusy=false;if(!closing&&!IsDisposed)RefreshButtons();}
 }
 internal static string RecoveryChoice(string previous,string candidate,bool partial){return !partial&&!String.IsNullOrEmpty(candidate)?candidate:previous;}
 async Task Recover() {
  if(recovering||working||refreshing||!autoSwitch.Checked||live==null||DateTime.UtcNow<retryAfter)return;
  recovering=true;abortRecovery=false;retryAfter=DateTime.UtcNow.AddMinutes(5);
  string previous=activeProfile;
  try {
   StopLive();RefreshButtons();status.Text="Проверяю запасной ALT. Связь может кратко прерваться.";
   for(int i=0;i<20&&engine.Running()&&!abortRecovery;i++)await Task.Delay(80);
   if(abortRecovery||!autoSwitch.Checked||closing)return;
   await Scan(true,false,previous);
   if(abortRecovery||!autoSwitch.Checked||closing)return;
   if(engine.Running()||Engine.ExternalRunning()){status.Text="Предыдущий процесс ещё не завершился. Автосмена отменена.";return;}
   string next=RecoveryChoice(previous,recommendation,recommendationBrowserOnly);
   if(next==null)return;
   await StartProfile(next);
   if(live!=null)status.Text=next==previous?"Запасной ALT не подтверждён. Возвращён "+NameOf(previous)+".":"Автосмена: "+NameOf(previous)+" → "+NameOf(next)+".";
  }catch(Exception e){status.Text="Автосмена не удалась: "+e.Message;}
  finally{recovering=false;Adopt();RefreshButtons();}
 }
 async Task Scan(bool fast,bool all=false,string exclude=null) {
  if(engine==null||live!=null||working||refreshing||!IsAdmin())return;
  if(Engine.ExternalRunning()){status.Text="Уже есть активная копия Zapret. Останови её вручную перед тестом.";return;}
  if(recommendation!=null)profiles.SelectedItem=profiles.Items.Cast<Entry>().FirstOrDefault(x=>x.File==Preferred());
  completed=0;total=grid.Rows.Count;scanStep="Без Zapret";recommendation=null;recommendationBrowserOnly=false;working=true;cancel=new CancellationTokenSource();var t=cancel.Token;RefreshButtons();
  int best=-1,bestDelay=Int32.MaxValue;DataGridViewRow winner=null;
  try {

   status.Text="Проверяю DNS YouTube…";
   var dns=await PrepareDns(t);t.ThrowIfCancellationRequested();
   status.Text=dns??"Проверяю связь без профиля…";
   var baseline=await InitialPair(t,fast?2000:4500,dns); t.ThrowIfCancellationRequested();lastNetworkCheck=DateTime.Now;
   int tested=0;
   directReadings=baseline;directTime=Stamp();showDirect=true;RefreshButtons();
   if(recovering&&SkipProfiles(fast,all,baseline)){status.Text="Оба сервиса отвечают без Zapret. Выбор профиля сохранён.";return;}
   foreach(DataGridViewRow row in grid.Rows)for(int c=1;c<=3;c++){row.Cells[c].Value=c==3?"Не проверен":"—";row.Cells[c].Style.ForeColor=Color.Empty;}
   foreach(DataGridViewRow r in grid.Rows)r.Tag=null;
   if(recovering&&dns!=null){status.Text=dns;return;}
   var previous=Preferred();
   foreach(DataGridViewRow row in grid.Rows.Cast<DataGridViewRow>().Where(x=>!String.Equals((string)x.Cells[0].Value,exclude,StringComparison.OrdinalIgnoreCase)).OrderBy(x=>fast&&String.Equals((string)x.Cells[0].Value,previous,StringComparison.OrdinalIgnoreCase)?0:1)) {
    tested++;scanStep=NameOf(Convert.ToString(row.Cells[0].Value));
    t.ThrowIfCancellationRequested();string profile=(string)row.Cells[0].Value;
    status.Text=(all?"Сравнение  "+tested+"/"+grid.Rows.Count:SpeedLabel(tested,grid.Rows.Count,fast))+": "+NameOf(profile);
    try {
     using(var j=engine.Start(profile)) {
      if(!await engine.WaitReady(t)){
       t.ThrowIfCancellationRequested();row.Cells[3].Value="Не запустился";row.Cells[1].Value=row.Cells[2].Value="Запуск";
      }else{
      var res=await Pair(t,fast?2000:4500,dns==YouTubeDns.Missing?dns:null); t.ThrowIfCancellationRequested();lastNetworkCheck=DateTime.Now;
      bool d=DiscordOk(res[0]), y=YouOk(res[1]);
      int dms=d?DelayOf(res[0]):Int32.MaxValue, yms=y?DelayOf(res[1]):Int32.MaxValue;
      string dr=ResultText(res[0],d), yr=ResultText(res[1],y);
      bool confirm=!fast||!all;
      if(confirm&&((d&&y)||(d&&fast&&!all&&!recovering))){
       var repeat=await Pair(t,fast?2600:4500,dns==YouTubeDns.Missing?dns:null);t.ThrowIfCancellationRequested();
       bool d2=DiscordOk(repeat[0]),y2=YouOk(repeat[1]);
       dms=Math.Max(dms,d2?DelayOf(repeat[0]):Int32.MaxValue);yms=Math.Max(yms,y2?DelayOf(repeat[1]):Int32.MaxValue);
       dr=d&&d2?"ОК · "+dms+" мс": d!=d2?"Нестабильно":ResultText(repeat[0],false);
       yr=y&&y2?"ОК · "+yms+" мс": y!=y2?"Нестабильно":ResultText(repeat[1],false);
       d=d&&d2;y=y&&y2;
      }
      row.Cells[1].Value=dr;row.Cells[2].Value=yr;
      row.Cells[3].Value=d&&y?"2 из 2":d||y?"1 из 2":"0 из 2";
      if(d)row.Cells[1].Style.ForeColor=mint;if(y)row.Cells[2].Style.ForeColor=healthy;
      int score=d&&y?2:d&&fast&&!all&&!recovering?1:0;
      int latency=score==2?Math.Max(dms,yms):dms;
      if(score>0&&(score>best||score==best&&latency<bestDelay)){best=score;bestDelay=latency;winner=row;}
      UpdateChips();
      }
     }
    }finally{
     if(!t.IsCancellationRequested&&Convert.ToString(row.Cells[3].Value)!="Не проверен"){
      row.Tag=Stamp();completed=tested;webHost.Push();
     }
    }
    for(int i=0;i<15&&engine.Running();i++)await Task.Delay(80,t);
    if(engine.Running())throw new InvalidOperationException("Предыдущий профиль не завершился. Следующий не запущен.");
   }
   t.ThrowIfCancellationRequested();
   bool automatic=fast&&!all;
   if(winner!=null){
    winner.Cells[3].Style.ForeColor=best==2?mint:Color.Empty;
    if(automatic){
     recommendationBrowserOnly=best==1;
     recommendation=(string)winner.Cells[0].Value;
     winner.Cells[3].Value=best==2?"Рекомендован · 2 из 2":"Рекомендован · Discord";
     profiles.SelectedItem=profiles.Items.Cast<Entry>().FirstOrDefault(x=>x.File==recommendation);
     showDirect=false;
    }
   }
   if(automatic&&winner!=null){
    status.Text="Сравнено "+tested+" из "+total+". "+(best==2?"Оба сервиса подтверждены дважды.":"Discord подтверждён дважды; YouTube не проверен панелью — проверь в браузере.")+" Выбран лучший профиль по задержке. Профиль не включён.";
    if(DiscordOk(baseline[0])&&YouOk(baseline[1]))status.Text+=" Без профиля оба сервиса тоже доступны; необходимость профиля не доказана.";
    else if(DiscordOk(baseline[0])&&best==1)status.Text+=" Discord доступен и без профиля; необходимость профиля для браузера не подтверждена.";
   }else if(automatic){
    status.Text="Ни один профиль не подтверждён для автоподбора. "+(dns==YouTubeDns.Missing?"Проверен только Discord. YouTube проверь в браузере.":"Попробуй полную проверку.");
   }else status.Text="Сравнение: "+tested+" из "+total+". Профиль не включён.";
   if(automatic&&winner==null&&DiscordOk(baseline[0])&&YouOk(baseline[1]))status.Text+=" Без профиля оба сервиса доступны.";

  } catch(OperationCanceledException){if(recovering)abortRecovery=true;status.Text="Проверка остановлена. Профиль не оставлен включённым.";}
  catch(Exception e){status.Text="Проверка остановлена: "+e.Message;}
  finally{scanStep="";cancel.Dispose();cancel=null;working=false;Adopt();RefreshButtons();}
 }
 static double Luminance(Color color){
  Func<byte,double> linear=b=>b<=10?b/3294.6:Math.Pow((b/255.0+0.055)/1.055,2.4);
  return .2126*linear(color.R)+.7152*linear(color.G)+.0722*linear(color.B);
 }
 static double Contrast(Color a,Color b){
  double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);
 }
 public static void SelfTest() {
  using(var f=new PanelApp(true)) {
   using(var g=f.CreateGraphics()) { if(g.DpiX<96)throw new Exception("DPI"); Console.WriteLine("DPI="+g.DpiX); }
   if(f.grid.Columns.Count!=4||f.check.Text!="Проверить все"||f.primary.Text!="Загрузить Flowseal"||f.start.Text!="Включить выбранный")throw new Exception("UI");
   f.theme.SelectedIndex=1; if(f.dark||f.BackColor.R<220)throw new Exception("Light theme");
   f.theme.SelectedIndex=2; if(!f.dark||f.BackColor.R>40)throw new Exception("Dark theme");
   if(Contrast(f.ink,f.surface)<4.5||Contrast(f.muted,f.background)<4.5||Contrast(f.accentInk,f.mint)<4.5)throw new Exception("Dark contrast");
   f.theme.SelectedIndex=1;
   if(Contrast(f.ink,f.surface)<4.5||Contrast(f.muted,f.background)<4.5||Contrast(f.accentInk,f.mint)<4.5)throw new Exception("Light contrast");
   var compact=f.ClientSize;
   if(!f.proxyCard.Visible&&f.Visible)throw new Exception("Proxy card");
   if(f.connectTelegram.Enabled||f.proxyNote.Text!="Прокси выключен")throw new Exception("Proxy initial state");
   f.SetDetails(true); if(!f.expanded||f.ClientSize!=compact||f.page.RowStyles[5].SizeType!=SizeType.Absolute)throw new Exception("Details");
   f.SetDetails(false); if(f.expanded||f.ClientSize.Height!=compact.Height)throw new Exception("Compact");
   var mock=new Engine{Root="",Tag="2.0.0"};
   f.engine=mock;f.recommendation="general (ALT3).bat";f.RefreshButtons();
   if(f.headline.Text!="Найден ALT3"||f.primary.Text!="Включить ALT3")throw new Exception("Recommendation");
   f.activeProfile="general (ALT3).bat";
   using(var group=new Job()){f.live=group;f.RefreshButtons();if(f.primary.Text!="Остановить")throw new Exception("Active");f.live=null;}
   var loss=new FailureGate();
   if(loss.Sample(1)||loss.Sample(1)||loss.Sample(0)||loss.Sample(1)||loss.Sample(2)||!loss.Sample(2)||loss.Sample(0)||loss.Sample(2))throw new Exception("Failover guard");
   if(TelegramApp.AssetName("AMD64")!="TgWsProxy_windows.exe"||TelegramApp.AssetName("ARM64")!="TgWsProxy_windows_arm64.exe"||TelegramApp.AssetName("x86")!=null)throw new Exception("Telegram assets");
   if(!YouOk("HTTP 204 | 121")||YouOk("HTTP 403")||ResultText("HTTP 200 | 87",true)!="ОК · 87 мс")throw new Exception("HTTPS classification");
   using(var j=new Job()){}
   var launch="start \"zapret: %~n0\" /min \"%BIN%winws2.exe\" --dummy ^\r\n--arg";
   if(Engine.QuietProfile(launch)!="start \"\" /b \"%BIN%winws2.exe\" --dummy ^\r\n--arg")throw new Exception("Quiet profile");
   var dto=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>("{\"assets\":[{\"name\":\"other.zip\"},{\"name\":\"zapret-discord-youtube-2.0.0.zip\",\"size\":123}]}");
   if(Convert.ToInt32(Engine.FindAsset(dto,"zapret-discord-youtube-2.0.0.zip")["size"])!=123)throw new Exception("Release JSON");
   var root=Path.Combine(Path.GetTempPath(),"ZapretPanel-test-"+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(root);
   try {
    var uri=TelegramApp.Setup(Path.Combine(root,"fixture.exe"));
    if(!Regex.IsMatch(uri,@"^tg://proxy\?server=127\.0\.0\.1&port=1443&secret=dd[0-9a-f]{32}$")||
     TelegramApp.Setup(Path.Combine(root,"fixture.exe"))!=uri||
     !File.Exists(Path.Combine(root,"TgWsProxy_data",".first_run_done_mtproto")))throw new Exception("Telegram setup");
    File.WriteAllText(Path.Combine(root,"general (ALT3).bat"),"@echo off\r\necho OK>fixture-ok.txt\r\n");
    File.WriteAllText(Path.Combine(root,"service.bat"),"@echo off\r\nexit /b\r\n");
    var e=new Engine{Root=root,Tag="2.0.0"};
    if(e.Profiles().Length!=1)throw new Exception("Profile filter");
    string marker=Path.Combine(root,"fixture-ok.txt");
    if(!Engine.ExternalRunning()){
     using(var j=e.Start("general (ALT3).bat")){
      for(int i=0;i<30&&!File.Exists(marker);i++)Thread.Sleep(100);
      if(!File.Exists(marker))throw new Exception("Profile process was not launched.");
     }
    }
   } finally {Directory.Delete(root,true);}
  }
 }
}

sealed partial class PanelApp {
 string systemDns="Не проверено",controlDns="Не использован",diagnosticAddress;
 bool googleAttempted;
 async Task<bool> TryGoogleDns(CancellationToken t){
  if(googleAttempted)return diagnosticAddress!=null;
  googleAttempted=true;controlDns="Проверка…";
  string value;try{value=await DiagnosticDns.Lookup(t);t.ThrowIfCancellationRequested();}
  catch(OperationCanceledException){controlDns="Отменено";throw;}
  System.Net.IPAddress ip;
  if(!System.Net.IPAddress.TryParse(value,out ip)){controlDns=value;return false;}
  diagnosticAddress=value;controlDns=DiagnosticDns.Found+" · только панель";return true;
 }
 async Task<string[]> InitialPair(CancellationToken t,int timeout,string dns){
  var pair=await Pair(t,timeout,dns);
  // A working OS resolver can still return an unusable address. Try one guarded alternate route.
  if(!YouOk(pair[1])&&!googleAttempted&&dns!=YouTubeDns.Offline){
   if(await TryGoogleDns(t)){
    pair[1]=await DiagnosticDns.Measure(diagnosticAddress,t,timeout);
    t.ThrowIfCancellationRequested();
   }
  }
  return pair;
 }
 async Task<string> PrepareDns(CancellationToken t){
  diagnosticAddress=null;googleAttempted=false;systemDns="Проверка…";controlDns="Не использован";
  try{
   var result=await YouTubeDns.Check(t);
   systemDns=result??DiagnosticDns.Found;
   if(result==null||result==YouTubeDns.Offline)return result;
   if(await TryGoogleDns(t))return null;
   return result;
  }catch(OperationCanceledException){
   if(systemDns=="Проверка…")systemDns="Отменено";
   if(controlDns=="Проверка…")controlDns="Отменено";
   throw;
  }
 }
}
