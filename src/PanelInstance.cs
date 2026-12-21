using System;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

internal sealed class PanelInstance : IDisposable {
 readonly Mutex mutex;
 readonly EventWaitHandle activate;
 internal bool IsOwner {get;private set;}
 static SecurityIdentifier User {get{using(var id=WindowsIdentity.GetCurrent())return id.User;}}
 static string Name(string scope,string kind){return @"Local\ZapretPanelClassic."+User.Value+"."+scope+"."+kind;}
 internal static Mutex Gate(string scope,string kind) {
  var rules=new MutexSecurity();rules.AddAccessRule(new MutexAccessRule(User,MutexRights.FullControl,AccessControlType.Allow));
  bool created;return new Mutex(false,Name(scope,kind),out created,rules);
 }
 internal static bool Acquire(Mutex m,int ms){
  try{return m.WaitOne(ms);}catch(AbandonedMutexException){return true;}
 }
 internal static bool RequestActivation(string scope){
  try{using(var e=EventWaitHandle.OpenExisting(Name(scope,"show"),EventWaitHandleRights.Modify))return e.Set();}
  catch(WaitHandleCannotBeOpenedException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 internal static bool HasActivationHandle(string scope){
  try{using(EventWaitHandle.OpenExisting(Name(scope,"show"),EventWaitHandleRights.Modify))return true;}
  catch(WaitHandleCannotBeOpenedException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 internal PanelInstance(string scope,int wait){
  mutex=Gate(scope,"instance");
  IsOwner=Acquire(mutex,wait);
  if(!IsOwner){if(wait==0)RequestActivation(scope);return;}
  try{
   var rules=new EventWaitHandleSecurity();rules.AddAccessRule(new EventWaitHandleAccessRule(User,EventWaitHandleRights.FullControl,AccessControlType.Allow));
   bool created;activate=new EventWaitHandle(false,EventResetMode.AutoReset,Name(scope,"show"),out created,rules);
  }catch{mutex.ReleaseMutex();mutex.Dispose();throw;}
 }
 internal bool Activated(){return activate!=null&&activate.WaitOne(0);}
 public void Dispose(){if(activate!=null)activate.Dispose();if(IsOwner){IsOwner=false;mutex.ReleaseMutex();}mutex.Dispose();}
}
