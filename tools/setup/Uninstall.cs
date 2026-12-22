using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

// Removal and cleanup touch only packaged files in version folders created by this installer.
// User settings live in another folder and are never deleted here.
internal static partial class NumDeckSetup {
 const string UninstallKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\NumDeckStudio",UninstallerName="NumDeckUninstall.exe";
 static bool Linked(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
 static IEnumerable<string> VersionFolders(string root){return Directory.Exists(root)&&!Linked(root)?Directory.GetDirectories(root).Where(d=>Regex.IsMatch(Path.GetFileName(d),"^[0-9A-F]{16}$")).ToArray():new string[0];}
 // A folder with anything unexpected inside is left untouched as a whole.
 internal static bool RemoveVersion(string dir){
  if(!Regex.IsMatch(Path.GetFileName(dir),"^[0-9A-F]{16}$")||Linked(dir))return false;
  string bridge=Path.Combine(dir,"bridge");var folders=Directory.GetDirectories(dir);
  if(folders.Any(d=>!String.Equals(d,bridge,StringComparison.OrdinalIgnoreCase)||Linked(d)||Directory.GetDirectories(d).Length>0))return false;
  var known=new HashSet<string>(Files.Select(f=>Path.Combine(dir,f)),StringComparer.OrdinalIgnoreCase);
  if(Directory.GetFiles(dir,"*",SearchOption.AllDirectories).Any(f=>!known.Contains(f)))return false;
  try{
   // The program goes first: if it is still running, nothing else is removed.
   foreach(string file in Files.Select(f=>Path.Combine(dir,f)))if(File.Exists(file))File.Delete(file);
   if(Directory.Exists(bridge))Directory.Delete(bridge);Directory.Delete(dir);return true;
  }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 internal static void RemoveOldVersions(string exe){
  string keep=Path.GetDirectoryName(exe);foreach(string dir in VersionFolders(Path.GetDirectoryName(keep)))if(!String.Equals(dir,keep,StringComparison.OrdinalIgnoreCase))RemoveVersion(dir);
 }
 internal static void RegisterUninstall(string key,string exe){
  string root=Path.GetDirectoryName(Path.GetDirectoryName(exe)),remover=Path.Combine(root,UninstallerName),self=Assembly.GetExecutingAssembly().Location;
  if(!String.Equals(Path.GetFullPath(self),Path.GetFullPath(remover),StringComparison.OrdinalIgnoreCase))File.Copy(self,remover,true);
  using(var k=Registry.CurrentUser.CreateSubKey(key)){
   k.SetValue("DisplayName","NumDeck Studio");k.SetValue("DisplayVersion",Assembly.GetExecutingAssembly().GetName().Version.ToString(3));k.SetValue("Publisher","Xani4ka");
   k.SetValue("DisplayIcon",exe+",0");k.SetValue("InstallLocation",root);k.SetValue("UninstallString","\""+remover+"\" --uninstall");
   k.SetValue("NoModify",1,RegistryValueKind.DWord);k.SetValue("NoRepair",1,RegistryValueKind.DWord);
   k.SetValue("EstimatedSize",(int)((Files.Sum(f=>new FileInfo(Path.Combine(Path.GetDirectoryName(exe),f)).Length)+new FileInfo(remover).Length)/1024),RegistryValueKind.DWord);
  }
 }
 // The program is already installed at this point, so a failed cleanup must not look like a failed install.
 static void FinishInstall(string exe){try{RegisterUninstall(UninstallKey,exe);RemoveOldVersions(exe);}catch(Exception ex){MessageBox.Show(T("NumDeck установлен, но удаление через Windows не настроено: ","NumDeck встановлено, але видалення через Windows не налаштовано: ","NumDeck is installed, but removal through Windows was not set up: ")+ex.Message,"NumDeck Studio");}}
 static bool Inside(string file,string root){return !String.IsNullOrEmpty(file)&&file.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);}
 internal static bool RemoveProgram(string root,string key,string runKey,string[] linkFolders){
  foreach(string folder in linkFolders){string target=ShortcutTarget(folder);if(PackagedTarget(target)&&Inside(target,root))File.Delete(Path.Combine(folder,LinkName));}
  using(var k=Registry.CurrentUser.OpenSubKey(runKey)){var run=k==null?null:k.GetValue("NumDeckStudio") as string;if(run!=null&&Inside(run.TrimStart('"'),root))NumDeck.LogonStart.Set(runKey,null,false);}
  bool all=true;foreach(string dir in VersionFolders(root))all&=RemoveVersion(dir);
  if(all)Registry.CurrentUser.DeleteSubKeyTree(key,false);return all;
 }
 static void Uninstall(){
  string self=Assembly.GetExecutingAssembly().Location,root=Path.GetDirectoryName(self);const string title="NumDeck Studio";
  if(!String.Equals(Path.GetFileName(self),UninstallerName,StringComparison.OrdinalIgnoreCase)||!VersionFolders(root).Any()&&!File.Exists(self))return;
  if(MessageBox.Show(T("Удалить NumDeck Studio с этого компьютера?\n\nТвои профили, сценарии и настройки останутся. После новой установки они появятся снова.","Видалити NumDeck Studio з цього комп'ютера?\n\nТвої профілі, сценарії та налаштування залишаться. Після нового встановлення вони з'являться знову.","Remove NumDeck Studio from this computer?\n\nYour profiles, scenarios and settings will stay. They will be back after you install it again."),title,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  while(EditorRunning())if(MessageBox.Show(T("NumDeck Studio открыт. Щёлкни правой кнопкой по его значку рядом с часами и выбери «Выход». Затем нажми «Повтор».","NumDeck Studio відкритий. Клацни правою кнопкою на його значку біля годинника й вибери «Вийти». Потім натисни «Повторити».","NumDeck Studio is open. Right-click its icon near the clock and choose Exit. Then click Retry."),title,MessageBoxButtons.RetryCancel,MessageBoxIcon.Information)!=DialogResult.Retry)return;
  bool all=RemoveProgram(root,UninstallKey,NumDeck.LogonStart.RunKey,new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)});
  MessageBox.Show(all?T("NumDeck Studio удалён. Настройки сохранены.","NumDeck Studio видалено. Налаштування збережено.","NumDeck Studio was removed. Your settings were kept."):T("Часть файлов осталась, потому что они заняты или добавлены не установщиком: ","Частина файлів залишилася, бо вони зайняті або додані не встановлювачем: ","Some files were left because they are in use or were not added by the installer: ")+root,title);
  if(!all)return;
  // A running program cannot delete itself. rmdir without /s removes the folder only when it is empty.
  Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c ping -n 3 127.0.0.1 >nul & del /q \""+self+"\" & rmdir \""+root+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory});
 }
}
