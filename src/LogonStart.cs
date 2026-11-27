using System;
using Microsoft.Win32;

namespace NumDeck {
 internal static class LogonStart {
  internal const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
  const string Name="NumDeckStudio";
  internal static bool Registered(string key){using(var k=Registry.CurrentUser.OpenSubKey(key))return k!=null&&k.GetValue(Name)!=null;}
  internal static void Set(string key,string exe,bool enable){
   using(var k=Registry.CurrentUser.CreateSubKey(key)){
    if(enable)k.SetValue(Name,"\""+exe+"\" --tray",RegistryValueKind.String);
    else k.DeleteValue(Name,false);
   }
  }
  internal static void Retarget(string key,string exe){if(Registered(key))Set(key,exe,true);}
 }
}
