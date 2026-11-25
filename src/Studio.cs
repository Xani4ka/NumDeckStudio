using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Threading;
using System.Text;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

using Path=System.IO.Path;

namespace NumDeck {
 internal sealed partial class Studio {
  readonly Window window;
  readonly string settings;
  readonly StudioState state;
  readonly Style buttonStyle,primary;
  readonly Dictionary<string,Button> keyButtons=new Dictionary<string,Button>();
  readonly Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
  readonly Dictionary<string,Geometry> icons=new Dictionary<string,Geometry>();
  List<KeySpec> keys;
  string selected="7";
  List<string> trace=new List<string>();
  bool running;
  CancellationTokenSource cancelRun;
  readonly HashSet<string> expandedGroups=new HashSet<string>{"Запуск"};
  BoardMetrics board=BoardMetrics.Fit(560,424,5);
  static readonly uint selfProcess=(uint)Process.GetCurrentProcess().Id;
  Profile Profile { get {return state.Profiles[state.Active];} }
  Slot Current { get {return mode==WorkspaceMode.Canvas?ScenarioSlot:TileSlot;} }
  TextBlock status {get {return Get<TextBlock>("Status");}}
  const string Ink="#EEEEEE",Dim="#B0B0B0",Line="#444444",Control="#2B2B2B",Panel="#2B2B2B",Glyph="#C8C8C8",Accent="#4C9AFF";
  const string DragType="NumDeck.Action";
  T Get<T>(string name) where T:class {return (T)window.FindName(name);}
  public Studio(string settings) {
   this.settings=settings;
   using(var stream=typeof(Studio).Assembly.GetManifestResourceStream("NumDeck.MainWindow.xaml")) window=(Window)XamlReader.Load(stream);
   buttonStyle=(Style)window.FindResource("Control"); primary=(Style)window.FindResource("Primary");
   try { state=Store.Load(settings); }
   catch(Exception ex) {
    state=StudioState.Fresh();
    try { File.Copy(settings,settings+".backup-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")); status.Text="Настройки не прочитаны. Сохранена резервная копия."; }
    catch { this.settings=null; status.Text="Настройки не прочитаны. Сохранение отключено: "+ex.Message; }
   }
   debounce=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(300)};
   debounce.Tick+=async (s,e)=>{debounce.Stop();await FlushAsync();};
   window.Closing+=OnClosing;
   Get<TextBox>("ActionSearch").TextChanged+=(s,e)=>DrawCatalog();
   Get<Button>("LayoutChoice").Click+=(s,e)=>ChooseLayout();
   Get<Button>("Scenarios").Click+=(s,e)=>ShowRecipes();
   Get<Button>("RenameProfile").Click+=(s,e)=>EditProfile(false);
   Get<Button>("Simulate").Click+=(s,e)=>Simulate();
   Get<Button>("RemoveSingle").Content=Icon("close",Glyph,16);
   Get<Button>("RemoveSingle").Click+=(s,e)=>{var slot=Current;if(running||slot==null)return;int index=mode==WorkspaceMode.Canvas?slot.Steps.IndexOf(canvasSelection):slot.Steps.Count==0?-1:Math.Min(inspectorStep,slot.Steps.Count-1);if(index>=0)RemoveStep(slot,index);};
   Get<Button>("RunAction").Click+=async (s,e)=>{if(cancelRun!=null)cancelRun.Cancel();else await Run();};
   Get<Grid>("BoardHost").SizeChanged+=(s,e)=>ResizeBoard();
   Get<Grid>("Workspace").SizeChanged+=(s,e)=>{bool tight=e.NewSize.Height<640;Get<RowDefinition>("BoardToolbarRow").Height=new GridLength(tight?64:80);Get<RowDefinition>("BoardHintRow").Height=new GridLength(tight?0:24);};
   Get<Button>("Profiles").Click+=(s,e)=>ChooseProfile();
   Get<ContentControl>("SearchGlyph").Content=Icon("search",Dim,15);
   Get<Button>("Scenarios").Content=Icon("list",Glyph,18);
   Get<Button>("RenameProfile").Content=Icon("tune",Glyph,16);
   Get<Button>("Simulate").Content=IconLabel("play",Ink,"Симуляция");
   InitializeWorkspace();InitializeHistory();DrawAll();DrawCatalog();
  }
  public Window Window {get {return window;}}
  Brush B(string value) {
   if(String.IsNullOrWhiteSpace(value)) value=Catalog.Violet;
   Brush hit;
   if(!brushes.TryGetValue(value,out hit)) {
    try { hit=(Brush)new BrushConverter().ConvertFromString(value); hit.Freeze(); }
    catch(FormatException) {return B(Catalog.Violet);}
    catch(NotSupportedException) {return B(Catalog.Violet);}
    brushes[value]=hit;
   }
   return hit;
  }
  FrameworkElement Icon(string icon,string color,double size=16) {
   Geometry geometry;
   if(!icons.TryGetValue(icon,out geometry)) {geometry=MaterialIcons.Load(icon);icons[icon]=geometry;}
   var path=new System.Windows.Shapes.Path {Data=geometry,Fill=B(color)};
   return new Viewbox {Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Child=new Canvas {Width=24,Height=24,Children={path}}};
  }
  TextBlock Text(string text,double size=13,string color=Ink,bool strong=false) {
   return new TextBlock { Text=text??"",FontSize=size,Foreground=B(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center };
  }
  TextBlock Wrap(string text,double size=12,string color=Dim) {var t=Text(text,size,color);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;return t;}
  TextBlock Tag(string text,string color=Dim) {var t=Text(text,10,color,true);t.Margin=new Thickness(0,0,0,7);return t;}
  Button Btn(object content,Action onClick=null,bool main=false) {
   var b=new Button {Style=main?primary:buttonStyle,Content=content}; if(onClick!=null)b.Click+=(s,e)=>onClick(); return b;
  }
  Border Card(UIElement content,string fill=Panel,string stroke=Line,double pad=10) {
   return new Border {Child=content,Background=B(fill),BorderBrush=B(stroke),BorderThickness=new Thickness(1),Padding=new Thickness(pad),CornerRadius=new CornerRadius(5)};
  }
  FrameworkElement IconLabel(string icon,string color,string label) {
   var row=new StackPanel {Orientation=Orientation.Horizontal}; row.Children.Add(Icon(icon,color));var t=Text(label,12);t.Margin=new Thickness(7,0,0,0);row.Children.Add(t);return row;
  }
  void DrawAll() {keys=Catalog.Keys(state.Layout); if(!keys.Any(k=>k.Id==selected))selected="7";DrawProfiles();DrawBoard();RefreshWorkspaceMode();DrawInspector();}
  void DrawProfiles() {
   var p=Profile;
   var profileContent=new StackPanel {Orientation=Orientation.Horizontal};var name=Text(p.Name,13);name.MaxWidth=160;profileContent.Children.Add(name);profileContent.Children.Add(Icon("arrow",Glyph,16));
   var profiles=Get<Button>("Profiles");profiles.Content=profileContent;AutomationProperties.SetName(profiles,"Профиль: "+p.Name);
   var layout=new StackPanel {Orientation=Orientation.Horizontal};layout.Children.Add(Text(state.Layout==0?"17 клавиш":"23 клавиши",12));var arrow=Icon("arrow",Dim,16);arrow.Margin=new Thickness(4,0,0,0);layout.Children.Add(arrow);Get<Button>("LayoutChoice").Content=layout;
  }
  void ChooseProfile() {if(!running)ShowChoices(Get<Button>("Profiles"),ProfileChoices(),218);}
  void SwitchProfile(int index) {
   if(running || index==state.Active)return;
   state.Active=index; trace.Clear();Changed();DrawAll(); status.Text="Профиль: "+Profile.Name;
  }
  void ChooseLayout() {
   if(running)return;var choices=new List<Choice>();
   for(int i=0;i<Catalog.Layouts.Length;i++) {int index=i;choices.Add(new Choice(Catalog.Layouts[i],"keyboard",i==state.Layout,()=>{state.Layout=index;trace.Clear();Changed();DrawAll();}));}
   ShowChoices(Get<Button>("LayoutChoice"),choices,223);
  }
  void DrawBoard() {
   var grid=Get<Grid>("KeyGrid");grid.Children.Clear();grid.RowDefinitions.Clear();grid.ColumnDefinitions.Clear();keyButtons.Clear();
   for(int i=0;i<4;i++)grid.ColumnDefinitions.Add(new ColumnDefinition());
   for(int i=0;i<(state.Layout==0?5:6);i++)grid.RowDefinitions.Add(new RowDefinition());
   foreach(var k in keys) {
    var b=Btn(null,()=>Select(k.Id,true));b.Style=(Style)window.FindResource("KeyTile");keyButtons[k.Id]=b;
    b.AllowDrop=true;b.Margin=new Thickness(BoardMetrics.Gap/2);b.Padding=new Thickness(5,4,5,4);
    b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Stretch;
    WireTile(b,k);
    Grid.SetRow(b,k.Row);Grid.SetColumn(b,k.Col);Grid.SetRowSpan(b,k.Tall);Grid.SetColumnSpan(b,k.Wide);grid.Children.Add(b);
   }
   ResizeBoard();
  }
  void ResizeBoard() {
   var host=Get<Grid>("BoardHost");var grid=Get<Grid>("KeyGrid");int rows=grid.RowDefinitions.Count;if(rows==0)return;
   board=BoardMetrics.Fit(host.ActualWidth>0?host.ActualWidth:560,host.ActualHeight>0?host.ActualHeight:424,rows);
   grid.Width=board.UsedWidth;grid.Height=board.UsedHeight(rows);
   foreach(var col in grid.ColumnDefinitions)col.Width=new GridLength(board.PitchWidth);
   foreach(var row in grid.RowDefinitions)row.Height=new GridLength(board.PitchHeight);
   PaintKeys();
  }
  string SlotLabel(Slot slot) {
   if(slot==null)return "";
   if(slot.Steps.Count==0)return !String.IsNullOrEmpty(slot.Title)?slot.Title:slot.Icon!=null||slot.Image!=null?"Значок":"";
   if(!String.IsNullOrWhiteSpace(slot.Title))return slot.Title;
   var def=Catalog.Find(slot.Steps[0].Id);
   if(slot.Steps.Count==1&&slot.Steps[0].Id==ScenarioRef)return ScenarioLabel(slot.Steps[0]);
   return slot.Steps.Count>1?slot.Steps.Count+" шага":def==null?"Действие":def.Name;
  }
  Grid TileContent(KeySpec k,Slot slot,double width,double height) {
   string label=SlotLabel(slot);bool full=label.Length>0;
   var tile=new Grid();
   string legendName=width<60?k.Id=="num"?"Num":k.Id=="back"?"Back":k.Id=="home"?"Дом":k.Label:k.Label;
   var legend=Text(legendName,10,full?"#9B9B9B":"#B0B0B0");legend.VerticalAlignment=VerticalAlignment.Top;legend.HorizontalAlignment=HorizontalAlignment.Left;tile.Children.Add(legend);
   if(full) {
    bool showTitle=height>=54;
    tile.RowDefinitions.Add(new RowDefinition {Height=new GridLength(12)});tile.RowDefinitions.Add(new RowDefinition());
    if(showTitle)tile.RowDefinitions.Add(new RowDefinition {Height=new GridLength(13)});
    var def=slot.Steps.Count>0?Catalog.Find(slot.Steps[0].Id):null;
    double size=Math.Min(30,Math.Max(8,height-12-12-(showTitle?13:0)));
    var icon=ArtGlyph(slot.Icon,slot.Image,def==null||slot.Steps.Count>1?"layers":def.Icon,Ink,size);
    Grid.SetRow(icon,1);tile.Children.Add(icon);
    if(showTitle){var text=Text(label,11,Ink);text.HorizontalAlignment=HorizontalAlignment.Center;text.MaxWidth=Math.Max(12,width-14);Grid.SetRow(text,2);tile.Children.Add(text);}
   }
   return tile;
  }
  void PaintKeys() {
   int count=0;
   foreach(var k in keys) {
    Slot slot;Profile.Slots.TryGetValue(k.Id,out slot);
    string label=SlotLabel(slot);if(slot!=null&&slot.Steps.Count>0)count++;
    var button=keyButtons[k.Id];bool focus=selected==k.Id;
    button.Background=B("#212121");button.BorderBrush=B(focus?Accent:"#505050");button.BorderThickness=new Thickness(2);
    button.Content=TileContent(k,slot,k.Wide*board.PitchWidth-BoardMetrics.Gap,k.Tall*board.PitchHeight-BoardMetrics.Gap);
    AutomationProperties.SetName(button,"Клавиша "+k.Label+(label.Length>0?": "+label:", пусто"));button.ToolTip=label.Length>0?k.Label+" · "+label:k.Label+" · без назначения";
   }
   Get<TextBlock>("Used").Text=count==0?"Выбери клавишу и добавь действие справа":count+" из "+keys.Count+" клавиш настроено";
  }
  void Select(string id,bool update) {
   if(running)return;
   selected=id;trace.Clear();if(update){PaintKeys();if(mode==WorkspaceMode.Canvas){DrawCanvas();graphScroll.ScrollToHome();}DrawInspector();}
  }
  Button SidebarRow(FrameworkElement content,Action click,double height,Thickness padding) {
   var b=Btn(content,click);b.Style=(Style)window.FindResource("ActionRow");b.Height=height;b.Padding=padding;return b;
  }
  void DrawCatalog(string focusGroup=null) {
   var list=Get<StackPanel>("ActionList");list.Children.Clear();
   var filter=Get<TextBox>("ActionSearch").Text.Trim();bool search=filter.Length>0;
   var items=Catalog.Actions.Where(a=>(a.Name+" "+a.Group+" "+a.Hint).IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
   Get<TextBlock>("CatalogCount").Text=items.Count+" / "+Catalog.Actions.Length+" действий";
   if(!HorizontalSize(GetDock("actions"))){DrawPalette(items,search);return;}
   if(items.Count==0){var empty=Wrap("Ничего не найдено");empty.Margin=new Thickness(16,12,16,12);list.Children.Add(empty);}
   foreach(var group in items.GroupBy(a=>a.Group)) {
    string id=group.Key;bool expanded=search||expandedGroups.Contains(id);
    var header=new Grid();header.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(18)});header.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(32)});header.ColumnDefinitions.Add(new ColumnDefinition());
    var arrow=Icon("down",Dim,16);
    if(!expanded){arrow.RenderTransformOrigin=new Point(.5,.5);arrow.RenderTransform=new RotateTransform(-90);}
    header.Children.Add(arrow);
    string groupIcon=id=="Запуск"?"launch":id=="Ввод"?"keyboard":id=="Медиа"?"music":id=="Сценарии"?"layers":id=="Браузер"?"globe":id=="Окна и система"?"grid":id=="Код и команды"?"keyboard":id=="Буфер и файлы"?"clipboard":"cast";
    var glyph=Icon(groupIcon,Glyph,22);Grid.SetColumn(glyph,1);header.Children.Add(glyph);
    var title=Text(id,13,Ink,true);Grid.SetColumn(title,2);header.Children.Add(title);
    Action toggle=()=>{if(search)return;if(!expandedGroups.Add(id))expandedGroups.Remove(id);DrawCatalog(id);};
    var b=SidebarRow(header,toggle,42,new Thickness(10,0,12,0));b.Background=B("#292929");
    AutomationProperties.SetName(b,id+(expanded?", раскрыто":", свёрнуто"));
    list.Children.Add(new Border {Child=b,BorderThickness=new Thickness(0,0,0,1),BorderBrush=B("#222222")});
    if(focusGroup==id)b.Focus();
    if(!expanded)continue;
    foreach(var a in group) {
     var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(26)});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(16)});
     row.Children.Add(Icon(a.Icon,Glyph,17));var name=Text(a.Name,12);Grid.SetColumn(name,1);row.Children.Add(name);
     if(!a.Real){var mark=Text("◇",12,Dim);Grid.SetColumn(mark,2);row.Children.Add(mark);}
     var action=SidebarRow(row,()=>AddStep(a),32,new Thickness(31,0,12,0));
     AutomationProperties.SetName(action,"Добавить: "+a.Name);action.ToolTip=a.Name+(a.Real?" · добавить на выбранную клавишу":" · пока только симуляция");
     EnableActionDrag(action,a);
     list.Children.Add(action);
    }
    if(id=="Сценарии"&&!search) {
     var library=SidebarRow(IconLabel("list",Glyph,"Шаблоны сценариев…"),ShowRecipes,32,new Thickness(36,0,12,0));
     AutomationProperties.SetName(library,"Открыть библиотеку сценариев");list.Children.Add(library);
    }
   }
  }
  void AddStep(ActionDef a,Point? position=null,int? at=null) {
   if(running)return;
   var slot=Current;
   if(slot==null&&mode==WorkspaceMode.Canvas){status.Text="Сначала создай или открой сценарий.";return;}
   if(slot!=null&&slot.Steps.Count>=24){status.Text=mode==WorkspaceMode.Canvas?"До 24 шагов в сценарии.":"До 24 шагов на клавишу.";return;}
   RecordEdit("Добавить «"+a.Name+"»");
   if(slot==null)Profile.Slots[selected]=slot=new Slot();
   var step=a.Make();
   if(mode==WorkspaceMode.Canvas&&(position.HasValue||slot.Steps.Any(x=>x.CanvasX.HasValue||x.CanvasY.HasValue))) {
    PinPositions(slot);PlaceNewStep(slot,step,position??DefaultStepPosition(slot.Steps.Count));
   }
   int index=at.HasValue?Math.Max(0,Math.Min(slot.Steps.Count,at.Value)):slot.Steps.Count;slot.Steps.Insert(index,step);
   inspectorSlot=slot;inspectorStep=index;
   trace.Clear();Changed();PaintKeys();
   if(mode==WorkspaceMode.Canvas){canvasSlot=slot;canvasSelection=step;DrawCanvas();}
   DrawInspector();status.Text="Добавлено: "+a.Name;
  }
  Slot inspectorSlot;
  int inspectorStep;
  void DrawInspector() {
   var pane=Get<StackPanel>("Inspector");pane.Children.Clear();
   var summary=Get<StackPanel>("InspectorSummary");summary.Children.Clear();
   var k=keys.First(x=>x.Id==selected);var slot=Current;bool action=slot!=null&&slot.Steps.Count>0;
   if(inspectorSlot!=slot){inspectorSlot=slot;inspectorStep=0;}
   if(action)inspectorStep=Math.Min(inspectorStep,slot.Steps.Count-1);
   int canvasIndex=action&&mode==WorkspaceMode.Canvas?Math.Max(0,slot.Steps.IndexOf(canvasSelection)):-1;
   int stepIndex=canvasIndex>=0?canvasIndex:inspectorStep;
   var first=action?Catalog.Find(slot.Steps[stepIndex].Id):null;
   Get<TextBlock>("InspectorHeading").Text=mode==WorkspaceMode.Canvas?"Параметры сценария":"Клавиша "+k.Label+"  /  Настройка";
   var delete=Get<Button>("RemoveSingle");delete.Visibility=action?Visibility.Visible:Visibility.Collapsed;delete.IsEnabled=!running;
   Get<Button>("Simulate").IsEnabled=action&&!running;
   var steps=ExpandSteps(slot).ToList();
   var run=Get<Button>("RunAction");run.Content=running?"Стоп":"Выполнить…";run.IsEnabled=running||action&&steps.All(IsRunnableStep);
   RefreshHistory();
   var caption=Get<TextBlock>("TestCaption");caption.Text=running?"Выполняется…":action&&!run.IsEnabled?"Только симуляция":action&&steps.Any(s=>Catalog.SendsKeys(s.Id))?"Ввод в другое окно":"";
   caption.Visibility=caption.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
   var preview=new Border {Width=80,Height=68,Padding=new Thickness(5,4,5,4),HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Background=B("#212121"),BorderBrush=B("#505050"),Child=TileContent(k,slot,80,68)};
   if(mode==WorkspaceMode.Keys) {
    var art=Btn(Icon("grid",Glyph,15),EditKeyArt);art.Height=26;art.Width=24;art.Padding=new Thickness(3);art.ToolTip="Значок или картинка…";art.IsEnabled=!running;AutomationProperties.SetName(art,"Значок или картинка");
    if(!narrowInspector){var tileArt=new DockPanel {LastChildFill=false};DockPanel.SetDock(preview,Dock.Left);tileArt.Children.Add(preview);art.VerticalAlignment=VerticalAlignment.Bottom;art.Margin=new Thickness(2,0,0,0);tileArt.Children.Add(art);summary.Children.Add(tileArt);}
    else {art.HorizontalAlignment=HorizontalAlignment.Left;summary.Children.Add(art);}
   }
   if(!action) {
    pane.Children.Add(Text(mode==WorkspaceMode.Canvas?slot==null?"Нет открытого сценария":"Добавь первый шаг":"Нет назначения",13,Ink,true));
    var help=Wrap(mode==WorkspaceMode.Canvas?"Действия можно перетаскивать на рабочее поле.":"Выбери действие справа или перетащи его на клавишу.");help.Margin=new Thickness(0,4,0,12);pane.Children.Add(help);
    var templates=Btn(IconLabel("list",Glyph,mode==WorkspaceMode.Canvas?"Мои сценарии":"Добавить сценарий"),()=>BrowseScenarios(mode==WorkspaceMode.Keys));templates.HorizontalAlignment=HorizontalAlignment.Left;templates.Height=28;templates.Padding=new Thickness(8,0,8,0);pane.Children.Add(templates);
   }
   if(slot!=null) {
    var field=Text(mode==WorkspaceMode.Canvas?"Название":"Подпись",11,Dim);field.Margin=new Thickness(0,6,0,2);summary.Children.Add(field);
    var name=new TextBox {Text=slot.Title??"",Height=28,MaxLength=mode==WorkspaceMode.Canvas?80:40,IsEnabled=!running};AutomationProperties.SetName(name,mode==WorkspaceMode.Canvas?"Название сценария":"Подпись на плитке");summary.Children.Add(name);
    TrackTextEdit(name);name.TextChanged+=(s,e)=>{RecordEdit(mode==WorkspaceMode.Canvas?"Название сценария":"Подпись клавиши",name);slot.Title=name.Text;Changed();PaintKeys();preview.Child=TileContent(k,slot,80,68);if(mode==WorkspaceMode.Canvas){canvasTitle.Text=String.IsNullOrWhiteSpace(slot.Title)?"Без названия":slot.Title;canvasTitle.ToolTip=canvasTitle.Text;}};
   }
   if(action) {
    if(canvasIndex<0&&slot.Steps.Count>1) {
     var rail=new WrapPanel {Margin=new Thickness(0,0,0,8)};pane.Children.Add(rail);
     for(int i=0;i<slot.Steps.Count;i++) {int target=i;var def=Catalog.Find(slot.Steps[i].Id);var btn=Btn(Text((i+1).ToString("00")+"  "+(def==null?"?":def.Name),11,i==stepIndex?Ink:Dim,true),()=>{inspectorStep=target;DrawInspector();});
      btn.ToolTip=def==null?null:def.Name;btn.MaxWidth=208;btn.Height=27;btn.IsEnabled=!running;btn.Padding=new Thickness(7,0,7,0);btn.Margin=new Thickness(0,0,5,4);btn.Background=B(i==stepIndex?"#364354":"#303030");btn.BorderBrush=B(i==stepIndex?"#6482A0":"#434343");rail.Children.Add(btn);}
    }
    var section=new StackPanel {Margin=new Thickness(0,0,0,2)};
    var title=Text(first==null?"Неизвестное действие":first.Name,14,Ink,true);title.Margin=new Thickness(0,0,0,6);section.Children.Add(title);
    section.Children.Add(StepEditor(slot,stepIndex,true));
    pane.Children.Add(Card(section,"#303030","#414141",12));
    if(mode==WorkspaceMode.Keys){var link=Btn(IconLabel("layers",Glyph,"Добавить сценарий…"),()=>BrowseScenarios(true));link.Height=28;link.IsEnabled=!running;link.HorizontalAlignment=HorizontalAlignment.Left;link.Margin=new Thickness(0,7,0,0);pane.Children.Add(link);}
   }
   if(trace.Count>0) {
    var log=new StackPanel();log.Children.Add(Tag("Журнал",Ink));
    foreach(var line in trace){var item=Wrap(line,11,"#CBCBCB");item.Margin=new Thickness(0,0,0,4);log.Children.Add(item);}
    var card=Card(log,"#272727",Line);card.Margin=new Thickness(0,8,0,0);pane.Children.Add(card);
   }
  }
  void RemoveStep(Slot slot,int index) {if(running||index<0||index>=slot.Steps.Count)return;RecordEdit("Удалить шаг");slot.Steps.RemoveAt(index);trace.Clear();Changed();PaintKeys();if(mode==WorkspaceMode.Canvas)DrawCanvas();DrawInspector();}
  FrameworkElement StepEditor(Slot slot,int i,bool singleView=false) {
   var step=slot.Steps[i];var def=Catalog.Find(step.Id);var body=new StackPanel();var bar=new DockPanel {LastChildFill=true};
   if(slot.Steps.Count>1&&!singleView) {
   var commands=new StackPanel {Orientation=Orientation.Horizontal};DockPanel.SetDock(commands,Dock.Right);
   if(slot.Steps.Count>1) {
    var up=SmallButton(Icon("up",Glyph,15),"Выше",()=>Move(slot,i,i-1));up.IsEnabled=!running&&i>0;commands.Children.Add(up);
    var down=SmallButton(Icon("down",Glyph,15),"Ниже",()=>Move(slot,i,i+1));down.IsEnabled=!running&&i+1<slot.Steps.Count;commands.Children.Add(down);
   }
   var remove=SmallButton(Icon("close",Glyph,14),"Убрать шаг",()=>RemoveStep(slot,i));remove.IsEnabled=!running;commands.Children.Add(remove);bar.Children.Add(commands);
   bar.Children.Add(Text((i+1)+". "+(def==null?"Неизвестный шаг":def.Name),11,Ink,true));body.Children.Add(bar);
   }
   if(singleView&&slot.Steps.Count>1) {var order=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,5)};order.Children.Add(Text("Шаг "+(i+1)+" из "+slot.Steps.Count,11,Dim));var up=SmallButton(Icon("up",Glyph,15),"Выше",()=>Move(slot,i,i-1));up.IsEnabled=!running&&i>0;order.Children.Add(up);var down=SmallButton(Icon("down",Glyph,15),"Ниже",()=>Move(slot,i,i+1));down.IsEnabled=!running&&i+1<slot.Steps.Count;order.Children.Add(down);body.Children.Add(order);}
   if(def!=null&&!def.Real) {var demo=Text("◇  Только симуляция",10,Dim);demo.Margin=new Thickness(0,2,0,0);body.Children.Add(demo);}
   string shortcut;
   if(Catalog.PresetKeys.TryGetValue(step.Id??"",out shortcut)) {
    body.Children.Add(Wrap("Сочетание: "+shortcut,12,Ink));
    var info=Wrap(step.Id=="pasteplain"?"Работает в приложениях, где поддерживается вставка без форматирования.":"Отправляется при ручном запуске в выбранное окно.",11,Dim);
    info.Margin=new Thickness(0,4,0,0);body.Children.Add(info);
   }
   if(step.Id==ScenarioRef) {
    var target=FindScenario(step.Value);body.Children.Add(Wrap(ScenarioLabel(step),13,Ink));
    if(target!=null){var edit=Btn("Открыть сценарий",()=>OpenScenario(target));edit.Height=28;edit.HorizontalAlignment=HorizontalAlignment.Left;edit.Margin=new Thickness(0,5,0,0);body.Children.Add(edit);}
   }
   if(CommandActions.IsCommand(step.Id)) body.Children.Add(CommandEditor(step,def));
   else if(UtilityActions.IsUtility(step.Id)) body.Children.Add(UtilityEditor(step,def));
   else if(def!=null && def.Hint.Length>0) {
    if(step.Id=="builtin"||step.Id=="settings"||step.Id=="profile") {
     var choices=step.Id=="builtin"?Catalog.Builtins:step.Id=="settings"?Catalog.Settings:state.Profiles.Select(p=>p.Name).ToArray();
     var pick=Btn(Text(String.IsNullOrWhiteSpace(step.Value)?"Выбрать…":step.Value,12),null);pick.Height=32;pick.IsEnabled=!running;pick.HorizontalContentAlignment=HorizontalAlignment.Left;
     AutomationProperties.SetName(pick,def.Hint+": "+step.Value);
     pick.Click+=(s,e)=>{
      var options=choices.Select(value=>new Choice(value,null,value==step.Value,()=>{if(value==step.Value)return;RecordEdit("Параметр: "+def.Hint);step.Value=value;pick.Content=Text(value,12);AutomationProperties.SetName(pick,def.Hint+": "+value);Changed();RefreshNodeValue(step);}));
      ShowChoices(pick,options,Math.Max(185,pick.ActualWidth));
     };
     body.Children.Add(EditField(def.Hint,pick,null));
    } else {
     var input=NewField(def.Hint,step.Value,value=>{step.Value=value;RefreshNodeValue(step);},step.Id=="type"||step.Id=="clip");
     if(step.Id=="hotkey")input.MaxLength=8192;
     Button accessory=null;
     switch(step.Id) {
      case "app": case "file":
       accessory=FieldButton("Обзор",()=>PickPath(input,false,step.Id=="app"));break;
      case "folder": accessory=FieldButton("Обзор",()=>PickPath(input,true));break;
      case "press": case "hotkey": accessory=CaptureButton(input,step.Id=="press");break;
     }
     body.Children.Add(EditField(def.Hint,input,accessory));
     if(step.Id=="press"||step.Id=="hotkey") {
      var hint=Wrap("",11,Dim);hint.Margin=new Thickness(0,5,0,0);body.Children.Add(hint);
      Action validate=()=>{
       bool single=step.Id=="press";ushort[] keys;List<ushort[]> chords;
       bool valid=single?MacroKeys.TryParse(input.Text,true,out keys):MacroKeys.TrySequence(input.Text,out chords);
       hint.Text=valid?(single?"Поддерживается отдельный Ctrl, Shift, Alt или Win.":"«+» соединяет клавиши, «;» разделяет сочетания."):(single?"Введи одну клавишу, например Ctrl.":"Пример: Ctrl + K ; Ctrl + U. Убери повторы клавиш внутри сочетания.");
       hint.Foreground=B(valid?Dim:"#F2BF8D");AutomationProperties.SetHelpText(input,hint.Text);
      };
      input.TextChanged+=(s,e)=>validate();validate();
     }
    }
    if(step.Id=="app") {
     var args=NewField("Аргументы",step.Arguments,value=>step.Arguments=value);
     body.Children.Add(EditField("Аргументы",args,null));
     var folder=NewField("Рабочая папка",step.WorkingFolder,value=>step.WorkingFolder=value);
     body.Children.Add(EditField("Рабочая папка",folder,FieldButton("Обзор",()=>PickPath(folder,true))));
    }
   }
   if(slot.Steps.Count==1||singleView)return body;
   return new Border {Child=body,BorderBrush=B(Line),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,0,0,8),Margin=new Thickness(0,0,0,8)};
  }
  TextBox NewField(string title,string value,Action<string> update,bool multiline=false) {
   var box=new TextBox {Text=value??"",Height=multiline?64:28,IsEnabled=!running,FontSize=12,MaxLength=4096,AcceptsReturn=multiline,TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,ToolTip=title};
   if(multiline)box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
   AutomationProperties.SetName(box,title);TrackTextEdit(box);
   box.TextChanged+=(s,e)=>{RecordEdit("Параметр: "+title,box);update(box.Text);Changed();};return box;
  }
  Grid EditField(string title,Control input,Button accessory) {
   var field=new Grid {Margin=new Thickness(0,narrowInspector?8:4,0,0)};
   field.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(narrowInspector?0:112)});
   field.ColumnDefinitions.Add(new ColumnDefinition());field.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
   string shortTitle=title=="Исполняемый файл (.exe)"?"Программа (.exe)":title.StartsWith("Миллисекунды",StringComparison.Ordinal)?"Задержка (мс)":title.StartsWith("Например Ctrl",StringComparison.Ordinal)?"Комбинация":title;
   var label=Text(shortTitle,11,Dim);label.Margin=new Thickness(0,0,8,0);label.ToolTip=title;field.Children.Add(label);
   Grid.SetColumn(input,1);field.Children.Add(input);
   if(accessory!=null) {Grid.SetColumn(accessory,2);field.Children.Add(accessory);}
   if(narrowInspector) {
    field.RowDefinitions.Add(new RowDefinition {Height=new GridLength(19)});field.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
    Grid.SetColumn(label,1);Grid.SetColumnSpan(label,2);Grid.SetRow(input,1);if(accessory!=null)Grid.SetRow(accessory,1);
   }
   return field;
  }
  Button FieldButton(string name,Action action) {
   var button=Btn(Text(name,11),action);button.Height=28;button.MinWidth=64;button.Margin=new Thickness(8,0,0,0);button.Padding=new Thickness(8,0,8,0);button.IsEnabled=!running;return button;
  }
  Button CaptureButton(TextBox input,bool single) {return FieldButton("Записать",()=>RecordKeys(input,single));}
  Button SmallButton(FrameworkElement content,string tip,Action click) {
   var b=Btn(content,click);b.MinWidth=24;b.Height=24;b.Padding=new Thickness(4,0,4,0);b.Margin=new Thickness(4,0,0,0);b.ToolTip=tip;AutomationProperties.SetName(b,tip);return b;
  }
  void Move(Slot slot,int from,int to) {
   if(running||from==to||from<0||from>=slot.Steps.Count||to<0||to>=slot.Steps.Count)return;
   RecordEdit("Изменить порядок шагов");
   if(mode==WorkspaceMode.Canvas)PinPositions(slot);
   var moving=slot.Steps[from];slot.Steps.RemoveAt(from);slot.Steps.Insert(to,moving);inspectorStep=to;trace.Clear();Changed();PaintKeys();if(mode==WorkspaceMode.Canvas)DrawCanvas();DrawInspector();
  }
  Tuple<Window,StackPanel> TupleDialog(string title,int width,int height,Window owner=null,bool closeOnEscape=true) {
   ClosePopup();var parent=owner??window;
   var dialog=new Window {Title=title,Width=width,Height=height,MinWidth=Math.Min(width,350),ResizeMode=ResizeMode.NoResize,
    WindowStartupLocation=parent.IsVisible?WindowStartupLocation.CenterOwner:WindowStartupLocation.CenterScreen,
    Background=B("#242424"),Foreground=B(Ink),FontFamily=window.FontFamily,ShowInTaskbar=false,UseLayoutRounding=true};
   if(parent.IsVisible)dialog.Owner=parent;
   dialog.Resources.Add(typeof(TextBox),window.FindResource(typeof(TextBox)));
   dialog.Resources.Add(typeof(ScrollBar),window.FindResource(typeof(ScrollBar)));
   dialog.Resources.Add(typeof(ToolTip),window.FindResource(typeof(ToolTip)));
   dialog.PreviewKeyDown+=(s,e)=>{if(closeOnEscape&&e.Key==Key.Escape){dialog.Close();e.Handled=true;}};
   var body=new StackPanel {Margin=new Thickness(20,15,20,16)};
   var header=Text(title,19,Ink,true);header.Margin=new Thickness(0,0,0,10);body.Children.Add(header);
   var scroll=new ScrollViewer {HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=body};
   var frame=new Border {Background=B("#292929"),BorderBrush=B("#494949"),BorderThickness=new Thickness(1),Child=scroll};
   dialog.Content=WindowFrame.Wrap(dialog,frame,true);return Tuple.Create(dialog,body);
  }
  void EditProfile(bool add,Profile target=null) {if(!running)BuildProfileDialog(add,target).ShowDialog();}
  Window BuildProfileDialog(bool add,Profile target=null) {
   var edited=target??Profile;
   var parts=TupleDialog(add?"Новый профиль":"Настройки профиля",457,309);var dialog=parts.Item1;var body=parts.Item2;
   string old=edited.Name,icon=add?"layers":edited.Icon,image=add?null:edited.Image;
   body.Children.Add(Wrap(add?"Профиль хранит отдельный набор назначений.":"Новое имя обновится и в шагах переключения профиля."));
   var input=new TextBox {Text=add?"":old,Margin=new Thickness(0,10,0,0),MaxLength=25};AutomationProperties.SetName(input,"Имя профиля");body.Children.Add(input);
   var artRow=new DockPanel {Margin=new Thickness(0,10,0,0)};body.Children.Add(artRow);
   var pic=new Border {Width=40,Height=40,Background=B("#373737"),Margin=new Thickness(0,0,9,0),CornerRadius=new CornerRadius(6),Child=ArtGlyph(icon,image,"layers",Glyph,28)};
   DockPanel.SetDock(pic,Dock.Left);artRow.Children.Add(pic);
   var customize=Btn("Изменить значок…",()=>EditArt(icon,image,"layers",(chosen,loaded)=>{icon=chosen;image=loaded;pic.Child=ArtGlyph(icon,image,"layers",Glyph,28);},dialog));
   customize.Height=30;customize.HorizontalAlignment=HorizontalAlignment.Left;artRow.Children.Add(customize);
   var feedback=Wrap("",11,"#EEEEEE");feedback.Margin=new Thickness(0,5,0,0);body.Children.Add(feedback);
   var save=Btn(add?"Создать":"Сохранить",()=>{
    string name=input.Text.Trim();
    if(name.Length==0) {feedback.Text="Введи имя профиля.";return;}
    if(state.Profiles.Any(p=>(add || p!=edited)&&String.Equals(name,p.Name,StringComparison.OrdinalIgnoreCase))) {feedback.Text="Такой профиль уже есть.";return;}
    if(!add&&name==edited.Name&&(icon??"layers")==edited.Icon&&image==edited.Image){dialog.Close();return;}
    RecordEdit(add?"Создать профиль":"Настроить профиль");
    if(add) {state.Profiles.Add(new Profile(name,icon??"layers",Catalog.Violet) {Image=image});state.Active=state.Profiles.Count-1;}
    else {edited.Name=name;edited.Icon=icon??"layers";edited.Image=image;RenameProfileTargets(old,name);}
    trace.Clear();Changed();DrawAll();status.Text="Профиль: "+name;dialog.Close();
   },true);
   var row=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,6,0,0)};
   var cancel=Btn("Отмена",()=>dialog.Close());cancel.Height=30;row.Children.Add(cancel);save.Height=30;save.Margin=new Thickness(8,0,0,0);save.IsDefault=true;row.Children.Add(save);body.Children.Add(row);
   dialog.ContentRendered+=(s,e)=>{input.Focus();input.SelectAll();};return dialog;
  }
  void ShowRecipes() {
   if(running)return;
   bool assign=mode==WorkspaceMode.Keys;
   var parts=TupleDialog("Шаблоны сценариев",785,600);var dialog=parts.Item1;var body=parts.Item2;
   var detail=Wrap(assign?"Из шаблона будет создан отдельный сценарий и добавлен на плитку «"+keys.First(x=>x.Id==selected).Label+"».":"Из шаблона будет создан новый сценарий. Открытый сценарий не изменится.",12);detail.Margin=new Thickness(0,0,0,13);body.Children.Add(detail);
   var grid=new UniformGrid {Columns=3};body.Children.Add(grid);
   foreach(var recipe in Catalog.Recipes) {
    var stack=new StackPanel();var head=IconLabel(recipe.Icon,Glyph,recipe.Group);head.Margin=new Thickness(0,0,0,8);stack.Children.Add(head);
    stack.Children.Add(Wrap(recipe.Name,14,Ink));var desc=Wrap(recipe.Description,11);desc.MinHeight=52;desc.Margin=new Thickness(0,4,0,4);stack.Children.Add(desc);
    var demo=recipe.Steps.Any(s=>!Catalog.Find(s.Id).Real);
    var count=Text(recipe.Steps.Count+(recipe.Steps.Count==1?" шаг":" шага")+(demo?"  ·  ◇ Симуляция":"  ·  Ручной запуск"),10,Dim);count.Margin=new Thickness(0,1,0,7);stack.Children.Add(count);
    var choose=Btn(assign?"Создать и назначить":"Создать сценарий",()=>{
     if(assign&&TileSlot!=null&&TileSlot.Steps.Count>=24) {Notify("Шаблоны сценариев","На клавишу помещается до 24 шагов и ссылок.",dialog);return;}
     dialog.Close();CreateFromRecipe(recipe,assign);
    });choose.Padding=new Thickness(7,5,7,5);AutomationProperties.SetName(choose,"Создать из шаблона: "+recipe.Name);stack.Children.Add(choose);
    var card=Card(stack,"#2A2A2A","#3F3F3F",11);card.Margin=new Thickness(0,0,7,7);grid.Children.Add(card);
   }
   dialog.ShowDialog();
  }
  string Describe(Step step) {
   if(step.Id==ScenarioRef)return ScenarioLabel(step)+" — нет исполняемых шагов";
   var def=Catalog.Find(step.Id);var text=step.Value??"";
   text=text.Replace('\r',' ').Replace('\n',' ');
   string shortcut;if(text.Length==0&&Catalog.PresetKeys.TryGetValue(step.Id??"",out shortcut))text=shortcut;
   if(text.Length>88)text=text.Substring(0,85)+"…";
   return (def==null?"Неизвестный шаг":def.Name)+(text.Length==0?"":" — "+text)+(step.Id=="delay"?" мс":"")+(step.Id=="app"&&!String.IsNullOrWhiteSpace(step.Arguments)?" · аргументы: "+ShortDescription(step.Arguments):"");
  }
  internal void Simulate() {
   var slot=Current;if(running||slot==null||slot.Steps.Count==0)return;
   trace=new List<string> {"Симуляция · системных действий нет"};
   var steps=ExpandSteps(slot).ToList();trace.AddRange(steps.Select((s,i)=>(i+1).ToString("00")+"  "+Describe(s)));
   DrawInspector();Get<ScrollViewer>("InspectorScroll").ScrollToEnd();
   status.Text="Симуляция: "+steps.Count+" шаг(а), ничего не запущено.";
  }
  static string ShortDescription(string text) {return text.Length<=88?text:text.Substring(0,85)+"…";}
  static bool IsRunnableStep(Step step) {var action=Catalog.Find(step.Id);return action!=null&&action.Real&&step.Id!=ScenarioRef;}
  async Task Run() {
   var slot=Current;if(closing||running||slot==null||slot.Steps.Count==0)return;
   var steps=ExpandSteps(slot).Select(s=>s.Copy()).ToList();
   var profileNames=new HashSet<string>(state.Profiles.Select(p=>p.Name),StringComparer.OrdinalIgnoreCase);
   running=true;cancelRun=new CancellationTokenSource();var token=cancelRun.Token;
   int done=0;IntPtr target=IntPtr.Zero;
   try {
    DrawInspector();status.Text="Проверка сценария…";
    var error=await Task.Run(()=>ValidateRun(steps,profileNames,token),token);
    token.ThrowIfCancellationRequested();
    if(error!=null){status.Text=error;Notify("Проверь сценарий",error);return;}
    bool input=steps.Any(s=>Catalog.SendsKeys(s.Id));
    string safety=input?"Перед первым шагом ввода будет 4 секунды, чтобы переключиться в нужное окно. Если фокус уйдёт с него, следующий шаг ввода не сработает.\n\n":"";
    int commandCount=steps.Count(s=>CommandActions.IsCommand(s.Id));
    string codeWarning=commandCount==0?"":"В цепочке есть запуск кода, скрипта или программы: "+commandCount+". Они выполняются без песочницы, с твоими правами. Проверь код и пути перед запуском.\n\n";
    string summary="Выполнить шаги сейчас? Физические клавиши не назначаются.\n\n"+codeWarning+safety+String.Join("\n",steps.Take(8).Select(Describe));
    if(steps.Count>8)summary+="\n… и ещё "+(steps.Count-8);
    if(!Ask("Ручной запуск",summary,"Выполнить")){status.Text="Запуск отменён.";return;}
    token.ThrowIfCancellationRequested();
    trace=new List<string>{"Ручной запуск"};
    foreach(var step in steps) {
     token.ThrowIfCancellationRequested();
     bool sends=Catalog.SendsKeys(step.Id);
     if(sends) {
      if(target==IntPtr.Zero)target=await PickInputWindow(token);
      EnsureInputTarget(target);
     }
     status.Text="Шаг "+(done+1)+" из "+steps.Count+"…";
     await Execute(step,token,target);done++;trace.Add(done.ToString("00")+"  "+Describe(step));
     // Let the foreground app consume a chord before checking focus for the next step.
     if(sends && done<steps.Count)await Task.Delay(100,token);
    }
    status.Text="Выполнено шагов: "+done+" из "+steps.Count+".";
   } catch(OperationCanceledException) {
    trace.Add("Остановлено пользователем.");status.Text="Остановлено после шагов: "+done+" из "+steps.Count+".";
   } catch(Exception ex) {
    trace.Add("Ошибка: "+ex.Message);status.Text="Шаг "+(done+1)+": "+ex.Message;
   } finally {
    cancelRun.Dispose();cancelRun=null;running=false;
    if(!closeApproved){DrawAll();Get<ScrollViewer>("InspectorScroll").ScrollToEnd();}
   }
  }
  static string ValidateRun(List<Step> steps,HashSet<string> profileNames,CancellationToken token) {
   for(int i=0;i<steps.Count;i++) {
    token.ThrowIfCancellationRequested();
    var error=steps[i].Id==ScenarioRef?"Сценарий не найден или не содержит исполняемых шагов.":Catalog.Validate(steps[i],profileNames);
    if(error!=null)return "Шаг "+(i+1)+": "+error;
   }
   return null;
  }
  static void EnsureInputTarget(IntPtr target) {
   if(MacroKeys.GetForegroundWindow()!=target||!MacroKeys.AcceptTarget(target,selfProcess))throw new InvalidOperationException("Фокус изменился. Ввод отменён.");
   if(!MacroKeys.ModifiersReleased())throw new InvalidOperationException("Отпусти Ctrl, Shift, Alt и Win перед отправкой.");
  }
  async Task<IntPtr> PickInputWindow(CancellationToken token) {
   for(int seconds=4;seconds>0;seconds--) {
    string wait="Переключись в целевое окно · "+seconds+" с";status.Text=wait;Get<TextBlock>("TestCaption").Text=wait;
    await Task.Delay(1000,token);
   }
   IntPtr handle=MacroKeys.GetForegroundWindow();
   if(!MacroKeys.AcceptTarget(handle,selfProcess))throw new InvalidOperationException("Окно для ввода не выбрано. Клавиши не отправлены.");
   Get<TextBlock>("TestCaption").Text="Ручной запуск выполняется…";return handle;
  }
  static Task Start(ProcessStartInfo command,CancellationToken token) {
   return Task.Run(()=>{token.ThrowIfCancellationRequested();using(var launched=Process.Start(command)){}},token);
  }
  static ProcessStartInfo Shell(string resource) {return new ProcessStartInfo(resource){UseShellExecute=true};}
  async Task Execute(Step step,CancellationToken token,IntPtr target) {
   string value=(step.Value??"").Trim();string preset;
   if(Catalog.PresetKeys.TryGetValue(step.Id,out preset)) {SendChord(preset,false);return;}
   if(CommandActions.IsCommand(step.Id)){await ExecuteCommand(step,token);return;}
   if(UtilityActions.IsUtility(step.Id)){await ExecuteUtility(step,token);return;}
   switch(step.Id) {
    case "app":
     await Start(new ProcessStartInfo(value,step.Arguments??"") {UseShellExecute=false,WorkingDirectory=String.IsNullOrWhiteSpace(step.WorkingFolder)?Path.GetDirectoryName(value):step.WorkingFolder.Trim()},token);break;
    case "web": case "file": case "folder": await Start(Shell(value),token);break;
    case "builtin":
     string[] apps={"notepad.exe","calc.exe","explorer.exe"};
     string exe=apps[Array.IndexOf(Catalog.Builtins,value)];string system=Path.Combine(Environment.SystemDirectory,exe);
     await Start(Shell(File.Exists(system)?system:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),exe)),token);break;
    case "settings": await Start(Shell(Catalog.SettingsUris[Array.IndexOf(Catalog.Settings,value)]),token);break;
    case "press": SendChord(value,true);break;
    case "hotkey": await MacroKeys.SendSequenceAsync(value,token,()=>EnsureInputTarget(target),MacroKeys.Send);break;
    case "type": MacroKeys.Send(MacroKeys.TextEvents(step.Value));break;
    case "clip": Clipboard.SetText(step.Value); break;
    case "delay": await Task.Delay(Int32.Parse(value,System.Globalization.CultureInfo.InvariantCulture),token);break;
    case "profile": state.Active=state.Profiles.FindIndex(p=>String.Equals(p.Name,value,StringComparison.OrdinalIgnoreCase));Changed();DrawProfiles();DrawBoard();break;
    case "mute": Media(0xAD);break;
    case "voldown": Media(0xAE);break;
    case "volup": Media(0xAF);break;
    case "next": Media(0xB0);break;
    case "previous": Media(0xB1);break;
    case "stop": Media(0xB2);break;
    case "play": Media(0xB3);break;
    default: throw new InvalidOperationException("Действие не поддерживает ручной запуск.");
   }
  }
  static void SendChord(string value,bool single) {
   ushort[] keys;if(!MacroKeys.TryParse(value,single,out keys))throw new InvalidOperationException("Клавиша не распознана.");
   MacroKeys.Send(MacroKeys.Chord(keys));
  }
  static void Media(ushort vk) {MacroKeys.Send(MacroKeys.Chord(new[]{vk}));}
  internal void SmokeTest() {
   Check(keys.Count==17 && Profile.Slots.Count==0 && !Get<Button>("RunAction").IsEnabled,"initial empty board");
   AddStep(Catalog.Find("web"));AddStep(Catalog.Find("delay"));
   Check(Current.Steps.Count==2,"compose");Move(Current,1,0);Check(Current.Steps[0].Id=="delay","reorder");
   Simulate();Check(trace.Count==3,"simulation timeline");
   state.Layout=1;DrawAll();Check(keys.Count==23 && Current.Steps.Count==2,"layout and preserved common keys");
   Select("tab",true);AddStep(Catalog.Find("hotkey"));Check(Get<Button>("RunAction").IsEnabled,"shortcut supports manual execution");AddStep(Catalog.Find("obsmic"));Check(!Get<Button>("RunAction").IsEnabled,"illustrative actions cannot run");
   SwitchProfile(1);Check(Current==null,"independent profiles");SwitchProfile(0);Check(Current.Steps.Count==2,"restore profile assignments");
   Get<TextBox>("ActionSearch").Text="Discord";Check(Get<TextBlock>("CatalogCount").Text.StartsWith("1 /"),"search");Get<TextBox>("ActionSearch").Text="";
   var aside=Get<StackPanel>("ActionList");int folded=aside.Children.Count;expandedGroups.Add("Ввод");DrawCatalog();Check(aside.Children.Count==folded+Catalog.Actions.Count(a=>a.Group=="Ввод"),"category expansion");expandedGroups.Remove("Ввод");DrawCatalog();
   AddStep(Catalog.Find("app"));var app=Current.Steps.Last();app.Arguments="--test value";app.WorkingFolder=Environment.SystemDirectory;
   FlushForTest();var result=Store.Load(settings);Check(result.Profiles[0].Slots["7"].Steps.Count==2,"JSON round trip");
   var saved=result.Profiles[0].Slots["tab"].Steps.Last();Check(saved.Arguments==app.Arguments&&saved.WorkingFolder==app.WorkingFolder,"app fields round trip");
  }
  internal void SetupPreview(string mode) {
   if(mode=="--render-extended"||mode=="--render-compact-extended")state.Layout=1;
   state.Active=2;
   var launcher=new Slot {Title="Блокнот"};launcher.Steps.Add(new Step("app",Path.Combine(Environment.SystemDirectory,"notepad.exe")) {WorkingFolder=Environment.SystemDirectory});Profile.Slots["7"]=launcher;
   var chord=new Slot {Title="Ctrl+S"};chord.Steps.Add(new Step("hotkey","Ctrl + S"));Profile.Slots["8"]=chord;
   var text=new Slot {Title="Ответ"};text.Steps.Add(new Step("type","Привет! Сейчас посмотрю и отвечу."));Profile.Slots["9"]=text;
   var music=new Slot {Title="Пауза"};music.Steps.Add(Catalog.Find("play").Make());Profile.Slots["4"]=music;
   if(mode=="--render-shortcut") {selected="8";expandedGroups.Clear();expandedGroups.Add("Ввод");}
   DrawAll();DrawCatalog();
  }
  internal string VerifyVisualLayouts() {
   var output=new StringBuilder("WPF layout, logical DIPs. Actual render geometry at 96 DPI.\r\n");
   var root=(FrameworkElement)window.Content;
   foreach(var size in new[]{new Size(880,784),new Size(760,586),new Size(1000,850)}) {
    for(int l=0;l<2;l++) {
     state.Layout=l;DrawAll();root.Width=size.Width;root.Height=size.Height;
     root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
     var host=Get<Grid>("BoardHost");var grid=Get<Grid>("KeyGrid");
     var hostRect=Bounds(host,root);var gridRect=Bounds(grid,root);
     var positions=keys.Select(k=>Bounds(keyButtons[k.Id],root)).ToArray();
     Rect visible=positions[0];foreach(var p in positions.Skip(1))visible.Union(p);
     Check(hostRect.Contains(visible),"tiles inside host at "+size);
     Check(Math.Abs(gridRect.Left+gridRect.Width/2-hostRect.Left-hostRect.Width/2)<=1,"board horizontal centering at "+size);
     for(int i=0;i<keys.Count;i++) {
      var key=keys[i];var rect=positions[i];
      Check(Math.Abs(rect.Width-(key.Wide*board.PitchWidth-BoardMetrics.Gap))<=1&&Math.Abs(rect.Height-(key.Tall*board.PitchHeight-BoardMetrics.Gap))<=1,"measured key extent "+key.Id);
      Check(Math.Abs(rect.X-(gridRect.X+key.Col*board.PitchWidth+BoardMetrics.Gap/2))<=1&&Math.Abs(rect.Y-(gridRect.Y+key.Row*board.PitchHeight+BoardMetrics.Gap/2))<=1,"aligned key "+key.Id);
      for(int j=i+1;j<positions.Length;j++)Check(!rect.IntersectsWith(positions[j]),"visible key intersection");
     }
     output.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,"{0:0} x {1:0} | {2} keys | left {3:0} | host h {4:0} | pitch {5:0} x {6:0} | tile {7:0} x {8:0} | keyboard x {9:0} y {10:0}, {11:0} x {12:0}\r\n",
      size.Width,size.Height,keys.Count,hostRect.Width+48,hostRect.Height,board.PitchWidth,board.PitchHeight,board.PitchWidth-BoardMetrics.Gap,board.PitchHeight-BoardMetrics.Gap,visible.X,visible.Y,visible.Width,visible.Height);
    }
   }
   return output.ToString();
  }
  static Rect Bounds(FrameworkElement element,Visual ancestor) {return element.TransformToAncestor(ancestor).TransformBounds(new Rect(0,0,element.ActualWidth,element.ActualHeight));}
  internal static void Check(bool ok,string message) {if(!ok)throw new InvalidOperationException("Test failed: "+message);}
 }
 internal static class Program {
  [STAThread] static void Main(string[] args) {
   bool test=args.Length==2 && args[0]=="--self-test";
   bool render=args.Length==2 && (args[0]=="--render"||args[0].StartsWith("--render-",StringComparison.Ordinal));
   string temp=Path.Combine(Path.GetTempPath(),"NumDeck-"+Guid.NewGuid().ToString("N"));
   string config=test||render?Path.Combine(temp,"settings.json"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NumDeckStudio","settings.json");
   FileStream lease=null;
   try {
    if(!test&&!render) {
     lease=SettingsLease.TryAcquire(config);
     if(lease==null){Environment.ExitCode=2;StartupProblem("NumDeck Studio уже открыт для этих настроек. Переключись в открытое окно или закрой его перед повторным запуском.");return;}
    }
    var app=new Application();var studio=new Studio(config);
    if(test) {
     app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
     SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
     SelfTest(studio);
     File.WriteAllText(Path.ChangeExtension(args[1],"layout.txt"),studio.VerifyVisualLayouts());
     studio.VerifyWorkspaceTools();studio.VerifyEditHistory();studio.VerifyCommandActions();studio.VerifySettingsPipeline();
     File.WriteAllText(args[1],"PASS: WPF layouts and docking, independent canvas, scenario refs and 1001-item storage, tile move/cut/copy/paste/delete, library search/paging, art round-trip, stale references, instance lock, background saves, editor undo/redo, tile action presets, script execution and utilities, key sequence guards and validation.");return;
    }
    if(render) {
     if(args[0]!="--render")studio.SetupWorkspacePreview(args[0]);
     bool compact=args[0].StartsWith("--render-compact",StringComparison.Ordinal);int width=compact?760:920,height=compact?586:824;
     bool dialog=args[0]=="--render-dialog";if(dialog){width=457;height=309;}
     bool library=args[0]=="--render-library";if(library){width=535;height=608;}
     bool recorder=args[0]=="--render-recorder";if(recorder){width=510;height=334;}
     bool code=args[0]=="--render-code";if(code){width=720;height=520;}
     var content=dialog?studio.ProfileDialogPreview():library?studio.ScenarioLibraryPreview():recorder?studio.KeyRecorderPreview():code?studio.CodeEditorPreview():(FrameworkElement)studio.Window.Content;content.Width=width;content.Height=height;
     content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();
     if(args[0]=="--render-popup"){studio.PutChoicePreview();content.UpdateLayout();}
     var surface=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);surface.Render(content);
     var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(surface));using(var fs=File.Create(args[1]))png.Save(fs);return;
    }
    app.Run(studio.Window);
   }catch(Exception ex){if(test||render) {File.WriteAllText(args[1]+".error.txt",ex.ToString());Environment.ExitCode=1;} else StartupProblem(ex.Message);}
   finally {if(lease!=null)lease.Dispose();if(File.Exists(config) && test) File.Delete(config);if((test||render)&&Directory.Exists(temp))Directory.Delete(temp);}
  }
  static void StartupProblem(string error) {
   var w=new Window {Width=480,Height=200,Title="NumDeck Studio",ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen};
   var text=new TextBlock {Text="Не удалось открыть редактор.\n\n"+error,TextWrapping=TextWrapping.Wrap,Foreground=WindowFrame.Brush("#E5E5E5"),Margin=new Thickness(20)};
   w.Content=WindowFrame.Wrap(w,new ScrollViewer {Content=text},true);w.ShowDialog();
  }
  static void SelfTest(Studio studio) {
   MaterialIcons.VerifyAll();
   for(int l=0;l<2;l++) {
    var keys=Catalog.Keys(l);Studio.Check(keys.Count==(l==0?17:23),"layout count");
    var coords=new HashSet<string>();var ids=new HashSet<string>();
    foreach(var k in keys) {
     Studio.Check(ids.Add(k.Id),"duplicate key");
     for(int x=k.Col;x<k.Col+k.Wide;x++) for(int y=k.Row;y<k.Row+k.Tall;y++) Studio.Check(x<4 && y<(l==0?5:6) && coords.Add(x+":"+y),"layout overlap");
    }
    Studio.Check(coords.Count==4*(l==0?5:6),"layout coverage");
   }
   var profileNames=new HashSet<string>(StudioState.Fresh().Profiles.Select(p=>p.Name),StringComparer.OrdinalIgnoreCase);
   const string combo="Ctrl + Shift + S";ushort[] parsed;
   Studio.Check(MacroKeys.TryParse(combo,false,out parsed)&&parsed.SequenceEqual(new ushort[]{0xA2,0xA0,0x53}),"parse chord");
   List<ushort[]> sequences;
   Studio.Check(MacroKeys.KeyName(Key.LeftCtrl)=="Ctrl"&&MacroKeys.TryParse("Ctrl",true,out parsed)&&parsed[0]==0xA2,"standalone modifier recording and parsing");
   Studio.Check(MacroKeys.TrySequence("Ctrl + Alt + Shift + Win + A + S ; Ctrl + K ; Ctrl + U",out sequences)&&sequences.Count==3&&sequences[0].Length==6,"large chords and sequential chords");
   Studio.Check(!MacroKeys.TrySequence("Ctrl + K;;Ctrl + U",out sequences),"reject missing segment in sequence");
   Studio.Check(MacroKeys.TrySequence("K + Ctrl + U + Shift",out sequences)&&sequences[0].SequenceEqual(new ushort[]{0xA2,0xA0,0x4B,0x55}),"recording a modifier last still sends it before ordinary keys");
   string wideChord="Ctrl + "+String.Join(" + ",Enumerable.Range(1,15).Select(n=>"F"+n));var longSequence=String.Join(" ; ",Enumerable.Repeat(wideChord,32));
   Studio.Check(MacroKeys.TrySequence(longSequence,out sequences)&&sequences.Count==32&&sequences.All(chord=>chord.Length==16),"maximum supported sequence");
   Studio.Check(!MacroKeys.TrySequence(longSequence+" ; A",out sequences)&&!MacroKeys.TrySequence(wideChord+" + F16",out sequences),"reject chords and sequences above the limit");
   int checks=0,sent=0;var blocked=new InvalidOperationException("simulated held modifier");
   var dispatch=MacroKeys.SendSequenceAsync("Ctrl + K ; Ctrl + U ; Ctrl + S",CancellationToken.None,
    ()=>{if(++checks==2)throw blocked;},eventsToSend=>sent++);
   try {Studio.WaitForTest(dispatch);}
   catch(InvalidOperationException ex) {if(!Object.ReferenceEquals(ex,blocked))throw;}
   Studio.Check(dispatch.IsFaulted&&checks==2&&sent==1,"input guard runs before every chord and blocks further sends");
   MacroKeys.TryParse(combo,false,out parsed);
   var events=MacroKeys.Chord(parsed); var keyEvents=events.Select(e=>e.Data.K).ToArray();
   Studio.Check(events.Length==6&&keyEvents[2].Vk==0x53&&keyEvents[2].Flags==0&&keyEvents[3].Vk==0x53&&keyEvents[3].Flags==MacroKeys.Up&&keyEvents[5].Vk==0xA2,"key press and reverse release");
   Studio.Check(Marshal.SizeOf(typeof(MacroKeys.Input))==(IntPtr.Size==8?40:28),"Win32 INPUT union size");
   Studio.Check(!MacroKeys.TryParse("Ctrl + Ctrl + S",false,out parsed)&&!MacroKeys.TryParse("Ctrl + P",true,out parsed)&&!MacroKeys.TryParse("F25",true,out parsed),"reject invalid shortcuts");
   Studio.Check(MacroKeys.TryParse("Num7",true,out parsed)&&parsed[0]==0x67&&MacroKeys.TryParse("F24",true,out parsed)&&parsed[0]==0x87,"numpad and F24");
   Studio.Check(MacroKeys.Capture(Key.S,ModifierKeys.Control|ModifierKeys.Shift,false)==combo&&MacroKeys.Capture(Key.Enter,ModifierKeys.None,true)=="Enter","record key names");
   var unicode=MacroKeys.TextEvents("Ї\r\nÅ");
   Studio.Check(unicode.Length==6&&unicode[0].Data.K.Scan=='Ї'&&unicode[0].Data.K.Flags==MacroKeys.Unicode&&unicode[1].Data.K.Flags==(MacroKeys.Unicode|MacroKeys.Up)&&unicode[2].Data.K.Vk==0x0D,"Unicode typing and Enter");
   Studio.Check(!MacroKeys.AcceptTarget(IntPtr.Zero,0),"no HWND cannot receive input");
   var folder=Environment.SystemDirectory;var exe=Path.Combine(folder,"cmd.exe");
   Studio.Check(Catalog.Validate(new Step("app",exe){Arguments="/s /c exit 0",WorkingFolder=folder},profileNames)==null,"local launch fields");
   Studio.Check(Catalog.Validate(new Step("app",exe){WorkingFolder="relative"},profileNames)!=null,"invalid working folder");
   Studio.Check(Catalog.Validate(new Step("folder",folder),profileNames)==null&&Catalog.Validate(new Step("file",exe),profileNames)==null,"open local resources");
   Studio.Check(Catalog.Validate(new Step("settings","Микшер громкости"),profileNames)==null&&Catalog.Validate(new Step("settings","несуществующий раздел"),profileNames)!=null,"settings allowlist");
   Studio.Check(Catalog.Validate(new Step("press","Enter"),profileNames)==null&&Catalog.Validate(new Step("hotkey",combo),profileNames)==null,"input validation");
   Studio.Check(Catalog.Validate(new Step("web","https://example.com"),profileNames)==null,"HTTPS");
   Studio.Check(Catalog.Validate(new Step("web","file:///C:/Windows"),profileNames)!=null,"non HTTP URL");
   Studio.Check(Catalog.Validate(new Step("app","relative.exe"),profileNames)!=null,"relative EXE");
   Studio.Check(Catalog.Validate(new Step("delay","30001"),profileNames)!=null,"delay range");
   Studio.Check(Catalog.Validate(new Step("profile","Работа"),profileNames)==null,"profile validation");
   Studio.Check(Catalog.Validate(new Step("discord",""),profileNames)!=null,"placeholder blocked");
   Studio.Check(Catalog.Recipes.SelectMany(r=>r.Steps).All(s=>Catalog.Find(s.Id)!=null),"template action IDs");
   Studio.Check(Catalog.Actions.Select(a=>a.Id).Distinct().Count()==Catalog.Actions.Length,"catalog action IDs are unique");
   string[] extra={"cuttext","pasteplain","savefile","printfile","windowleft","windowright","windowmax","windowdown","clipboardhistory","emojipanel","newdesktop","tabnext","tabprev","pageback","pageforward","browserhistory","browserdownloads","bookmarkpage","pagezoomin","pagezoomout","pagezoomreset"};
   Studio.Check(extra.All(id=>Catalog.PresetKeys.ContainsKey(id)&&Catalog.SendsKeys(id)),"new tile actions are guarded keyboard presets");
   foreach(var pair in Catalog.PresetKeys) {
    var action=Catalog.Find(pair.Key);
    Studio.Check(action!=null&&action.Real&&MacroKeys.TryParse(pair.Value,false,out parsed),"runnable preset: "+pair.Key);
   }
   studio.SmokeTest();
  }
 }
}






















