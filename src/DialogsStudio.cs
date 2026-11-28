using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace NumDeck {
 internal sealed partial class Studio {
  sealed class Choice {
   internal readonly string Label,IconName,Image;
   internal readonly bool Active;
   internal readonly Action Select;
   internal Choice(string label,string icon,bool active,Action select,string image=null) {Label=label;IconName=icon;Image=image;Active=active;Select=select;}
  }
  Popup choicesPopup;
  void ClosePopup() {if(choicesPopup!=null){choicesPopup.IsOpen=false;choicesPopup=null;}}
  FrameworkElement ChoiceSurface(IEnumerable<Choice> choices,double width,Action<Button> register=null,bool compactLabels=false) {
   var content=new StackPanel {Margin=new Thickness(4)};
   foreach(var c in choices) {
    var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(compactLabels?4:24)});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(22)});
    if(c.Image!=null)row.Children.Add(ArtGlyph(c.IconName,c.Image,"layers",c.Active?"#A4CCFA":Glyph,15));
    else if(!String.IsNullOrEmpty(c.IconName))row.Children.Add(Icon(c.IconName,c.Active?"#A4CCFA":Glyph,15));
    var label=Text(c.Label,12,Ink,c.Active);Grid.SetColumn(label,1);row.Children.Add(label);
    if(c.Active){var check=Text("✓",13,"#90BEF4",true);check.HorizontalAlignment=HorizontalAlignment.Center;Grid.SetColumn(check,2);row.Children.Add(check);}
    var button=Btn(row,()=>{ClosePopup();c.Select();});button.Background=B(c.Active?"#364354":"#303030");button.BorderBrush=B("Transparent");button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Height=29;button.Padding=new Thickness(3,0,3,0);
    AutomationProperties.SetName(button,c.Label+(c.Active?Loc.T(", выбрано"):""));content.Children.Add(button);if(register!=null)register(button);
   }
   var scroller=new ScrollViewer {MaxHeight=325,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=content};
   return new Border {Width=width,BorderBrush=B("#565656"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Background=B("#303030"),Child=scroller};
  }
  void ShowChoices(Button anchor,IEnumerable<Choice> choices,double width,bool compactLabels=false) {
   if(choicesPopup!=null&&choicesPopup.IsOpen&&choicesPopup.PlacementTarget==anchor){ClosePopup();return;}
   ClosePopup();var buttons=new List<Button>();
   var popup=new Popup {Placement=PlacementMode.Bottom,PlacementTarget=anchor,StaysOpen=false,AllowsTransparency=true,VerticalOffset=3};
   popup.Child=ChoiceSurface(choices,width,b=>buttons.Add(b),compactLabels);
   popup.Child.PreviewKeyDown+=(s,e)=>{
    if(e.Key==Key.Escape){ClosePopup();anchor.Focus();e.Handled=true;return;}
    if(e.Key!=Key.Down&&e.Key!=Key.Up)return;
    if(buttons.Count==0)return;
    int at=buttons.FindIndex(b=>b.IsKeyboardFocusWithin);int next=at<0?0:(at+(e.Key==Key.Down?1:buttons.Count-1))%buttons.Count;
    buttons[next].Focus();buttons[next].BringIntoView();e.Handled=true;
   };
   popup.Opened+=(s,e)=>{if(buttons.Count>0)buttons[0].Focus();};
   popup.Closed+=(s,e)=>{if(Object.ReferenceEquals(choicesPopup,popup))choicesPopup=null;};
   choicesPopup=popup;popup.IsOpen=true;
  }
  List<Choice> ProfileChoices() {
   var list=new List<Choice>();for(int i=0;i<state.Profiles.Count;i++){int index=i;var p=state.Profiles[i];list.Add(new Choice(p.Name,Array.IndexOf(ArtIcons,p.Icon)>=0?p.Icon:"layers",index==state.Active,()=>SwitchProfile(index),p.Image));}
   list.Add(new Choice(Loc.T("Управление профилями…"),"grid",false,()=>SetMode(WorkspaceMode.Profiles)));
   list.Add(new Choice(Loc.T("Новый профиль…"),"plus",false,()=>EditProfile(true)));return list;
  }
  void Notify(string title,string details,Window owner=null) {Ask(title,details,null,owner);}
  bool Ask(string title,string details,string agree,Window owner=null,string commands=null) {
   var parts=TupleDialog(title,450,Math.Min(570,190+Math.Max(28,details.Length/2)),owner);
   var dialog=parts.Item1;var body=parts.Item2;
   var message=Wrap(details,12,"#D0D0D0");message.Margin=new Thickness(0,0,0,16);body.Children.Add(message);
   if(commands!=null){var review=new TextBox{Text=commands.TrimStart('\n'),IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MaxHeight=195,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    body.Children.Add(new Expander{Header=Loc.T("Код и команды"),Foreground=B(Ink),Content=review,IsExpanded=true,Margin=new Thickness(0,0,0,10)});
   }
   var controls=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
   var dismiss=Btn(agree==null?Loc.T("Закрыть"):Loc.T("Отмена"),()=>dialog.DialogResult=false);dismiss.Height=30;dismiss.IsDefault=true;controls.Children.Add(dismiss);
   if(agree!=null){var yes=Btn(agree,()=>dialog.DialogResult=true,true);yes.Height=30;yes.Margin=new Thickness(8,0,0,0);controls.Children.Add(yes);}
   body.Children.Add(controls);return dialog.ShowDialog()==true;
  }
  sealed class PickerItem {
   internal readonly string Full,Name;
   internal readonly bool Folder;
   internal PickerItem(string path) {Full=path;Name=System.IO.Path.GetFileName(path);Folder=Directory.Exists(path);}
  }
  enum PickKind { File, Folder, Program, Exe, Picture }
  static bool Pickable(string path,PickKind kind){
   if(kind==PickKind.Folder)return Directory.Exists(path);
   if(!File.Exists(path))return false;
   string ext=Path.GetExtension(path).ToLowerInvariant();
   if(kind==PickKind.Program)return ext==".exe"||Catalog.IsShortcut(path);
   if(kind==PickKind.Exe)return ext==".exe";
   return kind!=PickKind.Picture||new[]{".png",".jpg",".jpeg",".bmp",".ico",".gif"}.Contains(ext);
  }
  sealed class PickerOwner:System.Windows.Forms.IWin32Window {
   public IntPtr Handle {get;private set;}internal PickerOwner(Window w){Handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;}
  }
  static string NativePick(Window owner,PickKind kind,string dir,string title){
   var parent=new PickerOwner(owner);
   if(kind==PickKind.Folder){using(var dlg=new System.Windows.Forms.FolderBrowserDialog{Description=title,SelectedPath=dir})return dlg.ShowDialog(parent)==System.Windows.Forms.DialogResult.OK?dlg.SelectedPath:null;}
   string filter=kind==PickKind.Program?Loc.T("Программы и ярлыки")+" (*.exe, *.lnk, *.url)|*.exe;*.lnk;*.url":kind==PickKind.Exe?"EXE (*.exe)|*.exe":kind==PickKind.Picture?Loc.T("Изображения")+"|*.png;*.jpg;*.jpeg;*.bmp;*.ico;*.gif":Loc.T("Все файлы")+" (*.*)|*.*";
   using(var dlg=new System.Windows.Forms.OpenFileDialog{Title=title,Filter=filter,InitialDirectory=dir,CheckFileExists=true,RestoreDirectory=true,DereferenceLinks=kind==PickKind.Picture||kind==PickKind.Exe,Multiselect=false,AutoUpgradeEnabled=true})return dlg.ShowDialog(parent)==System.Windows.Forms.DialogResult.OK?dlg.FileName:null;
  }
  void PickPath(TextBox output,bool folder,bool executable=false,Window owner=null,bool pictures=false,bool shortcutsAllowed=false,Action<ArtDraft> pasteArt=null) {
   if(running)return;var kind=folder?PickKind.Folder:shortcutsAllowed?PickKind.Program:executable?PickKind.Exe:pictures?PickKind.Picture:PickKind.File;
   var parts=TupleDialog(folder?Loc.T("Выбрать папку"):executable?Loc.T("Выбрать программу"):pictures?Loc.T("Выбрать изображение"):Loc.T("Выбрать файл"),640,558,owner);var dialog=parts.Item1;var body=parts.Item2;
   string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),active=home,chosen=null;int request=0;bool gone=false;dialog.Closed+=(s,e)=>gone=true;
   var pathBox=new TextBox {Height=30,MaxLength=4096};AutomationProperties.SetName(pathBox,Loc.T("Путь"));
   var header=new DockPanel {Margin=new Thickness(0,0,0,8)};body.Children.Add(header);
   var listing=new StackPanel();var area=new ScrollViewer {Height=283,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=listing};
   var feedback=Wrap("",11,Dim);feedback.Margin=new Thickness(0,7,0,9);
   if(pasteArt!=null)dialog.PreviewKeyDown+=(s,e)=>{
    if(e.Key!=Key.V||Keyboard.Modifiers!=ModifierKeys.Control)return;
    try{var art=ClipboardArt();if(art!=null){pasteArt(art);e.Handled=true;dialog.DialogResult=true;}}catch(Exception ex){feedback.Text=ex.Message;e.Handled=true;}
   };
   Func<string,Task> navigate=null;
   navigate=async path=>{
    int ticket=++request;chosen=null;path=(path??"").Trim();if(path.Length==0)path=home;
    feedback.Text=Loc.T("Загрузка…");listing.Children.Clear();
    try {
     string absolute=Path.GetFullPath(path);
     var result=await Task.Run(()=>{
      bool isFile=File.Exists(absolute);string dir=isFile?Path.GetDirectoryName(absolute):absolute;
      if(!Directory.Exists(dir))throw new IOException(Loc.T("Папка не найдена."));
      var values=Directory.EnumerateFileSystemEntries(dir).Select(p=>new PickerItem(p)).Where(o=>o.Folder||!folder&&Pickable(o.Full,kind)).Take(401).ToArray();
      return Tuple.Create(dir,isFile&&!folder?absolute:null,values);
     });
     if(gone||ticket!=request)return;
     active=result.Item1;chosen=result.Item2;pathBox.Text=chosen??active;
     feedback.Text=result.Item3.Length>400?Loc.T("Показаны первые 400 элементов. Можно ввести точный путь."):"";
     area.ScrollToTop();
     foreach(var entry in result.Item3.Take(400).OrderByDescending(o=>o.Folder).ThenBy(o=>o.Name,StringComparer.CurrentCultureIgnoreCase)) {
      var row=SidebarRow(IconLabel(entry.Folder?"brief":Catalog.IsShortcut(entry.Full)?"launch":"clipboard",Glyph,entry.Name),()=>{if(entry.Folder){var ignored=navigate(entry.Full);}else{chosen=entry.Full;pathBox.Text=chosen;}},29,new Thickness(8,0,8,0));
      if(!entry.Folder)row.MouseDoubleClick+=(sender,e)=>{if(!Pickable(entry.Full,kind))return;e.Handled=true;output.Text=entry.Full;dialog.DialogResult=true;};
      row.ToolTip=!entry.Folder&&Catalog.IsShortcut(entry.Full)?Loc.T("Ярлык")+": "+entry.Full:entry.Full;listing.Children.Add(row);
     }
    } catch(Exception ex) {if(!gone&&ticket==request)feedback.Text=ex.Message;}
   };
   var up=Btn(Text("↑",13),async ()=>{var parent=Directory.GetParent(active);if(parent!=null)await navigate(parent.FullName);});up.Width=32;up.Height=30;up.ToolTip=Loc.T("На уровень выше");up.Margin=new Thickness(0,0,6,0);DockPanel.SetDock(up,Dock.Left);header.Children.Add(up);
   var go=Btn(Loc.T("Перейти"),async ()=>await navigate(pathBox.Text));go.Height=30;go.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(go,Dock.Right);header.Children.Add(go);header.Children.Add(pathBox);
   pathBox.PreviewKeyDown+=async (s,e)=>{if(e.Key==Key.Enter){e.Handled=true;await navigate(pathBox.Text);}};
   var shortcuts=new WrapPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,8)};
   foreach(var entry in new[]{Tuple.Create(Loc.T("Домой"),home),Tuple.Create(Loc.T("Рабочий стол"),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),Tuple.Create(Loc.T("Общий рабочий стол"),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)),Tuple.Create(Loc.T("Системная папка"),Environment.SystemDirectory)}) {
    var quick=Btn(Text(entry.Item1,11),async ()=>await navigate(entry.Item2));quick.Height=25;quick.Margin=new Thickness(0,0,6,0);quick.Padding=new Thickness(7,0,7,0);shortcuts.Children.Add(quick);
   }
   var drives=Btn(Text(Loc.T("Диски ▾"),11),null);drives.Height=25;drives.Padding=new Thickness(7,0,7,0);
   drives.Click+=(s,e)=>ShowChoices(drives,Environment.GetLogicalDrives().Select(d=>new Choice(d,"brief",active.StartsWith(d,StringComparison.OrdinalIgnoreCase),async ()=>await navigate(d))),157);
   shortcuts.Children.Add(drives);body.Children.Add(shortcuts);
   body.Children.Add(new Border {BorderBrush=B(Line),BorderThickness=new Thickness(1),Background=B("#262626"),Child=area});body.Children.Add(feedback);
   var bottom=new StackPanel {HorizontalAlignment=HorizontalAlignment.Right,Orientation=Orientation.Horizontal};body.Children.Add(bottom);
   var native=Btn(Loc.T("Выбрать в Проводнике…"),()=>{try{
    var path=NativePick(dialog,kind,active,dialog.Title);if(path==null)return;
    if(!Pickable(path,kind)){feedback.Text=Loc.T("Выбери файл подходящего типа.");return;}output.Text=path;dialog.DialogResult=true;
   }catch(Exception ex){feedback.Text=ex.Message;}});native.Height=30;native.Margin=new Thickness(0,0,10,0);bottom.Children.Add(native);
   var cancel=Btn(Loc.T("Отмена"),()=>dialog.DialogResult=false);cancel.Height=30;bottom.Children.Add(cancel);
   var select=Btn(folder?Loc.T("Выбрать папку"):Loc.T("Выбрать файл"),()=>{
    string value=pathBox.Text.Trim();
    try {value=Path.GetFullPath(value);if(Pickable(value,kind)){output.Text=value;dialog.DialogResult=true;return;}}
    catch(Exception ex){feedback.Text=ex.Message;return;}
    feedback.Text=folder?Loc.T("Укажи существующую папку."):shortcutsAllowed?Loc.T("Выбери программу (.exe) или ярлык (.lnk, .url)."):executable?Loc.T("Укажи существующий файл .exe."):Loc.T("Укажи существующий файл.");
   },true);select.Height=30;select.Margin=new Thickness(8,0,0,0);bottom.Children.Add(select);
   dialog.Loaded+=async (s,e)=>await navigate(String.IsNullOrWhiteSpace(output.Text)?home:output.Text);dialog.ShowDialog();
  }
 }
}

