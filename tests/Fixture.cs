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
 internal static Task<string[]> Pair(CancellationToken t,int ms){
  if(Active&&Cancel!=null){Cancel();t.ThrowIfCancellationRequested();}
  return Task.FromResult(Queue.Dequeue());
 }
}
sealed partial class PanelApp {
 static void Assert(bool ok,string reason){if(!ok)throw new Exception(reason);}
 [STAThread] public static void FixtureMain(){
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
  var dir=Path.Combine(Path.GetTempPath(),"Classic-fixture-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(dir);AppStorage.TestRoot=dir;Engine.Cache=Path.Combine(dir,"Flowseal");
  using(var f=new PanelApp(true)){
   string p="general (ALT1).bat";
   foreach(var name in new[]{p,"general (ALT2).bat","general (ALT3).bat"})File.WriteAllText(Path.Combine(dir,name),"");
   Remember(p);f.engine=new Engine{Root=dir,Tag="2.0.0"};f.Populate();
   var ok=new[]{"HTTP 200 | 30","HTTP 204 | 40"};
   var bad=new[]{"Тайм-аут","HTTP 403"};
   var q=TestRun.Queue;
   q.Enqueue(ok);f.Scan(true).GetAwaiter().GetResult();
   Assert(TestRun.Count==0&&Preferred()==p&&f.showDirect,"baseline preserves");
   q.Enqueue(bad);q.Enqueue(ok);q.Enqueue(bad);q.Enqueue(ok);q.Enqueue(ok);
   f.Scan(true).GetAwaiter().GetResult();
   Console.WriteLine("count "+TestRun.Count+" q "+q.Count+" rec "+f.recommendation+" status "+f.status.Text);
   Assert(TestRun.Count==2&&!TestRun.Active&&q.Count==0&&!f.showDirect&&f.recommendation=="general (ALT2).bat","repeat");
   Assert(f.discordChip.Text.Contains("30 мс")&&f.measureTime!=""&&f.measureSource.Contains("ALT2"),"profile context");
   var chosen=Preferred();
   q.Enqueue(ok);q.Enqueue(bad);q.Enqueue(ok);q.Enqueue(bad);
   f.Scan(true,true).GetAwaiter().GetResult();
   Assert(f.completed==3&&TestRun.Count==5&&!TestRun.Active&&Preferred()==chosen&&q.Count==0,"compare");
   q.Enqueue(bad);q.Enqueue(bad);q.Enqueue(bad);q.Enqueue(bad);f.Scan(true).GetAwaiter().GetResult();
   Assert(f.recommendation==null&&Preferred()==chosen&&f.completed==3,"none");
   Assert(!f.discordChip.Text.Contains("мс")&&f.discordChip.Text.Contains("Тайм-аут"),"failure");
   var report=f.BuildReport();Assert(!report.Contains("ALT")&&!report.Contains(dir)&&Anonymous(@"C:\private\secret")=="Ошибка","privacy");
   q.Enqueue(bad);TestRun.Cancel=()=>f.cancel.Cancel();f.Scan(true,true).GetAwaiter().GetResult();
   Assert(!TestRun.Active&&TestRun.Count==9&&!f.working&&f.cancel==null&&f.status.Text.Contains("остановлена"),"cancel");
   Console.WriteLine("PASS baseline, confirmation, serial comparison, no winner, privacy, cancel");
  }
  Directory.Delete(dir,true);
 }
}
class Fixtures {
 [STAThread] static void Main(){PanelWebKit.InstallResolver();PanelApp.FixtureMain();}
}
