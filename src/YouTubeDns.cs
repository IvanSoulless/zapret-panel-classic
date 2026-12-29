using System;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

// Initial check uses only the system resolver. No explicit server, cache override or DNS configuration.
internal static class YouTubeDns {
 internal const string Url="https://www.youtube.com/generate_204";
 internal const string Missing="DNS не нашёл адрес YouTube";
 internal const string Temporary="Временная ошибка DNS";
 internal const string Timeout="Тайм-аут DNS";
 internal const string Offline="Сеть недоступна";
 internal static bool Diagnostic(string s){return s==Missing||s==Temporary||s==Timeout||s==Offline;}
 [DllImport("dnsapi.dll",EntryPoint="DnsQuery_W",ExactSpelling=true,CharSet=CharSet.Unicode)]
 static extern int Query(string name,ushort type,uint flags,IntPtr servers,out IntPtr records,IntPtr reserved);
 [DllImport("dnsapi.dll",EntryPoint="DnsFree",ExactSpelling=true)]
 static extern void Free(IntPtr records,int kind);
 static int Read(ushort type,uint flags){
  IntPtr records=IntPtr.Zero;
  try{
   int code=Query(new Uri(Url).DnsSafeHost,type,flags,IntPtr.Zero,out records,IntPtr.Zero);
   // A successful reply must contain the requested record (not just a CNAME).
   if(code!=0)return code;
   for(IntPtr p=records;p!=IntPtr.Zero;p=Marshal.ReadIntPtr(p))
    if(Marshal.ReadInt16(p,2*IntPtr.Size)==type)return 0;
   return -1; // inconclusive: only explicit negative status codes suppress a pass
  }finally{if(records!=IntPtr.Zero)Free(records,1);}
 }
 static bool Negative(int code){return code==9003||code==9501;} // NXDOMAIN / DNS_INFO_NO_RECORDS
 internal static string Classify(bool online,int a,int aaaa){
  if(!online)return Offline;
  if(a==0||aaaa==0)return null;
  if(Negative(a)&&Negative(aaaa))return Missing;
  if(a==1460||aaaa==1460||a==10060||aaaa==10060)return Timeout;
  return Temporary;
 }
 static string Resolve(CancellationToken token,System.Diagnostics.Stopwatch clock,uint flags){
  try{
   if(!NetworkInterface.GetIsNetworkAvailable())return Offline;
   int a=Read(1,flags);
   if(a==0)return null;
   if(token.IsCancellationRequested||clock.ElapsedMilliseconds>=3000)return Timeout;
   int aaaa=Read(28,flags);
   // Automatic Windows repair requires NXDOMAIN, not just empty A/AAAA records.
   if(flags!=0&&Negative(a)&&Negative(aaaa)&&a!=9003&&aaaa!=9003)return Temporary;
   return Classify(NetworkInterface.GetIsNetworkAvailable(),a,aaaa);
  }catch(Exception){return Temporary;}
 }
 internal static async Task<string> Wait(Task<string> query,CancellationToken token,int budget){
  token.ThrowIfCancellationRequested();
  using(var stop=CancellationTokenSource.CreateLinkedTokenSource(token)){
   var delay=Task.Delay(budget,stop.Token);
   var winner=await Task.WhenAny(query,delay).ConfigureAwait(false);
   token.ThrowIfCancellationRequested();
   if(winner!=query)return Timeout;
   stop.Cancel();
   return await query.ConfigureAwait(false);
  }
 }
 // The native call may finish after the deadline. No result is retained or sent to the UI.
 internal static Task<string> Check(CancellationToken token,uint flags=0){
  token.ThrowIfCancellationRequested();
  var clock=System.Diagnostics.Stopwatch.StartNew();
  return Wait(Task.Run(()=>Resolve(token,clock,flags),token),token,3000);
 }
}

// Only the YouTube diagnostic uses this fallback. Never configure an adapter.
internal static class DiagnosticDns {
 internal const string Blocked="Отключено политикой или средой";
 internal const string None="Адрес не получен";
 internal const string Found="Адрес получен";
 [DllImport("netapi32.dll",CharSet=CharSet.Unicode)]
 static extern int NetGetJoinInformation(string server,out IntPtr name,out int type);
 [DllImport("netapi32.dll")]
 static extern int NetApiBufferFree(IntPtr p);
 internal static bool Allowed(){return PolicyReason()==null;}
 internal static string PolicyReason(){
  IntPtr name=IntPtr.Zero;
  try{
   int type;
   int result=NetGetJoinInformation(null,out name,out type);
   if(result!=0||type==0)return "Windows не подтвердила тип присоединения к сети · код "+result;
   if(type!=2&&type!=1)return "Компьютер подключён к домену.";
   foreach(string path in new[]{@"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient",@"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig",@"SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo",@"SOFTWARE\Microsoft\Provisioning\OMADM\Accounts"})
    using(var k=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path))
     if(k!=null&&(k.ValueCount>0||k.SubKeyCount>0))return path.Contains("DNSClient")?"Обнаружены политики DNS Windows.":path.Contains("DnsPolicyConfig")?"Обнаружены правила разрешения имён NRPT.":path.Contains("JoinInfo")?"Обнаружено присоединение Microsoft Entra.":"Обнаружена конфигурация управления MDM.";
   return null;
  }catch(Exception e){return "Не удалось проверить управление устройством · "+e.GetType().Name;}
  finally{if(name!=IntPtr.Zero)NetApiBufferFree(name);}
 }
 public sealed class Record {public string name{get;set;} public int type{get;set;} public string data{get;set;}}
 public sealed class Response {public int? Status{get;set;} public bool TC{get;set;} public Record[] Question{get;set;} public Record[] Answer{get;set;}}
 static readonly Uri Target=new Uri(YouTubeDns.Url);
 internal static bool Public4(byte[] b){return !(b.Length!=4||b[0]==0||b[0]==10||b[0]==127||b[0]>=224||
       b[0]==100&&b[1]>=64&&b[1]<=127||b[0]==169&&b[1]==254||
       b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&(b[1]==168||b[1]==0||b[1]==88)||
       b[0]==198&&(b[1]==18||b[1]==19||b[1]==51)||b[0]==203&&b[1]==0&&b[2]==113);}
 internal static string Parse(string json){
  var r=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=10}.Deserialize<Response>(json);
  if(r==null||r.Status!=0||r.TC||r.Question==null||r.Question.Length!=1||r.Question[0].type!=1||r.Answer==null)return None;
  var host=Target.Host;
  if(!String.Equals((r.Question[0].name??"").TrimEnd('.'),host,StringComparison.OrdinalIgnoreCase))return None;
  for(int i=0;i<8;i++){
   string next=null;
   foreach(var a in r.Answer){
    if(!String.Equals((a.name??"").TrimEnd('.'),host,StringComparison.OrdinalIgnoreCase))continue;
    if(a.type==5)next=(a.data??"").TrimEnd('.');
    System.Net.IPAddress ip;
    if(a.type!=1||!System.Net.IPAddress.TryParse(a.data,out ip)||ip.ToString()!=a.data)continue;
    var b=ip.GetAddressBytes();
    if(!Public4(b))continue;
    return ip.ToString();
   }
   if(String.IsNullOrEmpty(next))break;
   host=next;
  }
  return None;
 }
 internal static async Task<string> Lookup(CancellationToken t){
  using(var limit=CancellationTokenSource.CreateLinkedTokenSource(t)){
   var ct=limit.Token;
   var query=Task.Run(()=>{
    try{
     if(!Allowed())return Blocked;
     ct.ThrowIfCancellationRequested();
     var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://dns.google/resolve?type=A&name="+Target.Host);
     req.Timeout=req.ReadWriteTimeout=3000;req.AllowAutoRedirect=false;req.KeepAlive=false;
     req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
     using(ct.Register(req.Abort))
     using(var res=(System.Net.HttpWebResponse)req.GetResponse()){
      if((int)res.StatusCode!=200||res.ContentLength>16384)return None;
      using(var reader=new System.IO.StreamReader(res.GetResponseStream())){
       var buf=new char[16385];int n=reader.ReadBlock(buf,0,buf.Length);
       return n>=buf.Length?None:Parse(new string(buf,0,n));
      }
     }
    }catch{return None;}
   },ct);
   try{return await YouTubeDns.Wait(query,t,3500).ConfigureAwait(false);}
   finally{limit.Cancel();}
  }
 }
 // Fixed target; a DoH result cannot inject command arguments or target a private address.
 internal static bool ValidMeasureAddress(string address){
  System.Net.IPAddress ip;
  return address!=null&&System.Net.IPAddress.TryParse(address,out ip)&&ip.ToString()==address&&
   ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&Public4(ip.GetAddressBytes());
 }
 internal static string CurlResult(string output,int exitCode,int timeout,bool elapsedLimit){
  if(elapsedLimit||exitCode==28)return "Тайм-аут";
  if(exitCode!=0||String.IsNullOrEmpty(output)||output.Length>64)return "Сбой HTTPS";
  var m=System.Text.RegularExpressions.Regex.Match(output.Trim(),@"\A([1-5][0-9]{2})\|([0-9]+(?:\.[0-9]{1,9})?)\z");
  decimal seconds;
  if(!m.Success||!Decimal.TryParse(m.Groups[2].Value,System.Globalization.NumberStyles.AllowDecimalPoint,
   System.Globalization.CultureInfo.InvariantCulture,out seconds)||seconds<0||seconds>(decimal)timeout/1000m)return "Сбой HTTPS";
  var status=m.Groups[1].Value;
  return "HTTP "+status+(status=="204"?" | "+Decimal.Round(seconds*1000m,0,MidpointRounding.AwayFromZero).ToString(System.Globalization.CultureInfo.InvariantCulture):"");
 }
 internal static string CurlArguments(string address,int timeout){
  if(!ValidMeasureAddress(address)||timeout<=0||timeout>30000)throw new ArgumentException("Недопустимый адрес или время проверки.");
  string seconds=((decimal)timeout/1000m).ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);
  // -q must be first: ignore ~/.curlrc. No redirect, no proxy, no certificate bypass.
  return "-q --silent --http1.1 --noproxy \"*\" --proto \"=https\" --max-time "+seconds+
   " --connect-timeout "+seconds+" --resolve "+Target.Host+":443:"+address+
   " --output NUL --write-out \"%{http_code}|%{time_total}\" "+Target.AbsoluteUri;
 }
 static void StopOwnCurl(System.Diagnostics.Process p){
  try{if(!p.HasExited){p.Kill();p.WaitForExit(250);}}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
 }
 static string CurlMeasure(string exe,string address,CancellationToken t,int timeout){
  t.ThrowIfCancellationRequested();
  var clock=System.Diagnostics.Stopwatch.StartNew();
  using(var p=new System.Diagnostics.Process()){
   bool started=false;
   try{
    p.StartInfo=new System.Diagnostics.ProcessStartInfo(exe,CurlArguments(address,timeout)){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
     WorkingDirectory=System.IO.Path.GetDirectoryName(exe)};
    foreach(string key in new[]{"CURL_CA_BUNDLE","SSL_CERT_FILE","SSL_CERT_DIR","SSLKEYLOGFILE"})p.StartInfo.EnvironmentVariables.Remove(key);
    p.ErrorDataReceived+=(sender,args)=>{};
    t.ThrowIfCancellationRequested();
    started=p.Start();
    if(!started)return "Сбой HTTPS";
    var output=p.StandardOutput.ReadToEndAsync();
    p.BeginErrorReadLine();
    for(;;){
     t.ThrowIfCancellationRequested();
     int remaining=timeout-(int)Math.Min(clock.ElapsedMilliseconds,Int32.MaxValue);
     if(remaining<=0)return "Тайм-аут";
     if(p.WaitForExit(Math.Min(40,remaining)))break;
    }
    t.ThrowIfCancellationRequested();
    // No unbounded pipe wait: only curl's own short status line is expected.
    int left=timeout-(int)Math.Min(clock.ElapsedMilliseconds,Int32.MaxValue);
    if(left<=0)return "Тайм-аут";
    using(var limit=CancellationTokenSource.CreateLinkedTokenSource(t)){
     limit.CancelAfter(left);
     try{output.Wait(limit.Token);}catch(OperationCanceledException){t.ThrowIfCancellationRequested();return "Тайм-аут";}
    }
    t.ThrowIfCancellationRequested();
    return CurlResult(output.Result,p.ExitCode,timeout,clock.ElapsedMilliseconds>=timeout);
   }catch(OperationCanceledException){throw;}
   catch(Exception){t.ThrowIfCancellationRequested();return clock.ElapsedMilliseconds>=timeout?"Тайм-аут":"Сбой HTTPS";}
   finally{if(started)StopOwnCurl(p);}
  }
 }
 // Same route as the Windows command proven to work: native curl, direct HTTP/1.1.
 // Keep SslStream only where the OS lacks curl.exe; failures are never retried via another proxy/client.
 internal static Task<string> Measure(string address,CancellationToken t,int timeout){
  t.ThrowIfCancellationRequested();
  if(!ValidMeasureAddress(address)||timeout<=0||timeout>30000)return Task.FromResult("Сбой HTTPS");
  string system=Environment.SystemDirectory;
  if(!String.IsNullOrEmpty(system)&&System.IO.Path.IsPathRooted(system)){
   string exe=System.IO.Path.Combine(system,"curl.exe");
   if(System.IO.File.Exists(exe))return Task.Run(()=>CurlMeasure(exe,address,t,timeout),t);
  }
  return MeasureSsl(address,t,timeout);
 }
 internal static async Task<string> MeasureSsl(string address,CancellationToken t,int timeout){
  using(var client=new System.Net.Sockets.TcpClient(System.Net.Sockets.AddressFamily.InterNetwork))
  using(var limit=CancellationTokenSource.CreateLinkedTokenSource(t))
  using(limit.Token.Register(client.Close)){
   limit.CancelAfter(timeout);
   try{
    var clock=System.Diagnostics.Stopwatch.StartNew();
    await client.ConnectAsync(System.Net.IPAddress.Parse(address),443).ConfigureAwait(false);
    using(var tls=new System.Net.Security.SslStream(client.GetStream(),false)){
     await tls.AuthenticateAsClientAsync(Target.Host,null,System.Security.Authentication.SslProtocols.None,true).ConfigureAwait(false);
     var request=System.Text.Encoding.ASCII.GetBytes("GET "+Target.PathAndQuery+" HTTP/1.1\r\nHost: "+Target.Host+"\r\nUser-Agent: ZapretPanel/0.1\r\nConnection: close\r\n\r\n");
     await tls.WriteAsync(request,0,request.Length,limit.Token).ConfigureAwait(false);
     var data=new byte[16384];int used=0;
     while(used<data.Length){
      int n=await tls.ReadAsync(data,used,data.Length-used,limit.Token).ConfigureAwait(false);
      if(n==0)break;
      used+=n;
      var headers=System.Text.Encoding.ASCII.GetString(data,0,used);
      if(!headers.Contains("\r\n\r\n"))continue;
      limit.Token.ThrowIfCancellationRequested();
      return Status(headers,clock.ElapsedMilliseconds);
     }
    }
   }catch(Exception){t.ThrowIfCancellationRequested();}
   return limit.IsCancellationRequested?"Тайм-аут":"Сбой HTTPS";
  }
 }
 internal static string Status(string headers,long elapsed){
  var m=System.Text.RegularExpressions.Regex.Match(headers,@"^HTTP/1\.[01] ([1-5][0-9]{2}) [^\r\n]*\r\n");
  if(!m.Success||!headers.Contains("\r\n\r\n"))return "Сбой HTTPS";
  var code=m.Groups[1].Value;
  return "HTTP "+code+(code=="204"?" | "+elapsed:"");
 }
}

