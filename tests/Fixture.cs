using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;
class TestRun:IDisposable {
 internal static bool Active;
 internal static int Count;
 internal static Action Cancel;
 internal static Queue<string[]> Queue=new Queue<string[]>();
 public static TestRun Open(){if(Active)throw new Exception("overlap");Active=true;Count++;return new TestRun();}
 public void Dispose(){Active=false;}
 internal static string DnsResult,Control=DiagnosticDns.None;
 internal static int Checks,Discord,YouTube,GoogleLookups,GoogleMeasurements;
 internal static string GoogleOverride;
 internal static Task<string> GoogleLookup(CancellationToken t){GoogleLookups++;t.ThrowIfCancellationRequested();return Task.FromResult(Control);}
 internal static Task<string> Measure(CancellationToken t){GoogleMeasurements++;if(GoogleOverride!=null){var value=GoogleOverride;GoogleOverride=null;YouTube++;return Task.FromResult(value);}return Request(YouTubeDns.Url,t);}
 internal static Action CancelLookup;
 static string[] current;
 internal static Task<string> Lookup(CancellationToken token){
  Checks++;if(CancelLookup!=null)CancelLookup();token.ThrowIfCancellationRequested();
  return Task.FromResult(DnsResult);
 }
 internal static Task<string> Request(string url,CancellationToken token){
  if(Active&&Cancel!=null){Cancel();token.ThrowIfCancellationRequested();}
  if(url==YouTubeDns.Url){YouTube++;return Task.FromResult(current[1]);}
  if(url!="https://discord.com/api/v10/gateway")throw new Exception("unexpected destination");
  Discord++;current=Queue.Dequeue();return Task.FromResult(current[0]);
 }
}
sealed partial class PanelApp {
 static void Assert(bool ok,string reason){if(!ok)throw new Exception(reason);}
 [STAThread] public static void FixtureMain(){
  Assert(YouTubeDns.Classify(true,9003,9003)==YouTubeDns.Missing,"NXDOMAIN");
  Assert(YouTubeDns.Classify(true,9501,9501)==YouTubeDns.Missing,"no address records");
  Assert(YouTubeDns.Classify(true,9501,0)==null,"IPv6 address");
  Assert(YouTubeDns.Classify(true,9003,9002)==YouTubeDns.Temporary,"SERVFAIL");
  Assert(YouTubeDns.Classify(false,9003,9003)==YouTubeDns.Offline,"offline");
  Assert(YouTubeDns.Classify(true,1460,9501)==YouTubeDns.Timeout,"native timeout");
  var pending=new TaskCompletionSource<string>();
  Assert(YouTubeDns.Wait(pending.Task,CancellationToken.None,15).GetAwaiter().GetResult()==YouTubeDns.Timeout,"timeout");
  var cts=new CancellationTokenSource();
  var waiting=YouTubeDns.Wait(pending.Task,cts.Token,3000);cts.Cancel();
  try{waiting.GetAwaiter().GetResult();throw new Exception("cancel not delivered");}catch(OperationCanceledException){}
  pending.SetResult(YouTubeDns.Missing);
  Console.WriteLine("PASS DNS classification, deadline, cancellation, late reply");
  var v=new Version(1,1,0);
  Assert(ReleaseInfo.Error(404).Text==ReleaseInfo.Unavailable&&ReleaseInfo.Error(500).Text==ReleaseInfo.Failed,"404");
  var none=ReleaseInfo.Parse("[]",v,true);
  Assert(none.Text==ReleaseInfo.Missing&&none.Text!=ReleaseInfo.Unavailable,"missing");
  Assert(ReleaseInfo.Parse("bad",v,true).Text==ReleaseInfo.Failed,"invalid");
  string good="{\"tag_name\":\"v1.2.1\",\"prerelease\":false,\"draft\":false}";
  var pre=good.Replace("1.2.1","1.3.0").Replace("prerelease\":false","prerelease\":true");
  var draft=good.Replace("1.2.1","1.4.0").Replace("draft\":false","draft\":true");
  var json="["+pre+","+draft+","+good+"]";
  Assert(ReleaseInfo.Parse(json,v,true).Tag=="v1.2.1","stable only");
  Assert(ReleaseInfo.Parse(json,new Version(1,2,1),false).Tag=="","current");
  Assert(ReleaseInfo.Parse(json,new Version(1,2,1),true).Tag=="v1.2.1","same version stable");
  Assert(!ReleaseInfo.ShouldNotify("v1.2.1","1.2.1")&&ReleaseInfo.ShouldNotify("v1.2.2","v1.2.1"),"once");
  Assert(ReleaseInfo.Stable("v1.2.1/other")==null,"tag");
  Assert(!ReleaseInfo.Due(TimeSpan.TicksPerDay,1)&&ReleaseInfo.Due(TimeSpan.TicksPerDay,0),"throttle");
  Console.WriteLine("PASS releases");
  var proxyFolder=Path.Combine(Path.GetTempPath(),"flowlink-proxy-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(proxyFolder);
  try{
   byte[] bytes=new byte[]{11,22,33,44};
   string sha;using(var h=System.Security.Cryptography.SHA256.Create())sha="sha256:"+BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","");
   string path=Path.Combine(proxyFolder,"proxy.exe");int fetched=0;
   TelegramApp.InstallVerified(path,sha,bytes.Length,stage=>{fetched++;File.WriteAllBytes(stage,bytes);});
   Assert(File.Exists(path)&&fetched==1,"download into expected folder");
   TelegramApp.InstallVerified(path,sha,bytes.Length,stage=>{throw new Exception("unexpected download");});
   string corrupt=Path.Combine(proxyFolder,"corrupt.exe");
   try{TelegramApp.InstallVerified(corrupt,sha,bytes.Length,stage=>File.WriteAllBytes(stage,new byte[]{1,2,3,4}));throw new Exception("corrupt accepted");}
   catch(InvalidDataException){}
   Assert(!File.Exists(corrupt)&&Directory.GetFiles(proxyFolder,"*.part").Length==0,"corrupt not installed");
   File.WriteAllBytes(corrupt,new byte[]{1,2,3,4});
   try{TelegramApp.InstallVerified(corrupt,sha,bytes.Length,stage=>{throw new Exception("unexpected overwrite");});throw new Exception("corrupt reused");}
   catch(InvalidDataException){}
   Assert(File.ReadAllBytes(corrupt)[0]==1,"existing file preserved");
   Assert(TelegramApp.ReleaseUriAllowed(new Uri("https://github.com/Flowseal/tg-ws-proxy"))&&TelegramApp.ReleaseUriAllowed(new Uri("https://release-assets.githubusercontent.com/file"))&&!TelegramApp.ReleaseUriAllowed(new Uri("http://github.com/"))&&!TelegramApp.ReleaseUriAllowed(new Uri("https://evil.example/")),"redirect allowlist");
  }finally{Directory.Delete(proxyFolder,true);}
  Console.WriteLine("PASS Telegram download staging, reuse, hash rejection, safe redirects");

  MemoryDns.Test();
  LinkCases.Run();
  var dir=Path.Combine(Path.GetTempPath(),"Classic-fixture-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(dir);AppStorage.TestRoot=dir;Engine.Cache=Path.Combine(dir,"Flowseal");
  using(var f=new PanelApp(true)){
   string p="general (ALT1).bat";
   foreach(var name in new[]{p,"general (ALT2).bat","general (ALT3).bat"})File.WriteAllText(Path.Combine(dir,name),"");
   Remember(p);f.engine=new Engine{Root=dir,Tag="2.0.0"};f.Populate();
   var ok=new[]{"HTTP 200 | 30","HTTP 204 | 40"};
   var bad=new[]{"Тайм-аут","HTTP 403"};
   var q=TestRun.Queue;
   Assert(RecoveryChoice(p,null,false)==p&&RecoveryChoice(p,"partial",true)==p&&RecoveryChoice(p,"verified",false)=="verified","recovery never starts partial, restores previous");
   Assert(FailureMask(new[]{ok[0],"HTTP 403"})==0&&FailureMask(new[]{bad[0],"HTTP 403"})==1,"monitoring ignores YouTube-only failure");
   q.Enqueue(ok);q.Enqueue(ok);q.Enqueue(ok);q.Enqueue(bad);q.Enqueue(bad);f.Scan(true).GetAwaiter().GetResult();
   Assert(TestRun.Count==3&&Preferred()==p&&f.recommendation==p&&f.status.Text.Contains("не доказана")&&q.Count==0,"healthy baseline explicit comparison");
   TestRun.Count=0;
   var fastPair=new[]{"HTTP 200 | 12","HTTP 204 | 15"};
   q.Enqueue(bad);q.Enqueue(ok);q.Enqueue(ok);q.Enqueue(fastPair);q.Enqueue(fastPair);q.Enqueue(bad);
   f.Scan(true).GetAwaiter().GetResult();
   Assert(TestRun.Count==3&&!TestRun.Active&&q.Count==0&&!f.showDirect&&f.recommendation=="general (ALT2).bat"&&f.completed==3&&Preferred()==p,"later faster wins; no implicit persistence");
   Assert(f.discordChip.Text.Contains("12 мс")&&f.measureTime!=""&&f.measureSource.Contains("ALT2"),"profile context");
   var chosen=Preferred();
   q.Enqueue(ok);q.Enqueue(bad);q.Enqueue(ok);q.Enqueue(bad);
   f.Scan(true,true).GetAwaiter().GetResult();
   Assert(f.completed==3&&TestRun.Count==6&&!TestRun.Active&&Preferred()==chosen&&q.Count==0&&f.recommendation==null,"compare");
   q.Enqueue(bad);q.Enqueue(bad);q.Enqueue(bad);q.Enqueue(bad);f.Scan(true).GetAwaiter().GetResult();
   Assert(f.recommendation==null&&Preferred()==chosen&&f.completed==3,"none");
   Assert(!f.discordChip.Text.Contains("мс")&&f.discordChip.Text.Contains("Тайм-аут"),"failure");
   var report=f.BuildReport();Assert(!report.Contains("ALT")&&!report.Contains(dir)&&Anonymous(@"C:\private\secret")=="Ошибка","privacy");
   q.Enqueue(bad);TestRun.Cancel=()=>f.cancel.Cancel();f.Scan(true,true).GetAwaiter().GetResult();
   Assert(!TestRun.Active&&TestRun.Count==10&&!f.working&&f.cancel==null&&f.status.Text.Contains("остановлена"),"cancel");
   TestRun.Cancel=null;
   TestRun.DnsResult=YouTubeDns.Missing;
   TestRun.Checks=TestRun.Discord=TestRun.YouTube=0;
   q.Enqueue(ok);f.ProbeWithoutZapret().GetAwaiter().GetResult();
   Assert(f.youtubeChip.Text.Contains(YouTubeDns.Missing)&&f.discordChip.Text.Contains("30 мс")&&f.BuildReport().Contains(YouTubeDns.Missing),"single negative");
   Assert(TestRun.Discord==1&&TestRun.YouTube==0,"single request counts");
   var slowD=new[]{"HTTP 200 | 45","HTTP 403"};
   var fastD=new[]{"HTTP 200 | 8","Тайм-аут"};
   // DNS preflight cannot resolve YouTube: select repeated Discord but never mark YouTube successful.
   q.Enqueue(bad);q.Enqueue(slowD);q.Enqueue(slowD);q.Enqueue(fastD);q.Enqueue(fastD);q.Enqueue(bad);
   f.Scan(true).GetAwaiter().GetResult();
   Assert(f.recommendation=="general (ALT2).bat"&&f.recommendationBrowserOnly&&f.completed==3&&f.youtubeChip.Text.Contains(YouTubeDns.Missing)&&Preferred()==chosen&&!TestRun.Active,"automatic best confirmed Discord");
   TestRun.DnsResult=null;TestRun.Control="8.8.4.4";
   TestRun.GoogleLookups=TestRun.GoogleMeasurements=0;TestRun.GoogleOverride="HTTP 204 | 13";
   q.Enqueue(bad);q.Enqueue(fastD);q.Enqueue(fastD);q.Enqueue(ok);q.Enqueue(ok);q.Enqueue(fastPair);q.Enqueue(bad);
   f.Scan(true).GetAwaiter().GetResult();
   Assert(f.recommendation=="general (ALT2).bat"&&!f.recommendationBrowserOnly&&q.Count==0&&TestRun.GoogleLookups==1&&TestRun.GoogleMeasurements==7,"full verification outranks Discord and failed repeat; one fixed Google route");
   TestRun.DnsResult=YouTubeDns.Missing;TestRun.Control=DiagnosticDns.None;
   for(int i=4;i<=24;i++)File.WriteAllText(Path.Combine(dir,"general (ALT"+i+").bat"),"");
   f.Populate();
   foreach(int mode in new[]{0,1,2}){
    TestRun.Checks=TestRun.Discord=TestRun.YouTube=0;
    int expected=mode==0?49:25;for(int i=0;i<expected;i++)q.Enqueue(ok);
    f.Scan(mode!=2,mode==1).GetAwaiter().GetResult();
    Assert(f.completed==24&&TestRun.Checks==1&&TestRun.Discord==expected&&TestRun.YouTube==0,"24 profiles, single lookup, no YouTube HTTPS");
    Assert(!TestRun.Active&&Preferred()==chosen&&(mode==0?f.recommendationBrowserOnly&&f.recommendation!=null:f.recommendation==null),"partial selection only for explicit auto search");
    for(int i=0;i<24;i++)Assert(Cell(f.grid.Rows[i],2)==YouTubeDns.Missing&&(Convert.ToString(f.grid.Rows[i].Cells[3].Value)=="1 из 2"||(mode==0&&Convert.ToString(f.grid.Rows[i].Cells[3].Value)=="Рекомендован · Discord")),"per row");
    var text=f.BuildReport();
    Assert(text.Contains(YouTubeDns.Missing)&&!text.Contains("ALT")&&!text.Contains(dir)&&!text.Contains("youtube.com")&&!text.Contains("127.0.0.1"),"private DNS report");
   }
   TestRun.DnsResult=null;q.Enqueue(ok);f.ProbeWithoutZapret().GetAwaiter().GetResult();
   Assert(TestRun.YouTube==1&&TestRun.Checks==2&&f.youtubeChip.Text.Contains("40 мс"),"next pass recovers");
   var response=@"{""Status"":0,""Question"":[{""type"":1,""name"":""www.youtube.com.""}],""Answer"":[{""type"":1,""name"":""www.youtube.com."",""data"":""8.8.4.4""}]}";
   Assert(DiagnosticDns.Parse(response)=="8.8.4.4"&&DiagnosticDns.Parse(response.Replace("8.8.4.4","127.0.0.1"))==DiagnosticDns.None,"public records only");
   Assert(DiagnosticDns.Status("HTTP/1.1 204 No Content\r\n\r\n",33)=="HTTP 204 | 33"&&DiagnosticDns.Status("HTTP/1.1 403 Forbidden\r\n\r\n",22)=="HTTP 403","real response required");
   Assert(DiagnosticDns.ValidMeasureAddress("8.8.4.4")&&!DiagnosticDns.ValidMeasureAddress("127.0.0.1")&&!DiagnosticDns.ValidMeasureAddress("10.0.0.1")&&!DiagnosticDns.ValidMeasureAddress("8.8.4.4 --insecure")&&!DiagnosticDns.ValidMeasureAddress("0x08080404")&&!DiagnosticDns.ValidMeasureAddress("::ffff:8.8.4.4"),"curl canonical public IPv4 only");
   var args=DiagnosticDns.CurlArguments("8.8.4.4",2600);
   Assert(args.StartsWith("-q ")&&args.Contains("--http1.1")&&args.Contains("--noproxy \"*\"")&&args.Contains("--resolve www.youtube.com:443:8.8.4.4")&&args.Contains("--max-time 2.6")&&args.EndsWith(YouTubeDns.Url)&&!args.Contains("--insecure")&&!args.Contains("--ssl-no-revoke"),"curl fixed direct TLS args");
   try{DiagnosticDns.CurlArguments("8.8.4.4 --insecure",2600);throw new Exception("malformed address");}catch(ArgumentException){}
   Assert(DiagnosticDns.CurlResult("204|0.212451",0,2000,false)=="HTTP 204 | 212"&&DiagnosticDns.CurlResult("204|0.255901",0,2000,false)=="HTTP 204 | 256"&&DiagnosticDns.CurlResult("403|0.22",0,2000,false)=="HTTP 403","curl valid status and latency");
   Assert(DiagnosticDns.CurlResult("204|0.212",35,2000,false)=="Сбой HTTPS"&&DiagnosticDns.CurlResult("204|0.212",28,2000,false)=="Тайм-аут"&&DiagnosticDns.CurlResult("204|0.212",0,2000,true)=="Тайм-аут","curl exit and timeout");
   foreach(var broken in new[]{"204|NaN","204|Infinity","204|-0.1","204|9.0","204|0,212","204|0.2\n404|0.1","204|0.2 junk","000|0.1","204|"})Assert(!DiagnosticDns.CurlResult(broken,0,2000,false).StartsWith("HTTP 204"),"curl rejects malformed output");
   var cancelCurl=new CancellationTokenSource();cancelCurl.Cancel();try{DiagnosticDns.Measure("8.8.4.4",cancelCurl.Token,2000);throw new Exception("cancel not observed");}catch(OperationCanceledException){}finally{cancelCurl.Dispose();}
   Console.WriteLine("PASS native curl fixed route, output parsing, timeout, cancelled preflight, malformed IPv4");
   TestRun.Control="8.8.4.4";TestRun.DnsResult=YouTubeDns.Missing;
   q.Enqueue(ok);f.ProbeWithoutZapret().GetAwaiter().GetResult();
   Assert(f.youtubeChip.Text.Contains("40 мс")&&f.BuildReport().Contains("только панель")&&!f.BuildReport().Contains(TestRun.Control),"fallback success, private");
   q.Enqueue(new[]{ok[0],"Сбой HTTPS"});f.ProbeWithoutZapret().GetAwaiter().GetResult();
   Assert(!f.youtubeChip.Text.Contains("мс")&&f.youtubeChip.Text.Contains("Сбой HTTPS"),"DNS alone is not HTTPS");
   q.Enqueue(ok);for(int i=0;i<24;i++)q.Enqueue(bad);f.Scan(true).GetAwaiter().GetResult();Assert(f.completed==24&&f.recommendation==null&&f.status.Text.Contains("оба сервиса доступны"),"healthy fallback still compares");
   TestRun.Checks=TestRun.YouTube=0;
   for(int i=0;i<25;i++)q.Enqueue(ok);
   f.Scan(true,true).GetAwaiter().GetResult();
   Assert(f.completed==24&&TestRun.Checks==1&&TestRun.YouTube==25&&!TestRun.Active&&f.recommendation==null,"one DNS check for all fallback results");
   TestRun.Control=DiagnosticDns.None;
   Console.WriteLine("PASS DNS fallback, HTTP status, no false success, privacy");
   foreach(var reason in new[]{YouTubeDns.Temporary,YouTubeDns.Timeout,YouTubeDns.Offline}){
    TestRun.DnsResult=reason;q.Enqueue(ok);f.ProbeWithoutZapret().GetAwaiter().GetResult();
    Assert(f.youtubeChip.Text.Contains(reason)&&!f.youtubeChip.Text.Contains(YouTubeDns.Missing),"uncertain");
   }
   TestRun.DnsResult=YouTubeDns.Temporary;q.Enqueue(ok);q.Enqueue(ok);q.Enqueue(ok);for(int i=0;i<23;i++)q.Enqueue(bad);
   f.Scan(true).GetAwaiter().GetResult();Assert(f.completed==24&&f.recommendation!=null&&q.Count==0,"transient DNS retried by ordinary HTTPS");
   TestRun.DnsResult=null;
   foreach(var result in new[]{"Нет связи","Тайм-аут","HTTP 403"}){
    q.Enqueue(new[]{ok[0],result});f.ProbeWithoutZapret().GetAwaiter().GetResult();
    Assert(!f.youtubeChip.Text.Contains("DNS")&&!f.youtubeChip.Text.Contains("мс")&&f.youtubeChip.Text.Contains(result=="Нет связи"?"Сбой HTTPS":result),"HTTPS errors");
   }
   int before=TestRun.Count;
   TestRun.CancelLookup=()=>f.cancel.Cancel();f.Scan(true).GetAwaiter().GetResult();
   Assert(TestRun.Count==before&&f.cancel==null&&!f.working,"cancel preflight");
   TestRun.CancelLookup=()=>f.singleProbe.Cancel();f.ProbeWithoutZapret().GetAwaiter().GetResult();
   Assert(!f.refreshing&&f.singleProbe==null&&f.status.Text.Contains("отменена"),"cancel single");
   Console.WriteLine("PASS single, fast, compare, full, 24 profiles, DNS recovery, transient, HTTPS failure, privacy");
   Console.WriteLine("PASS baseline, confirmation, serial comparison, no winner, privacy, cancel");
  }
  Directory.Delete(dir,true);
 }
}
class Fixtures {
 [STAThread] static void Main(){PanelWebKit.InstallResolver();PanelApp.FixtureMain();}
}

sealed class MemoryDns : IDnsPort {
 internal DnsRecord record;
 internal DnsSnapshot state;
 internal bool DelayRa;
 internal bool Fail6,Fail6After,Rollback6;
 internal bool ControlOk=true,Managed,FailAfter,RejectJournal,FailRestore;
 internal int writes,controls;
 internal Queue<string> answers=new Queue<string>();
 public MemoryDns(bool dhcp=true){
  state=new DnsSnapshot{Verified4=true,Verified6=true,Id="adapter-A",Adapter="Ethernet",Profile="private",Gateway="192.168.0.1",Owner="fixture",
   LeaseDns="192.168.0.1",IPv4=dhcp?"192.168.0.1":"9.9.9.9,149.112.112.112",Automatic4=dhcp,
   AddressDhcp=true,IPv6="fec0:0:0:ffff::1",Automatic6=true};
 }
 public DnsSnapshot Inspect(){
  if(Managed)throw new InvalidOperationException();
  return state;
 }
 public DnsRecord Read(){return record;}
 public void Store(DnsRecord r){
  if(RejectJournal&&r!=null&&r.Phase=="pending")throw new IOException();
  var json=new System.Web.Script.Serialization.JavaScriptSerializer();
  record=r==null?null:json.Deserialize<DnsRecord>(json.Serialize(r));
 }
 public void Change(DnsSnapshot expected,string servers){
  if(record==null||!expected.Same(state)||(record.Phase!="pending"&&record.Phase!="restore"))throw new Exception("write before durable snapshot");
  if(FailRestore&&record.Phase=="restore")throw new IOException();
  writes++;
  var json=new System.Web.Script.Serialization.JavaScriptSerializer();
  state=json.Deserialize<DnsSnapshot>(json.Serialize(state));
  if(servers=="")state.LeaseDns="192.168.0.254";
  state.IPv4=servers==""?state.LeaseDns:servers;state.Automatic4=servers=="";
  if(FailAfter&&record.Phase=="pending")throw new IOException();
 }
 public void Change6(DnsSnapshot expected,string servers){
  if(!expected.Same(state)||!record.Before.Dual||!record.Before.Automatic6)throw new Exception("unsafe v6 change");
  if(record.Phase=="restore6"&&Rollback6||record.Phase=="pending6"&&Fail6)throw new IOException();
  if(record.Phase!="pending6"&&record.Phase!="restore6")throw new Exception("missing v6 journal");
  var json=new System.Web.Script.Serialization.JavaScriptSerializer();
  state=json.Deserialize<DnsSnapshot>(json.Serialize(state));
  state.IPv6=servers==""?"fe80::abc%11":servers;state.Automatic6=servers=="";if(DelayRa&&state.Automatic6){state.IPv6="";state.Dual=false;}writes++;
  if(record.Phase=="pending6"&&Fail6After)throw new IOException();
 }
 public string SystemResult(){return answers.Dequeue();}
 public bool Control(){controls++;return ControlOk;}
 static void Expect(bool value){if(!value)throw new Exception("Windows DNS transaction failed");}
 internal int steps; internal string scenario;
 public string Trial(DnsSnapshot snapshot,string stage){
  if(stage=="baseline")return scenario=="healthy"?null:YouTubeDns.Missing;
  if(stage=="public")return scenario=="blocked"?"Google DNS · тайм-аут":null;
  if(stage!="verify")throw new Exception("wrong probe");
  steps++;
  if(scenario=="router"&&steps==1)return "DNS роутера по IPv6 · "+YouTubeDns.Missing;
  if(scenario=="unchanged")return YouTubeDns.Missing;
  if(scenario=="partial"&&steps==3)return "HTTPS · HTTP 403";
  if(scenario=="timeout"&&steps==2)return YouTubeDns.Timeout;
  if(scenario=="network"&&steps==1)state.Profile="other-network";
  if(scenario=="stale"&&steps==1)state.Id="adapter-C";
  if(scenario=="cancel"&&steps==1)return null;
  if(scenario=="rollback"&&steps==1)return "TLS";
  return null;
 }
 static void TrialTests(){
  Expect(TrialProbe.Layout());
  var v4=TrialProbe.ServerList(System.Net.IPAddress.Parse("8.8.4.4"));
  var v6=TrialProbe.ServerList(System.Net.IPAddress.Parse("fe80::1%11"));
  Expect(v4.Length==96&&v4[0]==1&&v4[4]==1&&v4[35]==53&&v4[36]==8&&v4[39]==4&&v6[40]==254&&v6[56]==11);
  Expect(TrialProbe.Result(0,9501)==null&&TrialProbe.Result(0,9003)!=null&&TrialProbe.Result(9003,9003)==YouTubeDns.Missing&&TrialProbe.Result(1460,1460)==YouTubeDns.Timeout);
  foreach(var name in new[]{"success","healthy","unchanged","partial","router","timeout","network","stale","blocked","proxy","untrusted","rollback","cancel","crash","journal","two","wrongZone"}){
   var p=new MemoryDns{scenario=name};
   var old=p.state;
   old.Public=true;old.RouterKey="router";old.ProfileKey="home";old.Single=name!="two";
   old.Index=name=="wrongZone"?7:11;
   old.IPv6="fe80::1%11,fe80::1%11";var original6=old.IPv6;
   old.Block=WindowsDns.Add(WindowsDns.ProxyReason(name=="proxy",false,false,false),WindowsDns.Classify6(old,"",false));
   var r=new DnsRepair(p);var msg=r.Enable(old,name!="untrusted");
   if(name=="proxy"||name=="untrusted"||name=="two"||name=="wrongZone"){
    Expect(msg!=DnsRepair.Ready&&p.record==null&&p.writes==0);continue;
   }
   Expect(msg==DnsRepair.Ready&&!old.Dual&&old.Trial4);
   p.FailRestore=name=="rollback";p.RejectJournal=name=="journal";
   try{msg=r.Check(()=>name=="cancel"&&p.steps>0);}
   catch(IOException){Expect(name=="journal");}
   Expect(original6==p.state.IPv6&&p.state.Automatic6);
   if(name=="journal"||name=="healthy"||name=="blocked"){Expect(p.writes==0);continue;}
   if(name=="stale"){Expect(p.writes==1&&p.record.Phase=="restore"&&msg.Contains("Резерв"));continue;}
   if(name=="success"||name=="crash"){
    Expect(msg==DnsRepair.Passed4&&p.steps==3&&p.writes==1&&p.record.Phase=="active");
    if(name=="success"){p.scenario="unchanged";new DnsRepair(p).Check(()=>false);}
    else{p.record.Phase="pending";new DnsRepair(p).Check(()=>false);}
   }else{
    Expect(msg!=DnsRepair.Passed4);
    if(name=="partial")Expect(p.steps==3&&msg.Contains("403"));
    if(name=="router")Expect(msg.Contains("роутера"));
    if(name=="rollback"){
     Expect(p.record.Phase=="restore"&&p.writes==1);p.FailRestore=false;new DnsRepair(p).Check(()=>false);
    }
   }
   Expect(p.writes==2&&original6==p.state.IPv6&&p.state.Automatic6&&p.state.Automatic4&&p.record==null);
  }
  Console.WriteLine("PASS IPv4 trial: 3/3, healthy, no improvement, HTTPS 403, IPv6 NXDOMAIN, timeout, network change, stale NIC, DNS unreachable, proxy, Public consent, cancellation, restart, failed backup and rollback, multiple NICs, zone mismatch");
 }
 static void DualTests(){
  foreach(bool dhcp in new[]{true,false}){
   foreach(string mode in new[]{"success","delayRA","public","no-trust","no-id","stale","proxy","auto-proxy","before6","after6","restore6","restore4","postcheck","restart"}){
    var p=new MemoryDns(dhcp);var s=p.state;var service=new DnsRepair(p);
    s.IPv6="fe80::1%11,fe80::1%11";
    Expect(WindowsDns.Classify6(s,"",true)==null&&s.Dual&&s.Automatic6);
    s.Public=mode!="success";s.ProfileKey="fixture-network";s.RouterKey=mode=="no-id"?null:"fixture-gateway";
    s.Block=WindowsDns.ProxyReason(mode=="proxy",false,mode=="auto-proxy",false);
    var enabled=service.Enable(s,mode!="no-trust");
    if(!dhcp||mode=="no-trust"||mode=="no-id"||mode=="proxy"||mode=="auto-proxy"){
     Expect(enabled!=DnsRepair.Ready&&p.record==null&&p.writes==0);continue;
    }
    Expect(enabled==DnsRepair.Ready);
    if(mode=="stale"){
     p.state.RouterKey="changed";
     service.Check(()=>false);Expect(p.writes==0&&p.controls==0);continue;
    }
    p.answers.Enqueue(YouTubeDns.Missing);p.answers.Enqueue(YouTubeDns.Missing);
    p.answers.Enqueue(mode=="postcheck"||mode=="restore4"?YouTubeDns.Missing:null);
    p.Fail6=mode=="before6";p.Fail6After=mode=="after6"||mode=="restore6";p.Rollback6=mode=="restore6";p.FailRestore=mode=="restore4";
    p.DelayRa=mode=="delayRA";
    var result=service.Check(()=>false);
    if(mode=="restore6"){
     Expect(p.record.Phase=="restore6"&&s.Ours(p.state));p.Rollback6=false;
     new DnsRepair(p).Check(()=>false);
    }else if(mode=="restore4"){
     Expect(p.record.Phase=="restore"&&s.First(p.state));p.FailRestore=false;
     new DnsRepair(p).Check(()=>false);
    }else if(mode=="restart"){
     Expect(s.Ours(p.state));p.record.Phase="pending6";new DnsRepair(p).Check(()=>false);
    }else if(mode=="success"||mode=="public"||mode=="delayRA"){
     Expect(result==DnsRepair.Done&&s.Ours(p.state)&&p.record.Phase=="active");
     service.Stop();
    }else Expect(result!=DnsRepair.Done);
    Expect(p.record==null&&p.writes==(mode=="before6"?2:4)&&s.Restored(p.state));
    Expect(p.state.IPv4!=s.IPv4&&p.state.Automatic4&&p.state.Automatic6);
    if(mode!="before6")Expect(p.state.IPv6!=s.IPv6);
   }
   foreach(var source in new[]{"RA","DHCPv6","link-local-static","local-only","mismatch","home"}){
    var p=new MemoryDns(dhcp);var s=p.state;
    s.Public=true;s.ProfileKey="home";s.RouterKey="gateway";
    s.IPv6=source=="DHCPv6"||source=="local-only"||source=="mismatch"?"2606:4700:4700::1111":"fe80::1%7,fe80::1%7";
    string manual=source=="local-only"||source=="link-local-static"?s.IPv6:source=="mismatch"?"2606:4700:4700::1001":"";
    var reason=WindowsDns.Classify6(s,manual,source=="mismatch");
    Expect(reason!=null);
    s.Block=WindowsDns.Add(WindowsDns.ProxyReason(source=="home",false,false,false),reason);
    if(source=="home")Expect(s.Block.Contains("прокси")&&s.Block.Contains("адаптера"));
    Expect(new DnsRepair(p).Enable(s,true)!=DnsRepair.Ready&&p.record==null&&p.writes==0);
   }
  }
  Console.WriteLine("PASS dual family, DHCP lease renewal, delayed RA, static refusal, IPv6 automatic, repeated link-local, Public opt-in and mismatch, proxy, second write failure, crash and failed restore retry");
 }
 internal static void Test(){
  TrialTests();
  DualTests();
  foreach(bool dhcp in new[]{true,false})foreach(string failure in new[]{YouTubeDns.Timeout,YouTubeDns.Missing}){
   var p=new MemoryDns(dhcp);var repair=new DnsRepair(p);var initial=p.state;
   Expect(repair.Check(()=>false)==DnsRepair.Off&&p.writes==0);
   if(!dhcp){Expect(repair.Enable(initial)!=DnsRepair.Ready&&p.record==null&&p.writes==0);continue;}
   Expect(repair.Enable(initial)==DnsRepair.Ready&&p.writes==0);
   p.answers.Enqueue(failure);p.answers.Enqueue(failure);p.answers.Enqueue(null);
   Expect(repair.Check(()=>false)==DnsRepair.Done&&p.writes==1&&initial.Ours(p.state)&&initial.Same(p.record.Before));
   Expect(new DnsRepair(p).Stop()!=DnsRepair.Saved&&initial.Same(p.state)&&p.record==null&&p.writes==2);
  }
  foreach(var reason in new[]{"offline","healthy","temporary","transient","control","adapter","managed","policy","journal","cancel","failed","no-answer","crash","stale","foreign","rollback","ipv6","network","dhcp"}){
   var p=new MemoryDns();var r=new DnsRepair(p);var start=p.state;
   r.Enable(start);
   var missing=YouTubeDns.Missing;
   p.answers.Enqueue(reason=="offline"?YouTubeDns.Offline:reason=="healthy"?null:reason=="temporary"?YouTubeDns.Temporary:missing);
   p.answers.Enqueue(reason=="transient"?null:missing);
   p.answers.Enqueue(reason=="no-answer"?missing:null);
   if(reason=="control")p.ControlOk=false;
   if(reason=="adapter")p.state.Id="adapter-B";
   if(reason=="network")p.state.Profile="different";
   if(reason=="ipv6"){p.state.IPv6="::1";p.state.Verified6=false;}
   if(reason=="dhcp")p.state.LeaseDns="192.168.0.2";
   if(reason=="managed"||reason=="policy")p.Managed=true;
   if(reason=="journal")p.RejectJournal=true;
   if(reason=="failed"||reason=="rollback")p.FailAfter=true;
   if(reason=="rollback")p.FailRestore=true;
   try{r.Check(()=>reason=="cancel");}
   catch(InvalidOperationException){Expect(p.Managed);}
   catch(IOException){Expect(p.RejectJournal);}
   if(reason=="failed"||reason=="no-answer")Expect(p.writes==2&&start.Same(p.state)&&p.record==null);
   else if(reason=="rollback"){
    Expect(p.record.Phase=="restore"&&p.writes==1);
    p.FailRestore=false;new DnsRepair(p).Check(()=>false);
    Expect(p.writes==2&&start.Same(p.state)&&p.record==null);
   }else if(reason=="crash"){
    p.record.Phase="pending";new DnsRepair(p).Check(()=>false);
    Expect(p.writes==2&&start.Same(p.state)&&p.record==null);
   }else if(reason=="stale"||reason=="foreign"){
    if(reason=="stale")p.state.Id="adapter-B";else p.state.IPv4="1.1.1.1";
    Expect(r.Stop().StartsWith(DnsRepair.Saved)&&p.writes==1&&p.record!=null);
   }else Expect(p.writes==0);
  }
  Console.WriteLine("PASS Windows DNS: default off, NXDOMAIN/timeout, DHCP/static, stale adapter, network, policy, IPv6, foreign DNS, cancellation, journal, interrupted apply, rollback + retry");
 }
}

static class LinkCases {
 static void Verify(bool ok){if(!ok)throw new Exception("Unexpected interface eligibility");}
 static void Refuse(Action a,string reason){
  try{a();}catch(Guard e){Verify(e.Message.Contains(reason));return;}
  throw new Exception("Expected refusal: "+reason);
 }
 public static void Run(){
  var ethernet=new WindowsDns.Link{Index=2,Physical=true,Supported=true,Address=true,Up=true,Default=true};
  var wifi=new WindowsDns.Link{Index=3,Physical=true,Supported=true,Address=true,Up=true,Default=true};
  var teredo=new WindowsDns.Link{Up=true,Native14=true,Tunnel=true,Address=true,Index=13,
   Unicast=new[]{System.Net.IPAddress.Parse("fe80::22%13"),System.Net.IPAddress.Parse("2001:0:abcd::11")}};
  teredo.Prefixes.AddRange(new[]{"ff00::/8","fe80::/64","fe80::22/128","2001:0:abcd::11/128","2001::/32"});
  Verify(WindowsDns.StockTransition(teredo)&&WindowsDns.Candidates(new[]{teredo,ethernet}).Length==1);
  foreach(string route in new[]{"0.0.0.0/0","::/0","::/1","8000::/1","8.8.8.8/32","2001:4860:4860::8888/128","2001::123/128","2000::/3"}){
   teredo.Prefixes.Add(route);
   Refuse(()=>WindowsDns.Candidates(new[]{teredo,ethernet}),"Teredo");
   teredo.Prefixes.Remove(route);
  }
  teredo.Native14=false;Refuse(()=>WindowsDns.Candidates(new[]{teredo,ethernet}),"туннель");
  teredo.Native14=true;teredo.Dns=true;Refuse(()=>WindowsDns.Candidates(new[]{teredo,ethernet}),"Teredo");
  teredo.Dns=false;teredo.Forward=true;Refuse(()=>WindowsDns.Candidates(new[]{teredo,ethernet}),"Teredo");
  string ru=" DNS-серверы с настройкой через DHCP: fe80::1%11\r\n             fe80::1%11\r\n";
  string en=" DNS servers configured through DHCP: 192.168.0.1\n";
  string manual=" Statically Configured DNS Servers: 8.8.8.8\n";
  Verify(WindowsDns.ParseMode(ru)=="auto"&&WindowsDns.ParseMode(en)=="auto");
  Verify(WindowsDns.ParseMode(manual)=="static"&&WindowsDns.ParseMode(" DNS-серверы со статической настройкой: ::1")=="static");
  Verify(WindowsDns.ParseMode(ru+manual)==null&&WindowsDns.ParseMode("Interface DHCP: auto")==null);
  Verify(WindowsDns.Proof("auto","8.8.8.8","8.8.8.8","IPv4")!=null&&WindowsDns.Proof("static","","","IPv6")!=null);
  var fixedSix=new MemoryDns();
  fixedSix.state.IPv6="2606:4700:4700::1111";
  Verify(WindowsDns.Classify6(fixedSix.state,fixedSix.state.IPv6,true)==null);
  Verify(new DnsRepair(fixedSix).Enable(fixedSix.state)!=DnsRepair.Ready&&fixedSix.record==null&&fixedSix.writes==0);
  Console.WriteLine("PASS Teredo allowlist, spoofed tunnel, probe routes, RU/EN netsh, static refusal, ambiguous input");
  var vpn=new WindowsDns.Link{Tunnel=true,Default=true,Address=true,Dns=true,Up=false};
  var idle=new WindowsDns.Link{Tunnel=true,Up=true,Dns=true};
  Verify(WindowsDns.Candidates(new[]{ethernet,vpn,idle}).Length==1);
  Verify(WindowsDns.Candidates(new[]{wifi,ethernet,vpn}).Length==2);
  foreach(var adapter in new[]{ethernet,wifi}){
   Verify(WindowsDns.Candidates(new[]{adapter})[0].Index==adapter.Index);
   WindowsDns.VerifySource("192.168.0.1","","192.168.0.1",true);
   WindowsDns.VerifySource("9.9.9.9","9.9.9.9","",false);
  }
  vpn.Up=true;
  Refuse(()=>WindowsDns.Candidates(new[]{vpn,ethernet}),"туннель");
  vpn.Default=false;vpn.Forward=true;
  Refuse(()=>WindowsDns.Candidates(new[]{vpn,wifi}),"туннель");
  vpn.Tunnel=false;
  Refuse(()=>WindowsDns.Candidates(new[]{vpn,ethernet}),"маршрут");
  Refuse(()=>WindowsDns.Candidates(new[]{idle}),"Нет активного");
  Refuse(()=>WindowsDns.VerifySource("192.168.0.1","","",true),"DHCP");
  Refuse(()=>WindowsDns.VerifySource("8.8.8.8","9.9.9.9","",false),"Статические");
  Verify(WindowsDns.Placeholder(System.Net.IPAddress.Parse("fec0::ffff:0:0:0:1%1")));
  Verify(!WindowsDns.Placeholder(System.Net.IPAddress.Parse("2001:4860:4860::8888")));
  Verify(WindowsDns.Suffix("LAN.")=="lan");
  Refuse(()=>WindowsDns.Suffix("corporate.example"),"суффикс");
  Verify(WindowsDns.WmiError("профиль сети",new UnauthorizedAccessException("private")).Contains("WMI · профиль сети · UnauthorizedAccessException"));
  Console.WriteLine("PASS Ethernet/Wi-Fi, DHCP/static, dormant/disconnected tunnel, split/default route, multiple NICs, no NIC, WMI, IPv6, suffix");
 }
}
