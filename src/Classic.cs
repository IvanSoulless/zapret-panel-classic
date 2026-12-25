using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class ReleaseInfo {
 internal const string Project="IvanSoulless/zapret-panel-classic";
 internal const string Unavailable="Репозиторий или релиз недоступен (404)";
 internal const string Missing="Стабильных релизов пока нет";
 internal const string Failed="Не удалось проверить версию Classic";
 internal string Tag="",Text;
 internal ReleaseInfo(string text){Text=text;}
 internal static Version Stable(string tag){
  Version v;
  return tag!=null&&Regex.IsMatch(tag,@"\Av?(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z")&&Version.TryParse(tag.TrimStart('v'),out v)?v:null;
 }
 internal static ReleaseInfo Parse(string json,Version current,bool isTest){
  try {
   var items=new JavaScriptSerializer{MaxJsonLength=2097152}.DeserializeObject(json) as object[];
   if(items==null)return new ReleaseInfo(Failed);
   Version latest=null;string tag="";bool invalid=false;
   foreach(var item in items){
    var m=(Dictionary<string,object>)item;
    if((bool)m["draft"]||(bool)m["prerelease"])continue;
    var name=(string)m["tag_name"];var v=Stable(name);
    if(v==null){invalid=true;continue;}
    if(latest==null||v>latest){latest=v;tag=name;}
   }
   if(latest==null)return new ReleaseInfo(invalid?"Неизвестный формат версии":items.Length>=30?"Среди последних релизов нет стабильного":Missing);
   if(latest>current||(isTest&&latest==current))return new ReleaseInfo("Доступна Classic "+latest){Tag=tag};
   return new ReleaseInfo(invalid?"Есть релизы с неизвестным номером":"Установлена актуальная версия");
  }catch{return new ReleaseInfo(Failed);}
 }
 internal static ReleaseInfo Error(int code){return new ReleaseInfo(code==404?Unavailable:Failed);}
 internal static ReleaseInfo Fetch(){
  try{
   var req=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/"+Project+"/releases?per_page=30");
   req.UserAgent="ZapretPanelClassic/1.1.1";req.Timeout=9000;req.ReadWriteTimeout=9000;req.AllowAutoRedirect=false;
   using(var r=(HttpWebResponse)req.GetResponse()){
    if(r.StatusCode!=HttpStatusCode.OK)return new ReleaseInfo(Failed);
    using(var reader=new StreamReader(r.GetResponseStream())){
     var buf=new char[2097153];int n=reader.ReadBlock(buf,0,buf.Length);
     if(n==buf.Length)return new ReleaseInfo(Failed);
     return Parse(new string(buf,0,n),new Version(typeof(ReleaseInfo).Assembly.GetName().Version.ToString(3)),true);
    }
   }
  }catch(WebException e){
   using(var r=e.Response as HttpWebResponse)return Error(r==null?0:(int)r.StatusCode);
  }catch{return new ReleaseInfo(Failed);}
 }
 internal static bool ShouldNotify(string tag,string seen){
  var v=Stable(tag);var previous=Stable(seen);
  return v!=null&&(previous==null||v>previous);
 }
 internal static bool Due(long now,long last){return now<last||now-last>=TimeSpan.TicksPerDay;}
}

sealed partial class PanelApp {
 ReleaseInfo release=new ReleaseInfo("Проверка ещё не выполнялась");
 bool releaseBusy,showRelease;
 string shownTag="",desktopNote="";
 readonly System.Windows.Forms.Timer releaseClock=new System.Windows.Forms.Timer{Interval=3600000};
 string NoticeFile {get{return Path.Combine(AppStorage.Root,"classic-releases.txt");}}
 long checkedTicks;
 void InitReleases(){
  try{
   var rows=File.ReadAllLines(NoticeFile);
   if(rows.Length>=2){long.TryParse(rows[0],out checkedTicks);shownTag=rows[1];}
   if(rows.Length>=3&&ReleaseInfo.Stable(rows[2])!=null){
    var cached=ReleaseInfo.Stable(rows[2]);
    if(cached>=new Version(typeof(PanelApp).Assembly.GetName().Version.ToString(3))){
     release=new ReleaseInfo("Последняя найденная версия "+cached){Tag=rows[2]};
    }
   }
   if(release.Tag==""&&checkedTicks>0&&checkedTicks<=DateTime.UtcNow.Ticks)release.Text="Последняя попытка "+new DateTime(checkedTicks,DateTimeKind.Utc).ToLocalTime().ToString("g");
  }catch{}
  releaseClock.Tick+=async(s,e)=>await CheckRelease(false);
  FormClosed+=(s,e)=>releaseClock.Dispose();releaseClock.Start();
 }
 async Task CheckRelease(bool manual){
  long now=DateTime.UtcNow.Ticks;
  if(preview||closing||IsDisposed||releaseBusy||(!manual&&!ReleaseInfo.Due(now,checkedTicks)))return;
  releaseBusy=true;checkedTicks=now;webHost.Push();
  var found=await Task.Run(()=>ReleaseInfo.Fetch());
  if(closing||IsDisposed)return;
  releaseBusy=false;
  bool fresh=ReleaseInfo.ShouldNotify(found.Tag,shownTag);
  showRelease=fresh||(showRelease&&release.Tag==found.Tag&&found.Tag!="");
  release=found;
  if(fresh)shownTag=found.Tag;
  try{Directory.CreateDirectory(AppStorage.Root);File.WriteAllLines(NoticeFile,new[]{checkedTicks.ToString(),shownTag,release.Tag});}
  catch{release.Text+=" · Не удалось сохранить историю";}
  webHost.Push();
 }
 void DesktopAction(string action){
  try{
   if(action=="release"){
    if(ReleaseInfo.Stable(release.Tag)!=null)
     Process.Start(new ProcessStartInfo("https://github.com/"+ReleaseInfo.Project+"/releases/tag/"+release.Tag){UseShellExecute=true});
    return;
   }
   string folder=AppDomain.CurrentDomain.BaseDirectory;
   if(action=="folder"){Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});return;}
   var desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
   if(String.IsNullOrEmpty(desktop))throw new IOException();
   var path=Path.Combine(desktop,"Zapret Panel Classic DNS Preview 7.lnk");
   if(File.Exists(path)){desktopNote="Ярлык уже существует";return;}
   dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
   dynamic shortcut=shell.CreateShortcut(path);
   shortcut.TargetPath=Application.ExecutablePath;shortcut.WorkingDirectory=folder;
   shortcut.IconLocation=Application.ExecutablePath+",0";shortcut.Save();
   desktopNote="Ярлык создан";
  }catch{desktopNote="Windows не удалось выполнить действие";if(action=="release")release.Text="Не удалось открыть страницу релиза";}
 }
 static string Stamp(){return DateTime.Now.ToString("dd.MM HH:mm:ss");}
 string directTime="",liveTime="",measureSource="Без Zapret",measureTime="";
 bool showDirect=true;
 string scanStep="";
 int completed,total;
 internal static bool SkipProfiles(bool fast,bool all,string[] pair){
  return fast&&!all&&DiscordOk(pair[0])&&YouOk(pair[1]);
 }
 static string Reading(string s){
  if(String.IsNullOrWhiteSpace(s)||s=="—")return "Не проверено";
  if(s=="Сбой HTTPS")return s;
  if(YouTubeDns.Diagnostic(s)||s=="Тайм-аут"||s=="Отменено"||s.StartsWith("ОК · "))return s;
  return "Ошибка · "+s;
 }
 static string Cell(DataGridViewRow row,int col){
  return row==null?"Не проверено":Reading(Convert.ToString(row.Cells[col].Value));
 }
 static string Direct(string[] pair,int i){
  return pair==null?"Не проверено":Reading(ResultText(pair[i],i==0?DiscordOk(pair[i]):YouOk(pair[i])));
 }
 internal static string Anonymous(string value){
  if(YouTubeDns.Diagnostic(value)||value=="Сбой HTTPS")return value;
  return Regex.IsMatch(value??"",@"\A(?:ОК · \d+ мс|Тайм-аут|Не проверено|Отменено|Ошибка · (?:HTTP \d{3}|Нет связи|Запуск))\z")?value:"Ошибка";
 }
}
