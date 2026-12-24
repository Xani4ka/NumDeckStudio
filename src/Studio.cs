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

  readonly HashSet<string> expandedGroups=new HashSet<string>{Loc.T("Запуск")};
  BoardMetrics board=BoardMetrics.Fit(560,424,5);
  static readonly uint selfProcess=(uint)Process.GetCurrentProcess().Id;
  Profile Profile { get {return state.Profiles[state.Active];} }
  Slot Current { get {return mode==WorkspaceMode.Canvas?ScenarioSlot:TileSlot;} }
  TextBlock status {get {return Get<TextBlock>("Status");}}
  const string Ink="#EEEEEE",Dim="#B0B0B0",Line="#444444",Control="#2B2B2B",Panel="#2B2B2B",Glyph="#C8C8C8",Accent="#4C9AFF";
  const string DragType="NumDeck.Action";
  T Get<T>(string name) where T:class {return (T)window.FindName(name);}
  internal bool EditorReady {get;private set;}
  public Studio(string settings,StudioState preloaded=null,Exception loadError=null,bool deferEditor=false) {
   this.settings=settings;
   using(var stream=typeof(Studio).Assembly.GetManifestResourceStream("NumDeck.MainWindow.xaml")) window=Loc.LoadWindow(stream);
   buttonStyle=(Style)window.FindResource("Control"); primary=(Style)window.FindResource("Primary");
   try { if(loadError!=null)throw loadError;state=preloaded??Store.Load(settings); }
   catch(Exception ex) {
    state=StudioState.Fresh();
    try {
     File.Copy(settings,settings+".backup-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
     if(File.Exists(settings+".previous")){state=Store.Load(settings+".previous");status.Text=Loc.T("Восстановлена предыдущая копия настроек.");}
     else status.Text=Loc.T("Настройки не прочитаны. Сохранена резервная копия.");
    }catch(Exception recovery){this.settings=null;status.Text=Loc.T("Настройки не прочитаны. Сохранение отключено: ")+ex.Message+" / "+recovery.Message;}
   }
   state.SelectStartupProfile();
   debounce=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(300)};
   debounce.Tick+=async (s,e)=>{debounce.Stop();await FlushAsync();};
   window.Closing+=OnClosing;
   Get<TextBox>("ActionSearch").TextChanged+=(s,e)=>DrawCatalog();
   Get<Button>("LayoutChoice").Click+=(s,e)=>ChooseLayout();
   Get<Button>("Scenarios").Click+=(s,e)=>{if(!running)BrowseScenarios(mode==WorkspaceMode.Keys);};
   Get<Button>("RenameProfile").Click+=(s,e)=>EditProfile(false);
   Get<Button>("Simulate").Click+=(s,e)=>Simulate();
   Get<Button>("RemoveSingle").Content=Icon("close",Glyph,16);
   Get<Button>("RemoveSingle").Click+=(s,e)=>{var slot=Current;if(running||slot==null)return;int index=mode==WorkspaceMode.Canvas?slot.Steps.IndexOf(canvasSelection):slot.Steps.Count==0?-1:Math.Min(inspectorStep,slot.Steps.Count-1);if(index>=0){if(mode==WorkspaceMode.Canvas)BlockCommand(Key.Delete);else RemoveStep(slot,index);}};
   Get<Button>("RunAction").Click+=async (s,e)=>{if(running)CancelRuns();else await Run();};
   Get<Grid>("BoardHost").SizeChanged+=(s,e)=>ResizeBoard();
   Get<Grid>("Workspace").SizeChanged+=(s,e)=>{bool tight=e.NewSize.Height<640;Get<RowDefinition>("BoardToolbarRow").Height=new GridLength(tight?64:80);Get<RowDefinition>("BoardHintRow").Height=new GridLength(tight?0:24);};
   Get<Button>("Profiles").Click+=(s,e)=>ChooseProfile();
   Get<ContentControl>("SearchGlyph").Content=Icon("search",Dim,15);
   Get<Button>("Scenarios").Content=Icon("list",Glyph,18);
   Get<Button>("RenameProfile").Content=Icon("tune",Glyph,16);
   Get<Button>("Simulate").Content=IconLabel("play",Ink,Loc.T("Симуляция"));
   Get<Button>("AppSettings").Click+=(s,e)=>OpenLogonSettings();
   Get<Button>("EnableLogon").Click+=(s,e)=>ApplyLogonChoice(true);
   Get<Button>("DeclineLogon").Click+=(s,e)=>ApplyLogonChoice(null);
   InitializeJournal();if(!deferEditor)EnsureEditor();
  }
  internal void EnsureEditor(){if(EditorReady)return;EditorReady=true;InitializeWorkspace();InitializeHistory();InitCanvasCommands();DrawAll();DrawCatalog();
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
   var profiles=Get<Button>("Profiles");profiles.Content=profileContent;AutomationProperties.SetName(profiles,Loc.T("Профиль: ")+p.Name);
   var layout=new StackPanel {Orientation=Orientation.Horizontal};layout.Children.Add(Text(state.Layout==0?Loc.T("17 клавиш"):Loc.T("23 клавиши"),12));var arrow=Icon("arrow",Dim,16);arrow.Margin=new Thickness(4,0,0,0);layout.Children.Add(arrow);Get<Button>("LayoutChoice").Content=layout;
  }
  void ChooseProfile() {if(!running)ShowChoices(Get<Button>("Profiles"),ProfileChoices(),218);}
  void SwitchProfile(int index) {
   if(running || index==state.Active)return;
   profileNavigation++;state.Active=index; Changed();DrawAll(); status.Text=Loc.T("Профиль: ")+Profile.Name;SaveProfileChange();
  }
  void ChooseLayout() {
   if(running)return;var choices=new List<Choice>();
   for(int i=0;i<Catalog.Layouts.Length;i++) {int index=i;choices.Add(new Choice(Catalog.Layouts[i],"keyboard",i==state.Layout,()=>{state.Layout=index;Changed();DrawAll();}));}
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
   if(slot.AlternateScenario!=null&&slot.Steps.Count>0)return (slot.AlternateNext?"B: "+ScenarioLabel(new Step(ScenarioRef,slot.AlternateScenario)):"A: "+(!String.IsNullOrWhiteSpace(slot.Title)?slot.Title:Describe(slot.Steps[0])));
   if(slot.Steps.Count==0&&slot.HoldScenario!=null&&String.IsNullOrWhiteSpace(slot.Title))return Loc.T("Удержание")+": "+ScenarioLabel(new Step(ScenarioRef,slot.HoldScenario));
   if(slot.Steps.Count==0)return !String.IsNullOrEmpty(slot.Title)?slot.Title:slot.Icon!=null||slot.Image!=null?Loc.T("Значок"):"";
   if(!String.IsNullOrWhiteSpace(slot.Title))return slot.Title;
   var def=Catalog.Find(slot.Steps[0].Id);
   if(slot.Steps.Count==1&&slot.Steps[0].Id==ScenarioRef)return ScenarioLabel(slot.Steps[0]);
   return slot.Steps.Count>1?slot.Steps.Count+Loc.T(" шага"):def==null?Loc.T("Действие"):def.Name;
  }
  Grid TileContent(KeySpec k,Slot slot,double width,double height) {
   string label=SlotLabel(slot);bool full=label.Length>0;
   var tile=new Grid();
   string legendName=width<60?k.Id=="num"?"Num":k.Id=="back"?"Back":k.Id=="home"?Loc.T("Дом"):k.Label:k.Label;
   var legend=Text(legendName,10,full?"#9B9B9B":"#B0B0B0");legend.VerticalAlignment=VerticalAlignment.Top;legend.HorizontalAlignment=HorizontalAlignment.Left;tile.Children.Add(legend);
   if(full) {
    bool showTitle=height>=54;
    tile.RowDefinitions.Add(new RowDefinition {Height=new GridLength(12)});tile.RowDefinitions.Add(new RowDefinition());
    if(showTitle)tile.RowDefinitions.Add(new RowDefinition {Height=new GridLength(13)});
    var def=slot.Steps.Count>0?Catalog.Find(slot.Steps[0].Id):null;
    double size=Math.Min(30,Math.Max(8,height-12-12-(showTitle?13:0)));
    double scale=ArtScale(slot.IconScale);bool large=scale>1;
    if(large)size=Math.Min(Math.Min(width-14,height-12),size*scale);else size*=scale;
    var icon=ArtGlyph(slot.Icon,slot.Image,def==null||slot.Steps.Count>1?"layers":def.Icon,Ink,size);
    Grid.SetRow(icon,large?0:1);if(large){Grid.SetRowSpan(icon,showTitle?3:2);System.Windows.Controls.Panel.SetZIndex(legend,1);legend.Background=B("#212121");}tile.Children.Add(icon);
    if(showTitle){var text=Text(label,11,Ink);text.HorizontalAlignment=HorizontalAlignment.Center;if(large)text.Background=B("#212121");text.MaxWidth=Math.Max(12,width-14);Grid.SetRow(text,2);tile.Children.Add(text);}
   }
   return tile;
  }
  void PaintKeys() {
   int count=0;
   foreach(var k in keys) {
    Slot slot;Profile.Slots.TryGetValue(k.Id,out slot);
    string label=SlotLabel(slot);if(slot!=null&&(slot.Steps.Count>0||slot.HoldScenario!=null))count++;
    var button=keyButtons[k.Id];bool focus=selected==k.Id;
    button.Background=B("#212121");button.BorderBrush=B(focus?Accent:"#505050");button.BorderThickness=new Thickness(2);
    button.Content=TileContent(k,slot,k.Wide*board.PitchWidth-BoardMetrics.Gap,k.Tall*board.PitchHeight-BoardMetrics.Gap);
    AutomationProperties.SetName(button,Loc.T("Клавиша ")+k.Label+(label.Length>0?": "+label:Loc.T(", пусто")));button.ToolTip=label.Length>0?k.Label+" · "+label:k.Label+Loc.T(" · без назначения");
   }
   Get<TextBlock>("Used").Text=count==0?Loc.T("Выбери клавишу и добавь действие справа"):count+Loc.T(" из ")+keys.Count+Loc.T(" клавиш настроено");
  }
  void Select(string id,bool update) {
   if(running)return;
   selected=id;if(update){PaintKeys();if(mode==WorkspaceMode.Canvas){DrawCanvas();graphScroll.ScrollToHome();}DrawInspector();}
  }
  Button SidebarRow(FrameworkElement content,Action click,double height,Thickness padding) {
   var b=Btn(content,click);b.Style=(Style)window.FindResource("ActionRow");b.Height=height;b.Padding=padding;return b;
  }
  static string CategoryIcon(string id){return id==Loc.T("Мои сценарии")?"library-shelf":id==Loc.T("Сценарии")?"steps-list":id==Loc.T("Логика")?"fork":id==Loc.T("Код и команды")?"terminal":id==Loc.T("Окна и система")?"monitor":id==Loc.T("Браузер")?"globe":id==Loc.T("Медиа")?"music":id==Loc.T("Ввод")?"keyboard":id==Loc.T("Буфер и файлы")?"clipboard":"launch";}
  void DrawCatalog() {
   var list=Get<StackPanel>("ActionList");list.Children.Clear();
   var filter=Get<TextBox>("ActionSearch").Text.Trim();bool search=filter.Length>0;
   var items=Catalog.Actions.Where(a=>(a.Name+" "+a.Group+" "+a.Hint).IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
   Get<TextBlock>("CatalogCount").Text=items.Count+" / "+Catalog.Actions.Length+Loc.T(" действий");
   if(!VerticalCatalog){DrawPalette(items,search);return;}
   string library=Loc.T("Мои сценарии");bool showLibrary=!search||(library+" "+Loc.T("Библиотека сценариев")).IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0;
   if(items.Count==0&&!showLibrary){var empty=Wrap(Loc.T("Ничего не найдено"));empty.Margin=new Thickness(16,12,16,12);list.Children.Add(empty);}
   var byGroup=items.ToLookup(a=>a.Group);
   foreach(string id in byGroup.Select(g=>g.Key).Concat(showLibrary?new[]{library}:new string[0])) {
    var group=byGroup[id];bool personal=id==library;bool expanded=search||expandedGroups.Contains(id);
    var header=new Grid();header.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(18)});header.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(32)});header.ColumnDefinitions.Add(new ColumnDefinition());
    var arrow=Icon("down",Dim,16);
    arrow.RenderTransformOrigin=new Point(.5,.5);var rotation=new RotateTransform(expanded?0:-90);arrow.RenderTransform=rotation;
    header.Children.Add(arrow);
    string groupIcon=CategoryIcon(id);
    var glyph=Icon(groupIcon,Glyph,22);Grid.SetColumn(glyph,1);header.Children.Add(glyph);
    var groupTitle=new StackPanel{VerticalAlignment=VerticalAlignment.Center};groupTitle.Children.Add(Text(id,13,Ink,true));
    if(!personal&&group.All(a=>!a.Real))groupTitle.Children.Add(Text(Loc.T("◇  Только симуляция"),10,Dim));Grid.SetColumn(groupTitle,2);header.Children.Add(groupTitle);
    var rows=new StackPanel{ClipToBounds=true,Tag=id};
    var b=SidebarRow(header,null,42,new Thickness(10,0,12,0));b.Background=B("#292929");
    Action label=()=>AutomationProperties.SetName(b,id+(expanded?Loc.T(", раскрыто"):Loc.T(", свёрнуто")));label();
    list.Children.Add(new Border {Child=b,BorderThickness=new Thickness(0,0,0,1),BorderBrush=B("#222222")});list.Children.Add(rows);
    Action fill=()=>{if(rows.Children.Count>0)return;
    if(personal){var row=SidebarRow(IconLabel("library-shelf",Glyph,Loc.T("Библиотека сценариев")),OpenPersonalLibrary,32,new Thickness(31,0,12,0));rows.Children.Add(row);return;}
    foreach(var a in group) {
     var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(26)});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(16)});
     row.Children.Add(Icon(a.Icon,Glyph,19));var name=Text(a.Name,12);Grid.SetColumn(name,1);row.Children.Add(name);
     if(!a.Real){var mark=Text("◇",12,Dim);Grid.SetColumn(mark,2);row.Children.Add(mark);}
     var action=SidebarRow(row,()=>AddStep(a),32,new Thickness(31,0,12,0));
     AutomationProperties.SetName(action,Loc.T("Добавить: ")+a.Name);action.ToolTip=a.Name+(a.Real?Loc.T(" · добавить на выбранную клавишу"):Loc.T(" · пока только симуляция"));
     EnableActionDrag(action,a);
     rows.Children.Add(action);
    }};
    if(expanded)fill();rows.Height=expanded?rows.Children.Count*32:0;rows.IsEnabled=expanded;
    b.Click+=(sender,e)=>{if(search)return;expanded=!expanded;if(expanded){expandedGroups.Add(id);fill();}else expandedGroups.Remove(id);
     label();rows.IsEnabled=expanded;Transition(rows,FrameworkElement.HeightProperty,rows.Height,expanded?rows.Children.Count*32:0,rows.IsVisible,170);
     Transition(rotation,RotateTransform.AngleProperty,rotation.Angle,expanded?0:-90,b.IsVisible,145);
    };
   }

  }
  void OpenPersonalLibrary(){if(!running)BrowseScenarios(mode==WorkspaceMode.Keys);}
  void AddStep(ActionDef a,Point? position=null,int? at=null,bool addElse=false) {
   if(running)return;
   var slot=Current;
   if(slot==null&&mode==WorkspaceMode.Canvas){status.Text=Loc.T("Сначала создай или открой сценарий.");return;}
   bool fork=mode==WorkspaceMode.Canvas&&BlockLogic.IsCondition(a.Id);
   if(slot!=null&&slot.Steps.Count+(fork?3:1)+(addElse?1:0)>24){status.Text=mode==WorkspaceMode.Canvas?Loc.T("До 24 шагов в сценарии."):Loc.T("До 24 шагов на клавишу.");return;}
   RecordEdit(Loc.T("Добавить «")+a.Name+Loc.T("»"));
   if(slot==null)Profile.Slots[selected]=slot=new Slot();
   var step=a.Make();if(step.Id=="profile")step.Value=Loc.ResolveDefaultProfile(step.Value,state.Profiles,Profile.Name);
   if(mode==WorkspaceMode.Canvas&&!fork&&branches==null&&(position.HasValue||slot.Steps.Any(x=>x.CanvasX.HasValue||x.CanvasY.HasValue))) {
    PinPositions(slot);PlaceNewStep(slot,step,position??DefaultStepPosition(slot.Steps.Count));
   }
   int index=at.HasValue?Math.Max(0,Math.Min(slot.Steps.Count,at.Value)):slot.Steps.Count;if(!at.HasValue&&!position.HasValue&&mode==WorkspaceMode.Canvas&&branches!=null&&canvasSelection!=null&&(BlockLogic.IsCondition(canvasSelection.Id)||canvasSelection.Id==BlockLogic.Else||slot.Steps.IndexOf(canvasSelection)<slot.Steps.Count-1))index=slot.Steps.IndexOf(canvasSelection)+1;
   if(addElse)slot.Steps.Insert(index++,new Step(BlockLogic.Else,""));
   slot.Steps.Insert(index,step);
   if(fork){slot.Steps.Insert(index+1,new Step(BlockLogic.Else,""));slot.Steps.Insert(index+2,new Step(BlockLogic.End,""));}
   inspectorSlot=slot;inspectorStep=index;
   Changed();PaintKeys();
   if(mode==WorkspaceMode.Canvas){canvasSlot=slot;canvasSelection=step;DrawCanvas();}
   DrawInspector();FadeIn(Get<StackPanel>("Inspector"));status.Text=Loc.T("Добавлено: ")+a.Name;
  }
  Slot inspectorSlot;
  int inspectorStep;
  void DrawInspector() {
   var pane=Get<StackPanel>("Inspector");pane.Children.Clear();
   var summary=Get<StackPanel>("InspectorSummary");summary.Children.Clear();
   bool scenario=mode==WorkspaceMode.Canvas;
   var scroller=Get<ScrollViewer>("InspectorScroll");Grid.SetColumn(scroller,scenario?0:1);Grid.SetColumnSpan(scroller,scenario?2:1);Grid.SetRow(scroller,!scenario&&narrowInspector?1:0);Grid.SetRowSpan(scroller,scenario?2:1);
   Get<StackPanel>("InspectorSummaryWrap").Visibility=scenario?Visibility.Collapsed:Visibility.Visible;
   double inset=narrowInspector?12:24;scroller.Margin=new Thickness(scenario?inset:narrowInspector?12:0,0,0,0);
   var k=keys.First(x=>x.Id==selected);var slot=Current;bool action=slot!=null&&slot.Steps.Count>0;
   if(inspectorSlot!=slot){inspectorSlot=slot;inspectorStep=0;}
   if(action)inspectorStep=Math.Min(inspectorStep,slot.Steps.Count-1);
   int canvasIndex=action&&mode==WorkspaceMode.Canvas?Math.Max(0,slot.Steps.IndexOf(canvasSelection)):-1;
   int stepIndex=canvasIndex>=0?canvasIndex:inspectorStep;
   var first=action?Catalog.Find(slot.Steps[stepIndex].Id):null;
   Get<TextBlock>("InspectorHeading").Text=mode==WorkspaceMode.Canvas?Loc.T("Параметры сценария"):Loc.T("Клавиша ")+k.Label+Loc.T("  /  Настройка");
   var delete=Get<Button>("RemoveSingle");delete.Visibility=action&&mode==WorkspaceMode.Canvas?Visibility.Visible:Visibility.Collapsed;delete.IsEnabled=!running&&(mode!=WorkspaceMode.Canvas||allBlocks||branches==null||canvasSelection==null||!Marker(canvasSelection));
   Get<Button>("Simulate").IsEnabled=action&&!running;
   var steps=ExpandSteps(slot).ToList();
   var run=Get<Button>("RunAction");run.Content=running?Loc.T("Стоп"):Loc.T("Выполнить…");run.IsEnabled=running||action&&steps.Count>0&&steps.All(IsRunnableStep);
   RefreshHistory();
   var caption=Get<TextBlock>("TestCaption");caption.Text=running?Loc.T("Выполняется…"):action&&!run.IsEnabled?Loc.T("Только симуляция"):action&&steps.Any(s=>Catalog.SendsKeys(s.Id))?Loc.T("Ввод в другое окно"):"";
   caption.Visibility=caption.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
   var preview=new Border {Width=80,Height=68,Padding=new Thickness(5,4,5,4),HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Background=B("#212121"),BorderBrush=B("#505050"),Child=TileContent(k,slot,80,68)};
   if(mode==WorkspaceMode.Keys) {
    var art=Btn(Icon("grid",Glyph,15),EditKeyArt);art.Height=26;art.Width=24;art.Padding=new Thickness(3);art.ToolTip=Loc.T("Значок или картинка…");art.IsEnabled=!running;AutomationProperties.SetName(art,Loc.T("Значок или картинка"));
    if(!narrowInspector){var tileArt=new DockPanel {LastChildFill=false};DockPanel.SetDock(preview,Dock.Left);tileArt.Children.Add(preview);art.VerticalAlignment=VerticalAlignment.Bottom;art.Margin=new Thickness(2,0,0,0);tileArt.Children.Add(art);summary.Children.Add(tileArt);}
    else {art.HorizontalAlignment=HorizontalAlignment.Left;summary.Children.Add(art);}
   }
   if(mode==WorkspaceMode.Keys&&slot!=null&&slot.HoldScenario!=null){
    var hold=Btn(IconLabel("clock",Glyph,Loc.T("Удержание")+": "+ScenarioLabel(new Step(ScenarioRef,slot.HoldScenario))+" · "+HoldThreshold(slot)+" "+Loc.T("мс")),()=>EditHold(selected));hold.IsEnabled=!running;hold.HorizontalAlignment=HorizontalAlignment.Left;hold.Margin=new Thickness(0,0,0,5);pane.Children.Add(hold);
   }
   if(scenario&&caption.Text.Length>0)pane.Children.Add(Wrap(caption.Text,11,Dim));
   if(!action) {
    pane.Children.Add(Text(mode==WorkspaceMode.Canvas?slot==null?Loc.T("Нет открытого сценария"):Loc.T("Добавь первый шаг"):slot!=null&&slot.HoldScenario!=null?Loc.T("Короткое нажатие не назначено"):Loc.T("Нет назначения"),13,Ink,true));
    var help=Wrap(mode==WorkspaceMode.Canvas?Loc.T("Действия можно перетаскивать на рабочее поле."):Loc.T("Выбери действие справа или перетащи его на клавишу."));help.Margin=new Thickness(0,4,0,12);pane.Children.Add(help);
    var templates=Btn(IconLabel("list",Glyph,mode==WorkspaceMode.Canvas?Loc.T("Мои сценарии"):Loc.T("Добавить сценарий")),()=>BrowseScenarios(mode==WorkspaceMode.Keys));templates.HorizontalAlignment=HorizontalAlignment.Left;templates.Height=28;templates.Padding=new Thickness(8,0,8,0);pane.Children.Add(templates);
   }
   if(slot!=null) {
    var field=Text(mode==WorkspaceMode.Canvas?Loc.T("Название"):Loc.T("Подпись"),11,Dim);field.Margin=new Thickness(0,6,0,2);if(!scenario)summary.Children.Add(field);
    var name=new TextBox {Text=slot.Title??"",Height=28,MaxLength=mode==WorkspaceMode.Canvas?80:40,IsEnabled=!running};AutomationProperties.SetName(name,mode==WorkspaceMode.Canvas?Loc.T("Название сценария"):Loc.T("Подпись на плитке"));if(scenario){var row=EditField(Loc.T("Название"),name,null);row.Margin=new Thickness(13,0,13,8);pane.Children.Insert(0,row);}else summary.Children.Add(name);
    TrackTextEdit(name);name.TextChanged+=(s,e)=>{RecordEdit(mode==WorkspaceMode.Canvas?Loc.T("Название сценария"):Loc.T("Подпись клавиши"),name);slot.Title=name.Text;Changed();PaintKeys();preview.Child=TileContent(k,slot,80,68);if(mode==WorkspaceMode.Canvas){canvasTitle.Text=String.IsNullOrWhiteSpace(slot.Title)?Loc.T("Без названия"):slot.Title;canvasTitle.ToolTip=canvasTitle.Text;}};
   }
   if(action) {
    if(mode==WorkspaceMode.Keys)TileChain(pane,slot,stepIndex);else {
    var section=new StackPanel {Margin=new Thickness(0,0,0,2)};
    var title=Text(first==null?Loc.T("Неизвестное действие"):first.Name,14,Ink,true);title.Margin=new Thickness(0,0,0,6);if(slot.Steps.Count>1){var header=new WrapPanel();title.VerticalAlignment=VerticalAlignment.Center;title.Margin=new Thickness(0,0,12,0);header.Children.Add(title);header.Children.Add(StepOrder(slot,stepIndex));section.Children.Add(header);}else section.Children.Add(title);
    section.Children.Add(StepEditor(slot,stepIndex,true));
    pane.Children.Add(Card(section,"#303030","#414141",12));}
    if(mode==WorkspaceMode.Keys){var link=Btn(IconLabel("layers",Glyph,Loc.T("Добавить сценарий…")),()=>BrowseScenarios(true));link.MinHeight=28;link.Padding=new Thickness(8,2,8,2);link.IsEnabled=!running;link.HorizontalAlignment=HorizontalAlignment.Left;link.Margin=new Thickness(0,7,0,0);pane.Children.Add(link);}
   }

  }
  void RemoveStep(Slot slot,int index) {if(running||index<0||index>=slot.Steps.Count)return;RecordEdit(Loc.T("Удалить шаг"));slot.Steps.RemoveAt(index);Changed();PaintKeys();if(mode==WorkspaceMode.Canvas)DrawCanvas();DrawInspector();}
  FrameworkElement StepEditor(Slot slot,int i,bool singleView=false) {
   var step=slot.Steps[i];var def=Catalog.Find(step.Id);var body=new StackPanel();var bar=new DockPanel {LastChildFill=true};
   if(slot.Steps.Count>1&&!singleView) {
   var commands=new StackPanel {Orientation=Orientation.Horizontal};DockPanel.SetDock(commands,Dock.Right);
   if(slot.Steps.Count>1) {
    var up=SmallButton(Icon("up",Glyph,15),Loc.T("Выше"),()=>Move(slot,i,i-1));up.IsEnabled=!running&&CanShift(slot,i,i-1);commands.Children.Add(up);
    var down=SmallButton(Icon("down",Glyph,15),Loc.T("Ниже"),()=>Move(slot,i,i+1));down.IsEnabled=!running&&CanShift(slot,i,i+1);commands.Children.Add(down);
   }
   var remove=SmallButton(Icon("close",Glyph,14),Loc.T("Убрать шаг"),()=>RemoveStep(slot,i));remove.IsEnabled=!running;commands.Children.Add(remove);bar.Children.Add(commands);
   bar.Children.Add(Text((i+1)+". "+(def==null?Loc.T("Неизвестный шаг"):def.Name),11,Ink,true));body.Children.Add(bar);
   }
   WrapPanel actions=null;
   if(mode==WorkspaceMode.Canvas){actions=new WrapPanel {Margin=new Thickness(0,8,0,0)};
    if(branches!=null&&BlockLogic.IsCondition(step.Id)){Button route=null;route=FieldButton(Loc.T("Добавить маршрут"),()=>ShowChoices(route,Catalog.Actions.Where(x=>BlockLogic.IsCondition(x.Id)).Select(x=>new Choice(x.Name,x.Icon,false,()=>AddRoute(step,x))),235));actions.Children.Add(route);}
    var pause=FieldButton(Loc.T("Добавить задержку"),()=>AddStep(Catalog.Find("delay"),null,i+1));actions.Children.Add(pause);
   }
   if(mode==WorkspaceMode.Canvas&&!Marker(step)&&!BlockLogic.IsCondition(step.Id))actions.Children.Add(FieldButton(step.Detached?Loc.T("Подключить блок"):Loc.T("Отсоединить блок"),()=>ToggleBlock(step)));

   if(def!=null&&!def.Real) {var demo=Text(Loc.T("◇  Только симуляция"),10,Dim);demo.Margin=new Thickness(0,2,0,0);body.Children.Add(demo);}
   string shortcut;
   if(Catalog.PresetKeys.TryGetValue(step.Id??"",out shortcut)) {
    body.Children.Add(Wrap(Loc.T("Сочетание: ")+shortcut,12,Ink));
    var info=Wrap(step.Id=="pasteplain"?Loc.T("Работает в приложениях, где поддерживается вставка без форматирования."):Loc.T("Отправляется при ручном запуске в выбранное окно."),11,Dim);
    info.Margin=new Thickness(0,4,0,0);body.Children.Add(info);
   }
   if(step.Id==ScenarioRef) {
    var target=FindScenario(step.Value);var assignment=new WrapPanel {Margin=new Thickness(0,6,0,0)};var label=Wrap(ScenarioLabel(step),13,Ink);label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(0,0,12,0);assignment.Children.Add(label);
    if(target!=null){var edit=Btn(Loc.T("Открыть сценарий"),()=>OpenScenario(target));edit.MinHeight=28;edit.Padding=new Thickness(8,2,8,2);assignment.Children.Add(edit);}body.Children.Add(assignment);
   }
   if(step.Id=="delay")body.Children.Add(DelayEditor(step));
   else if(AppWindow.TargetStep(step.Id)){body.Children.Add(TargetEditor(step));if(step.Id==WaitWindow){var label=Loc.T("Тайм-аут: от 1 до 120 секунд.");body.Children.Add(EditField(label,NewField(label,step.Timeout??"10",v=>step.Timeout=v),null));}}
   else if(CommandActions.IsCommand(step.Id)) body.Children.Add(CommandEditor(step,def));
   else if(UtilityActions.IsUtility(step.Id)) body.Children.Add(UtilityEditor(step,def));
   else if(def!=null && def.Hint.Length>0) {
    if(step.Id=="builtin"||step.Id=="settings"||step.Id=="profile") {
     var choices=step.Id=="builtin"?Catalog.Builtins:step.Id=="settings"?Catalog.Settings:state.Profiles.Select(p=>p.Name).ToArray();
     var pick=Btn(Text(String.IsNullOrWhiteSpace(step.Value)?Loc.T("Выбрать…"):Loc.ValueLabel(step.Id,step.Value),12),null);pick.Height=32;pick.IsEnabled=!running;pick.HorizontalContentAlignment=HorizontalAlignment.Left;
     AutomationProperties.SetName(pick,def.Hint+": "+Loc.ValueLabel(step.Id,step.Value));
     pick.Click+=(s,e)=>{
      var options=choices.Select(value=>new Choice(Loc.ValueLabel(step.Id,value),null,value==step.Value,()=>{if(value==step.Value)return;RecordEdit(Loc.T("Параметр: ")+def.Hint);step.Value=value;pick.Content=Text(Loc.ValueLabel(step.Id,value),12);AutomationProperties.SetName(pick,def.Hint+": "+Loc.ValueLabel(step.Id,value));Changed();RefreshNodeValue(step);}));
      ShowChoices(pick,options,Math.Max(185,pick.ActualWidth));
     };
     body.Children.Add(EditField(def.Hint,pick,null));
    } else {
     var input=NewField(def.Hint,step.Value,value=>{step.Value=value;RefreshNodeValue(step);},step.Id=="type"||step.Id=="clip");
     if(step.Id=="hotkey")input.MaxLength=8192;
     Button accessory=null;
     switch(step.Id) {
      case OpenOrShow:accessory=FieldButton(Loc.T("Обзор"),()=>PickPath(input,false,true));break;
      case "app": case "file":
       accessory=FieldButton(Loc.T("Обзор"),()=>PickPath(input,false,step.Id=="app",shortcutsAllowed:step.Id=="app"));break;
      case "folder": accessory=FieldButton(Loc.T("Обзор"),()=>PickPath(input,true));break;
      case "press": case "hotkey": accessory=CaptureButton(input,step.Id=="press");break;
     }
     body.Children.Add(EditField(def.Hint,input,accessory));
     if(step.Id=="press"||step.Id=="hotkey") {
      var hint=Wrap("",11,Dim);hint.Margin=new Thickness(0,5,0,0);body.Children.Add(hint);
      Action validate=()=>{
       bool single=step.Id=="press";ushort[] keys;List<ushort[]> chords;
       bool valid=single?MacroKeys.TryParse(input.Text,true,out keys):MacroKeys.TrySequence(input.Text,out chords);
       hint.Text=valid?(single?Loc.T("Левые и правые клавиши различаются: LeftCtrl и RightCtrl."):Loc.T("«+» соединяет клавиши, «;» разделяет сочетания.")):(single?Loc.T("Введи одну клавишу, например Ctrl."):Loc.T("Пример: Ctrl + K ; Ctrl + U. Убери повторы клавиш внутри сочетания."));
       hint.Foreground=B(valid?Dim:"#F2BF8D");AutomationProperties.SetHelpText(input,hint.Text);
      };
      input.TextChanged+=(s,e)=>validate();validate();
     }
    }
    if(step.Id=="app") {
     var args=NewField(Loc.T("Аргументы"),step.Arguments,value=>step.Arguments=value);
     body.Children.Add(EditField(Loc.T("Аргументы"),args,null));
     var folder=NewField(Loc.T("Рабочая папка"),step.WorkingFolder,value=>step.WorkingFolder=value);
     body.Children.Add(EditField(Loc.T("Рабочая папка"),folder,FieldButton(Loc.T("Обзор"),()=>PickPath(folder,true))));
    }
   }
   if(actions!=null){foreach(FrameworkElement control in actions.Children)control.Margin=new Thickness(0,0,8,4);body.Children.Add(actions);}
   if(slot.Steps.Count==1||singleView)return body;
   return new Border {Child=body,BorderBrush=B(Line),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,0,0,8),Margin=new Thickness(0,0,0,8)};
  }
  StackPanel StepOrder(Slot slot,int i){var order=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};order.Children.Add(Text(Loc.T("Шаг ")+(i+1)+Loc.T(" из ")+slot.Steps.Count,11,Dim));var up=SmallButton(Icon("up",Glyph,15),Loc.T("Выше"),()=>Move(slot,i,i-1));up.IsEnabled=!running&&CanShift(slot,i,i-1);order.Children.Add(up);var down=SmallButton(Icon("down",Glyph,15),Loc.T("Ниже"),()=>Move(slot,i,i+1));down.IsEnabled=!running&&CanShift(slot,i,i+1);order.Children.Add(down);return order;}
  TextBox NewField(string title,string value,Action<string> update,bool multiline=false) {
   var box=new TextBox {Text=value??"",Height=multiline?64:28,IsEnabled=!running,FontSize=12,MaxLength=4096,AcceptsReturn=multiline,TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,ToolTip=title};
   if(multiline)box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
   AutomationProperties.SetName(box,title);TrackTextEdit(box);
   box.TextChanged+=(s,e)=>{RecordEdit(Loc.T("Параметр: ")+title,box);update(box.Text);Changed();};return box;
  }
  Grid EditField(string title,Control input,Button accessory) {
   var field=new Grid {Margin=new Thickness(0,narrowInspector?8:4,0,0)};
   field.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(narrowInspector?0:112)});
   field.ColumnDefinitions.Add(new ColumnDefinition());field.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
   string shortTitle=title.StartsWith(Loc.T("Миллисекунды"),StringComparison.Ordinal)?Loc.T("Задержка (мс)"):title.StartsWith(Loc.T("Например Ctrl"),StringComparison.Ordinal)?Loc.T("Комбинация"):title;
   var label=Text(shortTitle,11,Dim);label.Margin=new Thickness(0,0,8,0);label.ToolTip=title;field.Children.Add(label);
   Grid.SetColumn(input,1);field.Children.Add(input);
   if(accessory!=null) {Grid.SetColumn(accessory,2);field.Children.Add(accessory);}
   if(narrowInspector) {
    field.RowDefinitions.Add(new RowDefinition {Height=new GridLength(19)});field.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
    Grid.SetColumn(label,1);Grid.SetColumnSpan(label,2);Grid.SetRow(input,1);if(accessory!=null)Grid.SetRow(accessory,1);
   }
   if(mode==WorkspaceMode.Canvas){var host=new Grid();host.ColumnDefinitions.Add(new ColumnDefinition{MaxWidth=720});host.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});host.Children.Add(field);return host;}
   return field;
  }
  Button FieldButton(string name,Action action) {
   var button=Btn(Text(name,11),action);button.Height=28;button.MinWidth=64;button.Margin=new Thickness(8,0,0,0);button.Padding=new Thickness(8,0,8,0);button.IsEnabled=!running;return button;
  }
  Button CaptureButton(TextBox input,bool single) {return FieldButton(Loc.T("Записать"),()=>RecordKeys(input,single));}
  Button SmallButton(FrameworkElement content,string tip,Action click) {
   var b=Btn(content,click);b.MinWidth=24;b.Height=24;b.Padding=new Thickness(4,0,4,0);b.Margin=new Thickness(4,0,0,0);b.ToolTip=tip;AutomationProperties.SetName(b,tip);return b;
  }
  void Move(Slot slot,int from,int to) {
   if(running||from==to||from<0||from>=slot.Steps.Count||to<0||to>=slot.Steps.Count)return;
   if(!CanShift(slot,from,to))return;
   RecordEdit(Loc.T("Изменить порядок шагов"));
   if(mode==WorkspaceMode.Canvas&&branches!=null){var list=slot.Steps;int count=GroupSize(list,from);var group=list.GetRange(from,count);list.RemoveRange(from,count);list.InsertRange(Math.Min(to,list.Count),group);CanvasEditDone(group[0]);return;}
   if(mode==WorkspaceMode.Canvas)PinPositions(slot);
   var moving=slot.Steps[from];slot.Steps.RemoveAt(from);slot.Steps.Insert(to,moving);inspectorStep=to;Changed();PaintKeys();if(mode==WorkspaceMode.Canvas)DrawCanvas();DrawInspector();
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
  bool RemoveProfile(Profile target) {
   if(running||target==null||state.Profiles.Count<=1)return false;
   int idx=state.Profiles.IndexOf(target);if(idx<0)return false;
   RecordEdit(Loc.T("Удалить профиль"));
   state.Profiles.RemoveAt(idx);
   if(state.Active==idx)state.Active=Math.Min(idx,state.Profiles.Count-1);
   else if(state.Active>idx)state.Active--;
   Changed();DrawAll();status.Text=Loc.T("Профиль удалён: ")+target.Name;
   return true;
  }
  async void DeleteProfileWithConfirm(Profile target,Window owner=null) {
   if(running||target==null||state.Profiles.Count<=1)return;
   if(!Ask(Loc.T("Удалить профиль"),String.Format(Loc.T("Удалить профиль «{0}»? Все его назначения клавиш будут удалены."),target.Name),Loc.T("Удалить"),owner))return;
   if(!RemoveProfile(target))return;
   var error=await CommitProfileChange();
   if(error!=null)status.Text=Loc.T("Не удалось сохранить: ")+error.Message;
  }
  void EditProfile(bool add,Profile target=null) {if(!running)BuildProfileDialog(add,target).ShowDialog();}
  Window BuildProfileDialog(bool add,Profile target=null) {
   var edited=target??Profile;ArtDraft profileDraft=null;
   var parts=TupleDialog(add?Loc.T("Новый профиль"):Loc.T("Настройки профиля"),457,309);var dialog=parts.Item1;var body=parts.Item2;
   string old=edited.Name,icon=add?"layers":edited.Icon,image=add?null:edited.Image;
   body.Children.Add(Wrap(add?Loc.T("Профиль хранит отдельный набор назначений."):Loc.T("Новое имя обновится и в шагах переключения профиля.")));
   var input=new TextBox {Text=add?"":old,Margin=new Thickness(0,10,0,0),MaxLength=25};AutomationProperties.SetAutomationId(input,"ProfileName");AutomationProperties.SetName(input,Loc.T("Имя профиля"));body.Children.Add(input);
   var artRow=new DockPanel {Margin=new Thickness(0,10,0,0)};body.Children.Add(artRow);
   var pic=new Border {Width=40,Height=40,Background=B("#373737"),Margin=new Thickness(0,0,9,0),CornerRadius=new CornerRadius(6),Child=ArtGlyph(icon,image,"layers",Glyph,28)};
   DockPanel.SetDock(pic,Dock.Left);artRow.Children.Add(pic);
   var customize=Btn(Loc.T("Изменить значок…"),()=>EditArt(icon,image,"layers",(chosen,loaded,draft)=>{icon=chosen;image=loaded;profileDraft=draft;pic.Child=DraftGlyph(icon,image,"layers",Glyph,28,draft);},dialog,profileDraft));
   customize.Height=30;customize.HorizontalAlignment=HorizontalAlignment.Left;artRow.Children.Add(customize);
   var feedback=Wrap("",11,"#EEEEEE");feedback.Margin=new Thickness(0,5,0,0);body.Children.Add(feedback);
   bool applied=false;
   var save=Btn(add?Loc.T("Создать"):Loc.T("Сохранить"),async ()=>{
    if(!applied){
    string name=input.Text.Trim();
    if(name.Length==0) {feedback.Text=Loc.T("Введи имя профиля.");return;}
    if(state.Profiles.Any(p=>(add || p!=edited)&&String.Equals(name,p.Name,StringComparison.OrdinalIgnoreCase))) {feedback.Text=Loc.T("Такой профиль уже есть.");return;}
    if(!add&&name==edited.Name&&(icon??"layers")==edited.Icon&&image==edited.Image){dialog.Close();return;}
    try{CommitArt(profileDraft);}catch(Exception ex){feedback.Text=ex.Message;return;}
    RecordEdit(add?Loc.T("Создать профиль"):Loc.T("Настроить профиль"));
    if(add) {state.Profiles.Add(new Profile(name,icon??"layers",Catalog.Violet) {Image=image});state.Active=state.Profiles.Count-1;}
    else {edited.Name=name;edited.Icon=icon??"layers";edited.Image=image;RenameProfileTargets(old,name);}
    Changed();DrawAll();status.Text=Loc.T("Профиль: ")+Profile.Name;applied=true;input.IsEnabled=false;customize.IsEnabled=false;
    }
    dialog.IsEnabled=false;var error=await CommitProfileChange();if(!dialog.IsVisible)return;dialog.IsEnabled=true;
    if(error!=null){feedback.Text=Loc.T("Не удалось сохранить: ")+error.Message;return;}dialog.Close();
   },true);
   var footer=new DockPanel {Margin=new Thickness(0,6,0,0)};
   if(!add){
    var remove=Btn(Loc.T("Удалить"),async ()=>{
     if(state.Profiles.Count<=1)return;
     if(!Ask(Loc.T("Удалить профиль"),String.Format(Loc.T("Удалить профиль «{0}»? Все его назначения клавиш будут удалены."),edited.Name),Loc.T("Удалить"),dialog))return;
     if(!RemoveProfile(edited))return;
     dialog.IsEnabled=false;var error=await CommitProfileChange();if(!dialog.IsVisible)return;dialog.IsEnabled=true;
     if(error!=null){feedback.Text=Loc.T("Не удалось сохранить: ")+error.Message;return;}dialog.Close();
    });
    remove.Height=30;remove.IsEnabled=state.Profiles.Count>1;
    remove.ToolTip=state.Profiles.Count>1?Loc.T("Удалить профиль"):Loc.T("Нельзя удалить последний профиль");
    DockPanel.SetDock(remove,Dock.Left);footer.Children.Add(remove);
   }
   var row=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
   var cancel=Btn(Loc.T("Отмена"),()=>dialog.Close());cancel.Height=30;row.Children.Add(cancel);save.Height=30;save.Margin=new Thickness(8,0,0,0);save.IsDefault=true;AutomationProperties.SetAutomationId(save,"ProfileSave");row.Children.Add(save);
   DockPanel.SetDock(row,Dock.Right);footer.Children.Add(row);body.Children.Add(footer);
   dialog.ContentRendered+=(s,e)=>{input.Focus();input.SelectAll();};return dialog;
  }
  void ShowRecipes(bool assign) {
   if(running)return;
   var parts=TupleDialog(Loc.T("Шаблоны сценариев"),785,600);var dialog=parts.Item1;var body=parts.Item2;
   var detail=Wrap(assign?Loc.T("Из шаблона будет создан отдельный сценарий и добавлен на плитку «")+keys.First(x=>x.Id==selected).Label+Loc.T("»."):Loc.T("Из шаблона будет создан новый сценарий. Открытый сценарий не изменится."),12);detail.Margin=new Thickness(0,0,0,13);body.Children.Add(detail);
   var grid=new UniformGrid {Columns=3};body.Children.Add(grid);
   foreach(var recipe in Catalog.Recipes) {
    var stack=new StackPanel();var head=IconLabel(recipe.Icon,Glyph,recipe.Group);head.Margin=new Thickness(0,0,0,8);stack.Children.Add(head);
    stack.Children.Add(Wrap(recipe.Name,14,Ink));var desc=Wrap(recipe.Description,11);desc.MinHeight=52;desc.Margin=new Thickness(0,4,0,4);stack.Children.Add(desc);
    var demo=recipe.Steps.Any(s=>!Catalog.Find(s.Id).Real);
    var count=Text(recipe.Steps.Count+(recipe.Steps.Count==1?Loc.T(" шаг"):Loc.T(" шага"))+(demo?Loc.T("  ·  ◇ Симуляция"):Loc.T("  ·  Ручной запуск")),10,Dim);count.Margin=new Thickness(0,1,0,7);stack.Children.Add(count);
    var choose=Btn(assign?Loc.T("Создать и назначить"):Loc.T("Создать сценарий"),()=>{
     if(assign&&TileSlot!=null&&TileSlot.Steps.Count>=24) {Notify(Loc.T("Шаблоны сценариев"),Loc.T("На клавишу помещается до 24 шагов и ссылок."),dialog);return;}
     dialog.Close();CreateFromRecipe(recipe,assign);
    });choose.Padding=new Thickness(7,5,7,5);AutomationProperties.SetName(choose,Loc.T("Создать из шаблона: ")+recipe.Name);stack.Children.Add(choose);
    var card=Card(stack,"#2A2A2A","#3F3F3F",11);card.Margin=new Thickness(0,0,7,7);grid.Children.Add(card);
   }
   dialog.ShowDialog();
  }
  string Describe(Step step) {
   if(step.Id=="delay")return Catalog.Find(step.Id).Name+": "+DelayUnits.Label(step);
   if(step.Id==ScenarioRef)return ScenarioLabel(step)+Loc.T(": нет исполняемых шагов");
   var def=Catalog.Find(step.Id);var text=Loc.ValueLabel(step.Id,step.Value)??"";
   text=text.Replace('\r',' ').Replace('\n',' ');
   string shortcut;if(text.Length==0&&Catalog.PresetKeys.TryGetValue(step.Id??"",out shortcut))text=shortcut;
   if(text.Length>88)text=text.Substring(0,85)+"…";
   return (def==null?Loc.T("Неизвестный шаг"):def.Name)+(text.Length==0?"":": "+text)+(step.Id=="app"&&!String.IsNullOrWhiteSpace(step.Arguments)?Loc.T(" · аргументы: ")+ShortDescription(step.Arguments):"");
  }
  internal void Simulate() {
   var slot=Current;if(running||slot==null||slot.Steps.Count==0)return;
   LogLine(Loc.T("Симуляция · системных действий нет"));
   var steps=ExpandSteps(slot).ToList();BlockLogic.Plan plan;string error=LogicError(slot,steps,out plan);if(error!=null){status.Text=error;return;}
   int count=0;try{foreach(int i in BlockLogic.Selected(steps,plan,BlockLogic.Running,()=>DateTime.Now)){count++;if(journalEnabled)LogLine((i+1).ToString("00")+"  "+Describe(steps[i]));}}catch(Exception ex){status.Text=Loc.T("Ошибка: ")+ex.Message;return;}
   DrawInspector();
   status.Text=Loc.T("Симуляция: ")+count+Loc.T(" шаг(а), ничего не запущено.");
  }
  string LogicError(Slot slot,List<Step> steps,out BlockLogic.Plan plan){
   plan=null;
   // References have their own scope; a broken scenario must not consume a caller’s end block.
   if(!slot.Steps.Any(s=>s.Id==ScenarioRef))return BlockLogic.Compile(steps,out plan);
   var error=BlockLogic.Validate(slot.Steps);if(error!=null)return error;
   var checkedRefs=new HashSet<string>(StringComparer.Ordinal);
   foreach(var s in slot.Steps.Where(x=>x.Id==ScenarioRef&&checkedRefs.Add(x.Value))){var item=FindScenario(s.Value);if(item!=null){error=BlockLogic.Validate(item.Content.Steps);if(error!=null)return ScenarioLabel(s)+": "+error;}}
   return BlockLogic.Compile(steps,out plan);
  }
  static string ShortDescription(string text) {return text.Length<=88?text:text.Substring(0,85)+"…";}
  static bool IsRunnableStep(Step step) {var action=Catalog.Find(step.Id);return action!=null&&action.Real&&step.Id!=ScenarioRef;}
  async Task Run(Slot padSlot=null,IntPtr padTarget=default(IntPtr),string padLabel=null,bool scheduled=false,Action success=null) {
   bool physical=padSlot!=null&&!scheduled;var slot=padSlot??Current;if(closing||slot==null||slot.Steps.Count==0||!physical&&!scheduled&&running)return;
   if(physical&&!CanStartRun(padLabel)){status.Text=runs.Count>=MaxRuns?Loc.T("Уже выполняется слишком много сценариев."):Loc.T("Эта клавиша ещё выполняется.");return;}
   var steps=ExpandSteps(slot).Select(s=>s.Copy()).ToList();
   // Only a physical single-modifier binding may target the main editor itself.
   // Never retarget to a previous foreground window or send text into NumDeck dialogs.
   IntPtr editorTarget=physical&&window.IsActive&&window.IsEnabled&&padDialog==null?new WindowInteropHelper(window).Handle:IntPtr.Zero;
   bool localModifier=CanTapModifierInEditor(steps,padTarget,editorTarget);
   var profileNames=new HashSet<string>(state.Profiles.Select(p=>p.Name),StringComparer.OrdinalIgnoreCase);
   var run=BeginRun(physical?padLabel:null,RunKind(steps));var token=run.Cancel.Token;
   int done=0,currentIndex=0;IntPtr target=physical?padTarget:IntPtr.Zero;
   try {
    if(runs.Count==1)DrawAfterRun(false);status.Text=Loc.T("Проверка сценария…");
    var deferred=new HashSet<int>();BlockLogic.Plan plan;var error=LogicError(slot,steps,out plan)??await Task.Run(()=>ValidateRun(steps,profileNames,token,deferred),token);
    token.ThrowIfCancellationRequested();
    if(error!=null){status.Text=error;LogLine(error);if(physical)RunNotice(error);else Notify(Loc.T("Проверь сценарий"),error);return;}
    bool input=steps.Any(s=>Catalog.SendsKeys(s.Id));
    string safety=input&&!physical?Loc.T("Перед первым шагом ввода будет 4 секунды, чтобы переключиться в нужное окно. Если фокус уйдёт с него, следующий шаг ввода не сработает.\n\n"):"";
    int commandCount=steps.Count(s=>CommandActions.IsCommand(s.Id));
    string codeWarning=commandCount==0?"":Loc.T("В цепочке есть запуск кода, скрипта или программы: ")+commandCount+Loc.T(". Они выполняются без песочницы, с твоими правами. Проверь код и пути перед запуском.\n\n");
    string summary=Loc.T("Выполнить шаги сейчас?\n\n")+codeWarning+safety+String.Join("\n",steps.Take(8).Select(Describe));
    if(steps.Count>8)summary+=Loc.T("\n… и ещё ")+(steps.Count-8);
    if(((!physical&&!scheduled)||commandCount>0||scheduled&&input)&&!Ask(scheduled?Loc.T("Запуск по расписанию"):physical?Loc.T("NumPad: подтвердить запуск кода"):Loc.T("Ручной запуск"),summary,Loc.T("Выполнить"),null,commandCount==0?null:CommandDetails(steps))){status.Text=Loc.T("Запуск отменён.");return;}
    token.ThrowIfCancellationRequested();
    await EnterLane(run);
    LogLine(scheduled?Loc.T("Запуск по расписанию")+": "+padLabel:physical?"NumPad · "+padLabel:Loc.T("Ручной запуск"));
    var elapsed=System.Diagnostics.Stopwatch.StartNew();uint? copiedFrom=null;
    for(int pc=0;pc<steps.Count;){int index=pc++;token.ThrowIfCancellationRequested();currentIndex=index+1;
     if(plan!=null&&plan.Jump[index]!=0){if(steps[index].Id==WaitWindow){bool found=await WaitUntil(()=>AppWindow.Match(plan.Names[index],false,true),plan.First[index],token);pc=found?index+1:plan.Jump[index];}else pc=BlockLogic.Next(steps,plan,index,BlockLogic.Running,()=>DateTime.Now);continue;}if(steps[index].Id==BlockLogic.End)continue;
     var step=steps[index];currentIndex=index+1;
     token.ThrowIfCancellationRequested();
     if(deferred.Contains(index)){var reason=Catalog.Validate(step,profileNames);if(reason!=null)throw new InvalidOperationException(reason);}
     bool sends=Catalog.SendsKeys(step.Id);
     if(sends) {
      if(!physical&&target==IntPtr.Zero)target=await PickInputWindow(token);
      await WaitForModifiers(MacroKeys.ModifiersReleased,ModifierWaitMs,token);
      EnsureInputTarget(target,localModifier&&window.IsActive&&window.IsEnabled&&padDialog==null?editorTarget:IntPtr.Zero);
     }
     status.Text=Loc.T("Шаг ")+currentIndex+Loc.T(" из ")+steps.Count+"…";
     if(CopiesSelection(step.Id))copiedFrom=GetClipboardSequenceNumber();
     else if(UtilityActions.ReadsClipboard(step.Id)&&copiedFrom.HasValue){await WaitForClipboardChange(copiedFrom.Value,GetClipboardSequenceNumber,token);copiedFrom=null;}
     else if(step.Id!="delay")copiedFrom=null;
     await Execute(step,token,target);done++;if(journalEnabled)LogLine(currentIndex.ToString("00")+"  "+Describe(step));
     // Let the foreground app consume a chord before checking focus for the next step.
     if(sends && done<steps.Count)await Task.Delay(100,token);
    }
    if(success!=null)success();
    status.Text=Loc.T("Выполнено шагов: ")+done+Loc.T(". Время: ")+elapsed.ElapsedMilliseconds+Loc.T(" мс");
   } catch(OperationCanceledException) {
    LogLine(Loc.T("Остановлено пользователем."));status.Text=Loc.T("Остановлено после шагов: ")+done+Loc.T(" из ")+steps.Count+".";
   } catch(Exception ex) {
    LogLine(Loc.T("Ошибка: ")+ex.Message);status.Text=Loc.T("Шаг ")+Math.Max(1,currentIndex)+": "+ex.Message;if(physical)RunNotice(status.Text);
   } finally {
    EndRun(run);if(!closeApproved&&!running)DrawAfterRun(true);
   }
  }
  static string ValidateRun(List<Step> steps,HashSet<string> profileNames,CancellationToken token,HashSet<int> deferred) {
   var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int depth=0;
   for(int i=0;i<steps.Count;i++) {
    token.ThrowIfCancellationRequested();
    var step=steps[i];var id=step.Id;var value=(step.Value??"").Trim();
    if(BlockLogic.IsCondition(id))depth++;else if(id==BlockLogic.End)depth--;
    // A branch may not run, and a previous step may create the resource.
    // Keep command checks and the complete confirmation list unconditional.
    if((depth>0&&(id=="file"||id=="folder"||id=="app"||id==OpenOrShow))||(id=="file"&&files.Contains(value))||(id=="folder"&&dirs.Contains(value))){deferred.Add(i);continue;}
    if(id=="mkdir")dirs.Add(value);else if(id=="createtext")files.Add(value);
    var error=steps[i].Id==ScenarioRef?Loc.T("Сценарий не найден или не содержит исполняемых шагов."):Catalog.Validate(steps[i],profileNames);
    if(error!=null)return Loc.T("Шаг ")+(i+1)+": "+error;
   }
   return null;
  }
  static string CommandDetails(List<Step> steps){
   var text=new StringBuilder();for(int i=0;i<steps.Count;i++){var c=steps[i];if(!CommandActions.IsCommand(c.Id))continue;
    text.Append("\n\n").Append(i+1).Append(". ").Append(Catalog.Find(c.Id).Name).Append('\n').Append(c.Value);
    foreach(var field in new[]{new[]{Loc.T("Аргументы"),c.Arguments},new[]{Loc.T("Интерпретатор"),c.Interpreter},new[]{Loc.T("Рабочая папка"),c.WorkingFolder}})
     if(!String.IsNullOrWhiteSpace(field[1]))text.Append('\n').Append(field[0]).Append(": ").Append(field[1]);
   }return text.ToString();
  }
  [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
  static bool CopiesSelection(string id){return id=="copy"||id=="cuttext";}
  static async Task WaitForClipboardChange(uint before,Func<uint> read,CancellationToken token,int timeout=1500){
   var timer=Stopwatch.StartNew();while(true){token.ThrowIfCancellationRequested();uint now=read();if(before!=0&&now!=0&&now!=before)return;
    if(timer.ElapsedMilliseconds>=timeout)throw new InvalidOperationException(Loc.T("Буфер не обновился после копирования. Текст не изменён."));await Task.Delay(30,token);
   }
  }
  static bool CanTapModifierInEditor(List<Step> steps,IntPtr target,IntPtr editor){
   ushort[] keys;return editor!=IntPtr.Zero&&editor==target&&steps.Count==1&&steps[0].Id=="press"&&MacroKeys.TryParse(steps[0].Value,true,out keys)&&MacroKeys.IsModifier(keys[0]);
  }
  static void EnsureInputTarget(IntPtr target,IntPtr allowedEditor=default(IntPtr)) {
   if(target==IntPtr.Zero||MacroKeys.GetForegroundWindow()!=target)throw new InvalidOperationException(Loc.T("Фокус изменился. Ввод отменён."));
   if(target!=allowedEditor&&!MacroKeys.AcceptTarget(target,selfProcess))throw new InvalidOperationException(Loc.T("Сейчас активно окно NumDeck. Перейди в нужное приложение и снова нажми кнопку NumPad."));
   if(!MacroKeys.ModifiersReleased())throw new InvalidOperationException(Loc.T("Отпусти Ctrl, Shift, Alt и Win перед отправкой."));
  }
  async Task<IntPtr> PickInputWindow(CancellationToken token) {
   for(int seconds=4;seconds>0;seconds--) {
    string wait=Loc.T("Переключись в целевое окно · ")+seconds+Loc.T(" с");status.Text=wait;Get<TextBlock>("TestCaption").Text=wait;
    await Task.Delay(1000,token);
   }
   IntPtr handle=MacroKeys.GetForegroundWindow();
   if(!MacroKeys.AcceptTarget(handle,selfProcess))throw new InvalidOperationException(Loc.T("Окно для ввода не выбрано. Клавиши не отправлены."));
   Get<TextBlock>("TestCaption").Text=Loc.T("Ручной запуск выполняется…");return handle;
  }
  static Task Start(ProcessStartInfo command,CancellationToken token) {
   return Task.Run(()=>{token.ThrowIfCancellationRequested();using(var launched=Process.Start(command)){}},token);
  }
  static ProcessStartInfo Shell(string resource) {return new ProcessStartInfo(resource){UseShellExecute=true};}
  static ProcessStartInfo ProgramStart(Step step){
   var path=step.Value.Trim();if(Catalog.IsShortcut(path))return Shell(path);
   return new ProcessStartInfo(path,step.Arguments??""){UseShellExecute=false,WorkingDirectory=String.IsNullOrWhiteSpace(step.WorkingFolder)?Path.GetDirectoryName(path):step.WorkingFolder.Trim()};
  }
  internal static Task OpenOrRestore(string path,CancellationToken token){
   token.ThrowIfCancellationRequested();if(!AppWindow.Match(path,false,false,true))return Start(ProgramStart(new Step("app",path)),token);
   if(!AppWindow.Match(path,true))throw new InvalidOperationException(Loc.T("Не удалось активировать окно программы."));return Task.FromResult(0);
  }
  static ProcessStartInfo QuickLaunch(string id){if(id=="mail-client")return Shell("mailto:");if(id=="calculator")return Shell(Path.Combine(Environment.SystemDirectory,"calc.exe"));throw new ArgumentException("id");}
  async Task Execute(Step step,CancellationToken token,IntPtr target) {
   string value=(step.Value??"").Trim();string preset;
   if(Catalog.PresetKeys.TryGetValue(step.Id,out preset)) {SendChord(preset,false);return;}
   if(CommandActions.IsCommand(step.Id)){await ExecuteCommand(step,token);return;}
   if(UtilityActions.IsUtility(step.Id)){await ExecuteUtility(step,token);return;}
   switch(step.Id) {
    case "calculator":case "mail-client":await Start(QuickLaunch(step.Id),token);break;
    case OpenOrShow:await OpenOrRestore(value,token);break;
    case AppWindow.Restore:if(!AppWindow.Match(AppWindow.Target(value,step.MatchPath),true))throw new InvalidOperationException(Loc.T("Не удалось активировать окно программы."));break;
    case "app":
     await Start(ProgramStart(step),token);break;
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
    case "profile": profileNavigation++;state.Active=state.Profiles.FindIndex(p=>String.Equals(p.Name,value,StringComparison.OrdinalIgnoreCase));Changed();if(EditorReady){DrawProfiles();DrawBoard();}break;
    case "lampon":case "lampoff":case "lamptoggle":await SetPadLamp(step.Id=="lampon"||step.Id=="lamptoggle"&&!lampOn);break;
    case "mute": Media(0xAD);break;
    case "voldown": Media(0xAE);break;
    case "volup": Media(0xAF);break;
    case "next": Media(0xB0);break;
    case "previous": Media(0xB1);break;
    case "stop": Media(0xB2);break;
    case "play": Media(0xB3);break;
    default: throw new InvalidOperationException(Loc.T("Действие не поддерживает ручной запуск."));
   }
  }
  static void SendChord(string value,bool single) {
   ushort[] keys;if(!MacroKeys.TryParse(value,single,out keys))throw new InvalidOperationException(Loc.T("Клавиша не распознана."));
   MacroKeys.Send(MacroKeys.Chord(keys));
  }
  static void Media(ushort vk) {MacroKeys.Send(MacroKeys.Chord(new[]{vk}));}
  internal void VerifyHiddenChain(){var slot=new Slot();slot.Steps.Add(new Step("delay","1"));slot.Steps.Add(new Step("delay","0"));bool done=false;WaitForTest(Run(slot,IntPtr.Zero,"test",false,()=>done=true));Check(done&&!EditorReady&&!window.IsVisible,"multi-step input works before opening editor");}
  internal void SmokeTest() {
   Check(keys.Count==17 && Profile.Slots.Count==0 && !Get<Button>("RunAction").IsEnabled,"initial empty board");
   AddStep(Catalog.Find("web"));AddStep(Catalog.Find("delay"));
   Check(Current.Steps.Count==2,"compose");Move(Current,1,0);Check(Current.Steps[0].Id=="delay","reorder");
   Simulate();Check(!journalEnabled&&trace.Count==0,"disabled journal stores no simulated steps");
   Get<Button>("JournalToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Simulate();Check(trace.Count==3&&Get<Border>("JournalDrawer").Visibility==Visibility.Visible,"enabled journal receives simulation");
   Check(journalOff.Parent is Grid&&Grid.GetColumn(journalOff)==1,"journal off in title bar");journalOff.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(!journalEnabled&&trace.Count==0&&Get<Border>("JournalDrawer").Visibility==Visibility.Collapsed,"turning journal off discards entries");
   state.Layout=1;DrawAll();Check(keys.Count==23 && Current.Steps.Count==2,"layout and preserved common keys");
   Select("tab",true);AddStep(Catalog.Find("hotkey"));Check(Get<Button>("RunAction").IsEnabled,"shortcut supports manual execution");AddStep(Catalog.Find("obsmic"));Check(!Get<Button>("RunAction").IsEnabled,"illustrative actions cannot run");
   SwitchProfile(1);Check(Current==null,"independent profiles");SwitchProfile(0);Check(Current.Steps.Count==2,"restore profile assignments");
   Get<TextBox>("ActionSearch").Text="Discord";Check(Get<TextBlock>("CatalogCount").Text.StartsWith("0 /"),"retired actions hidden from search");Get<TextBox>("ActionSearch").Text="";
   var aside=Get<StackPanel>("ActionList");var group=Loc.T("Ввод");var body=aside.Children.OfType<StackPanel>().Single(x=>Equals(x.Tag,group));
   var toggle=(Button)((Border)aside.Children[aside.Children.IndexOf(body)-1]).Child;
   for(int i=0;i<4;i++){toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));bool open=i%2==0;Check(body.Parent==aside&&expandedGroups.Contains(group)==open&&body.IsEnabled==open&&body.Height==(open?32*Catalog.Actions.Count(a=>a.Group==group):0),"toggle category in place without rebuilding headers");}
   AddStep(Catalog.Find("app"));var app=Current.Steps.Last();app.Arguments="--test value";app.WorkingFolder=Environment.SystemDirectory;
   FlushForTest();var result=Store.Load(settings);Check(result.Profiles[0].Slots["7"].Steps.Count==2,"JSON round trip");
   var saved=result.Profiles[0].Slots["tab"].Steps.Last();Check(saved.Arguments==app.Arguments&&saved.WorkingFolder==app.WorkingFolder,"app fields round trip");
  }
  internal void SetupPreview(string mode) {
   if(mode=="--render-extended"||mode=="--render-compact-extended")state.Layout=1;
   state.Active=2;
   var launcher=new Slot {Title=Loc.T("Блокнот")};launcher.Steps.Add(new Step("app",Path.Combine(Environment.SystemDirectory,"notepad.exe")) {WorkingFolder=Environment.SystemDirectory});Profile.Slots["7"]=launcher;
   var chord=new Slot {Title="Ctrl+S"};chord.Steps.Add(new Step("hotkey","Ctrl + S"));Profile.Slots["8"]=chord;
   var text=new Slot {Title=Loc.T("Ответ")};text.Steps.Add(new Step("type",Loc.T("Привет! Сейчас посмотрю и отвечу.")));Profile.Slots["9"]=text;
   var music=new Slot {Title=Loc.T("Пауза")};music.Steps.Add(Catalog.Find("play").Make());Profile.Slots["4"]=music;
   if(mode=="--render-shortcut") {selected="8";expandedGroups.Clear();expandedGroups.Add(Loc.T("Ввод"));}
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
  static string ActivationName() {
   return @"Local\NumDeckStudio.Show."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
  }
  static bool SignalResident() {
   for(int i=0;i<12;i++) {
    try {using(var signal=EventWaitHandle.OpenExisting(ActivationName()))return signal.Set();}
    catch(WaitHandleCannotBeOpenedException){Thread.Sleep(50);}
   }
   return false;
  }
  [STAThread] static void Main(string[] args) {
   if(args.Length==2&&args[0]=="--bench-scenarios"){File.WriteAllText(args[1],ScenarioBench.Measure());return;}
   bool bridgeTest=args.Length==2&&args[0]=="--test-wsl-bridge";
   bool startupTest=args.Length==2&&args[0]=="--test-startup";
   bool tray=args.Length==1&&args[0]=="--tray";
   bool trayTest=args.Length==2&&args[0]=="--test-tray";
   bool captionTest=args.Length==2&&(args[0]=="--test-splash-hide"||args[0]=="--test-splash-minimize");
   bool test=captionTest||trayTest||startupTest||bridgeTest||args.Length==2 && args[0]=="--self-test";
   bool render=args.Length==2 && (args[0]=="--render"||args[0].StartsWith("--render-",StringComparison.Ordinal));
   string temp=Path.Combine(Path.GetTempPath(),"NumDeck-"+Guid.NewGuid().ToString("N"));
   string config=test||render?Path.Combine(temp,"settings.json"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NumDeckStudio","settings.json");
   bool started=false;FileStream lease=null; EventWaitHandle activate=null;RegisteredWaitHandle listener=null;
   try {
    Loc.Initialize(config,test||render?(Environment.GetEnvironmentVariable("NUMDECK_TEST_LANGUAGE")??"ru"):null);
    if(!test&&!render) {
     lease=SettingsLease.TryAcquire(config);
     if(lease==null){if(!tray&&!SignalResident()){Environment.ExitCode=2;StartupProblem(Loc.T("Возможно, NumDeck уже запущен. Щёлкни правой кнопкой по его значку рядом с часами и выбери «Выход». Затем открой новую версию."));}return;}
     activate=new EventWaitHandle(false,EventResetMode.AutoReset,ActivationName());
    }
    var app=new Application();
    if(captionTest){
     bool hide=args[0]=="--test-splash-hide",passed=false;StartupSplash.Run(app,config,editor=>{
      var splash=app.MainWindow;var buttons=(StackPanel)splash.FindName("CaptionActions");((Button)buttons.Children[hide?1:0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
      bool acted=hide?!splash.IsVisible:splash.WindowState==WindowState.Minimized;
      editor.Window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{passed=acted&&app.MainWindow==editor.Window&&!editor.Window.IsVisible&&!app.Windows.Cast<Window>().Contains(splash);app.Shutdown();}));
     },message=>{throw new InvalidOperationException(message);});Studio.Check(passed,"background handoff after caption click");File.WriteAllText(args[1],"PASS: splash caption action and background editor handoff.");return;
    }
    if(startupTest){
     bool handedOff=false;string failure=null;StartupSplash.Run(app,config,editor=>{
      Studio.Check(!editor.Window.IsVisible&&app.MainWindow.IsVisible&&app.MainWindow!=editor.Window,"splash before editor");editor.Window.ShowActivated=false;
      editor.Window.ContentRendered+=(s,e)=>editor.Window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
       handedOff=app.MainWindow==editor.Window&&editor.Window.IsVisible&&app.Windows.Count==1;editor.Window.Close();}));
     },error=>failure=error);Studio.Check(handedOff&&failure==null,"startup handoff: "+failure);File.WriteAllText(args[1],"PASS: visible splash -> prepared editor -> splash closed; isolated settings, no physical device.");return;
    }
    if(!test&&!render&&!tray){StartupSplash.Run(app,config,editor=>{
      editor.GuardErrors(app);started=true;editor.InitializeResident();editor.OfferLogon();editor.Window.SourceInitialized+=(s,e)=>{if(listener==null)listener=ListenForActivation(editor,activate);};if(args.Length==1&&(args[0]=="--pair-pad"||args[0]=="--finish-setup"&&editor.NeedsPairing)){
       EventHandler pair=null;pair=(s,e)=>{editor.Window.ContentRendered-=pair;editor.Window.Dispatcher.BeginInvoke(new Action(editor.OpenPadWizard));};editor.Window.ContentRendered+=pair;
      }
     },message=>StartupProblem(message,started));return;}
    var trayWatch=System.Diagnostics.Stopwatch.StartNew();var studio=new Studio(config,deferEditor:tray||trayTest);
    if(trayTest){
     string key=@"Software\NumDeckTest-"+Guid.NewGuid().ToString("N");string exe=typeof(Studio).Assembly.Location;
     try{LogonStart.Retarget(key,exe);Studio.Check(!LogonStart.Registered(key),"opt-in only");LogonStart.Set(key,exe,true);
      LogonStart.Retarget(key,exe+" updated.exe");using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key))Studio.Check((string)k.GetValue("NumDeckStudio")=="\""+exe+" updated.exe\" --tray","quoted logon command after update");
      LogonStart.Set(key,exe,false);Studio.Check(!LogonStart.Registered(key),"logon disabled");studio.VerifyLogonOffer(key);
     }finally{Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key,false);}
     StartHidden(app,studio);trayWatch.Stop();var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(8)};
     timer.Tick+=(s,e)=>{timer.Stop();Studio.Check(!studio.Window.IsVisible&&!studio.EditorReady,"tray input starts before editor");using(var p=Process.GetCurrentProcess())File.WriteAllText(args[1],String.Format("PASS: tray init {2} ms; enable/update/disable; idle at 8 s: working set {0:F1} MiB, private bytes {1:F1} MiB (no paired device).",p.WorkingSet64/1048576.0,p.PrivateMemorySize64/1048576.0,trayWatch.ElapsedMilliseconds));studio.VerifyHiddenChain();studio.EnsureEditor();Studio.Check(studio.EditorReady&&!studio.Window.IsVisible,"deferred editor initialization");studio.VerifyWizardRegistration();app.Shutdown();};timer.Start();app.Run();return;
    }
    if(test) {
     app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
     SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
     if(bridgeTest){Studio.WaitForTest(studio.VerifyWslPipe());File.WriteAllText(args[1],"PASS: isolated WSL fixture -> evdev packet decoder -> Windows pipe -> active-profile actions (all 23 external keys), no hardware transfer or user settings.");return;}
     studio.VerifyLocalization();StartupSplash.VerifyMotion();SelfTest(studio);
     File.WriteAllText(Path.ChangeExtension(args[1],"layout.txt"),studio.VerifyVisualLayouts());
     Studio.VerifyPadComparison();Studio.VerifyBridgeFrames();studio.VerifyWorkspaceTools();studio.VerifyAuditFixes();studio.VerifyEditHistory();studio.VerifyCommandActions();studio.VerifyResidentPad();studio.VerifyPadMethod();studio.VerifyPadLamp();studio.VerifyConcurrentRuns();studio.VerifyRunNotices();studio.VerifyErrorGuard();studio.VerifyProfilePriority();studio.VerifySettingsPipeline();
     File.WriteAllText(args[1],"PASS: WPF layouts and docking, independent canvas, scenario refs and 1001-item storage, tile move/cut/copy/paste/delete, library search/paging, art round-trip, stale references, instance lock, background saves, editor undo/redo, tile action presets, script execution and utilities, key sequence guards and validation.");return;
    }
    if(render) {
     if(args[0]!="--render")studio.SetupWorkspacePreview(args[0]);
     bool compact=args[0].StartsWith("--render-compact",StringComparison.Ordinal);int width=compact?760:920,height=compact?586:824;
     bool dialog=args[0]=="--render-dialog";if(dialog){width=457;height=309;}
     bool method=args[0].StartsWith("--render-pad-method",StringComparison.Ordinal);if(method){width=470;height=430;}
     bool library=args[0]=="--render-library";if(library){width=535;height=608;}
     bool recorder=args[0]=="--render-recorder";if(recorder){width=510;height=334;}
     bool code=args[0]=="--render-code";if(code){width=720;height=520;}
     bool splash=args[0]=="--render-splash";if(splash){width=480;height=220;}
     bool art=args[0]=="--render-art"||args[0]=="--render-art-editor";bool framing=args[0]=="--render-art-editor";if(art)width=framing?484:464;
     var content=art?studio.ArtWindowPreview(framing):splash?(FrameworkElement)StartupSplash.Create().Content:dialog?studio.ProfileDialogPreview():method?studio.PadMethodPreview(!args[0].EndsWith("-wsl")):library?studio.ScenarioLibraryPreview():recorder?studio.KeyRecorderPreview():code?studio.CodeEditorPreview():(FrameworkElement)studio.Window.Content;content.Width=width;if(art){content.Measure(new Size(width,Double.PositiveInfinity));height=(int)Math.Ceiling(content.DesiredSize.Height);}content.Height=height;
     content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();
     if(args[0].EndsWith("-outlier")){studio.PreviewArrange();content.UpdateLayout();}
     if(args[0]=="--render-popup"||args[0].EndsWith("-settings-menu")){studio.PutChoicePreview(args[0].EndsWith("-settings-menu"));content.UpdateLayout();}
     var surface=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);surface.Render(content);
     var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(surface));using(var fs=File.Create(args[1]))png.Save(fs);return;
    }
    studio.GuardErrors(app);started=true;StartHidden(app,studio);listener=ListenForActivation(studio,activate);app.Run();
   }catch(Exception ex){if(test||render) {File.WriteAllText(args[1]+".error.txt",ex.ToString());Environment.ExitCode=1;} else {try{File.WriteAllText(Path.Combine(Path.GetDirectoryName(config),"last-error.log"),DateTime.Now.ToString("s")+"\r\n"+ex);}catch{}StartupProblem(ex.Message,started);}}
   finally {if(listener!=null)listener.Unregister(null);if(activate!=null)activate.Dispose();if(lease!=null)lease.Dispose();if(test&&Directory.Exists(temp)){File.Delete(config+".previous");File.Delete(config);}if((test||render)&&Directory.Exists(temp))Directory.Delete(temp);}
  }
  static RegisteredWaitHandle ListenForActivation(Studio studio,EventWaitHandle activate){
   return ThreadPool.RegisterWaitForSingleObject(activate,(o,timeout)=>{var d=studio.Window.Dispatcher;if(!d.HasShutdownStarted)d.BeginInvoke(new Action(studio.ShowFromSecondLaunch));},null,Timeout.Infinite,false);
  }
  static void StartHidden(Application app,Studio studio){studio.InitializeResident();app.MainWindow=studio.Window;new WindowInteropHelper(studio.Window).EnsureHandle();}
  static void StartupProblem(string error,bool started=false) {
   var w=new Window {Width=480,Height=200,Title="NumDeck Studio",ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen};
   var text=new TextBlock {Text=(started?Loc.T("NumDeck закрылся из-за ошибки.")+"\n\n":Loc.T("Не удалось открыть редактор.\n\n"))+error,TextWrapping=TextWrapping.Wrap,Foreground=WindowFrame.Brush("#E5E5E5"),Margin=new Thickness(20)};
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
   Studio.Check(MacroKeys.TryParse("Ctrl",true,out parsed)&&parsed[0]==0xA2,"standalone modifier recording and parsing");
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
   foreach(int vk in new[]{0xA0,0xA1,0xA2,0xA3,0xA4,0xA5,0x5B,0x5C,0x90,0x14,0x91,0x13,0x5D,0xAF,0xB3,0xA6,0xE2}){
    string name=MacroKeys.RecordedName(vk,0,false);Studio.Check(MacroKeys.TryParse(name,true,out parsed)&&parsed.Single()==vk,"capture and parse physical key "+vk);
    var pair=MacroKeys.Chord(parsed);Studio.Check(pair.Length==2&&pair[0].Data.K.Vk==vk&&pair[1].Data.K.Flags==(pair[0].Data.K.Flags|MacroKeys.Up),"press and release same key");
   }
   Studio.Check(MacroKeys.RecordedName(0x11,29,true)=="RightCtrl"&&MacroKeys.RecordedName(0x11,29,false)=="LeftCtrl"&&MacroKeys.RecordedName(0x10,54,false)=="RightShift"&&MacroKeys.RecordedName(0x12,56,true)=="RightAlt","native modifier message identity");
   Studio.Check(MacroKeys.TryParse("K + RCtrl + LeftCtrl",false,out parsed)&&parsed.SequenceEqual(new ushort[]{0xA3,0xA2,0x4B})&&MacroKeys.Chord(parsed)[0].Data.K.Flags==MacroKeys.Extended&&!MacroKeys.TryParse("Ctrl + LCtrl",false,out parsed),"sided chords and legacy aliases");
   Studio.Check(MacroKeys.RecordedName(13,28,true)=="NumEnter"&&MacroKeys.RecordedName(13,28,false)=="Enter"&&MacroKeys.TryParse("NumEnter",true,out parsed)&&MacroKeys.Chord(parsed)[0].Data.K.Vk==13&&MacroKeys.Chord(parsed)[0].Data.K.Flags==MacroKeys.Extended,"separate keypad Enter");
   var unicode=MacroKeys.TextEvents("Ї\r\nÅ");
   Studio.Check(unicode.Length==6&&unicode[0].Data.K.Scan=='Ї'&&unicode[0].Data.K.Flags==MacroKeys.Unicode&&unicode[1].Data.K.Flags==(MacroKeys.Unicode|MacroKeys.Up)&&unicode[2].Data.K.Vk==0x0D,"Unicode typing and Enter");
   Studio.Check(!MacroKeys.AcceptTarget(IntPtr.Zero,0),"no HWND cannot receive input");
   var folder=Environment.SystemDirectory;var exe=Path.Combine(folder,"cmd.exe");
   Studio.Check(Catalog.Validate(new Step("app",exe){Arguments="/s /c exit 0",WorkingFolder=folder},profileNames)==null,"local launch fields");
   Studio.Check(Catalog.Validate(new Step("app",exe){WorkingFolder="relative"},profileNames)!=null,"invalid working folder");
   Studio.Check(Catalog.Validate(new Step("folder",folder),profileNames)==null&&Catalog.Validate(new Step("file",exe),profileNames)==null,"open local resources");
   var home=Catalog.Find("settings").Make();
   Studio.Check(home.Value==Catalog.SettingsHome&&Catalog.Validate(home,profileNames)==null&&Catalog.Settings.Length==Catalog.SettingsUris.Length&&Catalog.SettingsUris[Array.IndexOf(Catalog.Settings,home.Value)]=="ms-settings:"&&Catalog.SettingsUris[Array.IndexOf(Catalog.Settings,"Звук")]=="ms-settings:sound","new settings action opens Home, existing Sound action stays on Sound");
   Studio.Check(Catalog.Validate(new Step("settings","Микшер громкости"),profileNames)==null&&Catalog.Validate(new Step("settings","несуществующий раздел"),profileNames)!=null,"settings allowlist");
   Studio.Check(Catalog.Validate(new Step("press","Enter"),profileNames)==null&&Catalog.Validate(new Step("hotkey",combo),profileNames)==null,"input validation");
   Studio.Check(Catalog.Validate(new Step("web","https://example.com"),profileNames)==null,"HTTPS");
   Studio.Check(Catalog.Validate(new Step("web","file:///C:/Windows"),profileNames)!=null,"non HTTP URL");
   Studio.Check(Catalog.Validate(new Step("app","relative.exe"),profileNames)!=null,"relative EXE");
   var branch=new[]{new Step(BlockLogic.If,"yes.exe"),new Step(BlockLogic.If,"no"),new Step("a",""),new Step(BlockLogic.Else,""),new Step("b",""),new Step(BlockLogic.End,""),new Step(BlockLogic.Else,""),new Step("c",""),new Step(BlockLogic.End,""),new Step("d","")};
   BlockLogic.Plan compiled;Studio.Check(BlockLogic.Compile(branch,out compiled)==null&&BlockLogic.Selected(branch,compiled,n=>n=="yes",()=>DateTime.Now).SequenceEqual(new[]{4,9}),"nested then/else");
   int probes=0;Studio.Check(BlockLogic.Selected(branch,compiled,n=>{probes++;return false;},()=>DateTime.Now).SequenceEqual(new[]{7,9})&&probes==1,"skip nested probes");
   Studio.Check(BlockLogic.Validate(branch.Take(5).ToList())!=null&&BlockLogic.Validate(branch.Skip(6).ToList())!=null&&BlockLogic.Name(@"C:\app.exe")==null,"reject incomplete logic and paths");
   var timed=new[]{new Step(BlockLogic.Time,"22:00-06:00"),new Step(BlockLogic.Days,"1,7"),new Step(BlockLogic.Unless,"notepad.exe"),new Step("delay","0"),new Step(BlockLogic.End,""),new Step(BlockLogic.End,""),new Step(BlockLogic.End,"")};
   Studio.Check(BlockLogic.Compile(timed,out compiled)==null,"compile overnight schedule");
   Func<DateTime,bool> matches=t=>BlockLogic.Selected(timed,compiled,n=>false,()=>t).Any();
   var monday=new DateTime(2024,1,1);Studio.Check(matches(monday.AddHours(22))&&matches(monday.AddMinutes(359))&&!matches(monday.AddHours(6))&&!matches(monday.AddDays(1))&&matches(monday.AddDays(6)),"local day and overnight boundaries");
   timed[0].Value="09:00-09:00";Studio.Check(BlockLogic.Validate(timed)!=null,"empty time range");timed[0].Value="09:00-18:00";timed[1].Value="1,8";Studio.Check(BlockLogic.Validate(timed)!=null,"invalid weekday");
   var when=new[]{new Step(BlockLogic.At,"18:30"),new Step("delay","0"),new Step(BlockLogic.Else,""),new Step("delay","1"),new Step(BlockLogic.End,"")};
   Func<string,string,DateTime,bool> then=(id,v,now)=>{when[0]=new Step(id,v);BlockLogic.Plan p;Studio.Check(BlockLogic.Compile(when,out p)==null,"compile "+id);int reads=0;int index=BlockLogic.Selected(when,p,n=>{throw new InvalidOperationException();},()=>{reads++;return now;}).Single();Studio.Check(reads==1,"one clock read");return index==1;};
   var stamp=new DateTime(2024,2,29,18,30,59);
   Studio.Check(then(BlockLogic.At,"18:30",stamp)&&!then(BlockLogic.At,"18:30",stamp.AddSeconds(1))&&!then(BlockLogic.At,"18:30",stamp.AddMinutes(-1)),"exact minute boundaries");
   Studio.Check(!then(BlockLogic.Before,"18:30",stamp)&&then(BlockLogic.From,"18:30",stamp)&&then(BlockLogic.Before,"18:30",stamp.AddMinutes(-1))&&!then(BlockLogic.From,"18:30",stamp.AddMinutes(-1)),"before/from boundary");
   Studio.Check(then(BlockLogic.Date,"2024-02-29",stamp)&&!then(BlockLogic.Date,"2024-02-28",stamp)&&then(BlockLogic.MonthDay,"29",stamp)&&!then(BlockLogic.MonthDay,"31",stamp),"calendar boundaries");
   Studio.Check(!then(BlockLogic.Weekend,"",stamp.AddDays(1))&&then(BlockLogic.Weekend,"",stamp.AddDays(2))&&then(BlockLogic.Weekend,"",stamp.AddDays(3))&&!then(BlockLogic.Weekend,"",stamp.AddDays(4)),"Saturday and Sunday only");
   foreach(var invalid in new[]{new Step(BlockLogic.At,"24:00"),new Step(BlockLogic.Date,"2025-02-29"),new Step(BlockLogic.MonthDay,"0"),new Step(BlockLogic.MonthDay,"32")}){when[0]=invalid;Studio.Check(BlockLogic.Validate(when)!=null,"invalid calendar value");}
   var processTarget=new Step(AppWindow.Restore,"notepad.exe");Studio.Check(Catalog.Validate(processTarget,profileNames)==null,"restore by name");processTarget.MatchPath=true;Studio.Check(Catalog.Validate(processTarget,profileNames)!=null,"path mode requires absolute executable");
   using(var own=Process.GetCurrentProcess()){processTarget.Value=own.MainModule.FileName;var path=AppWindow.Target(processTarget.Value,true);Studio.Check(AppWindow.Match(path,false)&&!AppWindow.Match(Path.Combine(Path.GetTempPath(),"numdeck-test-no-process",Path.GetFileName(path)),false),"process lookup by exact executable without activating window");}
   foreach(var pair in new[]{new[]{"1,5","1500"},new[]{"0.001","1"},new[]{"0","0"},new[]{"30.000","30000"}})Studio.Check(DelayUnits.StoreSeconds(pair[0])==pair[1],"exact seconds to ms");
   foreach(var bad in new[]{"-1","30.001","0.0001","abc",""}){var draft=new Step("delay",DelayUnits.StoreSeconds(bad)){DelaySeconds=true};Studio.Check(Catalog.Validate(draft,profileNames)!=null&&DelayUnits.Number(draft.Copy())==bad,"invalid seconds cannot execute and survive edit");}
   Studio.Check(Catalog.Validate(new Step("delay","30001"),profileNames)!=null,"delay range");
   Studio.Check(Catalog.Validate(new Step("profile",Loc.T("Работа")),profileNames)==null,"profile validation");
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






















