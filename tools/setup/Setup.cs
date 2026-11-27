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
  bool hover,down;
  internal PrimaryButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;DoubleBuffered=true;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent.BackColor);using(var path=Rounded(new Rectangle(1,1,Width-2,Height-2),7))using(var brush=new SolidBrush(C(!Enabled?"#777D86":down?"#70AAEE":hover?"#A7CDFF":"#8CBEFD")))g.FillPath(brush,path);
   TextRenderer.DrawText(g,Text,Font,ClientRectangle,C("#152335"),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5));}
 }
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int bytes);
 static Label Caption(string text,Font font,Color color,int x,int y,int w,int h){return new Label{Text=text,Font=font,ForeColor=color,BackColor=Color.Transparent,Bounds=new Rectangle(x,y,w,h),TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};}
 static Form BuildForm(){
   var form=new Form{Text="NumDeck Studio",Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(472,292),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=C("#222326"),ForeColor=C("#EEEEEE"),Font=new Font("Segoe UI",10)};
   form.HandleCreated+=(s,e)=>{try{int dark=1;if(DwmSetWindowAttribute(form.Handle,20,ref dark,4)!=0)DwmSetWindowAttribute(form.Handle,19,ref dark,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};
   var badge=new PictureBox{Image=form.Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Bounds=new Rectangle(24,22,40,40)};
   var heading=Caption("NumDeck Studio",new Font("Segoe UI Semibold",19),form.ForeColor,76,13,366,37);
   var sub=Caption(Loc.T("Установка для текущего пользователя"),new Font("Segoe UI",9.5f),C("#ADB2BB"),78,49,365,22);
   var card=new Surface{Bounds=new Rectangle(24,86,424,92)};
   card.Controls.Add(Caption(Loc.T("Профили и назначения сохранятся"),new Font("Segoe UI Semibold",11),form.ForeColor,16,10,392,28));
   card.Controls.Add(Caption(Loc.T("После установки NumDeck Studio можно открыть из меню «Пуск»."),new Font("Segoe UI",9.5f),C("#B0B4BB"),16,38,392,43));
   var pair=new CheckBox{Checked=true,Text=Loc.T("Настроить NumPad, если он ещё не привязан"),Cursor=Cursors.Hand,Bounds=new Rectangle(25,186,423,36),TabIndex=0};
   var footer=new Panel{Bounds=new Rectangle(0,232,472,60),BackColor=C("#292A2E")};footer.Paint+=(s,e)=>{using(var pen=new Pen(C("#393C41")))e.Graphics.DrawLine(pen,0,0,footer.Width,0);};
   var install=new PrimaryButton{Text=Loc.T("Установить"),Font=new Font("Segoe UI Semibold",10),Bounds=new Rectangle(304,11,144,38)};footer.Controls.Add(install);form.AcceptButton=install;
   install.Click+=(s,e)=>{try{if(EditorRunning()){MessageBox.Show(form,Loc.T("NumDeck Studio открыт. Щёлкни правой кнопкой по его значку рядом с часами и выбери «Выход». Затем нажми «Установить»."),form.Text);return;}install.Enabled=false;string exe=InstallFiles(Path.Combine(AppData,@"Programs\NumDeck Studio"));Shortcut(exe);NumDeck.LogonStart.Retarget(NumDeck.LogonStart.RunKey,exe);Process.Start(new ProcessStartInfo(exe,pair.Checked?"--finish-setup":""){WorkingDirectory=Path.GetDirectoryName(exe)});form.Close();}catch(Exception ex){install.Enabled=true;MessageBox.Show(form,ex.Message,form.Text,MessageBoxButtons.OK,MessageBoxIcon.Error);}};
   form.Controls.AddRange(new Control[]{badge,heading,sub,card,pair,footer});return form;
 }
 [STAThread]static void Main(){Application.EnableVisualStyles();try{
  string pref=Path.Combine(AppData,@"NumDeckStudio\language.txt");if(File.Exists(pref))lang=File.ReadAllText(pref).Trim();
  using(var form=BuildForm())Application.Run(form);
 }catch(Exception ex){MessageBox.Show(ex.Message,"NumDeck Studio");Environment.ExitCode=1;}}
}
