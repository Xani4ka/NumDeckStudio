using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;

internal static partial class NumDeckSetup {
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
 const string LinkName="NumDeck Studio.lnk";
 static string ShortcutTarget(string folder){
  string file=Path.Combine(folder,LinkName);if(!File.Exists(file))return null;
  dynamic shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));link=shell.CreateShortcut(file);return (string)link.TargetPath;}finally{Release(link);Release(shell);}
 }
 static void Release(object value){if(value!=null&&Marshal.IsComObject(value))Marshal.FinalReleaseComObject(value);}
 static void Shortcut(string exe,string folder){Directory.CreateDirectory(folder);dynamic shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));link=shell.CreateShortcut(Path.Combine(folder,LinkName));link.TargetPath=exe;link.Arguments="";link.WorkingDirectory=Path.GetDirectoryName(exe);link.IconLocation=exe+",0";link.Save();}finally{Release(link);Release(shell);}}
 static string InstallRoot(string input){string p=(input??"").Trim();if(p.Length<3||!Char.IsLetter(p[0])||p[1]!=':'||(p[2]!='\\'&&p[2]!='/')||p.Substring(2).Contains(":"))throw new IOException(Loc.T("Укажи полный путь к локальной папке установки."));return Path.GetFullPath(p);}
 static bool PackagedTarget(string exe){if(String.IsNullOrEmpty(exe)||!String.Equals(Path.GetFileName(exe),Files[0],StringComparison.OrdinalIgnoreCase))return false;string dir=Path.GetDirectoryName(exe);return !String.IsNullOrEmpty(dir)&&System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dir),"^[0-9A-Fa-f]{16}$");}
 static string DefaultRoot(string programs){try{var old=ShortcutTarget(programs);if(PackagedTarget(old))return InstallRoot(Path.GetDirectoryName(Path.GetDirectoryName(old)));}catch(Exception){}return Path.Combine(AppData,@"Programs\NumDeck Studio");}
 static void WriteLinks(string exe,string programs,string desktop,bool createDesktop){
  if(createDesktop&&File.Exists(Path.Combine(desktop,LinkName))&&!PackagedTarget(ShortcutTarget(desktop)))throw new IOException(Loc.T("На рабочем столе уже есть другой ярлык NumDeck Studio. Сними галочку или переименуй его."));
  Shortcut(exe,programs);if(createDesktop)Shortcut(exe,desktop);
 }
 static class Loc {
  static readonly Dictionary<string,Dictionary<string,string>> labels=Load();
  static Dictionary<string,Dictionary<string,string>> Load(){using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("Setup.Locales"))using(var reader=new StreamReader(input))return new JavaScriptSerializer().Deserialize<Dictionary<string,Dictionary<string,string>>>(reader.ReadToEnd());}
  internal static string T(string key){return lang=="ru"?key:labels[key][lang=="uk"?"uk":"en"];}
 }
 static Color C(string hex){return ColorTranslator.FromHtml(hex);}
 static GraphicsPath Rounded(Rectangle r,int radius){var path=new GraphicsPath();int d=2*radius;path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;}
 sealed class Surface:Panel {
  internal Surface(){DoubleBuffered=true;}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var outline=Rounded(new Rectangle(0,0,Width-1,Height-1),8))using(var fill=new SolidBrush(C("#2B2D31")))using(var stroke=new Pen(C("#41454B"))){e.Graphics.FillPath(fill,outline);e.Graphics.DrawPath(stroke,outline);}}
 }
 sealed class PrimaryButton:Button {
  internal bool Secondary;
  bool hover,down;
  internal PrimaryButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;DoubleBuffered=true;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent.BackColor);using(var path=Rounded(new Rectangle(1,1,Width-3,Height-3),9))using(var brush=new SolidBrush(C(!Enabled?"#55585D":Secondary?(down?"#383D44":hover?"#414750":"#303338"):(down?"#70AAEE":hover?"#A7CDFF":"#8CBEFD"))))using(var pen=new Pen(C(Secondary?"#50555C":"#90BFF8"))){g.FillPath(brush,path);g.DrawPath(pen,path);}
   TextRenderer.DrawText(g,Text,Font,ClientRectangle,C(Secondary?"#EEEEEE":"#152335"),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5));}
 }
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int bytes);
 static Label Caption(string text,Font font,Color color,int x,int y,int w,int h){return new Label{Text=text,Font=font,ForeColor=color,BackColor=Color.Transparent,Bounds=new Rectangle(x,y,w,h),TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};}
 static Form BuildForm(){
   var form=new Form{Text="NumDeck Studio",Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(520,360),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=C("#222326"),ForeColor=C("#EEEEEE"),Font=new Font("Segoe UI",10)};
   form.HandleCreated+=(s,e)=>{try{int dark=1;if(DwmSetWindowAttribute(form.Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(form.Handle,19,ref dark,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};
   var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty};root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,88));root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,64));form.Controls.Add(root);
   var head=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=Padding.Empty,Padding=new Padding(24,16,24,8)};head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,56));head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));head.RowStyles.Add(new RowStyle(SizeType.Percent,60));head.RowStyles.Add(new RowStyle(SizeType.Percent,40));root.Controls.Add(head,0,0);
   var badge=new PictureBox{Image=form.Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Size=new Size(40,40),Anchor=AnchorStyles.Left,Margin=Padding.Empty};head.Controls.Add(badge,0,0);head.SetRowSpan(badge,2);
   var heading=Caption("NumDeck Studio",new Font("Segoe UI Semibold",19),form.ForeColor,0,0,0,0);heading.Dock=DockStyle.Fill;head.Controls.Add(heading,1,0);
   var sub=Caption(Loc.T("Установка для текущего пользователя"),form.Font,C("#ADB2BB"),0,0,0,0);sub.Dock=DockStyle.Fill;head.Controls.Add(sub,1,1);
   var pages=new Panel{Dock=DockStyle.Fill,Margin=new Padding(24,4,24,14)};root.Controls.Add(pages,0,1);
   var intro=new Surface{Dock=DockStyle.Fill,Padding=new Padding(16)};var info=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,BackColor=C("#2B2D31")};intro.Controls.Add(info);info.RowStyles.Add(new RowStyle(SizeType.Absolute,36));info.RowStyles.Add(new RowStyle(SizeType.Percent,100));info.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   var welcome=Caption(Loc.T("Профили и назначения сохранятся"),new Font("Segoe UI Semibold",13),form.ForeColor,0,0,0,0);welcome.Dock=DockStyle.Fill;info.Controls.Add(welcome,0,0);
   var guide=Caption(Loc.T("На следующем шаге выбери папку для программы и укажи, нужен ли ярлык на рабочем столе."),form.Font,C("#C2C5CA"),0,0,0,0);guide.Dock=DockStyle.Fill;guide.TextAlign=ContentAlignment.TopLeft;info.Controls.Add(guide,0,1);
   var options=new TableLayoutPanel{Name="Options",Dock=DockStyle.Fill,ColumnCount=2,RowCount=6,Visible=false,Padding=new Padding(0,4,0,0)};options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,108));foreach(int h in new[]{28,40,8,28,28})options.RowStyles.Add(new RowStyle(SizeType.Absolute,h));options.RowStyles.Add(new RowStyle(SizeType.Percent,100));pages.Controls.Add(intro);pages.Controls.Add(options);
   string programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs),desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
   var pathLabel=Caption(Loc.T("Папка установки"),form.Font,form.ForeColor,0,0,0,0);pathLabel.Dock=DockStyle.Fill;pathLabel.Margin=Padding.Empty;options.Controls.Add(pathLabel,0,0);
   var path=new TextBox{Name="InstallPath",Text=DefaultRoot(programs),Dock=DockStyle.Fill,BackColor=C("#303134"),ForeColor=form.ForeColor,BorderStyle=BorderStyle.FixedSingle,AccessibleName=pathLabel.Text,Margin=new Padding(0,7,8,0),TabIndex=0};options.Controls.Add(path,0,1);
   var browse=new PrimaryButton{Secondary=true,Text=Loc.T("Обзор"),Dock=DockStyle.Fill,Margin=new Padding(0,2,0,2),TabIndex=1};options.Controls.Add(browse,1,1);
   browse.Click+=(s,e)=>{using(var picker=new FolderBrowserDialog{Description=pathLabel.Text,ShowNewFolderButton=true}){if(Directory.Exists(path.Text))picker.SelectedPath=path.Text;if(picker.ShowDialog(form)==DialogResult.OK)path.Text=picker.SelectedPath;}};
   var desk=new CheckBox{Text=Loc.T("Создать ярлык на рабочем столе"),Checked=false,Cursor=Cursors.Hand,TabIndex=2};
   try{desk.Checked=PackagedTarget(ShortcutTarget(desktop));}catch(Exception){}
   var pair=new CheckBox{Checked=true,Text=Loc.T("Настроить NumPad, если он ещё не привязан"),Cursor=Cursors.Hand,TabIndex=3};
   desk.Name="DesktopShortcut";desk.Dock=pair.Dock=DockStyle.Fill;desk.Margin=pair.Margin=Padding.Empty;options.Controls.Add(desk,0,3);options.Controls.Add(pair,0,4);options.SetColumnSpan(desk,2);options.SetColumnSpan(pair,2);
   var footer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty,Padding=new Padding(24,12,24,12),BackColor=C("#292A2E")};footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,146));root.Controls.Add(footer,0,2);
   var stage=Caption(Loc.T("Шаг 1 из 2"),form.Font,C("#ADB2BB"),0,0,0,0);stage.Dock=DockStyle.Fill;stage.Margin=Padding.Empty;footer.Controls.Add(stage,0,0);
   var back=new PrimaryButton{Name="Back",Secondary=true,Text=Loc.T("Назад"),Visible=false,Dock=DockStyle.Fill,Margin=new Padding(0,0,8,0)};footer.Controls.Add(back,1,0);
   var install=new PrimaryButton{Name="Continue",Text=Loc.T("Далее"),Font=new Font("Segoe UI Semibold",10),Dock=DockStyle.Fill,Margin=Padding.Empty};footer.Controls.Add(install,2,0);form.AcceptButton=install;
   bool second=false;Action<bool> show=next=>{second=next;intro.Visible=!next;options.Visible=next;back.Visible=next;stage.Text=Loc.T(next?"Шаг 2 из 2":"Шаг 1 из 2");install.Text=Loc.T(next?"Установить":"Далее");if(next){browse.Focus();}else install.Focus();};back.Click+=(s,e)=>show(false);
   install.Click+=(s,e)=>{if(!second){show(true);return;}try{if(EditorRunning()){MessageBox.Show(form,Loc.T("NumDeck Studio открыт. Щёлкни правой кнопкой по его значку рядом с часами и выбери «Выход». Затем нажми «Установить»."),form.Text);return;}install.Enabled=false;string exe=InstallFiles(InstallRoot(path.Text));WriteLinks(exe,programs,desktop,desk.Checked);NumDeck.LogonStart.Retarget(NumDeck.LogonStart.RunKey,exe);FinishInstall(exe);Process.Start(new ProcessStartInfo(exe,pair.Checked?"--finish-setup":""){WorkingDirectory=Path.GetDirectoryName(exe)});form.Close();}catch(Exception ex){install.Enabled=true;MessageBox.Show(form,ex.Message,form.Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}};
   form.ActiveControl=install;return form;
 }
 [STAThread]static void Main(string[] args){Application.EnableVisualStyles();try{
  string pref=Path.Combine(AppData,@"NumDeckStudio\language.txt");if(File.Exists(pref))lang=File.ReadAllText(pref).Trim();
  if(args.Length==1&&args[0]=="--uninstall"){Uninstall();return;}
  using(var form=BuildForm())Application.Run(form);
 }catch(Exception ex){MessageBox.Show(ex.Message,"NumDeck Studio");Environment.ExitCode=1;}}
}
