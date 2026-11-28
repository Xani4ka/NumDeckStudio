using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NumDeck {
 internal sealed partial class Studio {

  const double MapLimit=4096,MaxX=3792,MaxY=3888;
  const double GraphGrid=16,NodeWidth=208,NodeHeight=70,StartX=64,StartY=32,TerminalHeight=40;
  readonly Dictionary<Step,TextBlock> nodeValues=new Dictionary<Step,TextBlock>();
  readonly Dictionary<Step,Border> cards=new Dictionary<Step,Border>();
  Canvas graph,lines,overview;
  Border overviewFrame;
  ScrollViewer graphScroll;
  ScaleTransform graphZoom;
  TextBlock zoomReadout, canvasTitle,canvasSubtitle;
  Button canvasKey, canvasNew,canvasMore;
  Step canvasSelection;
  Slot canvasSlot;
  Border endBlock,startBlock;
  BranchMap branches;
  readonly Dictionary<int,FrameworkElement> branchNodes=new Dictionary<int,FrameworkElement>();
  double zoom=1;
  FrameworkElement MakeCanvas() {
   var view=new Grid {Background=B("#252525")};var headRow=new RowDefinition {Height=new GridLength(66)};view.RowDefinitions.Add(headRow);view.RowDefinitions.Add(new RowDefinition());view.RowDefinitions.Add(new RowDefinition {Height=new GridLength(23)});
   var bar=new Grid {Margin=new Thickness(16,0,12,0)};bar.ColumnDefinitions.Add(new ColumnDefinition());bar.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});bar.RowDefinitions.Add(new RowDefinition());var smallRow=new RowDefinition {Height=new GridLength(0)};bar.RowDefinitions.Add(smallRow);view.Children.Add(bar);
   var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center};canvasTitle=Text(Loc.T("Сценарий"),17,Ink,true);canvasSubtitle=Text(Loc.T("Клавиша"),11,Dim);canvasSubtitle.Margin=new Thickness(0,3,0,0);words.Children.Add(canvasTitle);words.Children.Add(canvasSubtitle);bar.Children.Add(words);
   var tools=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(tools,1);bar.Children.Add(tools);
   canvasNew=CanvasTool(Loc.T("Новый"),Loc.T("Создать отдельный сценарий"),NewScenario);tools.Children.Add(canvasNew);
   canvasKey=CanvasTool(Loc.T("Мои сценарии"),Loc.T("Открыть сохранённый сценарий"),()=>BrowseScenarios(false));tools.Children.Add(canvasKey);
   canvasMore=CanvasTool("⋯",Loc.T("Действия со сценарием"),()=>ManageScenario(canvasMore));tools.Children.Add(canvasMore);
   var arrange=CanvasTool(Loc.T("Разложить"),Loc.T("Расставить шаги по порядку"),AutoArrange);arrange.Margin=new Thickness(12,0,0,0);tools.Children.Add(arrange);
   var zoomOut=CanvasTool("−",Loc.T("Уменьшить масштаб"),()=>SetZoom(zoom-.1));zoomOut.Margin=new Thickness(12,0,0,0);tools.Children.Add(zoomOut);
   zoomReadout=Text("100%",11,Dim);zoomReadout.Width=42;zoomReadout.TextAlignment=TextAlignment.Center;tools.Children.Add(zoomReadout);
   tools.Children.Add(CanvasTool("+",Loc.T("Увеличить масштаб"),()=>SetZoom(zoom+.1)));
   tools.Children.Add(CanvasTool(Loc.T("Вписать"),Loc.T("Вписать сценарий в область"),FitGraph));
   view.SizeChanged+=(s,e)=>{
    bool tight=e.NewSize.Width<700;headRow.Height=new GridLength(tight?84:66);smallRow.Height=new GridLength(tight?34:0);
    Grid.SetColumn(tools,tight?0:1);Grid.SetRow(tools,tight?1:0);Grid.SetColumnSpan(tools,tight?2:1);
    canvasMore.Visibility=e.NewSize.Width<340?Visibility.Collapsed:Visibility.Visible;
    if(e.NewSize.Width<428)tools.Children[tools.Children.Count-1].Visibility=Visibility.Collapsed;else tools.Children[tools.Children.Count-1].Visibility=Visibility.Visible;
   };
   var background=new DrawingBrush {TileMode=TileMode.Tile,Viewport=new Rect(0,0,16,16),ViewportUnits=BrushMappingMode.Absolute,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,16,16),Stretch=Stretch.None};
   var dots=new DrawingGroup();dots.Children.Add(new GeometryDrawing(B("#222222"),null,new RectangleGeometry(new Rect(0,0,16,16))));dots.Children.Add(new GeometryDrawing(B("#414141"),null,new EllipseGeometry(new Point(1,1),.75,.75)));background.Drawing=dots;background.Freeze();
   graph=new Canvas {Background=background,MinWidth=504,MinHeight=446,AllowDrop=true,ClipToBounds=true};graphZoom=new ScaleTransform(1,1);graph.LayoutTransform=graphZoom;
   graphScroll=new ScrollViewer {Style=(Style)window.FindResource("GraphScroll"),Content=graph,HorizontalContentAlignment=HorizontalAlignment.Left,VerticalContentAlignment=VerticalAlignment.Top,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=B("#222222")};
   var frame=new Border {BorderBrush=B("#1A1A1A"),BorderThickness=new Thickness(0,1,0,0),Child=graphScroll};Grid.SetRow(frame,1);view.Children.Add(frame);
   overview=new Canvas {Width=132,Height=80,Background=B("#23262B"),ClipToBounds=true,Cursor=Cursors.Hand};
   overviewFrame=new Border {Child=overview,BorderBrush=B("#4A515A"),BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,15,15),ToolTip=Loc.T("Кликни на мини-карте, чтобы перейти в эту область")};
   Grid.SetRow(overviewFrame,1);view.Children.Add(overviewFrame);
   overview.MouseLeftButtonDown+=(s,e)=>{var pt=e.GetPosition(overview);double scale=OverviewScale();graphScroll.ScrollToHorizontalOffset((pt.X-5)*zoom/scale-graphScroll.ViewportWidth/2);graphScroll.ScrollToVerticalOffset((pt.Y-5)*zoom/scale-graphScroll.ViewportHeight/2);e.Handled=true;};
   graphScroll.ScrollChanged+=(s,e)=>DrawOverview();
   var legend=Text(Loc.T("Колесо: прокрутка   ·   Правая кнопка: перемещение   ·   Ctrl + колесо: масштаб"),10,"#AAAAAA");legend.Margin=new Thickness(12,0,8,0);Grid.SetRow(legend,2);view.Children.Add(legend);
   graphScroll.AllowDrop=true;
   graphScroll.DragOver+=(s,e)=>{e.Effects=!running&&Current!=null&&e.Data.GetDataPresent(DragType)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
   graphScroll.Drop+=(s,e)=>{var def=Catalog.Find(e.Data.GetData(DragType) as string);if(def!=null&&!running&&Current!=null){AddStep(def,e.GetPosition(graph));e.Effects=DragDropEffects.Copy;}e.Handled=true;};
   graphScroll.PreviewMouseWheel+=(s,e)=>{
    var modifiers=Keyboard.Modifiers;
    if((modifiers&ModifierKeys.Control)!=0){ZoomAt(e.GetPosition(graphScroll),e.Delta>0?1.12:1/1.12);e.Handled=true;}
    else if((modifiers&ModifierKeys.Shift)!=0){graphScroll.ScrollToHorizontalOffset(graphScroll.HorizontalOffset-e.Delta/2.0);e.Handled=true;}
   };
   Point panStart=new Point();double panX=0,panY=0;bool panning=false;MouseButton panButton=MouseButton.Middle;
   graphScroll.PreviewMouseDown+=(s,e)=>{if(e.ChangedButton!=MouseButton.Middle&&e.ChangedButton!=MouseButton.Right&&!(e.ChangedButton==MouseButton.Left&&Keyboard.IsKeyDown(Key.Space)))return;
    panButton=e.ChangedButton;panning=graphScroll.CaptureMouse();panStart=e.GetPosition(graphScroll);panX=graphScroll.HorizontalOffset;panY=graphScroll.VerticalOffset;graphScroll.Cursor=Cursors.SizeAll;e.Handled=true;};
   graphScroll.PreviewMouseMove+=(s,e)=>{if(!panning)return;var q=e.GetPosition(graphScroll);graphScroll.ScrollToHorizontalOffset(panX+panStart.X-q.X);graphScroll.ScrollToVerticalOffset(panY+panStart.Y-q.Y);e.Handled=true;};
   graphScroll.PreviewMouseUp+=(s,e)=>{if(e.ChangedButton==panButton&&panning){panning=false;graphScroll.ReleaseMouseCapture();graphScroll.ClearValue(FrameworkElement.CursorProperty);e.Handled=true;}};
   graphScroll.LostMouseCapture+=(s,e)=>{panning=false;graphScroll.ClearValue(FrameworkElement.CursorProperty);};
   graphScroll.SizeChanged+=(s,e)=>{SetGraphRoom(e.NewSize.Width,e.NewSize.Height);DrawOverview();};
   InitEdgeInsert();return view;
  }
  Button CanvasTool(string label,string tip,Action click) {
   var button=Btn(Text(label,11),click);button.Height=26;button.MinWidth=25;button.Padding=new Thickness(6,0,6,0);button.Margin=new Thickness(4,0,0,0);button.ToolTip=tip;AutomationProperties.SetName(button,tip);return button;
  }
  void SetZoom(double next) {zoom=Limit(Math.Round(next,3),.05,1.55);graphZoom.ScaleX=zoom;graphZoom.ScaleY=zoom;SetGraphRoom(graphScroll.ActualWidth,graphScroll.ActualHeight);zoomReadout.Text=Math.Round(zoom*100)+"%";}
  void SetGraphRoom(double width,double height) {graph.MinWidth=Limit((width+320)/zoom,504,MapLimit);graph.MinHeight=Limit((height+300)/zoom,446,MapLimit);}
  void ZoomAt(Point cursor,double factor) {
   double old=zoom,x=graphScroll.HorizontalOffset,y=graphScroll.VerticalOffset;SetZoom(old*factor);
   graphScroll.UpdateLayout();graphScroll.ScrollToHorizontalOffset((x+cursor.X)*zoom/old-cursor.X);graphScroll.ScrollToVerticalOffset((y+cursor.Y)*zoom/old-cursor.Y);
  }
  void FitGraph() {
   if(graphScroll.ViewportWidth<=0||graphScroll.ViewportHeight<=0)return;
   if(Current==null||cards.Count==0||endBlock==null){graphScroll.ScrollToHome();return;}
   Rect box=CardBox(startBlock);box.Union(CardBox(endBlock));foreach(var node in LayoutCards())box.Union(CardBox(node));
   foreach(System.Windows.Shapes.Path wire in lines.Children)box.Union(wire.Data.Bounds);
   const double margin=16;SetZoom(Math.Min(1,Math.Min((graphScroll.ViewportWidth-margin*2)/box.Width,(graphScroll.ViewportHeight-margin*2)/box.Height)));graphScroll.UpdateLayout();
   graphScroll.ScrollToHorizontalOffset((box.Left+box.Width/2)*zoom-graphScroll.ViewportWidth/2);
   graphScroll.ScrollToVerticalOffset((box.Top+box.Height/2)*zoom-graphScroll.ViewportHeight/2);
  }
  static double SnapGraph(double value) {return Math.Round(value/GraphGrid,MidpointRounding.AwayFromZero)*GraphGrid;}
  static Point DefaultStepPosition(int index) {return new Point(index%2==0?64:144,112+index*112);}
  Point StepPosition(Step step,int index) {
   Point preset;if(branches==null||!branches.Positions.TryGetValue(index,out preset))preset=DefaultStepPosition(index);return Bound(new Point(step.CanvasX??preset.X,step.CanvasY??preset.Y));
  }
  static Point Bound(Point p){return new Point(Limit(p.X,16,MaxX),Limit(p.Y,96,MaxY));}
  static Point Snapped(Point p){return Bound(new Point(SnapGraph(p.X),SnapGraph(p.Y)));}
  static void SetStepPosition(Step step,Point point){point=Snapped(point);step.CanvasX=point.X;step.CanvasY=point.Y;}
  void PlaceNewStep(Slot slot,Step step,Point desired) {
   var occupied=slot.Steps.Select((existing,index)=>StepPosition(existing,index)).ToArray();
   SetStepPosition(step,desired);
   Point candidate=new Point(step.CanvasX.Value,step.CanvasY.Value);
   for(int i=0;i<slot.Steps.Count+1;i++) {
    var box=new Rect(candidate.X-8,candidate.Y-8,NodeWidth+16,NodeHeight+16);
    if(!occupied.Any(p=>box.IntersectsWith(new Rect(p.X,p.Y,NodeWidth,NodeHeight)))) {SetStepPosition(step,candidate);return;}
    candidate.Y+=96;
    if(candidate.Y>MaxY){candidate.Y=96;candidate.X=candidate.X+256>MaxX?16:candidate.X+256;}
   }
  }
  void PinPositions(Slot slot) {
   for(int i=0;i<slot.Steps.Count;i++) {var step=slot.Steps[i];var point=StepPosition(step,i);SetStepPosition(step,point);}
  }
  void AutoArrange() {
   if(running||Current==null)return;
   if(!Current.Steps.Any(s=>s.CanvasX.HasValue||s.CanvasY.HasValue||s.ThenX.HasValue||s.ThenY.HasValue)){FitGraph();return;}
   RecordEdit(Loc.T("Разложить блоки"));
   foreach(var step in Current.Steps){step.CanvasX=null;step.CanvasY=null;step.ThenX=null;step.ThenY=null;}Changed();DrawCanvas();FitGraph();
  }
  void DrawCanvas() {
   if(graph==null)return;ClearGesture();
   var slot=Current;
   if(!Object.ReferenceEquals(slot,canvasSlot)) {allBlocks=false;canvasSlot=slot;canvasSelection=null;}
   var steps=slot==null?new List<Step>():slot.Steps;
   branchNodes.Clear();branches=BranchMap.Build(steps);
   if(!steps.Contains(canvasSelection))canvasSelection=steps.FirstOrDefault();
   canvasMore.IsEnabled=slot!=null&&!running;
   canvasTitle.Text=slot!=null&&!String.IsNullOrWhiteSpace(slot.Title)?slot.Title:Loc.T("Мастерская сценариев");canvasTitle.ToolTip=canvasTitle.Text;
   canvasSubtitle.Text=slot==null?Loc.T("Сценарии не привязаны к конкретной клавише"):steps.Count==0?Loc.T("Новый сценарий  ·  без действий"):Loc.T("Независимый сценарий   /   Шагов: ")+steps.Count;
   graph.Children.Clear();cards.Clear();nodeValues.Clear();lines=new Canvas{IsHitTestVisible=false};graph.Children.Add(lines);edgePlus.Visibility=Visibility.Collapsed;edgeInsert=null;graph.Children.Add(edgePlus);
   if(slot==null){
    endBlock=null;var empty=new StackPanel();empty.Children.Add(Text(Loc.T("Создай сценарий"),17,Ink,true));var hint=Wrap(Loc.T("Собери действия на канвасе и назначь один сценарий на любые клавиши."));hint.Margin=new Thickness(0,5,0,9);empty.Children.Add(hint);empty.Children.Add(CanvasTool(Loc.T("Новый сценарий"),Loc.T("Создать сценарий"),NewScenario));
    var intro=Card(empty,"#292D35","#46536A",16);intro.Width=284;Place(intro,48,64);graph.Children.Add(intro);graph.Width=520;graph.Height=448;DrawOverview();return;
   }
   var start=startBlock=Terminal(Loc.T("Старт"),"play",true);Place(start,StartX,StartY);graph.Children.Add(start);
   if(steps.Count==0) {
    endBlock=null;
    var prompt=new StackPanel();prompt.Children.Add(Text(Loc.T("Первый шаг"),14,Ink,true));var desc=Wrap(Loc.T("Перетащи сюда действие. Линии показывают порядок запуска."),11,Dim);desc.Margin=new Thickness(0,4,0,0);prompt.Children.Add(desc);
    var drop=new Border {Width=230,Padding=new Thickness(12),Background=B("#272E36"),BorderBrush=B("#425971"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Child=prompt};
    Place(drop,64,112);graph.Children.Add(drop);graph.Width=520;graph.Height=448;DrawOverview();return;
   }
   for(int i=0;i<steps.Count;i++) {
    var step=steps[i];var node=MakeNode(step,i);cards.Add(step,node);var point=StepPosition(step,i);Place(node,point.X,point.Y);graph.Children.Add(node);
   }
   if(branches!=null){
    for(int i=0;i<steps.Count;i++)branchNodes[i]=cards[steps[i]];
    foreach(var entry in branches.Positions.Where(p=>p.Key<0)){
     int owner=~entry.Key;var step=steps[owner];var label=new Grid{Width=NodeWidth,Height=32,AllowDrop=true,ToolTip=Loc.T("Часть развилки. Можно переместить, нельзя отсоединить.")};
     label.Children.Add(new Border{Background=B("#303030"),BorderBrush=B(Line),BorderThickness=new Thickness(1),Child=IconLabel("layers",Glyph,Loc.T("То"))});var handle=MoveHandle();label.Children.Add(handle);label.PreviewMouseDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Left)SelectNode(step);};
     BindMove(handle,label,p=>{step.ThenX=p.X;step.ThenY=p.Y;});
     label.DragOver+=(s,e)=>{if(e.Data.GetDataPresent(DragType)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
     label.Drop+=(s,e)=>{var a=Catalog.Find(e.Data.GetData(DragType) as string);if(a!=null){AddStep(a,null,owner+1);e.Handled=true;}};
     var pos=Bound(new Point(step.ThenX??entry.Value.X,step.ThenY??entry.Value.Y));Place(label,pos.X,pos.Y);graph.Children.Add(label);branchNodes[entry.Key]=label;
    }
   }
   FollowAutomaticJoins();SeparateCards();
   endBlock=Terminal(Loc.T("Готово"),"close",false);graph.Children.Add(endBlock);
   UpdateGraph();HighlightNodes();
  }
  Border Terminal(string name,string icon,bool begin) {
   var contents=IconLabel(icon,begin?"#8AD0B3":Dim,name);contents.HorizontalAlignment=HorizontalAlignment.Center;
   return new Border {Width=110,Height=TerminalHeight,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),BorderBrush=B(begin?"#437364":"#484848"),Background=B(begin?"#263A35":"#2B2B2B"),Child=contents};
  }
  Border MakeNode(Step step,int index) {
   var def=Catalog.Find(step.Id);string name=def==null?step.Id:def.Name;
   var node=new Border {Width=NodeWidth,Height=NodeHeight,Background=B("#303030"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),AllowDrop=true,Tag=step,ToolTip=name};
   var body=new Grid();body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(38)});body.RowDefinitions.Add(new RowDefinition());var header=new Grid {Background=B("#353535")};
   bool structural=Marker(step)||BlockLogic.IsCondition(step.Id);if(structural){node.ToolTip=name+" · "+Loc.T("Часть развилки. Можно переместить, нельзя отсоединить.");}
   var grip=MoveHandle();
   header.Children.Add(grip);
   var top=new Grid {Margin=new Thickness(8,0,8,0),IsHitTestVisible=false};top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(29)});top.ColumnDefinitions.Add(new ColumnDefinition());top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(25)});
   top.Children.Add(Icon(def==null?"layers":def.Icon,"#A3C2E7",18));var title=Text(name,12,Ink,true);Grid.SetColumn(title,1);top.Children.Add(title);
   var number=Text((index+1).ToString("00"),10,Dim);number.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(number,2);top.Children.Add(number);header.Children.Add(top);body.Children.Add(header);
   var meta=Text(NodeSummary(step,def),11,Dim);nodeValues[step]=meta;meta.Margin=new Thickness(10,0,18,0);Grid.SetRow(meta,1);body.Children.Add(meta);
   var inPort=new Ellipse{Width=8,Height=8,Fill=B("#2E3B4A"),Stroke=B("#88B8EE"),StrokeThickness=1,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,-5,0,0),IsHitTestVisible=false};body.Children.Add(inPort);
   var outPort=new Ellipse{Width=10,Height=10,Fill=B("#6D9ED4"),Stroke=B("#1D2935"),StrokeThickness=1,VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,-5),Cursor=Cursors.Cross,ToolTip=Loc.T("Перетащи на другой блок, чтобы поставить его следующим")};Grid.SetRow(outPort,1);body.Children.Add(outPort);
   node.Child=body;AutomationProperties.SetName(node,Loc.T("Шаг ")+(index+1)+": "+name);
   node.PreviewMouseDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Left)SelectNode(step);};
   BindMove(grip,node,p=>SetStepPosition(step,p));
   Point start=new Point();bool armingLink=false,wire=false;outPort.Focusable=true;
   outPort.MouseLeftButtonDown+=(s,e)=>{if(running)return;outPort.Focus();start=e.GetPosition(graph);armingLink=outPort.CaptureMouse();e.Handled=true;};
   outPort.MouseMove+=(s,e)=>{if(!armingLink)return;var p=e.GetPosition(graph);if(!wire&&(p-start).Length*zoom<4)return;wire=true;int hit=CardAt(p);ShowGuide(p,index,CanRelink(index,hit)?hit:-1,true);};
   outPort.MouseLeftButtonUp+=(s,e)=>{if(!armingLink)return;int hit=wire?CardAt(e.GetPosition(graph)):-1;outPort.ReleaseMouseCapture();if(!running&&CanRelink(index,hit))Relink(Current,index,hit);e.Handled=true;};
   outPort.LostMouseCapture+=(s,e)=>{armingLink=wire=false;ClearGesture();};outPort.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&armingLink){outPort.ReleaseMouseCapture();e.Handled=true;}};
   node.DragOver+=(s,e)=>{if(running)return;if(e.Data.GetDataPresent(DragType)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
   node.Drop+=(s,e)=>{
    if(running)return;
    var action=Catalog.Find(e.Data.GetData(DragType) as string);if(action!=null){AddStep(action,branches==null?(Point?)e.GetPosition(graph):null,index+1);e.Handled=true;}
   };
   return node;
  }
  void RefreshNodeValue(Step step) {TextBlock label;if(nodeValues.TryGetValue(step,out label))label.Text=NodeSummary(step,Catalog.Find(step.Id));}
  static string NodeSummary(Step step,ActionDef def) {
   if(step.Id=="delay"&&!step.Detached)return DelayUnits.Label(step);
   if(step.Detached)return Loc.T("Блок отсоединён");
   if(def==null)return Loc.T("Недоступно");
   if(!def.Real)return Loc.T("Только симуляция");
   if(String.IsNullOrWhiteSpace(step.Value))return def.Hint.Length==0?def.Group:Loc.T("Нужно настроить");
   if(step.Id=="app"||step.Id=="folder"||step.Id=="file")return step.Value.Replace('\\','/').TrimEnd('/').Split('/').Last();
   return Loc.ValueLabel(step.Id,step.Value).Replace('\r',' ').Replace('\n',' ');
  }
  void SelectNode(Step step) {if(running||!allBlocks&&Object.ReferenceEquals(step,canvasSelection))return;allBlocks=false;canvasSelection=step;HighlightNodes();DrawOverview();DrawInspector();}
  void HighlightNodes() {foreach(var pair in cards)pair.Value.BorderBrush=B(allBlocks||Object.ReferenceEquals(pair.Key,canvasSelection)?"#79AEED":"#494949");}
  static void Place(UIElement element,double x,double y) {Canvas.SetLeft(element,x);Canvas.SetTop(element,y);}
  static Rect CardBox(FrameworkElement n){return new Rect(Canvas.GetLeft(n),Canvas.GetTop(n),n.Width,n.Height);}
  Point FreePoint(FrameworkElement node,Point wanted,List<Rect> used,Point fallback){
   Func<Point,bool> fits=p=>{var box=new Rect(p.X-4,p.Y-4,node.Width+8,node.Height+8);return !used.Any(r=>r.IntersectsWith(box));};
   if(fits(wanted))return wanted;fallback=Bound(fallback);if(fits(fallback))return fallback;
   for(int row=0;row<=((MaxY-96)/96);row++)for(int col=0;col<=((MaxX-16)/224);col++){
    var p=Bound(new Point(fallback.X+224*col,fallback.Y+96*row));if(fits(p))return p;
   }
   for(int y=96;y<=MaxY;y+=96)for(int x=16;x<=MaxX;x+=224){var p=new Point(x,y);if(fits(p))return p;}return wanted;
  }
  IEnumerable<FrameworkElement> LayoutCards(){foreach(var step in Current.Steps)yield return cards[step];foreach(var e in branchNodes)if(e.Key<0&&e.Key!=BranchMap.Start)yield return e.Value;}
  Point FreeDrop(FrameworkElement node,Point p,Point origin){return FreePoint(node,p,LayoutCards().Where(n=>n!=node).Select(CardBox).ToList(),origin);}
  void FollowAutomaticJoins(){
   if(branches==null)return;
   // Edges are emitted in execution order. Move only automatic joins and their
   // downstream nodes; explicit coordinates remain the user’s decision.
   var shifted=new HashSet<int>();foreach(var group in branches.Edges.Where(e=>e.Item1!=BranchMap.Start&&e.Item2!=BranchMap.Finish).GroupBy(e=>e.Item2)){
    int id=group.Key;var step=Current.Steps[id<0?~id:id];if((id<0?step.ThenY:step.CanvasY).HasValue)continue;
    if(!(id>=0&&step.Id==BlockLogic.End)&&!group.Any(e=>shifted.Contains(e.Item1)))continue;
    var node=branchNodes[id];var parents=group.Select(e=>branchNodes[e.Item1]).ToArray();double bottom=parents.Max(p=>Canvas.GetTop(p)+p.Height);
    if(bottom+24<=Canvas.GetTop(node))continue;double x=Canvas.GetLeft(node);if(id>=0&&step.Id==BlockLogic.End&&!step.CanvasX.HasValue)x=(parents.Min(p=>Canvas.GetLeft(p))+parents.Max(p=>Canvas.GetLeft(p)))/2;
    var pos=Bound(new Point(x,bottom+32));Place(node,pos.X,pos.Y);shifted.Add(id);
   }
  }
  void SeparateCards(){var used=new List<Rect>();int index=0;foreach(var n in LayoutCards()){
   Point fallback;if(branches==null||!branches.Positions.TryGetValue(index<Current.Steps.Count?index:branchNodes.First(e=>e.Value==n).Key,out fallback))fallback=DefaultStepPosition(index);
   var pos=FreePoint(n,CardBox(n).TopLeft,used,fallback);Place(n,pos.X,pos.Y);used.Add(CardBox(n));index++;}}
  static bool FixedDestination(int target,IList<Step> steps){return target<0||target==BranchMap.Finish||Marker(steps[target])||BlockLogic.IsCondition(steps[target].Id);}
  void UpdateGraph() {
   if(Current==null||Current.Steps.Count==0||endBlock==null)return;
   lines.Children.Clear();var points=Current.Steps.Where(step=>cards.ContainsKey(step)).Select(step=>cards[step]).ToArray();
   if(points.Length==0)return;var connected=Current.Steps.Where(s=>!s.Detached).Select(s=>cards[s]).ToArray();
   var last=connected.LastOrDefault()??points[0];double endY=points.Max(n=>Canvas.GetTop(n)+NodeHeight)+52;double endX=Canvas.GetLeft(last)+(NodeWidth-110)/2;
   Place(endBlock,endX,endY);
   double right=points.Max(n=>Canvas.GetLeft(n)+NodeWidth);
   foreach(var pair in branchNodes)if(pair.Key<0&&pair.Key!=BranchMap.Start){right=Math.Max(right,Canvas.GetLeft(pair.Value)+NodeWidth);endY=Math.Max(endY,Canvas.GetTop(pair.Value)+pair.Value.Height+52);}
   Place(endBlock,endX,endY);graph.Width=Limit(right+136,520,MapLimit);graph.Height=Limit(endY+TerminalHeight+32,446,MapLimit);
   if(branches!=null){
    double sx=Canvas.GetLeft(branchNodes[branches.First])+(NodeWidth-110)/2;Place(startBlock,sx,StartY);
    branchNodes[BranchMap.Start]=startBlock;branchNodes[BranchMap.Finish]=endBlock;
    foreach(var edge in branches.Edges){var a=branchNodes[edge.Item1];var b=branchNodes[edge.Item2];double x=Canvas.GetLeft(a)+a.Width/2;
     if(edge.Item1>=0&&edge.Item1<Current.Steps.Count&&BlockLogic.IsCondition(Current.Steps[edge.Item1].Id))x+=edge.Item2<0?-48:48;
     DrawLink(new Point(x,Canvas.GetTop(a)+a.Height),new Point(Canvas.GetLeft(b)+b.Width/2,Canvas.GetTop(b)),FixedDestination(edge.Item2,Current.Steps),Insertion(edge.Item1,edge.Item2));
    }DrawOverview();return;
   }
   Point previous=new Point(StartX+55,StartY+TerminalHeight);
   int source=BranchMap.Start;foreach(var node in connected) {var x=Canvas.GetLeft(node)+NodeWidth/2;var y=Canvas.GetTop(node);DrawLink(previous,new Point(x,y),Marker((Step)node.Tag)||BlockLogic.IsCondition(((Step)node.Tag).Id),Insertion(source,Current.Steps.IndexOf((Step)node.Tag)));source=Current.Steps.IndexOf((Step)node.Tag);previous=new Point(x,y+NodeHeight);}
   DrawLink(previous,new Point(endX+55,endY),true,Insertion(source,BranchMap.Finish));DrawOverview();
  }
  double OverviewScale() {return Math.Min(122/Math.Max(graph.MinWidth,graph.Width),70/Math.Max(graph.MinHeight,graph.Height));}
  void DrawOverview() {
   if(overviewFrame==null)return;
   bool show=cards.Count>0&&graphScroll.ActualWidth>=360&&graphScroll.ActualHeight>=190;
   overviewFrame.Visibility=show?Visibility.Visible:Visibility.Collapsed;if(!show)return;
   int count=cards.Count;while(overview.Children.Count>count+1)overview.Children.RemoveAt(overview.Children.Count-1);while(overview.Children.Count<count+1)overview.Children.Add(new Rectangle{IsHitTestVisible=false});int i=0;double scale=OverviewScale();
   foreach(var pair in cards){var original=pair.Value;var chip=(Rectangle)overview.Children[i++];chip.Width=NodeWidth*scale;chip.Height=NodeHeight*scale;chip.Stroke=null;chip.Fill=B(Object.ReferenceEquals(pair.Key,canvasSelection)?"#80B3ED":"#586A80");Place(chip,5+Canvas.GetLeft(original)*scale,5+Canvas.GetTop(original)*scale);}
   var frame=(Rectangle)overview.Children[count];frame.Fill=null;frame.Stroke=B("#4992E7");frame.StrokeThickness=1;frame.Width=Math.Max(1,graphScroll.ViewportWidth*scale/zoom);frame.Height=Math.Max(1,graphScroll.ViewportHeight*scale/zoom);Place(frame,5+graphScroll.HorizontalOffset*scale/zoom,5+graphScroll.VerticalOffset*scale/zoom);
  }
  static readonly DoubleCollection FixedDashes=MakeDashes();
  static DoubleCollection MakeDashes(){var d=new DoubleCollection{4,3};d.Freeze();return d;}
  void DrawLink(Point from,Point to,bool fixedLink,Tuple<int,bool> at) {
   double bend=Math.Max(20,Math.Abs(from.Y-to.Y)*.5);
   var fig=new PathFigure {StartPoint=from};
   if(to.Y>=from.Y+12)fig.Segments.Add(new BezierSegment(new Point(from.X,from.Y+bend),new Point(to.X,to.Y-bend),to,true));
   else if(Math.Abs(to.X-from.X)>NodeWidth+32){
    // Return through the space between columns, not beyond the outermost card.
    double mid=(from.X+to.X)/2,dy=Math.Min(48,Math.Max(18,Math.Abs(to.Y-from.Y)*.25));
    fig.Segments.Add(new BezierSegment(new Point(from.X,from.Y+dy),new Point(mid,from.Y+dy),new Point(mid,from.Y),true));
    fig.Segments.Add(new BezierSegment(new Point(mid,from.Y-dy),new Point(mid,to.Y-2*dy),new Point(mid,to.Y-dy),true));
    fig.Segments.Add(new BezierSegment(new Point(mid,to.Y),new Point(to.X,to.Y-dy),to,true));
   }else {
    double right=Math.Max(from.X,to.X)+NodeWidth/2+24;
    fig.Segments.Add(new BezierSegment(new Point(from.X,from.Y+24),new Point(right,from.Y+24),new Point(right,from.Y+8),true));
    fig.Segments.Add(new LineSegment(new Point(right,to.Y-16),true));
    fig.Segments.Add(new BezierSegment(new Point(right,to.Y-29),new Point(to.X,to.Y-30),to,true));
   }
   var curve=new System.Windows.Shapes.Path {Data=new PathGeometry(new[]{fig}),Stroke=B("#6794C5"),StrokeThickness=1.6};if(fixedLink){curve.StrokeDashArray=FixedDashes;curve.StrokeDashCap=PenLineCap.Round;curve.StrokeThickness=2;}curve.Tag=at;lines.Children.Add(curve);
  }
  void Relink(Slot slot,int from,int target) {
   if(from<0||target<0||from>=slot.Steps.Count||target>=slot.Steps.Count||from==target)return;
   if(target==from+1&&!slot.Steps[target].Detached)return;
   if(branches!=null){if(Marker(slot.Steps[target])||BlockLogic.IsCondition(slot.Steps[target].Id))return;RecordEdit(Loc.T("Пересвязать блоки"));var item=slot.Steps[target];var anchorStep=slot.Steps[from];slot.Steps.RemoveAt(target);slot.Steps.Insert(slot.Steps.IndexOf(anchorStep)+1,item);item.Detached=false;CanvasEditDone(item);return;}
   RecordEdit(Loc.T("Пересвязать блоки"));
   PinPositions(slot);var anchor=slot.Steps[from];var next=slot.Steps[target];next.Detached=false;slot.Steps.RemoveAt(target);slot.Steps.Insert(slot.Steps.IndexOf(anchor)+1,next);
   canvasSelection=next;Changed();PaintKeys();DrawCanvas();DrawInspector();
  }
 }
}




