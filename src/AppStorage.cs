using System;
using System.IO;
using Microsoft.Win32;

internal static class AppStorage {
 internal const string Name="ZapretPanel-Classic-DnsPreview7";
 internal const string InstanceScope="classic-dnspreview7";
 internal static string TestRoot;
 internal static string Root {
  get{
   if(TestRoot!=null)return TestRoot;
   var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
   if(String.IsNullOrEmpty(local))throw new IOException("Нет локальной папки данных.");
   var root=Path.Combine(local,Name);
   if(Directory.Exists(root)&&(File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)
    throw new IOException("Папка данных FlowLink перенаправлена.");
   return root;
  }
 }
}

internal static class WinAutoStart {
 const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
 internal static bool Enabled(){
  try{using(var key=Registry.CurrentUser.OpenSubKey(Key))return key!=null&&key.GetValue(AppStorage.Name) is string;}
  catch(UnauthorizedAccessException){return false;}
  catch(System.Security.SecurityException){return false;}
 }
 internal static void Set(string executable,bool value){
  using(var key=Registry.CurrentUser.CreateSubKey(Key)){
   if(value)key.SetValue(AppStorage.Name,"\""+executable+"\" --no-admin");
   else key.DeleteValue(AppStorage.Name,false);
  }
 }
}
