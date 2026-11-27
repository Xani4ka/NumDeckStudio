using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Windows.Media.Imaging;

namespace NumDeck {
 internal static class DeckBrand {
  static Stream Open(){return typeof(DeckBrand).Assembly.GetManifestResourceStream("NumDeck.Brand.ico");}
  internal static Icon IconAt(int size){using(var stream=Open())using(var icon=new Icon(stream,size,size))return (Icon)icon.Clone();}
  internal static BitmapFrame WindowImage(){using(var stream=Open()){var d=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);var f=d.Frames[d.Frames.Count-1];f.Freeze();return f;}}
 }
 internal sealed class DeckTrayMenu:ContextMenuStrip {
  internal string ProfileName="";internal bool Online;
  internal readonly ToolStripMenuItem Stop,Logon;
  static Color C(string hex){return ColorTranslator.FromHtml(hex);}
  internal static Color Surface=C("#252629"),Stroke=C("#42464C"),TextColor=C("#F1F3F6"),Quiet=C("#ADB2BB"),Accent=C("#8CBEFD"),Live=C("#A7CDFF");
  internal readonly Font Heading,Caption,RowFont;internal readonly Icon Badge;
  readonly float factor;internal int U(float v){return (int)Math.Round(v*factor);}
  internal DeckTrayMenu(Action open,Action setup,Action stop,Action logon,Action exit){
   using(var g=CreateGraphics())factor=Math.Max(1,g.DpiX/96f);
   RowFont=new Font("Segoe UI",9.5f);Heading=new Font("Segoe UI Semibold",11f);Caption=new Font("Segoe UI",9f);Badge=DeckBrand.IconAt(U(24));
   AutoSize=false;Font=RowFont;BackColor=Surface;ForeColor=TextColor;ShowImageMargin=false;ShowCheckMargin=false;
   LayoutStyle=ToolStripLayoutStyle.Flow;var flow=(FlowLayoutSettings)LayoutSettings;flow.FlowDirection=FlowDirection.TopDown;flow.WrapContents=false;
   Padding=new Padding(U(8));Renderer=new FramePainter(this);
   Items.Add(new Header(this));
   AddRow(Loc.T("Открыть редактор"),0,open);AddRow(Loc.T("Настроить NumPad…"),1,setup);Stop=AddRow(Loc.T("Остановить сценарий"),2,stop);
   Items.Add(new Divider(this));Logon=AddRow(Loc.T("Автозапуск при входе"),4,logon);AddRow(Loc.T("Выход"),3,exit);
   int height=Padding.Vertical;foreach(ToolStripItem item in Items){item.Margin=Padding.Empty;height+=item.Height;}
   // DropDownMenu supplies its own vertical padding after items are added.
   // Reserve the footer explicitly, independently of that system inset.
   Size=new Size(U(258),height+U(8)); UpdateClip();
  }
  void UpdateClip(){if(factor<=0||Width<U(22)||Height<U(22))return;using(var path=Round(ClientRectangle,U(11)))Region=new Region(path);}
  protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(factor>0)foreach(ToolStripItem item in Items)item.Width=Math.Max(1,ClientSize.Width-Padding.Horizontal);UpdateClip();}
  ToolStripMenuItem AddRow(string name,int kind,Action action){var row=new Row(this,name,kind);row.Click+=(s,e)=>action();Items.Add(row);return row;}
  internal void UpdateStatus(string profile,bool online,string device,bool running){ProfileName=profile;Online=online;Stop.Enabled=running;Items[0].AccessibleName="NumDeck Studio. "+Loc.T("Профиль: ")+profile+". "+device;Items[0].ToolTipText=Loc.T("Профиль: ")+profile+"\n"+device;Invalidate(true);}
  protected override void Dispose(bool disposing){base.Dispose(disposing);if(disposing){Heading.Dispose();Caption.Dispose();RowFont.Dispose();Badge.Dispose();}}
  internal static GraphicsPath Round(Rectangle r,int radius){var p=new GraphicsPath();int d=radius*2;p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
  sealed class FramePainter:ToolStripRenderer {
   readonly DeckTrayMenu menu;internal FramePainter(DeckTrayMenu m){menu=m;}
   protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Surface);}
   protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;using(var path=Round(new Rectangle(0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1),menu.U(11)))using(var p=new Pen(Stroke))e.Graphics.DrawPath(p,path);}
  }
  static void Label(Graphics g,string text,Font font,Rectangle r,Color color){TextRenderer.DrawText(g,text,font,r,color,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);}
  sealed class Header:ToolStripItem {
   readonly DeckTrayMenu m;internal Header(DeckTrayMenu menu){m=menu;AutoSize=false;Size=new Size(m.U(242),m.U(52));AccessibleRole=AccessibleRole.StaticText;}
   public override bool CanSelect {get{return false;}}
   protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;var u=new Func<float,int>(m.U);g.SmoothingMode=SmoothingMode.AntiAlias;
    g.DrawIcon(m.Badge,new Rectangle(u(8),u(14),u(24),u(24)));
    int x=u(42),right=Width-u(12),dot=u(6);
    Label(g,"NumDeck Studio",m.Heading,new Rectangle(x,u(6),right-x,u(22)),TextColor);
    using(var brush=new SolidBrush(m.Online?Live:Quiet))g.FillEllipse(brush,x,u(36)-dot/2,dot,dot);
    x+=dot+u(5);Label(g,m.ProfileName,m.Caption,new Rectangle(x,u(27),right-x,u(18)),m.Online?Live:Quiet);
   }
  }
  sealed class Divider:ToolStripItem {
   readonly DeckTrayMenu m;internal Divider(DeckTrayMenu menu){m=menu;AutoSize=false;Size=new Size(m.U(242),m.U(9));AccessibleRole=AccessibleRole.Separator;}
   public override bool CanSelect {get{return false;}}
   protected override void OnPaint(PaintEventArgs e){using(var p=new Pen(Stroke))e.Graphics.DrawLine(p,m.U(12)-Bounds.Left,Height/2,m.ClientSize.Width-m.U(12)-Bounds.Left,Height/2);}
  }
  sealed class Row:ToolStripMenuItem {
   readonly DeckTrayMenu m;readonly int kind;internal Row(DeckTrayMenu menu,string text,int k):base(text){m=menu;kind=k;AutoSize=false;Size=new Size(m.U(242),m.U(30));AccessibleName=text;}
   protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;int left=m.U(8)-Bounds.Left,right=m.ClientSize.Width-m.U(8)-Bounds.Left;g.SmoothingMode=SmoothingMode.AntiAlias;bool hot=Selected&&Enabled;
    if(hot){using(var path=Round(new Rectangle(left,1,right-left,Height-2),m.U(6)))using(var b=new SolidBrush(C(kind==3?"#412D36":"#323D4A")))g.FillPath(b,path);}
    Color ink=!Enabled?C("#858A92"):kind==3&&hot?C("#FFB8C2"):TextColor;
    using(var chip=Round(new Rectangle(left+m.U(8),(Height-m.U(24))/2,m.U(24),m.U(24)),m.U(6)))using(var brush=new SolidBrush(C("#343539")))g.FillPath(brush,chip);
    var saved=g.Save();g.TranslateTransform(left+m.U(11),Height/2-m.U(9));g.ScaleTransform(m.factor,m.factor);
    using(var p=new Pen(!Enabled?ink:kind==0?Accent:kind==3&&hot?ink:Quiet,1.7f)){p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
     if(kind==0){g.DrawRectangle(p,1,2,16,12);g.DrawLine(p,5,17,13,17);g.DrawLine(p,9,14,9,17);}
     else if(kind==1){g.DrawRectangle(p,3,1,12,16);for(int y=5;y<=13;y+=4){g.DrawLine(p,6,y,7,y);g.DrawLine(p,10,y,11,y);}}
     else if(kind==2){using(var path=Round(new Rectangle(4,4,10,10),2))g.DrawPath(p,path);}
     else if(kind==4){g.DrawArc(p,2,2,14,14,-60,300);g.DrawLine(p,9,0,9,8);}
     else {g.DrawLines(p,new[]{new Point(8,2),new Point(2,2),new Point(2,16),new Point(8,16)});g.DrawLine(p,7,9,17,9);g.DrawLines(p,new[]{new Point(13,5),new Point(17,9),new Point(13,13)});}
    }g.Restore(saved);Label(g,Text,m.RowFont,new Rectangle(left+m.U(42),0,right-left-m.U(kind==4?86:50),Height),ink);
    if(kind==4){int h=m.U(16),w=m.U(30),x=right-m.U(8)-w,y=(Height-h)/2;
     using(var track=Round(new Rectangle(x,y,w,h),h/2))using(var brush=new SolidBrush(Checked?Accent:C("#55565A")))g.FillPath(brush,track);
     int d=h-2*m.U(2);using(var brush=new SolidBrush(Checked?Surface:TextColor))g.FillEllipse(brush,Checked?x+w-d-m.U(2):x+m.U(2),y+m.U(2),d,d);}

   }
  }
 }
}
