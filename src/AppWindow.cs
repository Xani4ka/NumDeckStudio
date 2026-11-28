using System;
using System.Diagnostics;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
namespace NumDeck {
 internal static class AppWindow {
  internal const string Restore="restore-window";
  internal static bool TargetStep(string id){return id=="if-wait-window"||id==Restore||id==BlockLogic.If||id==BlockLogic.Unless;}
  internal static string Target(string value,bool byPath){if(!byPath)return BlockLogic.Name(value);try{string p=(value??"").Trim();return p.Length>3&&char.IsLetter(p[0])&&p[1]==':'&&(p[2]=='\\'||p[2]=='/')&&p.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?Path.GetFullPath(p):null;}catch(ArgumentException){return null;}catch(NotSupportedException){return null;}catch(IOException){return null;}}
  [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  internal static bool Match(string target,bool restore,bool windowOnly=false,bool strict=false){
   bool path=Path.IsPathRooted(target);var matches=Process.GetProcessesByName(path?Path.GetFileNameWithoutExtension(target):target);
   try{foreach(var p in matches){try{if(path&&!String.Equals(p.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))continue;
    if(!restore&&!windowOnly)return true;var h=p.MainWindowHandle;if(h==IntPtr.Zero)continue;if(!restore)return true;bool requestedRestore=IsIconic(h)&&ShowWindowAsync(h,9);if(SetForegroundWindow(h)||requestedRestore)return true;
   }catch(Win32Exception){if(strict)throw;}catch(InvalidOperationException){}}return false;}finally{foreach(var p in matches)p.Dispose();}
  }
 }
}
