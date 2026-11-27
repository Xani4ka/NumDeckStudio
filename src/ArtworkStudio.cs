using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace NumDeck {
 internal sealed partial class Studio {
  static readonly string[] ArtIcons={"keyboard","game","cast","brief","music","layers","grid","globe","mic","play","record","sound","clock","launch","clipboard","search","tune","plus","next","decrease","increase","list","previous","stop","folder","camera","headphones","mail","star","bolt","lock","terminal","home","monitor","save","bookmark","bell","chat","pause","moon","download","upload","print","file","calendar","trash","edit","check","heart","video","film","image","wifi","battery","cloud","flag","pin","compass","bulb","coffee","book","brush","phone","mouse","plane","train","umbrella","leaf","hourglass","magnet","shield","chart"};
  static readonly Dictionary<string,string> ArtLabels=new Dictionary<string,string>{{"download","Скачать"},{"upload","Выгрузить"},{"print","Принтер"},{"file","Документ"},{"calendar","Календарь"},{"trash","Корзина"},{"edit","Карандаш"},{"check","Галочка"},{"heart","Сердце"},{"video","Видеокамера"},{"film","Киноплёнка"},{"image","Фотография"},{"wifi","Wi-Fi"},{"battery","Батарея"},{"cloud","Облако"},{"flag","Флаг"},{"pin","Метка на карте"},{"compass","Компас"},{"bulb","Лампочка"},{"coffee","Кофе"},{"book","Книга"},{"brush","Кисть"},{"phone","Телефон"},{"mouse","Мышь"},{"plane","Самолёт"},{"train","Поезд"},{"umbrella","Зонт"},{"leaf","Лист"},{"hourglass","Песочные часы"},{"magnet","Магнит"},{"shield","Щит"},{"chart","Диаграмма"}};
  readonly Dictionary<string,BitmapSource> artCache=new Dictionary<string,BitmapSource>(StringComparer.Ordinal);
  string ArtDirectory {get{return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settings??System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NumDeckStudio","settings.json")),"icons");}}
  static bool SafeArtId(string id) {if(id==null||id.Length!=64)return false;foreach(char ch in id)if(!Uri.IsHexDigit(ch))return false;return true;}
  BitmapSource GetArt(string id) {
   BitmapSource result;if(!SafeArtId(id))return null;
   if(artCache.TryGetValue(id,out result))return result;
   try {result=DecodeArt(System.IO.Path.Combine(ArtDirectory,id+".png"));if(artCache.Count>=128)artCache.Clear();artCache[id]=result;return result;}
   catch(IOException){return null;}catch(NotSupportedException){return null;}catch(FormatException){return null;}catch(UnauthorizedAccessException){return null;}
  }
  static BitmapSource DecodeArt(string path) {
   using(var stream=System.IO.File.OpenRead(path))return DecodeArt(stream);
  }
  static BitmapSource DecodeArt(Stream stream) {
    if(stream.Length>16*1024*1024)throw new IOException(Loc.T("Файл должен быть меньше 16 МБ."));
    var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];int w=frame.PixelWidth,h=frame.PixelHeight;stream.Position=0;
    var image=new BitmapImage();image.BeginInit();image.StreamSource=stream;if(Math.Max(w,h)>1024){if(w>=h)image.DecodePixelWidth=1024;else image.DecodePixelHeight=1024;}image.CacheOption=BitmapCacheOption.OnLoad;image.EndInit();image.Freeze();return image;
  }
  sealed class ArtDraft {internal string Id;internal byte[] Bytes;internal BitmapSource Preview;}
  static ArtDraft PrepareArt(string path) {
   string ext=System.IO.Path.GetExtension(path).ToLowerInvariant();if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg"&&ext!=".bmp"&&ext!=".ico"&&ext!=".gif")throw new IOException(Loc.T("Выбери PNG, JPG, BMP, ICO или GIF."));
   return EncodeArt(DecodeArt(path));
  }
  static ArtDraft EncodeArt(BitmapSource image) {
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
   byte[] bytes;using(var mem=new MemoryStream()){encoder.Save(mem);bytes=mem.ToArray();}
   string id;using(var sha=SHA256.Create())id=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
   return new ArtDraft{Id=id,Bytes=bytes,Preview=image};
  }
  void CommitArt(ArtDraft draft){
   if(draft==null)return;
   Directory.CreateDirectory(ArtDirectory);string target=Path.Combine(ArtDirectory,draft.Id+".png");if(File.Exists(target))return;
   string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.WriteAllBytes(temp,draft.Bytes);File.Move(temp,target);}finally{if(File.Exists(temp))File.Delete(temp);}
  }
  FrameworkElement ArtGlyph(string icon,string image,string fallback,string color,double size) {
   var source=GetArt(image);
   if(source!=null)return new Image {Source=source,Width=size,Height=size,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   return Icon(String.IsNullOrEmpty(icon)||Array.IndexOf(ArtIcons,icon)<0?fallback:icon,color,size);
  }
  FrameworkElement DraftGlyph(string icon,string image,string fallback,string color,double size,ArtDraft draft){
   return draft!=null&&draft.Id==image?(FrameworkElement)new Image{Source=draft.Preview,Width=size,Height=size,Stretch=Stretch.Uniform}:ArtGlyph(icon,image,fallback,color,size);
  }
  static double ArtScale(double value){return value>0?Limit(value,.5,2):1;}
  static Int32Rect SquareCrop(BitmapSource source,double zoom,double x,double y){
   int w=source.PixelWidth,h=source.PixelHeight,n=Math.Max(1,(int)Math.Round(Math.Min(w,h)/Limit(zoom,1,4)));
   return new Int32Rect((int)Math.Round((w-n)*Limit(x,0,1)),(int)Math.Round((h-n)*Limit(y,0,1)),n,n);
  }
  static ArtDraft ClipboardArt(){return ReadArtData(Clipboard.GetDataObject());}
  static ArtDraft ReadArtData(IDataObject data){
   if(data==null)return null;
   var png=data.GetData("PNG",false) as Stream;
   if(png!=null&&png.CanSeek){if(png.Length>16*1024*1024)throw new IOException(Loc.T("Файл должен быть меньше 16 МБ."));png.Position=0;return EncodeArt(DecodeArt(png));}
   var bitmap=data.GetData(DataFormats.Bitmap) as BitmapSource;
   if(bitmap!=null){double ratio=1024.0/Math.Max(bitmap.PixelWidth,bitmap.PixelHeight);
    return EncodeArt(ratio<1?(BitmapSource)new TransformedBitmap(bitmap,new ScaleTransform(ratio,ratio)):bitmap);}
   var files=data.GetData(DataFormats.FileDrop) as string[];return files!=null&&files.Length==1?PrepareArt(files[0]):null;
  }
  void EditArt(string currentIcon,string currentImage,string fallback,Action<string,string,ArtDraft> save,Window owner=null,ArtDraft draft=null,double initialScale=1,Action<double> setScale=null) {
   BuildArtDialog(currentIcon,currentImage,fallback,save,owner,draft,initialScale,setScale,ClipboardArt).ShowDialog();
  }
  struct ArtFrame {
   internal bool Crop;internal double Zoom,X,Y,Scale;
   internal ArtFrame(double scale){Scale=scale;Zoom=1;X=Y=.5;Crop=false;}
   internal BitmapSource View(BitmapSource source){return source!=null&&Crop?new CroppedBitmap(source,SquareCrop(source,Zoom,X,Y)):source;}
  }
  Tuple<Window,StackPanel> ArtWindow(string title,int width,Window owner){
   var parts=TupleDialog(title,width,400,owner);parts.Item2.Children.Clear();parts.Item2.Margin=new Thickness(20,16,20,16);
   parts.Item1.SizeToContent=SizeToContent.Height;parts.Item1.MaxHeight=SystemParameters.WorkArea.Height;return parts;
  }
  Button ArtButton(object label,Action click,bool primaryAction=false){var b=Btn(label,click,primaryAction);b.Height=32;b.Padding=new Thickness(12,0,12,0);if(primaryAction){b.Background=B("#354354");b.BorderBrush=B("#628FC3");}return b;}
  void ArtFooter(StackPanel panel,Button left,Button right){var row=new DockPanel{LastChildFill=false};DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);row.Children.Add(left);panel.Children.Add(new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=B(Line),Margin=new Thickness(0,14,0,0),Padding=new Thickness(0,12,0,0),Child=row});}
  FrameworkElement ArtSample(string icon,BitmapSource image,double pixels){return image==null?Icon(icon,Glyph,pixels):(FrameworkElement)new Image{Source=image,Width=pixels,Height=pixels,Stretch=Stretch.Uniform};}
  Window BuildArtEditor(Window owner,string icon,BitmapSource source,ArtFrame frame,bool resizable,Action<ArtFrame> accept){
   var parts=ArtWindow(Loc.T("Редактор значка"),484,owner);var dialog=parts.Item1;var panel=parts.Item2;
   var layout=new Grid();layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(176)});layout.ColumnDefinitions.Add(new ColumnDefinition());panel.Children.Add(layout);
   var preview=Card(null,"#212121",Line,0);preview.Height=176;preview.ClipToBounds=true;preview.VerticalAlignment=VerticalAlignment.Top;layout.Children.Add(preview);
   var controls=new StackPanel{Margin=new Thickness(20,0,0,0)};Grid.SetColumn(controls,1);layout.Children.Add(controls);
   var crop=new CheckBox{Content=Loc.T("Обрезать по квадрату"),Foreground=B(Ink),IsChecked=frame.Crop,Margin=new Thickness(0,2,0,8)};AutomationProperties.SetAutomationId(crop,"SquareCrop");
   Action refresh=null;var updates=new System.Collections.Generic.List<Action>();
   Action<string,string,Func<double>,Action<double>,double,double,double> stepper=(label,id,get,set,min,max,step)=>{
    controls.Children.Add(Text(label,12,Dim));var row=new Grid{Margin=new Thickness(0,4,0,12)};foreach(var w in new[]{32,-1,32})row.ColumnDefinitions.Add(new ColumnDefinition{Width=w<0?new GridLength(1,GridUnitType.Star):new GridLength(w)});controls.Children.Add(row);
    var value=Text("",14,Ink,true);value.HorizontalAlignment=HorizontalAlignment.Center;Grid.SetColumn(value,1);row.Children.Add(value);
    var minus=ArtButton("−",()=>{set(Math.Max(min,Math.Round(get()-step,2)));refresh();});var plus=ArtButton("+",()=>{set(Math.Min(max,Math.Round(get()+step,2)));refresh();});minus.Padding=plus.Padding=new Thickness(0);Grid.SetColumn(plus,2);row.Children.Add(minus);row.Children.Add(plus);
    AutomationProperties.SetName(minus,label+" −");AutomationProperties.SetName(plus,label+" +");AutomationProperties.SetAutomationId(plus,id+"Plus");updates.Add(()=>{bool enabled=id!="CropZoom"||frame.Crop;minus.IsEnabled=enabled&&get()>min;plus.IsEnabled=enabled&&get()<max;value.Text=Math.Round(get()*100)+"%";});
   };
   if(resizable)stepper(Loc.T("Размер значка"),"ArtSize",()=>frame.Scale,v=>frame.Scale=v,.5,2,.1);
   if(source!=null){controls.Children.Add(crop);stepper(Loc.T("Масштаб кадра"),"CropZoom",()=>frame.Zoom,v=>frame.Zoom=v,1,4,.25);}
   var hint=Wrap(Loc.T("Перетащи изображение, чтобы выбрать участок."),11,Dim);if(source!=null)controls.Children.Add(hint);
   refresh=()=>{foreach(var update in updates)update();preview.Child=ArtSample(icon,frame.View(source),84*frame.Scale);preview.Cursor=frame.Crop?Cursors.SizeAll:Cursors.Arrow;hint.Visibility=frame.Crop?Visibility.Visible:Visibility.Collapsed;};
   crop.Checked+=(s,e)=>{frame.Crop=true;refresh();};crop.Unchecked+=(s,e)=>{frame.Crop=false;refresh();};Point last=new Point();
   preview.MouseLeftButtonDown+=(s,e)=>{if(frame.Crop){last=e.GetPosition(preview);preview.CaptureMouse();}};preview.MouseLeftButtonUp+=(s,e)=>preview.ReleaseMouseCapture();preview.MouseMove+=(s,e)=>{if(!preview.IsMouseCaptured||source==null)return;var pt=e.GetPosition(preview);int n=SquareCrop(source,frame.Zoom,frame.X,frame.Y).Width;double factor=n/(84*frame.Scale);if(source.PixelWidth>n)frame.X=Limit(frame.X-(pt.X-last.X)*factor/(source.PixelWidth-n),0,1);if(source.PixelHeight>n)frame.Y=Limit(frame.Y-(pt.Y-last.Y)*factor/(source.PixelHeight-n),0,1);last=pt;refresh();};
   var done=ArtButton(Loc.T("Готово"),()=>{accept(frame);dialog.Close();},true);AutomationProperties.SetAutomationId(done,"AcceptFrame");ArtFooter(panel,ArtButton(Loc.T("Отмена"),dialog.Close),done);refresh();return dialog;
  }
  Window BuildArtDialog(string currentIcon,string currentImage,string fallback,Action<string,string,ArtDraft> save,Window owner,ArtDraft draft,double initialScale,Action<double> setScale,Func<ArtDraft> clipboard,Action<Window> inspect=null){
   var parts=ArtWindow(Loc.T("Значок и изображение"),464,owner);var dialog=parts.Item1;var panel=parts.Item2;
   string icon=currentIcon,image=currentImage;BitmapSource source=draft!=null?draft.Preview:GetArt(image);var frame=new ArtFrame(ArtScale(initialScale));Action refresh=null;
   var top=new Grid();foreach(var w in new[]{56,-1,0})top.ColumnDefinitions.Add(new ColumnDefinition{Width=w<0?new GridLength(1,GridUnitType.Star):w==0?GridLength.Auto:new GridLength(w)});panel.Children.Add(Card(top,"#303030",Line,12));
   var preview=Card(null,"#212121",Line,0);preview.Height=56;top.Children.Add(preview);
   var words=new StackPanel{Margin=new Thickness(12,0,8,0),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(words,1);top.Children.Add(words);words.Children.Add(Text(Loc.T("Предпросмотр"),15,Ink,true));var details=Text("",12,Dim);details.Margin=new Thickness(0,4,0,0);words.Children.Add(details);
   var edit=ArtButton(IconLabel("tune",Glyph,Loc.T("Редактор")),()=>{var child=BuildArtEditor(dialog,icon??fallback,source,frame,setScale!=null,v=>{frame=v;refresh();});if(inspect!=null)inspect(child);else child.ShowDialog();});Grid.SetColumn(edit,2);top.Children.Add(edit);AutomationProperties.SetAutomationId(edit,"EditArtFrame");
   var section=new DockPanel{Margin=new Thickness(0,16,0,6)};var count=Text(ArtIcons.Length.ToString(),11,Dim,true);var badge=new Border{Child=count,Padding=new Thickness(7,1,7,1),CornerRadius=new CornerRadius(8),Background=B("#333333")};DockPanel.SetDock(badge,Dock.Right);section.Children.Add(badge);section.Children.Add(Text(Loc.T("Коллекция значков"),13,Ink,true));panel.Children.Add(section);
   var grid=new UniformGrid{Columns=8,Rows=(ArtIcons.Length+7)/8,Margin=new Thickness(0,0,4,0)};AutomationProperties.SetAutomationId(grid,"ArtCollection");var gallery=new ScrollViewer{Height=4*48,Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Visible,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};gallery.Resources.Add(typeof(ScrollBar),window.FindResource("ArtScrollBar"));gallery.Style=(Style)window.FindResource("GraphScroll");panel.Children.Add(gallery);var buttons=new Dictionary<string,Button>();
   foreach(string key in ArtIcons){var face=new Grid();face.Children.Add(Icon(key,Glyph,20));var mark=new Border{Width=12,Height=3,CornerRadius=new CornerRadius(2),Background=B(Accent),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,3),Visibility=Visibility.Hidden};face.Children.Add(mark);var b=Btn(face,()=>{icon=key;image=null;source=null;draft=null;frame=new ArtFrame(frame.Scale);refresh();});b.Tag=mark;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Stretch;b.Margin=new Thickness(3);b.Height=42;b.Padding=new Thickness(0);string labelKey;string tip=ArtLabels.TryGetValue(key,out labelKey)?Loc.T(labelKey):key;b.ToolTip=tip;AutomationProperties.SetName(b,tip);buttons[key]=b;grid.Children.Add(b);}
   var error=Wrap("",11,"#F2A6A0");Action<string> report=msg=>{error.Text=msg;error.Visibility=String.IsNullOrEmpty(msg)?Visibility.Collapsed:Visibility.Visible;};
   refresh=()=>{preview.Child=ArtSample(icon??fallback,frame.View(source),28*frame.Scale);details.Text=source==null?Loc.T("Значок"):Loc.T("Изображение");if(setScale!=null)details.Text+=" · "+Math.Round(frame.Scale*100)+"%";edit.IsEnabled=setScale!=null||source!=null;foreach(var p in buttons){bool chosen=source==null&&p.Key==(icon??fallback);((Border)p.Value.Tag).Visibility=chosen?Visibility.Visible:Visibility.Hidden;p.Value.BorderThickness=new Thickness(chosen?2:1);p.Value.BorderBrush=B(chosen?Accent:Line);p.Value.Background=B(chosen?"#354354":Control);}report("");};
   Action<ArtDraft> load=art=>{if(art==null){report(Loc.T("В буфере нет изображения."));return;}draft=art;image=art.Id;icon=null;source=art.Preview;frame=new ArtFrame(frame.Scale);refresh();};Action paste=()=>{try{load(clipboard());}catch(Exception ex){report(ex.Message);}};dialog.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.V&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;paste();}};
   var upload=ArtButton(IconLabel("launch",Glyph,Loc.T("Загрузить…")),()=>{var field=new TextBox();PickPath(field,false,false,dialog,true,false,load);if(field.Text.Length>0)try{load(PrepareArt(field.Text));}catch(Exception ex){report(ex.Message);}});
   var pasteButton=ArtButton(IconLabel("clipboard",Glyph,Loc.T("Вставить")+" · Ctrl+V"),paste);AutomationProperties.SetAutomationId(pasteButton,"PasteArt");var imports=new UniformGrid{Columns=2,Margin=new Thickness(0,10,0,0)};upload.Margin=new Thickness(0,0,3,0);pasteButton.Margin=new Thickness(3,0,0,0);imports.Children.Add(upload);imports.Children.Add(pasteButton);panel.Children.Add(imports);panel.Children.Add(error);
   var reset=ArtButton(Loc.T("По умолчанию"),()=>{icon=image=null;source=null;draft=null;frame=new ArtFrame(1);refresh();});var apply=ArtButton(Loc.T("Применить"),()=>{try{var result=source!=null&&frame.Crop?EncodeArt(frame.View(source)):draft;if(setScale!=null)setScale(frame.Scale);save(icon,result==null?image:result.Id,result);dialog.Close();}catch(Exception ex){report(ex.Message);}},true);AutomationProperties.SetAutomationId(apply,"ApplyArt");ArtFooter(panel,reset,apply);dialog.ContentRendered+=(s,e)=>{Button selectedButton;if(source==null&&buttons.TryGetValue(icon??fallback,out selectedButton))selectedButton.BringIntoView();};refresh();return dialog;
  }
  void EditKeyArt() { EditKeyArt(null); }
  void EditKeyArt(ArtDraft pasted) {
   if(running||mode!=WorkspaceMode.Keys)return;var slot=TileSlot;string id=selected;
   double scale=ArtScale(slot==null?0:slot.IconScale);
   EditArt(slot==null?null:slot.Icon,pasted!=null?pasted.Id:slot==null?null:slot.Image,slot!=null&&slot.Steps.Count==1&&Catalog.Find(slot.Steps[0].Id)!=null?Catalog.Find(slot.Steps[0].Id).Icon:"layers",(icon,image,draft)=>{
    if(slot==null?icon==null&&image==null:slot.Icon==icon&&slot.Image==image&&ArtScale(slot.IconScale)==scale)return;
    CommitArt(draft);RecordEdit(Loc.T("Оформление клавиши"));
    if(slot==null)Profile.Slots[id]=slot=new Slot();slot.Icon=icon;slot.Image=image;slot.IconScale=scale;Changed();PaintKeys();DrawInspector();
   },null,pasted,scale,v=>scale=v);
  }
 }
}
