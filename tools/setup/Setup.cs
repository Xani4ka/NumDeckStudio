using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;

internal static class NumDeckSetup {
 static readonly string[] Files={"NumDeckStudio.exe","Material-Icons-LICENSE.txt",@"bridge\Start-ExclusivePad.ps1",@"bridge\Inspect-PairedPad.ps1",@"bridge\reader-linux-amd64"};
 static readonly string AppData=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
 static string lang=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
 static string T(string ru,string uk,string en){return lang=="uk"?uk:lang=="ru"?ru:en;}
 static Stream Payload(int i){return Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload."+i);}
 static string Digest(Stream stream){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");}
 internal static string InstallFiles(string root){
  Directory.CreateDirectory(root);string version;using(var f=File.OpenRead(Assembly.GetExecutingAssembly().Location))version=Digest(f).Substring(0,16);
  string dest=Path.Combine(root,version);if(!Directory.Exists(dest)){
   string tmp=Path.Combine(root,"setup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(tmp);
   try{for(int i=0;i<Files.Length;i++){string path=Path.Combine(tmp,Files[i]);Directory.CreateDirectory(Path.GetDirectoryName(path));using(var from=Payload(i))using(var to=new FileStream(path,FileMode.CreateNew))from.CopyTo(to);}Directory.Move(tmp,dest);}
   finally{if(Directory.Exists(tmp))Directory.Delete(tmp,true);}
  }else{
   // Repair only packaged files. Leave other files and valid installed components untouched.
   foreach(string part in new[]{dest,Path.Combine(dest,"bridge")})if(Directory.Exists(part)&&(File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)throw new IOException(part);
   for(int i=0;i<Files.Length;i++){
    string path=Path.Combine(dest,Files[i]);bool exists=File.Exists(path);
    if(exists){if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException(path);using(var src=Payload(i))using(var dst=File.OpenRead(path))if(Digest(src)==Digest(dst))continue;}
    Directory.CreateDirectory(Path.GetDirectoryName(path));string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{using(var src=Payload(i))using(var dst=new FileStream(tmp,FileMode.CreateNew))src.CopyTo(dst);
     using(var src=Payload(i))using(var dst=File.OpenRead(tmp))if(Digest(src)!=Digest(dst))throw new IOException(tmp);
     if(exists)File.Replace(tmp,path,null);else File.Move(tmp,path);
    }finally{if(File.Exists(tmp))File.Delete(tmp);}
   }
  }
  for(int i=0;i<Files.Length;i++)using(var src=Payload(i))using(var dst=File.OpenRead(Path.Combine(dest,Files[i])))if(Digest(src)!=Digest(dst))throw new IOException(T("Повреждён файл установки: ","Пошкоджено файл встановлення: ","Damaged installation file: ")+Files[i]);
  return Path.Combine(dest,Files[0]);
 }
 static bool EditorRunning(){string lockfile=Path.Combine(AppData,@"NumDeckStudio\settings.json.lock");if(!File.Exists(lockfile))return false;try{using(File.Open(lockfile,FileMode.Open,FileAccess.ReadWrite,FileShare.None))return false;}catch(IOException){return true;}}
 static void Shortcut(string exe){dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));dynamic link=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"NumDeck Studio.lnk"));link.TargetPath=exe;link.WorkingDirectory=Path.GetDirectoryName(exe);link.IconLocation=exe+",0";link.Save();}
 [STAThread]static void Main(){Application.EnableVisualStyles();try{
  string pref=Path.Combine(AppData,@"NumDeckStudio\language.txt");if(File.Exists(pref))lang=File.ReadAllText(pref).Trim();
  using(var form=new Form{Text="NumDeck Studio",Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),ClientSize=new Size(490,218),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.FromArgb(35,39,45),ForeColor=Color.White,Font=new Font("Segoe UI",10)}){
   var title=new Label{Text=T("Установка NumDeck Studio","Встановлення NumDeck Studio","Install NumDeck Studio"),Font=new Font("Segoe UI",17),Bounds=new Rectangle(22,16,452,40)};
   var info=new Label{Text=T("Для текущего пользователя. Профили и назначения сохранятся. Ярлык появится в меню «Пуск».","Для поточного користувача. Профілі й призначення збережуться. Ярлик з’явиться в меню «Пуск».","Installs for the current user and adds a Start menu shortcut. Existing profiles and assignments are kept."),Bounds=new Rectangle(24,62,445,56)};
   var pair=new CheckBox{Checked=true,Text=T("Настроить NumPad, если он ещё не привязан","Налаштувати NumPad, якщо його ще не прив’язано","Set up the NumPad if it is not paired yet"),Bounds=new Rectangle(24,116,445,35)};
   var install=new Button{Text=T("Установить","Встановити","Install"),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(47,70,100),Bounds=new Rectangle(323,166,143,32)};form.AcceptButton=install;
   install.Click+=(s,e)=>{try{if(EditorRunning()){MessageBox.Show(form,T("Сначала выйди из NumDeck через значок в трее → Выход. Затем нажми «Установить».","Спочатку вийди з NumDeck через значок у треї → Вийти. Потім натисни «Встановити».","Exit NumDeck from its tray menu first, then click Install."),form.Text);return;}install.Enabled=false;string exe=InstallFiles(Path.Combine(AppData,@"Programs\NumDeck Studio"));Shortcut(exe);NumDeck.LogonStart.Retarget(NumDeck.LogonStart.RunKey,exe);Process.Start(new ProcessStartInfo(exe,pair.Checked?"--finish-setup":""){WorkingDirectory=Path.GetDirectoryName(exe)});form.Close();}catch(Exception ex){install.Enabled=true;MessageBox.Show(form,ex.Message,form.Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}};
   form.Controls.AddRange(new Control[]{title,info,pair,install});Application.Run(form);
  }
 }catch(Exception ex){MessageBox.Show(ex.Message,"NumDeck Studio");Environment.ExitCode=1;}}
}
