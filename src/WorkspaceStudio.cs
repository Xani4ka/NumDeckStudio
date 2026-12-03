using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace NumDeck {
 internal sealed partial class Studio {
  enum WorkspaceMode { Keys, Canvas, Profiles }
  WorkspaceMode mode;
  bool VerticalCatalog {get{return HorizontalSize(GetDock("actions"));}}
  const string DockData="NumDeck.Dock";
  readonly Dictionary<string,DockBand> dockBands=new Dictionary<string,DockBand>();
  Grid shell,center;
  FrameworkElement profileSurface,canvasSurface;
  bool narrowInspector;
  static readonly string[] DockSides={"Left","Right","Top","Bottom"};
  static readonly string[] DockNames={Loc.T("Слева"),Loc.T("Справа"),Loc.T("Сверху"),Loc.T("Снизу")};
  sealed class DockBand {
   internal readonly Grid Root;
   internal readonly Dock Side;
   internal DockBand(Grid root,Dock side){Root=root;Side=side;}
  }
  void InitializeWorkspace() {
   var original=(FrameworkElement)window.Content;var modes=Get<StackPanel>("Modes");Detach(modes);window.Content=null;
   shell=WindowFrame.Wrap(window,original,false,modes);window.Content=shell;WindowFrame.SetIcon(window);
   if(state.JournalDock==null)state.JournalDock=new DockPreference("Bottom",245,146);
   if(state.ActionsDock==null)state.ActionsDock=new DockPreference("Right",320,248);
   if(state.InspectorDock==null)state.InspectorDock=new DockPreference("Bottom",332,224);
   center=new Grid {ClipToBounds=true,Background=B("#2B2B2B")};
   var boardPane=Get<Grid>("BoardPane");Detach(boardPane);center.Children.Add(boardPane);
   profileSurface=MakeProfiles();center.Children.Add(profileSurface);
   canvasSurface=MakeCanvas();center.Children.Add(canvasSurface);
   var host=Get<Grid>("DockSurface");host.SizeChanged+=(s,e)=>SizeDocks();
   Get<Grid>("HorizontalCatalog").SizeChanged+=(s,e)=>Get<UniformGrid>("PaletteActions").Columns=PaletteColumns(e.NewSize.Width);
   Get<Border>("InspectorPane").SizeChanged+=(s,e)=>ReflowInspector(e.NewSize.Width);
   CreateDockTargets();LayoutDocks();
  }
  static void Detach(FrameworkElement child) {
   var parent=child.Parent as Panel;if(parent!=null)parent.Children.Remove(child);
  }
  void SetMode(WorkspaceMode next) {
   if(mode==next||running)return;mode=next;ClosePopup();LayoutDocks();RefreshWorkspaceMode();DrawInspector();
  }
  void RefreshWorkspaceMode() {
   Get<Grid>("BoardPane").Visibility=mode==WorkspaceMode.Keys?Visibility.Visible:Visibility.Collapsed;
   profileSurface.Visibility=mode==WorkspaceMode.Profiles?Visibility.Visible:Visibility.Collapsed;
   canvasSurface.Visibility=mode==WorkspaceMode.Canvas?Visibility.Visible:Visibility.Collapsed;
   var tabs=Get<StackPanel>("Modes");tabs.Children.Clear();
   ModeTab(tabs,WorkspaceMode.Keys,"keyboard",Loc.T("Клавиши"));ModeTab(tabs,WorkspaceMode.Canvas,"layers",Loc.T("Сценарии"));ModeTab(tabs,WorkspaceMode.Profiles,"grid",Loc.T("Профили"));
   if(mode==WorkspaceMode.Profiles)DrawProfileCards();
   if(mode==WorkspaceMode.Canvas)DrawCanvas();
  }
  void ModeTab(Panel tabs,WorkspaceMode target,string icon,string label) {
   bool active=mode==target;var button=Btn(IconLabel(icon,active?"#8CBEFD":Glyph,label),()=>SetMode(target));
   button.Height=26;button.Margin=new Thickness(0,0,6,0);button.Padding=new Thickness(8,0,8,0);
   button.Background=B(active?"#343B46":"Transparent");button.BorderBrush=B(active?"#48586B":"Transparent");
   AutomationProperties.SetName(button,label+(active?Loc.T(", выбрано"):""));tabs.Children.Add(button);
  }
  DockPreference Pref(string id) {return id=="journal"?state.JournalDock:id=="actions"?state.ActionsDock:state.InspectorDock;}
  Dock GetDock(string id) {
   string side=Pref(id).Side;
   if(side=="Left")return Dock.Left;if(side=="Right")return Dock.Right;if(side=="Top")return Dock.Top;if(side=="Bottom")return Dock.Bottom;
   return id=="actions"?Dock.Right:Dock.Bottom;
  }
  static bool HorizontalSize(Dock d) {return d==Dock.Left||d==Dock.Right;}
  void SetDock(string id,Dock side) {if(id!="actions"&&id!="inspector"&&id!="journal")return;Pref(id).Side=side.ToString();Changed();LayoutDocks();}
  void LayoutDocks() {
   var parent=Get<DockPanel>("DockLayout");
   var actions=Get<Border>("ActionsPane");var inspector=Get<Border>("InspectorPane");Detach(actions);Detach(inspector);
   var journal=Get<Border>("JournalDrawer");Detach(journal);
   parent.Children.Clear();dockBands.Clear();
   if(journalEnabled){var side=GetDock("journal");var band=MakeDockBand("journal",side,journal);dockBands.Add("journal",new DockBand(band,side));DockPanel.SetDock(band,side);parent.Children.Add(band);}
   if(mode!=WorkspaceMode.Profiles) {
    foreach(string id in new[]{"actions","inspector"}) {
     var side=GetDock(id);var content=id=="actions"?actions:inspector;
     var band=MakeDockBand(id,side,content);dockBands.Add(id,new DockBand(band,side));DockPanel.SetDock(band,side);parent.Children.Add(band);
    }
   }
   parent.Children.Add(center);SizeDocks();
   bool vertical=VerticalCatalog;
   Get<ScrollViewer>("VerticalCatalog").Visibility=vertical?Visibility.Visible:Visibility.Collapsed;
   Get<Grid>("HorizontalCatalog").Visibility=vertical?Visibility.Collapsed:Visibility.Visible;
   if(keys!=null)DrawCatalog();
  }
  Grid MakeDockBand(string id,Dock side,FrameworkElement content) {
   bool wide=HorizontalSize(side),reverse=side==Dock.Right||side==Dock.Bottom;
   var grip=new Thumb {Cursor=wide?Cursors.SizeWE:Cursors.SizeNS,Background=B("#1D1D1D"),ToolTip=Loc.T("Потяни, чтобы изменить размер панели")};
   var gripBorder=new FrameworkElementFactory(typeof(Border));gripBorder.Name="Divider";gripBorder.SetValue(Border.BackgroundProperty,B("#1D1D1D"));
   var template=new ControlTemplate(typeof(Thumb)) {VisualTree=gripBorder};
   var hover=new Trigger {Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,B("#4A74A3"),"Divider"));template.Triggers.Add(hover);
   grip.Template=template;
   AutomationProperties.SetName(grip,Loc.T("Размер панели: ")+(id=="actions"?Loc.T("Действия"):id=="journal"?Loc.T("Журнал"):Loc.T("Свойства")));
   var panel=new Grid {ClipToBounds=true};var body=new DockPanel {LastChildFill=true};
   var title=DockTitle(id);DockPanel.SetDock(title,Dock.Top);body.Children.Add(title);body.Children.Add(content);
   if(wide) {
    panel.ColumnDefinitions.Add(new ColumnDefinition{Width=reverse?new GridLength(5):new GridLength(1,GridUnitType.Star)});
    panel.ColumnDefinitions.Add(new ColumnDefinition{Width=reverse?new GridLength(1,GridUnitType.Star):new GridLength(5)});
    Grid.SetColumn(body,reverse?1:0);Grid.SetColumn(grip,reverse?0:1);
   } else {
    panel.RowDefinitions.Add(new RowDefinition{Height=reverse?new GridLength(5):new GridLength(1,GridUnitType.Star)});
    panel.RowDefinitions.Add(new RowDefinition{Height=reverse?new GridLength(1,GridUnitType.Star):new GridLength(5)});
    Grid.SetRow(body,reverse?1:0);Grid.SetRow(grip,reverse?0:1);
   }
   panel.Children.Add(body);panel.Children.Add(grip);
   double requested=0,oldSize=0;Point pointer=new Point();var host=Get<Grid>("DockSurface");
   grip.DragStarted+=(s,e)=>{pointer=Mouse.GetPosition(host);requested=wide?panel.ActualWidth:panel.ActualHeight;oldSize=wide?Pref(id).Width:Pref(id).Height;};
   grip.DragDelta+=(s,e)=>{
    var current=Mouse.GetPosition(host);var change=wide?current.X-pointer.X:current.Y-pointer.Y;
    var size=requested+(reverse?-1:1)*change;
    if(wide)Pref(id).Width=Limit(size,214,640);else Pref(id).Height=Limit(size,140,520);
    SizeDocks();
   };
   grip.DragCompleted+=(s,e)=>{if(e.Canceled){if(wide)Pref(id).Width=oldSize;else Pref(id).Height=oldSize;SizeDocks();}else Changed();};return panel;
  }
  static double Limit(double value,double min,double max) {if(Double.IsNaN(value)||Double.IsInfinity(value))return min;return Math.Max(min,Math.Min(max,value));}
  void SizeDocks() {
   var host=Get<Grid>("DockSurface");double width=host.ActualWidth>0?host.ActualWidth:880,height=host.ActualHeight>0?host.ActualHeight:680;
   foreach(bool verticalStrips in new[]{true,false}) {
    var entries=dockBands.Where(pair=>HorizontalSize(pair.Value.Side)==verticalStrips).ToArray();if(entries.Length==0)continue;
    double min=Math.Min(verticalStrips?214:140,Math.Max(32,((verticalStrips?width:height)-(verticalStrips?300:190))/entries.Length));
    double available=Math.Max(min*entries.Length,(verticalStrips?width:height)-(verticalStrips?300:190));
    var requested=entries.Select(e=>{
     double cap=verticalStrips?640:height<610?Math.Max(140,height*.33):520;
     if(!verticalStrips&&mode==WorkspaceMode.Keys&&e.Key=="inspector")cap=Math.Min(cap,Math.Max(145,height*.37));
     return Limit(verticalStrips?Pref(e.Key).Width:Pref(e.Key).Height,min,cap);
    }).ToArray();
    double slack=requested.Sum()-min*entries.Length;
    double ratio=slack<=0?1:Math.Min(1,(available-min*entries.Length)/slack);
    for(int i=0;i<entries.Length;i++) {
     double size=Math.Round(min+(requested[i]-min)*ratio);
     if(verticalStrips)entries[i].Value.Root.Width=size;else entries[i].Value.Root.Height=size;
    }
   }
  }
  FrameworkElement DockTitle(string id) {
   var title=new Grid {Background=B("#303030"),Height=26};title.ColumnDefinitions.Add(new ColumnDefinition());title.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(28)});
   var handle=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center};
   var dots=new UniformGrid {Rows=3,Columns=2,Width=7,Height=12,Margin=new Thickness(0,0,8,0)};
   for(int i=0;i<6;i++)dots.Children.Add(new System.Windows.Shapes.Ellipse {Width=2,Height=2,Fill=B("#888888")});
   handle.Children.Add(dots);handle.Children.Add(Text(id=="actions"?Loc.T("Действия"):id=="journal"?Loc.T("Журнал"):Loc.T("Свойства"),11,"#C9C9C9",true));title.Children.Add(handle);title.Cursor=Cursors.SizeAll;
   title.ToolTip=Loc.T("Перетащи заголовок на одну из четырёх зон закрепления.");
   if(id=="journal"){
    title.ColumnDefinitions.Insert(1,new ColumnDefinition{Width=GridLength.Auto});
    journalOff=Btn(Loc.T("Выключить журнал"),()=>{SetJournalEnabled(false);Get<Button>("JournalToggle").Focus();});
    journalOff.Height=23;journalOff.Padding=new Thickness(8,0,8,0);journalOff.Margin=new Thickness(4,0,4,0);journalOff.Cursor=Cursors.Hand;
    Grid.SetColumn(journalOff,1);title.Children.Add(journalOff);
   }
   var menu=Btn(Text("⋯",15),null);menu.Style=(Style)window.FindResource("ActionRow");menu.Cursor=Cursors.Arrow;menu.ToolTip=Loc.T("Расположение панели");AutomationProperties.SetName(menu,Loc.T("Расположение панели"));Grid.SetColumn(menu,title.ColumnDefinitions.Count-1);title.Children.Add(menu);
   menu.Click+=(s,e)=>{
    var choices=new List<Choice>();for(int i=0;i<DockSides.Length;i++){Dock side=(Dock)Enum.Parse(typeof(Dock),DockSides[i]);choices.Add(new Choice(DockNames[i],null,GetDock(id)==side,()=>SetDock(id,side)));}
    choices.Add(new Choice(Loc.T("Сбросить рабочее место"),"tune",false,()=>{state.JournalDock=new DockPreference("Bottom",245,146);state.ActionsDock=new DockPreference("Right",320,248);state.InspectorDock=new DockPreference("Bottom",332,224);Changed();LayoutDocks();}));
    ShowChoices(menu,choices,205);
   };
   Point start=new Point();bool pending=false;
   title.MouseLeftButtonDown+=(s,e)=>{start=e.GetPosition(title);pending=title.CaptureMouse();e.Handled=pending;};
   title.MouseLeftButtonUp+=(s,e)=>{pending=false;if(title.IsMouseCaptured)title.ReleaseMouseCapture();};
   title.LostMouseCapture+=(s,e)=>pending=false;
   title.MouseMove+=(s,e)=>{
    if(!pending||e.LeftButton!=MouseButtonState.Pressed)return;
    var point=e.GetPosition(title);if(Math.Abs(point.X-start.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(point.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    pending=false;title.ReleaseMouseCapture();ClosePopup();var overlay=Get<Grid>("DockOverlay");overlay.Visibility=Visibility.Visible;
    try{DragDrop.DoDragDrop(title,new DataObject(DockData,id),DragDropEffects.Move);}finally{overlay.Visibility=Visibility.Collapsed;}
   };return title;
  }
  void CreateDockTargets() {
   var overlay=Get<Grid>("DockOverlay");
   var guide=Card(Text(Loc.T("Куда закрепить панель?"),14,Ink,true),"#292929","#505050",12);
   guide.HorizontalAlignment=HorizontalAlignment.Center;guide.VerticalAlignment=VerticalAlignment.Center;guide.IsHitTestVisible=false;overlay.Children.Add(guide);
   foreach(Dock side in new[]{Dock.Left,Dock.Right,Dock.Top,Dock.Bottom}) {
    bool wide=HorizontalSize(side);bool leading=side==Dock.Left||side==Dock.Top;
    var target=new Border {Width=wide?110:176,Height=wide?66:54,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=B("#628FC3"),Background=B("#2C3F56"),Margin=new Thickness(18),AllowDrop=true,
     HorizontalAlignment=wide?(leading?HorizontalAlignment.Left:HorizontalAlignment.Right):HorizontalAlignment.Center,VerticalAlignment=wide?VerticalAlignment.Center:(leading?VerticalAlignment.Top:VerticalAlignment.Bottom)};
    target.Child=Text(side==Dock.Left?Loc.T("Слева"):side==Dock.Right?Loc.T("Справа"):side==Dock.Top?Loc.T("Сверху"):Loc.T("Снизу"),13,Ink,true);((TextBlock)target.Child).HorizontalAlignment=HorizontalAlignment.Center;
    target.DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DockData)?DragDropEffects.Move:DragDropEffects.None;target.Background=B("#395578");e.Handled=true;};
    target.DragLeave+=(s,e)=>target.Background=B("#2C3F56");
    target.Drop+=(s,e)=>{var id=e.Data.GetDataPresent(DockData,false)?e.Data.GetData(DockData,false) as string:null;if(id=="actions"||id=="inspector"||id=="journal"){SetDock(id,side);e.Effects=DragDropEffects.Move;}e.Handled=true;};
    overlay.Children.Add(target);
   }
  }
  void ReflowInspector(double width) {
   bool narrow=width>0&&width<480;if(narrow==narrowInspector)return;narrowInspector=narrow;
   var body=Get<Grid>("InspectorBody");var summary=Get<StackPanel>("InspectorSummaryWrap");var scroll=Get<ScrollViewer>("InspectorScroll");
   body.ColumnDefinitions[0].Width=new GridLength(narrow?0:144);
   body.RowDefinitions[0].Height=narrow?GridLength.Auto:new GridLength(1,GridUnitType.Star);
   body.RowDefinitions[1].Height=narrow?new GridLength(1,GridUnitType.Star):new GridLength(0);
   Grid.SetColumn(summary,narrow?1:0);Grid.SetRow(scroll,narrow?1:0);scroll.Margin=new Thickness(narrow?12:0,0,0,0);
   summary.Margin=narrow?new Thickness(12,0,12,8):new Thickness(24,0,12,8);
   var toolbar=Get<Grid>("InspectorToolbar");var tools=Get<StackPanel>("InspectorTools");
   toolbar.Margin=narrow?new Thickness(12,0,12,0):new Thickness(24,0,24,0);
   Get<RowDefinition>("InspectorToolbarRow").Height=new GridLength(narrow?63:48);
   Get<RowDefinition>("InspectorToolButtonsRow").Height=new GridLength(narrow?31:0);
   Grid.SetRow(tools,narrow?1:0);Grid.SetColumn(tools,narrow?0:1);Grid.SetColumnSpan(tools,narrow?2:1);tools.HorizontalAlignment=narrow?HorizontalAlignment.Left:HorizontalAlignment.Right;
   Get<StackPanel>("Inspector").Margin=narrow?new Thickness(0,0,12,12):new Thickness(0,0,24,12);
   if(keys!=null)DrawInspector();
  }
  UniformGrid profileCards;
  Button listViewButton,cardViewButton;
  void SetProfileView(bool cards){if(state.ProfileCardView==cards)return;state.ProfileCardView=cards;Changed();DrawProfileCards();}
  void PaintProfileView(Button button,bool selected){
   string label=button==listViewButton?Loc.T("Список"):Loc.T("Карточки");
   button.Content=IconLabel(button==listViewButton?"list":"grid",selected?"#8CBEFD":Glyph,label);
   button.Background=B(selected?"#343B46":"Transparent");button.BorderBrush=B(selected?"#48586B":"Transparent");
   AutomationProperties.SetName(button,label+(selected?Loc.T(", выбрано"):""));
  }
  Border ProfileRail(UIElement child){return new Border{Child=child,Padding=new Thickness(2),CornerRadius=new CornerRadius(8),Background=B("#252525"),BorderBrush=B(Line),BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Center};}
  void StyleProfileButton(Button b){b.Style=(Style)window.FindResource("ProfileButton");}
  FrameworkElement MakeProfiles() {
   var main=new Grid();main.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});main.RowDefinitions.Add(new RowDefinition());
   var heading=new Grid {Margin=new Thickness(24,24,24,16)};heading.ColumnDefinitions.Add(new ColumnDefinition());heading.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var titles=new StackPanel();titles.Children.Add(Text(Loc.T("Профили"),23,Ink,true));var tip=Wrap(Loc.T("У каждого профиля свои назначения. Сценарии из библиотеки можно использовать в любом."));tip.Margin=new Thickness(0,4,0,0);titles.Children.Add(tip);heading.Children.Add(titles);
   var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(actions,1);heading.Children.Add(actions);
   listViewButton=Btn(Loc.T("Список"),()=>SetProfileView(false));cardViewButton=Btn(Loc.T("Карточки"),()=>SetProfileView(true));
   var segments=new StackPanel{Orientation=Orientation.Horizontal};actions.Children.Add(ProfileRail(segments));foreach(var button in new[]{listViewButton,cardViewButton}){StyleProfileButton(button);button.Height=26;button.Padding=new Thickness(8,0,8,0);segments.Children.Add(button);}
   var add=Btn(IconLabel("plus",Glyph,Loc.T("Новый профиль")),()=>EditProfile(true),true);StyleProfileButton(add);add.Background=B("#354354");add.BorderBrush=B("#628FC3");AutomationProperties.SetName(add,Loc.T("Новый профиль"));add.Height=32;add.Margin=new Thickness(8,0,0,0);actions.Children.Add(add);main.Children.Add(heading);
   profileCards=new UniformGrid {Columns=2,MaxWidth=1020,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(20,0,20,20)};
   main.SizeChanged+=(s,e)=>profileCards.Columns=state.ProfileCardView?(e.NewSize.Width>=1000?3:2):1;
   var scroll=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=profileCards};Grid.SetRow(scroll,1);main.Children.Add(scroll);return main;
  }
  static string AssignmentCount(int count) {
   if(Loc.Language=="en")return count+(count==1?Loc.T(" назначение"):Loc.T(" назначений"));
   int tens=count%100, digit=count%10;
   return count+((tens>=11&&tens<=14)?Loc.T(" назначений"):digit==1?Loc.T(" назначение"):digit>=2&&digit<=4?Loc.T(" назначения"):Loc.T(" назначений"));
  }
  const string ProfileDrag="NumDeck.ProfileOrder";
  Profile draggingProfile;
  void MoveProfile(Profile profile,int to){
   int from=state.Profiles.IndexOf(profile);if(running||from<0||to<0||to>=state.Profiles.Count||from==to)return;
   var active=Profile;RecordEdit(Loc.T("Порядок профилей"));state.Profiles.RemoveAt(from);state.Profiles.Insert(to,profile);state.Active=state.Profiles.IndexOf(active);Changed();DrawAll();SaveProfileChange();
  }
  void ToggleStartupProfile(Profile profile){
   if(running||!state.Profiles.Contains(profile))return;RecordEdit(Loc.T("Стартовый профиль"));bool pin=!profile.OpenOnStartup;
   foreach(var p in state.Profiles)p.OpenOnStartup=pin&&p==profile;Changed();DrawProfileCards();SaveProfileChange();
  }
  static int ProfileInsertIndex(int from,int target,bool after){int gap=target+(after?1:0);return gap-(from<gap?1:0);}
  void AllowProfileDrag(Grid handle,Border card,Profile profile){
   handle.Background=Brushes.Transparent;handle.Cursor=Cursors.SizeAll;handle.ToolTip=Loc.T("Перетащи на другую карточку, чтобы изменить порядок");
   Point start=new Point();bool pending=false;handle.MouseLeftButtonDown+=(s,e)=>{if(running)return;start=e.GetPosition(handle);pending=handle.CaptureMouse();e.Handled=pending;};
   handle.LostMouseCapture+=(s,e)=>pending=false;handle.MouseLeftButtonUp+=(s,e)=>{if(handle.IsMouseCaptured)handle.ReleaseMouseCapture();};
   handle.MouseMove+=(s,e)=>{if(!pending||e.LeftButton!=MouseButtonState.Pressed)return;var pos=e.GetPosition(handle);if(Math.Abs(pos.X-start.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(pos.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    handle.ReleaseMouseCapture();draggingProfile=profile;try{DragDrop.DoDragDrop(handle,new DataObject(ProfileDrag,true),DragDropEffects.Move);}finally{draggingProfile=null;}};
   card.AllowDrop=true;var normal=card.BorderBrush;var edge=card.BorderThickness;
   Func<DragEventArgs,bool> valid=e=>!running&&draggingProfile!=null&&draggingProfile!=profile&&e.Data.GetDataPresent(ProfileDrag,false);
   Func<DragEventArgs,bool> after=e=>state.ProfileCardView?e.GetPosition(card).X>=card.ActualWidth/2:e.GetPosition(card).Y>=card.ActualHeight/2;
   Action clear=()=>{card.BorderBrush=normal;card.BorderThickness=edge;};
   card.DragOver+=(s,e)=>{bool ok=valid(e);if(ok){bool tail=after(e);card.BorderBrush=B(Accent);card.BorderThickness=state.ProfileCardView?new Thickness(tail?0:3,0,tail?3:0,0):new Thickness(0,tail?0:3,0,tail?3:0);}else clear();e.Effects=ok?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
   card.DragLeave+=(s,e)=>clear();card.Drop+=(s,e)=>{bool ok=valid(e);bool tail=after(e);clear();if(ok)MoveProfile(draggingProfile,ProfileInsertIndex(state.Profiles.IndexOf(draggingProfile),state.Profiles.IndexOf(profile),tail));e.Effects=ok?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
  }
  void DrawProfileCards() {
   bool list=!state.ProfileCardView;profileCards.Columns=list?1:profileSurface.ActualWidth>=1000?3:2;
   PaintProfileView(listViewButton,list);PaintProfileView(cardViewButton,!list);profileCards.Children.Clear();
   for(int i=0;i<state.Profiles.Count;i++) {
    int index=i;var profile=state.Profiles[i];bool active=index==state.Active;
    var layout=new Grid();if(list){layout.ColumnDefinitions.Add(new ColumnDefinition());layout.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});}else {layout.RowDefinitions.Add(new RowDefinition());layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(29)});}
    var top=new Grid();top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(16)});top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(list?44:54)});top.ColumnDefinitions.Add(new ColumnDefinition());layout.Children.Add(top);
    var grip=new UniformGrid{Columns=2,Rows=3,Width=8,Height=14,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
    for(int dot=0;dot<6;dot++)grip.Children.Add(new System.Windows.Shapes.Ellipse{Width=2.5,Height=2.5,Fill=B(Dim)});top.Children.Add(grip);
    var mark=new Border{Width=list?32:42,Height=list?32:42,CornerRadius=new CornerRadius(6),Background=B(active?"#324960":"#393939"),Child=ArtGlyph(profile.Icon,profile.Image,"layers",active?"#A0C9FB":Glyph,list?22:28),HorizontalAlignment=HorizontalAlignment.Left};Grid.SetColumn(mark,1);top.Children.Add(mark);
    var titles=new StackPanel {VerticalAlignment=VerticalAlignment.Center};titles.Children.Add(Text(profile.Name,list?13:15,Ink,true));titles.Children.Add(Text(AssignmentCount(profile.Slots.Values.Count(slot=>slot.Steps.Count>0)),11,Dim));Grid.SetColumn(titles,2);top.Children.Add(titles);
    var foot=new DockPanel {LastChildFill=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,list?0:4,0,0)};if(list)Grid.SetColumn(foot,1);else Grid.SetRow(foot,1);layout.Children.Add(foot);
    var commands=new StackPanel {Orientation=Orientation.Horizontal};DockPanel.SetDock(commands,Dock.Right);foot.Children.Add(commands);
    var tools=new StackPanel{Orientation=Orientation.Horizontal};commands.Children.Add(ProfileRail(tools));
    var priority=SmallButton(Text(profile.OpenOnStartup?"★":"☆",16,profile.OpenOnStartup?"#E8C371":Glyph),profile.OpenOnStartup?Loc.T("При запуске открывать последний профиль"):Loc.T("При запуске открывать этот профиль"),()=>ToggleStartupProfile(profile));tools.Children.Add(priority);
    var up=SmallButton(Icon("up",Glyph,14),Loc.T("Выше"),()=>MoveProfile(profile,index-1));up.IsEnabled=!running&&index>0;tools.Children.Add(up);
    var down=SmallButton(Icon("down",Glyph,14),Loc.T("Ниже"),()=>MoveProfile(profile,index+1));down.IsEnabled=!running&&index+1<state.Profiles.Count;tools.Children.Add(down);
    var edit=Btn(Icon("tune",Glyph,14),()=>EditProfile(false,profile));edit.Height=26;edit.Width=28;edit.Padding=new Thickness(4);edit.ToolTip=Loc.T("Настроить профиль");AutomationProperties.SetName(edit,Loc.T("Настроить профиль ")+profile.Name);tools.Children.Add(edit);
    var remove=SmallButton(Icon("close",Glyph,14),state.Profiles.Count>1?Loc.T("Удалить профиль"):Loc.T("Нельзя удалить последний профиль"),()=>DeleteProfileWithConfirm(profile));remove.IsEnabled=!running&&state.Profiles.Count>1;AutomationProperties.SetName(remove,Loc.T("Удалить профиль ")+profile.Name);tools.Children.Add(remove);
    foreach(var tool in new[]{priority,up,down,edit,remove}){StyleProfileButton(tool);tool.Width=27;tool.Height=22;tool.Margin=new Thickness(0);tool.Padding=new Thickness(2,0,2,0);tool.Background=B("Transparent");tool.BorderBrush=B("Transparent");}
    if(active){var badge=Text(Loc.T("●  Активный"),11,"#A0C9FB",true);badge.Margin=new Thickness(0,0,8,0);foot.Children.Add(badge);}
    else {var choose=Btn(Text(Loc.T("Выбрать"),11),()=>SwitchProfile(index));StyleProfileButton(choose);choose.Background=B("#343B46");choose.BorderBrush=B("#48586B");choose.Height=28;choose.Padding=new Thickness(8,0,8,0);choose.Margin=new Thickness(0,0,6,0);commands.Children.Insert(0,choose);}
    var card=Card(layout,active?"#303741":"#303030",active?"#536D8D":"#3F3F3F",list?8:12);card.Height=list?54:111;card.Margin=new Thickness(4,0,4,list?4:8);AllowProfileDrag(top,card,profile);profileCards.Children.Add(card);
   }
  }
 }
}





