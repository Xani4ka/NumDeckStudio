using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NumDeck {
 internal sealed partial class Studio {
  static readonly string[] ArtIcons={"keyboard","game","cast","brief","music","layers","grid","globe","mic","play","record","sound","clock","launch","clipboard","search","tune","plus","next","decrease","increase","list"};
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
   using(var stream=System.IO.File.OpenRead(path)) {
    if(stream.Length>16*1024*1024)throw new IOException(Loc.T("Файл должен быть меньше 16 МБ."));
    var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];int w=frame.PixelWidth,h=frame.PixelHeight;stream.Position=0;
    var image=new BitmapImage();image.BeginInit();image.StreamSource=stream;if(Math.Max(w,h)>192){if(w>=h)image.DecodePixelWidth=192;else image.DecodePixelHeight=192;}image.CacheOption=BitmapCacheOption.OnLoad;image.EndInit();image.Freeze();return image;
   }
  }
  sealed class ArtDraft {internal string Id;internal byte[] Bytes;internal BitmapSource Preview;}
  static ArtDraft PrepareArt(string path) {
   string ext=System.IO.Path.GetExtension(path).ToLowerInvariant();if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg"&&ext!=".bmp"&&ext!=".ico"&&ext!=".gif")throw new IOException(Loc.T("Выбери PNG, JPG, BMP, ICO или GIF."));
   var image=DecodeArt(path);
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
  void EditArt(string currentIcon,string currentImage,string fallback,Action<string,string,ArtDraft> save,Window owner=null,ArtDraft draft=null) {
   var modal=TupleDialog(Loc.T("Значок и изображение"),482,456,owner);var dialog=modal.Item1;var panel=modal.Item2;
   string icon=currentIcon,image=currentImage;
   var preview=new Border {Width=52,Height=52,CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,12,0),Background=B("#222222"),HorizontalAlignment=HorizontalAlignment.Left};
   var top=new DockPanel {Margin=new Thickness(0,0,0,10)};panel.Children.Add(top);DockPanel.SetDock(preview,Dock.Left);top.Children.Add(preview);
   var copy=new StackPanel {VerticalAlignment=VerticalAlignment.Center};copy.Children.Add(Text(Loc.T("Предпросмотр"),13,Ink,true));copy.Children.Add(Text(Loc.T("Коллекция или файл с компьютера"),11,Dim));top.Children.Add(copy);
   var choices=new UniformGrid {Columns=7,Margin=new Thickness(0,0,0,8)};panel.Children.Add(choices);
   var buttons=new Dictionary<string,Button>();Action refresh=()=>{
    preview.Child=DraftGlyph(icon,image,fallback,Ink,37,draft);
    foreach(var pair in buttons){pair.Value.Background=B(String.IsNullOrEmpty(image)&&pair.Key==icon?"#354354":"#303030");pair.Value.BorderBrush=B(String.IsNullOrEmpty(image)&&pair.Key==icon?"#7099C8":"#414141");}
   };
   foreach(string name in ArtIcons){string key=name;var item=Btn(Icon(name,Glyph,22),()=>{icon=key;image=null;refresh();});item.Width=42;item.Height=38;item.Padding=new Thickness(4);item.Margin=new Thickness(0,0,4,5);item.ToolTip=name;AutomationProperties.SetName(item,name);buttons[name]=item;choices.Children.Add(item);}
   var error=Wrap("",11,"#F2A6A0");panel.Children.Add(error);
   var commands=new WrapPanel {Margin=new Thickness(0,7,0,0)};panel.Children.Add(commands);
   var imported=new TextBox();var upload=Btn(Loc.T("Загрузить…"),()=>{
    imported.Text="";PickPath(imported,false,false,dialog,true);if(imported.Text.Length==0)return;
    try{draft=PrepareArt(imported.Text);image=draft.Id;icon=null;error.Text="";refresh();}catch(Exception ex){error.Text=ex.Message;}
   });
   var reset=Btn(Loc.T("По умолчанию"),()=>{icon=null;image=null;error.Text="";refresh();});var apply=Btn(Loc.T("Применить"),()=>{try{save(icon,image,draft!=null&&draft.Id==image?draft:null);dialog.Close();}catch(Exception ex){error.Text=ex.Message;}},true);
   foreach(var button in new[]{upload,reset,apply}){button.Height=30;button.Margin=new Thickness(0,0,6,0);commands.Children.Add(button);}
   refresh();dialog.ShowDialog();
  }
  void EditKeyArt() {
   if(running||mode!=WorkspaceMode.Keys)return;var slot=TileSlot;string id=selected;
   EditArt(slot==null?null:slot.Icon,slot==null?null:slot.Image,"layers",(icon,image,draft)=>{
    if(slot==null?icon==null&&image==null:slot.Icon==icon&&slot.Image==image)return;
    CommitArt(draft);RecordEdit(Loc.T("Оформление клавиши"));
    if(slot==null)Profile.Slots[id]=slot=new Slot();slot.Icon=icon;slot.Image=image;Changed();PaintKeys();DrawInspector();
   });
  }
 }
}
