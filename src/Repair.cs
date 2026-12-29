using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

// Only the captured GUID is eligible. Manual DNS is never replaced by a new repair.
// Automatic DNS and DHCP for the IP address are independent settings.
internal sealed class DnsSnapshot {
 public string Suffix,Owner,Id,Adapter,Mac,Profile,Gateway,IPv4,IPv6,LeaseDns;
 public bool Verified4,Verified6,Trial4,Single;
 public int Index;
 public bool LocalOnly(){
  if(!Single||Index<=0||Dual||!Automatic6||String.IsNullOrEmpty(IPv6))return false;
  var servers=IPv6.Split(',').Select(IPAddress.Parse).Where(a=>!WindowsDns.Placeholder(a)).Distinct().ToArray();
  return servers.Length==1&&servers[0].IsIPv6LinkLocal&&servers[0].ScopeId==Index;
 }
 public bool Automatic4,Automatic6,AddressDhcp,Public,Trusted,Dual;
 public string ProfileKey,RouterKey,Block;
 public bool Eligible(bool trust){
  if(!Verified4||!Verified6||!Automatic4||!Automatic6)return false;
  if(Trial4&&(!LocalOnly()||!AddressDhcp||LeaseDns!=IPv4||String.IsNullOrEmpty(RouterKey)))return false;
  if(!Trial4&&!Dual&&!String.IsNullOrEmpty(IPv6)&&IPv6.Split(',').Any(a=>!WindowsDns.Placeholder(IPAddress.Parse(a))))return false;
  return String.IsNullOrEmpty(Block)&&(!Public||(trust&&!String.IsNullOrEmpty(ProfileKey)&&!String.IsNullOrEmpty(RouterKey)))
   &&(!Dual||!String.IsNullOrEmpty(IPv6)&&IPv6!=DnsRepair.Google6);
 }
 public bool Matches(DnsSnapshot b){
  return b!=null&&Trial4==b.Trial4&&(!Trial4||(b.LocalOnly()&&Index==b.Index&&IPv6==b.IPv6))&&Public==b.Public&&ProfileKey==b.ProfileKey&&RouterKey==b.RouterKey&&b.Verified4&&b.Verified6&&String.IsNullOrEmpty(b.Block)&&Suffix==b.Suffix&&Owner==b.Owner&&Id==b.Id&&Adapter==b.Adapter&&Mac==b.Mac&&Profile==b.Profile
   &&Gateway==b.Gateway&&AddressDhcp==b.AddressDhcp;
 }
 // Source and interface identity are durable. DHCP/RA may legitimately return new addresses.
 bool Same6(DnsSnapshot b){return Automatic6==b.Automatic6&&(Automatic6?Dual==b.Dual:IPv6==b.IPv6);}
 public bool Same(DnsSnapshot b){return Matches(b)&&Same6(b)&&Automatic4==b.Automatic4&&
   (Automatic4?b.IPv4==b.LeaseDns&&b.AddressDhcp:IPv4==b.IPv4);}
 // A verified automatic source can be restored before the first router advertisement.
 // Rollback is a reset on the original hardware only. An SSID/profile change
 // invalidates the trial, but must not strand our override on the same adapter.
 bool ResetIdentity(DnsSnapshot b){
  return Trial4?b!=null&&Owner==b.Owner&&Id==b.Id&&Mac==b.Mac&&Index==b.Index&&
    b.Verified4&&b.Verified6&&b.AddressDhcp&&String.IsNullOrEmpty(b.Block):Matches(b);
 }
 public bool Restored(DnsSnapshot b){return ResetIdentity(b)&&Automatic4&&Automatic6&&b.Automatic4&&b.Automatic6&&b.AddressDhcp&&b.IPv4==b.LeaseDns;}
 public bool CanRestore4(DnsSnapshot b){return ResetIdentity(b)&&Automatic6&&b.Automatic6&&!b.Automatic4&&b.IPv4==DnsRepair.Google;}
 public bool First(DnsSnapshot b){return Matches(b)&&Same6(b)&&!b.Automatic4&&b.IPv4==DnsRepair.Google;}
 public bool Ours(DnsSnapshot b){return Matches(b)&&!b.Automatic4&&b.IPv4==DnsRepair.Google&&(Dual?(!b.Automatic6&&b.IPv6==DnsRepair.Google6):Same6(b));}
}
internal sealed class DnsRecord {
 public string Phase;
 public DnsSnapshot Before;
 public DnsRecord(){}
 internal DnsRecord(string phase,DnsSnapshot before){Phase=phase;Before=before;}
}
internal interface IDnsPort {
 DnsSnapshot Inspect();
 DnsRecord Read();
 void Store(DnsRecord item);
 void Change(DnsSnapshot expected,string servers);
 void Change6(DnsSnapshot expected,string servers);
 string SystemResult();
 bool Control();
 string Trial(DnsSnapshot snapshot,string stage);
}
internal sealed class DnsRepair {
 internal const string Google6="2001:4860:4860::8888,2001:4860:4860::8844";
 internal const string Google="8.8.8.8,8.8.4.4";
 internal const string Unsafe="После согласия изменились адаптер, сеть или параметры DNS. Проверьте выбор заново.";
 internal const string Saved="Резерв сохранён. Вернитесь к выбранной сети и повторите восстановление.";
 internal const string Off="Выключено";
 internal const string Ready="Включено · ожидание сбоя DNS";
 internal const string Done="Google DNS задан · имя YouTube найдено";
 readonly IDnsPort port;
 internal DnsRepair(IDnsPort p){port=p;}
 internal static bool Failure(string value){return value==YouTubeDns.Missing||value==YouTubeDns.Timeout;}
 internal string Enable(DnsSnapshot consent,bool trustPublic=false){
  if(!consent.Eligible(trustPublic))return "Нет согласия на доверенную сеть или точного снимка DNS.";
  if(port.Read()!=null||!consent.Same(port.Inspect())||consent.IPv4==Google)return Unsafe;
  consent.Trusted=consent.Public&&trustPublic;
  port.Store(new DnsRecord("armed",consent));return Ready;
 }
 internal string Stop(){
  var record=port.Read();if(record==null)return Off;
  if(record.Phase=="armed"){port.Store(null);return Off;}
  return Restore(record.Before);
 }
 string Restore(DnsSnapshot old){
  try{
   var journal=port.Read();
   bool mayHaveSix=old.Dual&&(journal.Phase=="pending6"||journal.Phase=="active"||journal.Phase=="restore6");
   port.Store(new DnsRecord(mayHaveSix?"restore6":"restore",old));
   DnsSnapshot current=null;
   for(int attempt=0;attempt<3;attempt++){
    try{current=port.Inspect();break;}
    catch{if(attempt==2)throw;Thread.Sleep(500);}
   }
   if(mayHaveSix){
    if(old.Ours(current)){
     port.Change6(current,old.Automatic6?"":old.IPv6);
     current=port.Inspect();
    }
    if(!old.CanRestore4(current)&&!old.Restored(current))return Saved+" Проверьте сеть и DNS IPv6.";
    port.Store(new DnsRecord("restore",old));
   }
   if(!old.Restored(current)){
    if(!old.CanRestore4(current))return Saved+(old.Id!=current.Id?" Адаптер заменён.":!old.Matches(current)?" Изменился сетевой профиль или аренда.":" DNS изменены извне.");
    port.Change(current,old.Automatic4?"":old.IPv4);
    if(!old.Restored(port.Inspect()))return Saved+" Windows не подтвердила исходные DNS.";
   }
   port.Store(null);return old.Trial4?"DNS IPv4 возвращён в DHCP. IPv6 не менялся.":"Исходные DNS восстановлены · режим выключен";
  }catch(Guard e){return Saved+" "+e.Message;}catch{return Saved;}
 }
 internal const string Mode4="Исправление IPv4, IPv6 не меняется";
 internal const string Passed4="IPv4 · Windows DNS и прямой HTTPS прошли 3 из 3. IPv6 не менялся.";
 string CheckTrial(DnsRecord record,Func<bool> cancel){
  var old=record.Before;
  bool changed=record.Phase=="active";
  if(!changed&&record.Phase!="armed")return Unsafe;
  try{
   if(!changed){
    if(!old.Same(port.Inspect()))return Unsafe;
    if(cancel())return Ready;
    var first=port.Trial(old,"baseline");
    if(first==null)return "Прямой HTTPS уже работает. DNS не менялись.";
    if(!Failure(first))return first+". Сбой DNS не подтверждён, без изменений.";
    if(cancel()||!old.Same(port.Inspect()))return Unsafe;
    var control=port.Trial(old,"public");
    if(control!=null)return control+". DNS не менялись.";
    if(cancel()||!old.Same(port.Inspect()))return Unsafe;
    if(first!=port.Trial(old,"baseline"))return "Исходный сбой не повторился. DNS не менялись.";
    var current=port.Inspect();
    if(cancel()||!old.Same(current))return Unsafe;
    current.Trusted=old.Trusted;old=current;
    port.Store(new DnsRecord("pending",old));
    var saved=port.Read();
    if(saved==null||saved.Phase!="pending"||!old.Same(saved.Before)||old.IPv4!=saved.Before.IPv4||
       !saved.Before.Eligible(saved.Before.Trusted))return "Резерв IPv4 не подтверждён. Записи в адаптер не было.";
    if(cancel())return Restore(old);
    changed=true;
    port.Change(old,Google);
   }
   for(int i=1;i<=3;i++){
    if(cancel())throw new Guard("Проверка отменена.");
    if(!old.Ours(port.Inspect()))throw new Guard("Изменились сеть, адаптер или DNS.");
    string problem=port.Trial(old,"verify");
    if(problem!=null)throw new Guard("Проверка "+i+"/3 · "+problem+".");
   }
   if(cancel()||!old.Ours(port.Inspect()))throw new Guard("Изменение сети или отмена.");
   if(record.Phase!="active")port.Store(new DnsRecord("active",old));
   return Passed4;
  }catch(Exception e){
   var reason=Guard.Reason(e);
   return changed?reason+" "+Restore(old):reason+" DNS не менялись.";
  }
 }
 internal string Check(Func<bool> cancel){
  var record=port.Read();if(record==null)return Off;
  var old=record.Before;
  if(record.Phase=="pending6"||record.Phase=="restore6"||record.Phase=="pending"||record.Phase=="restore")return Restore(old);
  if(!old.Eligible(old.Trusted))return "Согласие не подтверждено. Проверьте сеть.";
  if(old.Trial4)return CheckTrial(record,cancel);
  if(record.Phase=="active"){
   var current=port.Inspect();
   if(!old.Matches(current))return Saved+" Изменились адаптер или сеть.";
   if(!old.Ours(current))return Saved+" Текущие DNS отличаются от заданных панелью.";
   return port.SystemResult()==null?Done:"Google DNS задан · имя YouTube не подтверждено";
  }
  if(record.Phase!="armed")return "Неизвестная фаза резерва DNS.";
  var now=port.Inspect();
  if(old.Id!=now.Id||old.Mac!=now.Mac)return "Сохранённый адаптер отключён или заменён.";
  if(!old.Matches(now))return "Изменился сетевой профиль, шлюз или параметры аренды. Новое согласие обязательно.";
  if(!old.Same(now))return "DNS изменились после согласия. Сначала выключите режим.";
  if(cancel())return Ready;
  var first=port.SystemResult();
  if(!Failure(first))return first==null?Ready:"Нет подтверждённого сбоя DNS · без изменений";
  if(!old.Same(port.Inspect()))return Unsafe;
  if(cancel()||!port.Control())return "Резервный DNS или HTTPS не подтверждён · без изменений";
  if(cancel()||first!=port.SystemResult()||cancel())return "Сбой не повторился · без изменений";
  var before=port.Inspect();
  if(cancel())return "Проверка отменена";
  if(!old.Same(before))return Unsafe;
  before.Trusted=old.Trusted;
  port.Store(new DnsRecord("pending",before));
  try{
   if(cancel())return Restore(before);
   port.Change(before,Google);
   if(before.Dual){
    var middle=port.Inspect();
    if(!before.First(middle)||cancel())throw new IOException();
    port.Store(new DnsRecord("pending6",before));
    if(cancel())throw new IOException();
    port.Change6(middle,Google6);
   }
   if(!before.Ours(port.Inspect())||cancel()||port.SystemResult()!=null||cancel()||!before.Ours(port.Inspect()))
    throw new IOException();
   port.Store(new DnsRecord("active",before));return Done;
  }catch(Exception e){
   var text=Restore(before);
   return (e is Guard?e.Message:"Не удалось подтвердить исправление.")+" "+text;
  }
 }
}

internal sealed class Guard:InvalidOperationException {
 internal Guard(string message):base(message){}
 internal static string Reason(Exception e){
  if(e is Guard)return e.Message;
  if(e is UnauthorizedAccessException||e is System.Security.SecurityException)return "Windows отказала в доступе к параметрам адаптера или резерву.";
  if(e is NetworkInformationException)return "Ошибка чтения сетевых интерфейсов Windows · "+((NetworkInformationException)e).ErrorCode;
  if(e is EntryPointNotFoundException)return "Эта версия Windows не поддерживает настройку DNS через системный API.";
  if(e is FormatException)return "Не удалось разобрать адрес DNS или идентификатор адаптера.";
  return "Ошибка проверки Windows · "+e.GetType().Name+" · "+e.HResult.ToString("X8");
 }
}
internal sealed class WindowsDns : IDnsPort {
 // A single flushed registry value under HKLM, independent of the writable app folder.
 const string Key=@"SOFTWARE\ZapretPanelClassicDnsPreview7";
 const string Entry="RepairV1";
 readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=6};
 static string Sid{get{using(var w=WindowsIdentity.GetCurrent())return w.User.Value;}}
 static void Require(bool valid,string message="Не удалось подтвердить целостность резерва DNS."){if(!valid)throw new Guard(message);}
 public DnsRecord Read(){
  using(var k=Registry.LocalMachine.OpenSubKey(Key)){
   if(k==null)return null;
   var raw=k.GetValue(Entry,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
   if(raw==null)return null;
   Require(k.GetValueKind(Entry)==RegistryValueKind.String);
   var r=json.Deserialize<DnsRecord>((string)raw);
   Require(r!=null&&r.Before!=null&&r.Before.Owner==Sid&&new[]{"armed","pending","pending6","active","restore","restore6"}.Contains(r.Phase));
   return r;
  }
 }
 public void Store(DnsRecord item){
  using(var k=Registry.LocalMachine.CreateSubKey(Key)){
   if(item==null)k.DeleteValue(Entry,false);
   else k.SetValue(Entry,json.Serialize(item),RegistryValueKind.String);
   k.Flush();
  }
  Require(json.Serialize(Read())==json.Serialize(item));
 }
 static string DnsList(RegistryKey k,string value,AddressFamily family){
  var raw=k.GetValue(value,"",RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
  Require(raw!=null,"Неизвестный формат "+value+".");
  return String.Join(",",raw.Split(new[]{' ',',',';','\t'},StringSplitOptions.RemoveEmptyEntries).Select(x=>{
   var ip=IPAddress.Parse(x);Require(ip.AddressFamily==family&&!IPAddress.IsLoopback(ip)&&!ip.Equals(IPAddress.Any),"Локальный или некорректный DNS в "+value+".");
   return ip.ToString();
  }));
 }
 // Hardware and routing facts are joined by interface index, never by the localized name.
 // x64 MIB_IF_ROW2 prefix through TunnelType. Reserve more than the full row.
 [StructLayout(LayoutKind.Explicit,Size=2048)]
 struct IfRow {
  [FieldOffset(8)] public uint Index;
  [FieldOffset(12)] public Guid Id;
  [FieldOffset(1128)] public uint Kind;
  [FieldOffset(1132)] public uint TunnelKind;
 }
 [DllImport("iphlpapi.dll",ExactSpelling=true)]
 static extern uint GetIfEntry2(ref IfRow row);
 static bool NativeTeredo(NetworkInterface nic,int index){
  if(nic.NetworkInterfaceType!=NetworkInterfaceType.Tunnel||index<=0)return false;
  var row=new IfRow{Index=(uint)index};
  return GetIfEntry2(ref row)==0&&row.Index==index&&row.Id==Guid.Parse(nic.Id)&&
   row.Kind==131&&row.TunnelKind==14&&
   (nic.Description.Equals("Teredo Tunneling Pseudo-Interface",StringComparison.OrdinalIgnoreCase)||
    nic.Description.Equals("Microsoft Teredo Tunneling Adapter",StringComparison.OrdinalIgnoreCase));
 }
 static bool TeredoAddress(IPAddress address){
  var b=address.GetAddressBytes();
  return b.Length==16&&b[0]==32&&b[1]==1&&b[2]==0&&b[3]==0;
 }
 internal static bool StockTransition(Link link){
  if(!link.Native14||!link.Up||link.Physical||!link.Tunnel||link.Default||link.Route6||link.Forward||link.Dns||link.Unicast==null)return false;
  var addresses=link.Unicast;
  if(addresses.Length!=2||addresses.Count(x=>x.IsIPv6LinkLocal)!=1||addresses.Count(TeredoAddress)!=1)return false;
  var hosts=new System.Collections.Generic.HashSet<string>();
  bool teredo=false,local=false,multi=false;
  foreach(var route in link.Prefixes){
   var parts=route.Split('/');IPAddress ip;
   if(parts.Length!=2||!IPAddress.TryParse(parts[0],out ip)||ip.AddressFamily!=AddressFamily.InterNetworkV6)return false;
   var addr=new IPAddress(ip.GetAddressBytes()).ToString().ToLowerInvariant();
   if(addr=="2001::"&&parts[1]=="32")teredo=true;
   else if(addr=="fe80::"&&parts[1]=="64")local=true;
   else if(addr=="ff00::"&&parts[1]=="8")multi=true;
   else if(parts[1]=="128"&&addresses.Any(a=>a.GetAddressBytes().SequenceEqual(ip.GetAddressBytes())))hosts.Add(addr);
   else return false;
  }
  return teredo&&local&&multi&&hosts.Count==2;
 }
 // Read only the source label. Numeric index only, no shell, no persisted command output.
 internal static string ParseMode(string text){
  string mode=null;
  foreach(string line in text.Split('\n')){
   int colon=line.IndexOf(':');if(colon<0)continue;
   var label=System.Text.RegularExpressions.Regex.Replace(line.Substring(0,colon).Trim().ToLowerInvariant(),@"\s+"," ").Replace('‑','-').Replace('–','-');
   string next;
   switch(label){
    case "dns servers configured through dhcp":case "dns servers configured via dhcp":
    case "dns-серверы с настройкой через dhcp":case "dns-серверы, настроенные через dhcp":
    case "dns-серверы с настройкой по dhcp":case "dns-серверы, настраиваемые через dhcp":
    case "dns-серверы, настроенные с помощью dhcp":next="auto";break;
    case "statically configured dns servers":case "статически настроенные dns-серверы":case "статически настраиваемые dns-серверы":
    case "dns-серверы со статической настройкой":case "dns-серверы, настроенные статически":
    case "статические dns-серверы":next="static";break;
    default:continue;
   }
   if(mode!=null)return null;
   mode=next;
  }
  return mode;
 }
 [DllImport("kernel32.dll",ExactSpelling=true)]
 static extern uint GetOEMCP();
 static string Mode(int index,bool six){
  Require(index>0,"Не определён индекс адаптера.");
  var dir=Environment.SystemDirectory;
  var start=new System.Diagnostics.ProcessStartInfo(Path.Combine(dir,"netsh.exe"),
   "interface "+(six?"ipv6":"ipv4")+" show dnsservers name="+index.ToString(System.Globalization.CultureInfo.InvariantCulture)){
   CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=dir,RedirectStandardOutput=true,RedirectStandardError=true,
   StandardOutputEncoding=System.Text.Encoding.GetEncoding(28591)};
  using(var proc=System.Diagnostics.Process.Start(start)){
   var output=proc.StandardOutput.ReadToEndAsync();var errors=proc.StandardError.ReadToEndAsync();
   if(!proc.WaitForExit(3500)){
    try{proc.Kill();}catch{}
    return null;
   }
   if(proc.ExitCode!=0||!Task.WaitAll(new Task[]{output,errors},1000)||!String.IsNullOrWhiteSpace(errors.Result))return null;
   var raw=System.Text.Encoding.GetEncoding(28591).GetBytes(output.Result);
   var modes=new[]{(int)GetOEMCP(),866,1251,65001}.Distinct()
    .Select(code=>ParseMode(System.Text.Encoding.GetEncoding(code).GetString(raw)))
    .Where(mode=>mode!=null).Distinct().ToArray();
   return modes.Length==1?modes[0]:null;
  }
 }
 internal static string Proof(string mode,string manual,string active,string family){
  if(mode==null)return family+" · Windows не подтвердила источник DNS (netsh).";
  if(mode=="auto"&&manual.Length==0)return null;
  if(mode=="static"&&manual.Length>0&&manual==active)return null;
  return family+" · источник DNS в netsh и конфигурации адаптера не совпадает.";
 }

 internal sealed class Link {
  public bool Native14;
  public IPAddress[] Unicast;
  public readonly System.Collections.Generic.List<string> Prefixes=new System.Collections.Generic.List<string>();
  public NetworkInterface Nic;
  public int Index;
  public bool Public,Route6,Single;
  public string ProfileKey;
  public bool Up,Physical,Tunnel,Default,Forward,Address,Dns,Supported;
 }
 internal static Link[] Candidates(Link[] links){
  var list=new System.Collections.Generic.List<Link>();
  foreach(var a in links){
   if(!a.Up)continue;
   if(StockTransition(a))continue;
   if(a.Native14)throw new Guard("Teredo: нештатные адреса, DNS или маршруты. Изменения остановлены.");
   if(!a.Physical||a.Tunnel){
    if(a.Tunnel&&(a.Default||a.Forward))throw new Guard("Активен туннель или PPP. Отключите его и повторите проверку.");
    if(a.Tunnel&&a.Address)throw new Guard("У туннельного интерфейса есть адрес. Не удалось исключить активное подключение.");
    if(a.Default||a.Forward)throw new Guard("Есть маршрут через виртуальный интерфейс либо WMI не подтвердила физический адаптер.");
    if(a.Address&&a.Dns)throw new Guard("Другой виртуальный интерфейс активен и имеет DNS.");
    continue;
   }
   if(a.Default&&!a.Supported)throw new Guard("Маршрут по умолчанию использует неподдерживаемый тип подключения.");
   if(a.Default&&a.Supported&&a.Address)list.Add(a);
  }
  if(list.Count==0)throw new Guard("Нет активного физического Ethernet или Wi-Fi с маршрутом IPv4 по умолчанию.");
  return list.ToArray();
 }
 internal static bool Placeholder(IPAddress ip){
  if(ip.AddressFamily!=AddressFamily.InterNetworkV6)return false;
  var b=ip.GetAddressBytes();
  return b[0]==254&&b[1]==192&&b[6]==255&&b[7]==255&&b[15]>=1&&b[15]<=3&&
   b.Skip(2).Take(4).All(x=>x==0)&&b.Skip(8).Take(7).All(x=>x==0);
 }
 internal static string Suffix(string value){
  var s=(value??"").Trim().TrimEnd('.').ToLowerInvariant();
  Require(new[]{"","lan","home","home.arpa","local","localdomain","fritz.box"}.Contains(s),"Нестандартный DNS-суффикс. Нельзя исключить служебную сеть.");
  return s;
 }
 internal static void VerifySource(string actual,string manual,string lease,bool dhcp){
  Require(actual.Length>0,"У адаптера нет действующих DNS IPv4.");
  if(manual=="")Require(dhcp&&actual==lease,"Не подтверждён DHCP: выданные и действующие DNS IPv4 не совпадают или источник неизвестен.");
  else Require(manual==actual,"Статические DNS IPv4 отличаются от действующих. Проверьте политику и профиль.");
 }
 internal static string WmiError(string stage,Exception e){
  return "WMI · "+stage+" · "+(e is ManagementException?((ManagementException)e).ErrorCode.ToString():e.GetType().Name);
 }
 static void Rows(string ns,string query,string stage,Action<ManagementObject> read){
  try{
   using(var search=new ManagementObjectSearcher(ns,query,new System.Management.EnumerationOptions{Timeout=TimeSpan.FromSeconds(6)}))
   using(var rows=search.Get())foreach(ManagementObject a in rows)using(a)read(a);
  }catch(Guard){throw;}catch(Exception e){throw new Guard(WmiError(stage,e));}
 }
 static string Profile(int index,Link link){
  string name=null;
  Rows(@"root\StandardCimv2","SELECT * FROM MSFT_NetConnectionProfile WHERE InterfaceIndex="+index,"профиль сети",p=>{
   Require(name==null,"У адаптера несколько профилей Windows. Нельзя определить текущий.");
   Require(p["NetworkCategory"]!=null,"Не определена категория сети Windows.");
   int category=Convert.ToInt32(p["NetworkCategory"]);
   Require(category==1||category==0,"Доменная или неопределённая категория сети.");
   link.Public=category==0;
   Guid key;
   if(Guid.TryParse(Convert.ToString(p["InstanceID"]),out key)&&key!=Guid.Empty)link.ProfileKey=key.ToString("D");
   name=p["Name"] as string;
   Require(!String.IsNullOrWhiteSpace(name)&&!name.Any(Char.IsControl),"Не удалось определить имя профиля сети.");
  });
  Require(name!=null,"Windows не вернула профиль выбранного адаптера.");
  return name;
 }
 static Link[] Network(){
  Require(StartupBridge.IsAdmin(),"Для режима нужны права администратора.");
  var policy=DiagnosticDns.PolicyReason();if(policy!=null)throw new Guard(policy);
  Suffix(IPGlobalProperties.GetIPGlobalProperties().DomainName);
  var physical=new System.Collections.Generic.HashSet<Guid>();
  Rows(@"root\cimv2","SELECT GUID,PNPDeviceID FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True","физические адаптеры",a=>{
   Guid id;var p=(a["PNPDeviceID"] as string??"").ToUpperInvariant();
   if(Guid.TryParse(a["GUID"] as string,out id)&&(p.StartsWith(@"PCI\")||p.StartsWith(@"USB\")))physical.Add(id);
  });
  var links=new System.Collections.Generic.List<Link>();
  foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
   if(nic.NetworkInterfaceType==NetworkInterfaceType.Loopback||nic.OperationalStatus!=OperationalStatus.Up)continue;
   var props=nic.GetIPProperties();var type=nic.NetworkInterfaceType;
   var v4=nic.Supports(NetworkInterfaceComponent.IPv4)?props.GetIPv4Properties():null;
   var v6=nic.Supports(NetworkInterfaceComponent.IPv6)?props.GetIPv6Properties():null;
   Require(v4!=null||v6!=null,"Нет индекса активного интерфейса.");
   bool hardware=physical.Contains(Guid.Parse(nic.Id));
   var link=new Link{Nic=nic,Index=v4!=null?v4.Index:v6.Index,Up=true,Physical=hardware,
    Supported=v4!=null&&(type==NetworkInterfaceType.Ethernet||type==NetworkInterfaceType.Wireless80211),
    Tunnel=type==NetworkInterfaceType.Tunnel||type==NetworkInterfaceType.Ppp||
     (!hardware&&System.Text.RegularExpressions.Regex.IsMatch(nic.Description,@"(?i)wintun|wireguard|tap-windows|openvpn|vpn|tunnel")),
    Address=props.UnicastAddresses.Any(x=>x.Address.AddressFamily==AddressFamily.InterNetwork?!x.Address.ToString().StartsWith("169.254."):!x.Address.IsIPv6LinkLocal),
    Dns=props.DnsAddresses.Any(x=>!Placeholder(x))};
   link.Native14=NativeTeredo(nic,link.Index);
   if(link.Native14)link.Unicast=props.UnicastAddresses.Select(x=>x.Address).ToArray();
   links.Add(link);
  }
  Rows(@"root\StandardCimv2","SELECT InterfaceIndex,DestinationPrefix,NextHop FROM MSFT_NetRoute","активные маршруты",r=>{
   int ix=Convert.ToInt32(r["InterfaceIndex"]);
   var a=links.SingleOrDefault(x=>x.Index==ix);if(a==null)return;
   string prefix=(string)r["DestinationPrefix"],hop=(string)r["NextHop"];
   Require(!String.IsNullOrEmpty(prefix)&&!String.IsNullOrEmpty(hop),"WMI вернула неполный маршрут.");
   if(a.Native14){
    a.Prefixes.Add(prefix);
    if(hop!="::")a.Forward=true;
   }
   if(prefix=="0.0.0.0/0")a.Default=true;
   if(prefix=="::/0")a.Route6=true;
   if((hop!="0.0.0.0"&&hop!="::")||prefix=="::/0"||prefix.EndsWith("/1")||prefix.EndsWith("/2"))a.Forward=true;
  });
  var candidates=Candidates(links.ToArray());
  if(candidates.Length==1&&links.Count(a=>a.Up&&a.Physical)==1)candidates[0].Single=true;
  return candidates;
 }
 internal string Selected;
 internal DnsSnapshot[] Discover(){
  using(var old=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ZapretPanelClassicDnsPreview3"))
   Require(old==null||old.GetValue(Entry)==null,"В test.3 сохранён режим DNS. Сначала выключите его и восстановите DNS в test.3.");
  using(var old=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ZapretPanelClassicDnsPreview4"))
   Require(old==null||old.GetValue(Entry)==null,"В test.4 сохранён режим DNS. Сначала восстановите его в test.4.");
  using(var old=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ZapretPanelClassicDnsPreview5"))
   Require(old==null||old.GetValue(Entry)==null,"В test.5 остался резерв или согласие. Сначала выключите режим в test.5.");
  using(var old=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ZapretPanelClassicDnsPreview6"))
   Require(old==null||old.GetValue(Entry)==null,"В test.6 остался резерв или согласие. Сначала выключите режим в test.6.");
  var proxy=ProxyStatus();
  Link[] links;
  try{links=Network();}catch(Guard e){throw new Guard(Add(proxy,e.Message));}
  var choices=new System.Collections.Generic.List<DnsSnapshot>();
  foreach(var link in links){
   var profile=Profile(link.Index,link);
   try{choices.Add(Capture(link.Nic,profile,link,proxy));}
   catch(Guard ex){throw new Guard(Add(proxy,link.Nic.Name+" · "+ex.Message));}
  }
  if(Read()==null)foreach(var c in choices){
   if(!c.Automatic4||!c.Automatic6)c.Block=Add(c.Block,"Есть ручные DNS. Панель их не заменяет.");
  }
  return choices.ToArray();
 }
 public DnsSnapshot Inspect(){
  var choices=Discover();
  if(String.IsNullOrEmpty(Selected)){
   Require(choices.Length==1,"Несколько адаптеров. Выберите один для исправления DNS.");
   Selected=choices[0].Id;
  }
  var current=choices.SingleOrDefault(x=>x.Id==Selected);
  Require(current!=null,"Выбранный адаптер отключён или заменён. Настройки не изменены.");
  if(!String.IsNullOrEmpty(current.Block))throw new Guard(current.Block);
  return current;
 }
 static DnsSnapshot Capture(NetworkInterface nic,string profile,Link link,string proxy){
  var id=Guid.Parse(nic.Id);var ip=nic.GetIPProperties();var v4=ip.GetIPv4Properties();
  var suffix=Suffix(ip.DnsSuffix);
  Require(v4!=null&&nic.GetPhysicalAddress().GetAddressBytes().Length==6,"Не подтверждён аппаратный адрес или IPv4.");
  var gateways=ip.GatewayAddresses.Select(entry=>entry.Address).Where(x=>x.AddressFamily==AddressFamily.InterNetwork).Distinct().ToArray();
  Require(gateways.Length==1,"Требуется один однозначный шлюз IPv4.");
  var gateway=gateways[0];var g=gateway.GetAddressBytes();
  Require(g[0]==10||g[0]==192&&g[1]==168||g[0]==172&&g[1]>=16&&g[1]<=31,"Шлюз IPv4 вне частного диапазона.");
  var state=new DnsSnapshot{Id=id.ToString("B"),Owner=Sid,Mac=nic.GetPhysicalAddress().ToString(),Adapter=nic.Name,
   Public=link.Public,ProfileKey=link.ProfileKey,Profile=profile,Suffix=suffix,Gateway=gateway.ToString(),AddressDhcp=v4.IsDhcpEnabled};
  state.Block=proxy;
  state.Index=link.Index;state.Single=link.Single;
  if(state.Public||state.Single){
   try{
    Rows(@"root\StandardCimv2","SELECT * FROM MSFT_NetNeighbor WHERE InterfaceIndex="+link.Index,"шлюз",r=>{
     if(Convert.ToString(r["IPAddress"])!=state.Gateway)return;
     var mac=Convert.ToString(r["LinkLayerAddress"]).Replace("-","").Replace(":","").ToUpperInvariant();
     if(System.Text.RegularExpressions.Regex.IsMatch(mac,"^[0-9A-F]{12}$")&&mac!="000000000000"&&mac!="FFFFFFFFFFFF")
      state.RouterKey=mac;
    });
   }catch(Guard e){state.Block=Add(state.Block,e.Message);}
   if(state.Public&&(String.IsNullOrEmpty(state.ProfileKey)||String.IsNullOrEmpty(state.RouterKey)))
    state.Block=Add(state.Block,"Public · не подтверждён идентификатор сети или шлюза.");
  }
  Require(!state.Adapter.Any(Char.IsControl),"Не удалось проверить имя адаптера.");
  var four=AddressFamily.InterNetwork;var six=AddressFamily.InterNetworkV6;
  state.IPv4=String.Join(",",ip.DnsAddresses.Where(x=>x.AddressFamily==four).Select(x=>x.ToString()));
  state.IPv6=String.Join(",",ip.DnsAddresses.Where(x=>x.AddressFamily==six).Select(x=>x.ToString()));
  foreach(var stack in new[]{"Tcpip","Tcpip6"}){
   var path=@"SYSTEM\CurrentControlSet\Services\"+stack+@"\Parameters";
   using(var root=Registry.LocalMachine.OpenSubKey(path)){
    Require(root!=null,"Не прочитана конфигурация "+stack+".");
    using(var k=root.OpenSubKey(@"Interfaces\"+state.Id)){
     Require(k!=null,"Нет параметров "+stack+" для выбранного адаптера.");
     Require(String.IsNullOrWhiteSpace(Convert.ToString(root.GetValue("NameServer"))),"Windows использует глобальный DNS "+stack+".");
     Require(String.IsNullOrWhiteSpace(Convert.ToString(k.GetValue("ProfileNameServer"))),"Задан отдельный DNS для профиля сети.");
     Require(String.IsNullOrWhiteSpace(Convert.ToString(k.GetValue("SearchList"))),"У адаптера настроен список поиска DNS.");
     if(stack=="Tcpip"){
      string list=DnsList(k,"NameServer",four);
      state.Automatic4=list=="";
      state.LeaseDns=DnsList(k,"DhcpNameServer",four);
      VerifySource(state.IPv4,list,state.LeaseDns,state.AddressDhcp);
      string issue=Proof(Mode(link.Index,false),list,state.IPv4,"IPv4");
      state.Verified4=issue==null;state.Block=Add(state.Block,issue);
     }else{
      var manual=DnsList(k,"NameServer",six);
      string issue=Proof(Mode(link.Index,true),manual,state.IPv6,"IPv6");
      state.Verified6=issue==null;state.Block=Add(state.Block,issue);
      bool global=link.Route6&&ip.UnicastAddresses.Any(u=>Global6(u.Address));
      state.Block=Add(state.Block,Classify6(state,manual,global));
     }
    }
   }
  }
  return state;
 }
 internal static string Add(string previous,string extra){
  return String.IsNullOrEmpty(extra)?previous:String.IsNullOrEmpty(previous)?extra:previous+" "+extra;
 }
 static bool Global6(IPAddress ip){
  return ip.AddressFamily==AddressFamily.InterNetworkV6&&(ip.GetAddressBytes()[0]&224)==32;
 }
 internal static string Classify6(DnsSnapshot state,string manual,bool internet){
  state.Automatic6=manual=="";
  state.Dual=false;state.Trial4=false;
  var addresses=(state.IPv6??"").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(IPAddress.Parse).Where(x=>!Placeholder(x)).ToArray();
  if(addresses.Length==0&&state.Automatic6)return null;
  if(state.Automatic6){
   if(!state.Verified6)return "Режим IPv6 не подтверждён.";
   if(!internet){
    if(!state.Single)return "Исправление IPv4 требует единственного активного физического адаптера.";
    if(!state.LocalOnly())return "Нужен один локальный DNS IPv6 с индексом текущего адаптера.";
    if(String.IsNullOrEmpty(state.RouterKey))return "Не подтверждён сетевой адрес шлюза.";
    state.Trial4=true;
    return null;
   }
   state.Dual=true;
   return null;
  }
  if(manual!=state.IPv6||addresses.Length==0||!addresses.All(Global6)||!internet)
   return "Не подтверждены статические DNS IPv6 и доступ в интернет по IPv6. Обе семьи без изменений.";

  state.Dual=true;return null;
 }
 [StructLayout(LayoutKind.Sequential)] struct UserProxy {
  public int Auto;public IntPtr Pac,Server,Bypass;
 }
 [StructLayout(LayoutKind.Sequential)] struct MachineProxy {
  public uint Access;public IntPtr Server,Bypass;
 }
 [DllImport("winhttp.dll",ExactSpelling=true,SetLastError=true)]
 static extern bool WinHttpGetIEProxyConfigForCurrentUser(out UserProxy config);
 [DllImport("winhttp.dll",ExactSpelling=true,SetLastError=true)]
 static extern bool WinHttpGetDefaultProxyConfiguration(out MachineProxy config);
 [DllImport("kernel32.dll",ExactSpelling=true)] static extern IntPtr GlobalFree(IntPtr p);
 internal static string ProxyReason(bool manual,bool pac,bool auto,bool machine){
  if(manual||machine)return "Включён системный прокси. Нельзя подтвердить прямой путь HTTPS.";
  if(pac)return "Задан сценарий прокси PAC. Путь HTTPS не подтверждён.";
  if(auto)return "Включено автообнаружение прокси. Без запуска PAC нельзя подтвердить прямое подключение.";
  return null;
 }
 static string ProxyStatus(){
  UserProxy user=new UserProxy();MachineProxy machine=new MachineProxy();
  try{
   using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
    if(k!=null&&Convert.ToInt32(k.GetValue("ProxyEnable",0))!=0)return ProxyReason(true,false,false,false);
   if(!WinHttpGetIEProxyConfigForCurrentUser(out user))return "Не удалось прочитать системный прокси пользователя.";
   if(user.Server!=IntPtr.Zero)return ProxyReason(true,false,false,false);
   if(!WinHttpGetDefaultProxyConfiguration(out machine))
    return "Не удалось прочитать параметры системного прокси.";
   return ProxyReason(user.Server!=IntPtr.Zero,user.Pac!=IntPtr.Zero,user.Auto!=0,machine.Access==3||machine.Server!=IntPtr.Zero);
  }catch{return "Не удалось проверить системный прокси.";}
  finally{
   foreach(var ptr in new[]{user.Pac,user.Server,user.Bypass,machine.Server,machine.Bypass})if(ptr!=IntPtr.Zero)GlobalFree(ptr);
  }
 }

 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Settings {
  public uint Version;public ulong Flags;
  public IntPtr Domain;
  [MarshalAs(UnmanagedType.LPWStr)] public string NameServer;
  public IntPtr SearchList;
  public uint RegistrationEnabled,RegisterAdapterName,EnableLLMNR,QueryAdapterName;
  public IntPtr ProfileNameServer;
 }
 [DllImport("iphlpapi.dll",ExactSpelling=true)]
 static extern uint SetInterfaceDnsSettings(Guid id,ref Settings settings);
 public void Change(DnsSnapshot expected,string servers){
  var journal=Read();
  Require(journal!=null&&((journal.Phase=="pending"&&journal.Before.Eligible(journal.Before.Trusted)&&journal.Before.Same(expected)&&servers==DnsRepair.Google)||
   (journal.Phase=="restore"&&journal.Before.CanRestore4(expected)&&servers==(journal.Before.Automatic4?"":journal.Before.IPv4))));
  var again=Inspect();
  Require(journal.Phase=="restore"?journal.Before.CanRestore4(again):expected.Same(again),"Адаптер или DNS изменились непосредственно перед записью.");
  var settings=new Settings{Version=1,Flags=2,NameServer=servers};
  var code=SetInterfaceDnsSettings(Guid.Parse(expected.Id),ref settings);if(code!=0)throw new Guard("Windows отклонила запись DNS · код "+code);
  Thread.Sleep(1200);
 }
 public void Change6(DnsSnapshot expected,string servers){
  var r=Read();
  Require(r!=null&&r.Before.Dual&&r.Before.Automatic6&&r.Before.Verified6&&
   ((r.Phase=="pending6"&&r.Before.Eligible(r.Before.Trusted)&&r.Before.First(expected)&&servers==DnsRepair.Google6)||
    (r.Phase=="restore6"&&r.Before.Ours(expected)&&servers=="")));
  Require(expected.Same(Inspect()),"Сеть изменилась перед записью IPv6.");
  // Empty adapter list clears the static override; the journal remains until the mode is verified.
  var settings=new Settings{Version=1,Flags=3,NameServer=servers};
  var result=SetInterfaceDnsSettings(Guid.Parse(expected.Id),ref settings);
  if(result!=0)throw new Guard("Windows отклонила запись DNS IPv6 · код "+result);
  Thread.Sleep(1200);
 }
 public string Trial(DnsSnapshot snapshot,string stage){
  if(!snapshot.Trial4||!snapshot.LocalOnly())return "Не подтверждена конфигурация IPv4";
  return TrialProbe.Probe(snapshot,stage);
 }
 public string SystemResult(){return YouTubeDns.Check(CancellationToken.None,8).GetAwaiter().GetResult();}
 public bool Control(){
  var token=CancellationToken.None;
  var result=DiagnosticDns.Lookup(token).GetAwaiter().GetResult();
  IPAddress address;
  return IPAddress.TryParse(result,out address)&&DiagnosticDns.MeasureSsl(result,token,4000).GetAwaiter().GetResult().StartsWith("HTTP 204 | ",StringComparison.Ordinal);
 }
}

sealed partial class PanelApp {
 readonly System.Windows.Forms.Timer repairTimer=new System.Windows.Forms.Timer{Interval=120000};
 bool repairBusy,repairEnabled,repairBackup;
 bool DiagnosticOnly(){return choices.Any(c=>c.Id==selectedId&&!String.IsNullOrEmpty(c.Block));}
 static string NetworkTitle(DnsSnapshot s){return (s.Public?"Public":"Частная сеть")+" · "+(s.Verified4?(s.Automatic4?"IPv4 DHCP":"IPv4 вручную"):"IPv4 · источник не подтверждён");}
 static string Details(DnsSnapshot s){return NetworkTitle(s)+" · "+(s.Trial4?DnsRepair.Mode4+". ":"")+(s.Block??(s.Public?"Для включения подтвердите доверие этой сети.":"Режим выключен."));}
 DnsSnapshot[] choices=new DnsSnapshot[0];
 string selectedId="";
 object[] RepairChoices(){return choices.Select(x=>(object)new{id=x.Id,label=x.Adapter+" · "+(x.Verified4?(x.Automatic4?"DHCP":"вручную"):"не определено")}).ToArray();}
 void PickAdapter(string id){
  if(repairBusy||repairEnabled||repairBackup||preview)return;
  selectedId=choices.Any(x=>x.Id==id)?id:"";
  repairText=selectedId==""?"Выберите адаптер.":Details(choices.Single(x=>x.Id==selectedId));
 }
 volatile bool stopRepair;
 string repairText="Выключено",repairAdapter="";
 void StartRepair(){
  if(preview||AppStorage.TestRoot!=null)return;
  repairTimer.Tick+=async(s,e)=>{if((repairEnabled||repairBackup||DiagnosticOnly())&&!repairBusy&&!working&&!refreshing&&!recovering)await RepairAction("tick");};
  repairTimer.Start();
  BeginInvoke(new Action(async()=>await RepairAction("tick")));
 }
 async Task RepairAction(string action){
  if(preview||AppStorage.TestRoot!=null||closing||IsDisposed)return;
  if(repairBusy){if(action=="off")stopRepair=true;return;}
  if(!IsAdmin()){repairText="Для проверки режима нужны права администратора";if(webHost!=null)webHost.Push();return;}
  if(action!="off"&&(working||refreshing||recovering)){
   repairText="Дождитесь завершения проверки";
   if(action=="tick")try{var saved=new WindowsDns().Read();repairEnabled=saved!=null&&(saved.Phase=="active"||saved.Phase=="armed");repairBackup=saved!=null&&saved.Phase!="armed";}catch(Exception err){repairText=Guard.Reason(err);}
   return;
  }
  repairBusy=true;stopRepair=false;
  var port=new WindowsDns();var service=new DnsRepair(port);
  try{
   if(webHost!=null)webHost.Push();
   DnsSnapshot approved=null;
   var existing=port.Read();
   port.Selected=existing==null?selectedId:existing.Before.Id;
   if(action=="retry"||action=="on"||action=="tick"&&existing==null){
    var fresh=await Task.Run(()=>port.Discover());
    if(IsDisposed||closing)return;
    choices=fresh;
    if(existing!=null){
     var check=choices.SingleOrDefault(x=>x.Id==existing.Before.Id);
     if(check==null)throw new Guard("Сохранённый адаптер не найден в текущей сети.");
     if(check.Block!=null)throw new Guard(check.Block);
     if(!existing.Before.Matches(check))throw new Guard("Текущая сеть не совпадает с сохранённой.");
     if(!existing.Before.Same(check)&&!existing.Before.Ours(check))throw new Guard("DNS уже изменены другой программой. Перезапись запрещена.");
     repairText=(repairBackup?"Резерв сохранён. ":"")+"Проверка адаптера пройдена. DNS не менялись.";
     return;
    }
    if(!choices.Any(x=>x.Id==selectedId)){
     selectedId=choices.Length==1?choices[0].Id:"";
     if(action=="on"&&port.Selected!="")throw new Guard("Список адаптеров изменился. Повторите проверку.");
    }
    if(selectedId==""){repairText="Несколько адаптеров. Выберите один.";return;}
    var chosen=choices.Single(x=>x.Id==selectedId);
    if(DiagnosticOnly()){
     var answer=await YouTubeDns.Check(CancellationToken.None);
     repairText=Details(chosen)+" Windows · "+(answer??"адрес YouTube найден")+
      " · "+DateTime.Now.ToString("HH:mm");
     return;
    }
    if(action!="on"){repairText=Details(chosen);return;}
   }
   if(action=="on"){
    port.Selected=selectedId;
    var snapshot=choices.Single(x=>x.Id==selectedId);
    repairText="Режим выключен";
    if(closing||IsDisposed||stopRepair||port.Read()!=null)return;
    if(snapshot.IPv4==DnsRepair.Google||snapshot.IPv6==DnsRepair.Google6){repairText="Google DNS уже задан для одной из семей. Без изменений.";return;}
    string details=(snapshot.Trial4?DnsRepair.Mode4+".\nЭкспериментально. До записи проверяются оба DNS Google по IPv4. При неудаче любого из трёх замеров Windows DNS и HTTPS панель попытается вернуть DHCP.\n\n":"")+"Адаптер: "+snapshot.Adapter+"\nСеть: "+snapshot.Profile+" ("+(snapshot.Public?"Public":"Private")+")"+
     "\nIPv4: "+(snapshot.Automatic4?"DHCP · ":"вручную · ")+snapshot.IPv4+" → "+DnsRepair.Google+
     (snapshot.Dual?"\nIPv6 автоматически: "+String.Join(", ",snapshot.IPv6.Split(',').Distinct())+" → "+DnsRepair.Google6:"\nIPv6 без изменений")+
     "\n\nПри повторном сбое DNS YouTube и успешной контрольной проверке панель сохранит настройки и задаст Google DNS для всех программ этого адаптера. Проверка раз в две минуты, пока панель открыта.\n\n"+
     "Google может получать запросы других сайтов. Настройка сохраняется после выхода и смены сети. Перед сменой сети или удалением панели восстановите DNS. Не включайте в служебных и общедоступных сетях.\n\n"+
     (snapshot.Public?"Windows пометила эту сеть как Public. Профиль и брандмауэр не изменятся. Нажимая «Да», я подтверждаю, что это моя доверенная домашняя сеть «"+snapshot.Profile+"», и разрешаю автоматическое исправление DNS.":"Включить автоматическое исправление DNS?");
    if(System.Windows.Forms.MessageBox.Show(this,details,"DNS Windows · экспериментальная функция",System.Windows.Forms.MessageBoxButtons.YesNo,System.Windows.Forms.MessageBoxIcon.Warning,System.Windows.Forms.MessageBoxDefaultButton.Button2)!=System.Windows.Forms.DialogResult.Yes)return;
    if(working||recovering||refreshing||closing||IsDisposed||stopRepair)return;
    approved=snapshot;
   }
   repairText=await Task.Run(()=>{
    using(var mutex=new Mutex(false,@"Global\ZapretPanelClassicDnsRepair3")){
     try{if(!mutex.WaitOne(0))return "Операция уже выполняется";}catch(AbandonedMutexException){}
     try{
      if(action=="off"||stopRepair)return service.Stop();
      if(action=="on"){
       var result=service.Enable(approved,approved.Public);
       if(result!=DnsRepair.Ready)return result;
      }
      return service.Check(()=>stopRepair);
     }finally{mutex.ReleaseMutex();}
    }
   });
  }catch(Exception err){
   repairText=Guard.Reason(err);
   choices=new DnsSnapshot[0];selectedId="";
  }
  finally{
   try{
    var item=port.Read();
    repairEnabled=item!=null&&(item.Phase=="armed"||item.Phase=="active");
    repairBackup=item!=null&&item.Phase!="armed";
    repairAdapter=item==null?"":item.Before.Adapter;
    if(item!=null){if(item.Before.Trial4&&!repairText.StartsWith(DnsRepair.Mode4))repairText=DnsRepair.Mode4+". "+repairText;selectedId=item.Before.Id;choices=new DnsSnapshot[0];}
    else if(action=="off"){choices=new DnsSnapshot[0];selectedId="";}
   }catch{repairEnabled=false;repairBackup=true;repairText="Резерв недоступен. Проверьте права и учётную запись.";}
   repairBusy=false;
   if(!closing&&!IsDisposed){
    if(webHost!=null)webHost.Push();
    if(stopRepair&&action!="off"&&(repairEnabled||repairBackup))await RepairAction("off");
   }
  }
 }
}

// Fixed YouTube probe. DnsQueryEx is synchronous (no callback); no browser, DoH
// fallback or proxy is involved. DNS_ADDR_ARRAY is for one server. x64 SDK layout.
internal static class TrialProbe {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct Request {
  public uint Version;
  [MarshalAs(UnmanagedType.LPWStr)] public string Name;
  public ushort Type;
  public ulong Options;
  public IntPtr Servers;
  public uint IfIndex;
  public IntPtr Callback,Context;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct Reply {public uint Version;public int Status;public ulong Options;public IntPtr Records,Reserved;}
 [DllImport("dnsapi.dll",ExactSpelling=true)]
 static extern int DnsQueryEx(ref Request request,ref Reply result,IntPtr cancel);
 [DllImport("dnsapi.dll",ExactSpelling=true)]
 static extern void DnsFree(IntPtr records,int kind);
 internal static byte[] ServerList(IPAddress ip){
  var socket=new IPEndPoint(ip,53).Serialize();
  var data=new byte[96];data[0]=data[4]=1;
  data[12]=socket[0];data[13]=socket[1];
  for(int i=0;i<socket.Size;i++)data[32+i]=socket[i];
  return data;
 }
 internal static bool Layout(){return Marshal.SizeOf(typeof(Request))==64&&Marshal.SizeOf(typeof(Reply))==32;}
 static int Query(IPAddress server,int index,ushort type,out string address){
  address=null;
  var request=new Request{Version=1,Name=new Uri(YouTubeDns.Url).Host,Type=type,
    Options=server==null?0x1008UL:0x19c8UL,IfIndex=server==null?0u:(uint)index};
  var reply=new Reply{Version=1};
  try{
   if(server!=null){
    var bytes=ServerList(server);
    request.Servers=Marshal.AllocHGlobal(bytes.Length);
    Marshal.Copy(bytes,0,request.Servers,bytes.Length);
   }
   var status=DnsQueryEx(ref request,ref reply,IntPtr.Zero);
   if(status!=0)return status;
   if(reply.Status!=0)return reply.Status;
   for(var p=reply.Records;p!=IntPtr.Zero;p=Marshal.ReadIntPtr(p)){
    if(Marshal.ReadInt16(p,16)!=type||(Marshal.ReadInt32(p,20)&3)!=1)continue;
    if(type==28)return 0;
    if(Marshal.ReadInt16(p,18)<4)continue;
    byte[] b=new byte[4];Marshal.Copy(IntPtr.Add(p,32),b,0,4);
    if(!DiagnosticDns.Public4(b))return -2;
    address=new IPAddress(b).ToString();return 0;
   }
   return -1;
  }finally{
   if(reply.Records!=IntPtr.Zero)DnsFree(reply.Records,1);
   if(request.Servers!=IntPtr.Zero)Marshal.FreeHGlobal(request.Servers);
  }
 }
 static bool Timed(int status){return status==1460||status==10060;}
 internal static string Result(int a,int aaaa){
  if(a==0&&(aaaa==0||aaaa==9501))return null;
  if((a==9003||a==9501)&&(aaaa==9003||aaaa==9501)&&(a==9003||aaaa==9003))return YouTubeDns.Missing;
  if(Timed(a)&&Timed(aaaa))return YouTubeDns.Timeout;
  if(a==9003||aaaa==9003)return "Противоречивый ответ DNS · NXDOMAIN";
  if(Timed(a)||Timed(aaaa))return "Частичный тайм-аут DNS";
  if(a==-2)return "DNS вернул непубличный IPv4";
  return "Нет подтверждённого ответа DNS IPv4";
 }
 static string Read(IPAddress server,int index,bool https){
  if(!Layout())return "Не поддерживается структура DNS API";
  var query=Task.Run(()=>{
   try{
    string address,unused;
    int a=Query(server,index,1,out address);
    int aaaa=Query(server,index,28,out unused);
    return Tuple.Create(Result(a,aaaa),address);
   }catch{return Tuple.Create("Ошибка DNS API",(string)null);}
  });
  // A scheduling deadline is not itself proof of a DNS timeout.
  if(!query.Wait(6000))return "Истекло время проверки DNS";
  var answer=query.Result;
  if(answer.Item1!=null||!https)return answer.Item1;
  if(String.IsNullOrEmpty(answer.Item2))return "Нет IPv4 для HTTPS";
  try{
   var tls=DiagnosticDns.MeasureSsl(answer.Item2,CancellationToken.None,4000);
   if(!tls.Wait(5000))return "Тайм-аут HTTPS";
   return tls.Result.StartsWith("HTTP 204 | ",StringComparison.Ordinal)?null:"HTTPS · "+tls.Result;
  }catch{return "Не удалось подтвердить HTTPS или сертификат";}
 }
 internal static string Probe(DnsSnapshot snapshot,string stage){
  if(stage=="public"){
   foreach(string resolver in DnsRepair.Google.Split(',')){
    string text=Read(IPAddress.Parse(resolver),snapshot.Index,true);
    if(text!=null)return "Google DNS "+resolver+" · "+text;
   }
   return null;
  }
  var system=Read(null,0,true);
  if(system!=null||stage=="baseline")return system;
  foreach(string item in snapshot.IPv6.Split(',').Distinct()){
   var router=IPAddress.Parse(item);
   if(WindowsDns.Placeholder(router))continue;
   if(!router.IsIPv6LinkLocal||router.ScopeId!=snapshot.Index)return "Изменилась зона DNS IPv6";
   var issue=Read(router,snapshot.Index,false);
   if(issue!=null)return "DNS роутера по IPv6 · "+issue;
  }
  return null;
 }
}
