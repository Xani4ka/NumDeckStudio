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
  const string LinkData="NumDeck.CanvasLink";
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
  Border endBlock;
  double zoom=1;
  FrameworkElement MakeCanvas() {
   var view=new Grid {Background=B("#252525")};var headRow=new RowDefinition {Height=new GridLength(66)};view.RowDefinitions.Add(headRow);view.RowDefinitions.Add(new RowDefinition());view.RowDefinitions.Add(new RowDefinition {Height=new GridLength(23)});
   var bar=new Grid {Margin=new Thickness(16,0,12,0)};bar.ColumnDefinitions.Add(new ColumnDefinition());bar.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});bar.RowDefinitions.Add(new RowDefinition());var smallRow=new RowDefinition {Height=new GridLength(0)};bar.RowDefinitions.Add(smallRow);view.Children.Add(bar);
   var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center};canvasTitle=Text(Loc.T("Сценарий"),17,Ink,true);canvasSubtitle=Text(Loc.T("Клавиша"),11,Dim);canvasSubtitle.Margin=new Thickness(0,3,0,0);words.Children.Add(canvasTitle);words.Children.Add(canvasSubtitle);bar.Children.Add(words);
   var tools=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(tools,1);bar.Children.Add(tools);
   canvasKey=CanvasTool(Loc.T("Мои сценарии"),Loc.T("Открыть сохранённый сценарий"),()=>BrowseScenarios(false));tools.Children.Add(canvasKey);
   canvasNew=CanvasTool(Loc.T("Новый"),Loc.T("Создать отдельный сценарий"),NewScenario);tools.Children.Add(canvasNew);
   canvasMore=CanvasTool("⋯",Loc.T("Действия со сценарием"),()=>ManageScenario(canvasMore));tools.Children.Add(canvasMore);
   tools.Children.Add(CanvasTool(Loc.T("Разложить"),Loc.T("Расставить шаги по порядку"),AutoArrange));
   tools.Children.Add(CanvasTool("−",Loc.T("Уменьшить масштаб"),()=>SetZoom(zoom-.1)));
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
   return view;
  }
  Button CanvasTool(string label,string tip,Action click) {
   var button=Btn(Text(label,11),click);button.Height=26;button.MinWidth=25;button.Padding=new Thickness(6,0,6,0);button.Margin=new Thickness(4,0,0,0);button.ToolTip=tip;AutomationProperties.SetName(button,tip);return button;
  }
  void SetZoom(double next) {zoom=Limit(Math.Round(next,3),.05,1.55);graphZoom.ScaleX=zoom;graphZoom.ScaleY=zoom;SetGraphRoom(graphScroll.ActualWidth,graphScroll.ActualHeight);zoomReadout.Text=Math.Round(zoom*100)+"%";}
  void SetGraphRoom(double width,double height) {graph.MinWidth=Math.Max(504,(width+320)/zoom);graph.MinHeight=Math.Max(446,(height+300)/zoom);}
  void ZoomAt(Point cursor,double factor) {
   double old=zoom,x=graphScroll.HorizontalOffset,y=graphScroll.VerticalOffset;SetZoom(old*factor);
   graphScroll.UpdateLayout();graphScroll.ScrollToHorizontalOffset((x+cursor.X)*zoom/old-cursor.X);graphScroll.ScrollToVerticalOffset((y+cursor.Y)*zoom/old-cursor.Y);
  }
  void FitGraph() {
   if(graphScroll.ViewportWidth<=0||graphScroll.ViewportHeight<=0)return;
   SetZoom(Math.Min(1,Math.Min((graphScroll.ViewportWidth-6)/graph.Width,(graphScroll.ViewportHeight-6)/graph.Height)));
   graphScroll.ScrollToHome();
  }
  static double SnapGraph(double value) {return Math.Round(value/GraphGrid,MidpointRounding.AwayFromZero)*GraphGrid;}
  static Point DefaultStepPosition(int index) {return new Point(index%2==0?64:144,112+index*112);}
  static Point StepPosition(Step step,int index) {
   var preset=DefaultStepPosition(index);return new Point(step.CanvasX.HasValue?Limit(step.CanvasX.Value,16,6912):preset.X,step.CanvasY.HasValue?Limit(step.CanvasY.Value,96,6912):preset.Y);
  }
  static void SetStepPosition(Step step,Point point) {step.CanvasX=Limit(SnapGraph(point.X),16,6912);step.CanvasY=Limit(SnapGraph(point.Y),96,6912);}
  static void PlaceNewStep(Slot slot,Step step,Point desired) {
   var occupied=slot.Steps.Select((existing,index)=>StepPosition(existing,index)).ToArray();
   SetStepPosition(step,desired);
   Point candidate=new Point(step.CanvasX.Value,step.CanvasY.Value);
   for(int i=0;i<slot.Steps.Count+1;i++) {
    var box=new Rect(candidate.X-8,candidate.Y-8,NodeWidth+16,NodeHeight+16);
    if(!occupied.Any(p=>box.IntersectsWith(new Rect(p.X,p.Y,NodeWidth,NodeHeight)))) {SetStepPosition(step,candidate);return;}
    candidate.Y+=96;
    if(candidate.Y>6912){candidate.Y=96;candidate.X=candidate.X>6656?16:candidate.X+256;}
   }
  }
  static void PinPositions(Slot slot) {
   for(int i=0;i<slot.Steps.Count;i++) {var step=slot.Steps[i];var point=StepPosition(step,i);SetStepPosition(step,point);}
  }
  void AutoArrange() {
   if(running||Current==null)return;
   if(!Current.Steps.Any(s=>s.CanvasX.HasValue||s.CanvasY.HasValue)){graphScroll.ScrollToHome();return;}
   RecordEdit(Loc.T("Разложить блоки"));
   foreach(var step in Current.Steps){step.CanvasX=null;step.CanvasY=null;}Changed();DrawCanvas();graphScroll.ScrollToHome();
  }
  void DrawCanvas() {
   if(graph==null)return;
   var slot=Current;
   if(!Object.ReferenceEquals(slot,canvasSlot)) {canvasSlot=slot;canvasSelection=null;}
   var steps=slot==null?new List<Step>():slot.Steps;
   if(!steps.Contains(canvasSelection))canvasSelection=steps.FirstOrDefault();
   canvasMore.IsEnabled=slot!=null&&!running;
   canvasTitle.Text=slot!=null&&!String.IsNullOrWhiteSpace(slot.Title)?slot.Title:Loc.T("Мастерская сценариев");canvasTitle.ToolTip=canvasTitle.Text;
   canvasSubtitle.Text=slot==null?Loc.T("Сценарии не привязаны к конкретной клавише"):steps.Count==0?Loc.T("Новый сценарий  ·  без действий"):Loc.T("Независимый сценарий   /   Шагов: ")+steps.Count;
   graph.Children.Clear();cards.Clear();nodeValues.Clear();lines=new Canvas{IsHitTestVisible=false};graph.Children.Add(lines);
   if(slot==null){
    endBlock=null;var empty=new StackPanel();empty.Children.Add(Text(Loc.T("Создай сценарий"),17,Ink,true));var hint=Wrap(Loc.T("Собери действия на канвасе и назначь один сценарий на любые клавиши."));hint.Margin=new Thickness(0,5,0,9);empty.Children.Add(hint);empty.Children.Add(CanvasTool(Loc.T("Новый сценарий"),Loc.T("Создать сценарий"),NewScenario));
    var intro=Card(empty,"#292D35","#46536A",16);intro.Width=284;Place(intro,48,64);graph.Children.Add(intro);graph.Width=520;graph.Height=448;DrawOverview();return;
   }
   var start=Terminal(Loc.T("Старт"),"play",true);Place(start,StartX,StartY);graph.Children.Add(start);
   if(steps.Count==0) {
    endBlock=null;
    var prompt=new StackPanel();prompt.Children.Add(Text(Loc.T("Первый шаг"),14,Ink,true));var desc=Wrap(Loc.T("Перетащи сюда действие. Линии показывают порядок запуска."),11,Dim);desc.Margin=new Thickness(0,4,0,0);prompt.Children.Add(desc);
    var drop=new Border {Width=230,Padding=new Thickness(12),Background=B("#272E36"),BorderBrush=B("#425971"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Child=prompt};
    Place(drop,64,112);graph.Children.Add(drop);graph.Width=520;graph.Height=448;DrawOverview();return;
   }
   for(int i=0;i<steps.Count;i++) {
    var step=steps[i];var node=MakeNode(step,i);cards.Add(step,node);var point=StepPosition(step,i);Place(node,point.X,point.Y);graph.Children.Add(node);
   }
   endBlock=Terminal(Loc.T("Готово"),"close",false);graph.Children.Add(endBlock);
   UpdateGraph();HighlightNodes();
  }
  Border Terminal(string name,string icon,bool begin) {
   var contents=IconLabel(icon,begin?"#8AD0B3":Dim,name);contents.HorizontalAlignment=HorizontalAlignment.Center;
   return new Border {Width=110,Height=TerminalHeight,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),BorderBrush=B(begin?"#437364":"#484848"),Background=B(begin?"#263A35":"#2B2B2B"),Child=contents};
  }
  Border MakeNode(Step step,int index) {
   var def=Catalog.Find(step.Id);string name=def==null?step.Id:def.Name;
   var node=new Border {Width=NodeWidth,Height=NodeHeight,Background=B("#303030"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),AllowDrop=true,ToolTip=name};
   var body=new Grid();body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(38)});body.RowDefinitions.Add(new RowDefinition());var header=new Grid {Background=B("#353535")};
   var grip=new Thumb {Cursor=Cursors.SizeAll};var gripFactory=new FrameworkElementFactory(typeof(Border));gripFactory.SetValue(Border.BackgroundProperty,Brushes.Transparent);grip.Template=new ControlTemplate(typeof(Thumb)){VisualTree=gripFactory};
   header.Children.Add(grip);
   var top=new Grid {Margin=new Thickness(8,0,8,0),IsHitTestVisible=false};top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(29)});top.ColumnDefinitions.Add(new ColumnDefinition());top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(25)});
   top.Children.Add(Icon(def==null?"layers":def.Icon,"#A3C2E7",18));var title=Text(name,12,Ink,true);Grid.SetColumn(title,1);top.Children.Add(title);
   var number=Text((index+1).ToString("00"),10,Dim);number.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(number,2);top.Children.Add(number);header.Children.Add(top);body.Children.Add(header);
   var meta=Text(NodeSummary(step,def),11,Dim);nodeValues[step]=meta;meta.Margin=new Thickness(10,0,18,0);Grid.SetRow(meta,1);body.Children.Add(meta);
   var inPort=new Ellipse{Width=8,Height=8,Fill=B("#2E3B4A"),Stroke=B("#88B8EE"),StrokeThickness=1,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,-5,0,0),IsHitTestVisible=false};body.Children.Add(inPort);
   var outPort=new Ellipse{Width=10,Height=10,Fill=B("#6D9ED4"),Stroke=B("#1D2935"),StrokeThickness=1,VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,-5),Cursor=Cursors.Cross,ToolTip=Loc.T("Перетащи на другой блок, чтобы поставить его следующим")};Grid.SetRow(outPort,1);body.Children.Add(outPort);
   node.Child=body;AutomationProperties.SetName(node,Loc.T("Шаг ")+(index+1)+": "+name);
   node.MouseLeftButtonDown+=(s,e)=>SelectNode(step);
   Point offset=new Point();
   grip.DragStarted+=(s,e)=>{if(running){grip.CancelDrag();return;}SelectNode(step);var p=Mouse.GetPosition(graph);offset=new Point(p.X-Canvas.GetLeft(node),p.Y-Canvas.GetTop(node));};
   grip.DragDelta+=(s,e)=>{if(running)return;var p=Mouse.GetPosition(graph);Place(node,Limit(p.X-offset.X,16,6912),Limit(p.Y-offset.Y,96,6912));UpdateGraph();};
   grip.DragCompleted+=(s,e)=>{
    if(running)return;
    var origin=StepPosition(step,index);var proposed=new Point(Canvas.GetLeft(node),Canvas.GetTop(node));
    var snapped=new Point(Limit(SnapGraph(proposed.X),16,6912),Limit(SnapGraph(proposed.Y),96,6912));
    if(e.Canceled||proposed==origin||snapped==origin)Place(node,origin.X,origin.Y);
    else {RecordEdit(Loc.T("Переместить блок"));SetStepPosition(step,proposed);Place(node,step.CanvasX.Value,step.CanvasY.Value);Changed();}
    UpdateGraph();
   };
   Point start=new Point();bool armingLink=false;
   outPort.MouseLeftButtonDown+=(s,e)=>{if(running)return;SelectNode(step);start=e.GetPosition(graph);armingLink=outPort.CaptureMouse();e.Handled=true;};
   outPort.MouseLeftButtonUp+=(s,e)=>{if(armingLink){armingLink=false;outPort.ReleaseMouseCapture();e.Handled=true;}};
   outPort.LostMouseCapture+=(s,e)=>armingLink=false;
   outPort.MouseMove+=(s,e)=>{if(running||!armingLink||e.LeftButton!=MouseButtonState.Pressed)return;var p=e.GetPosition(graph);if((p-start).Length<6)return;armingLink=false;outPort.ReleaseMouseCapture();DragDrop.DoDragDrop(outPort,new DataObject(LinkData,index.ToString()),DragDropEffects.Move);e.Handled=true;};
   node.DragOver+=(s,e)=>{if(running)return;if(e.Data.GetDataPresent(LinkData)){e.Effects=DragDropEffects.Move;e.Handled=true;}else if(e.Data.GetDataPresent(DragType)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
   node.Drop+=(s,e)=>{
    if(running)return;
    int from;string link=e.Data.GetData(LinkData) as string;
    if(Int32.TryParse(link,out from)&&Current!=null&&from>=0&&from<Current.Steps.Count){Relink(Current,from,Current.Steps.IndexOf(step));e.Handled=true;return;}
    var action=Catalog.Find(e.Data.GetData(DragType) as string);if(action!=null){AddStep(action,e.GetPosition(graph),index+1);e.Handled=true;}
   };
   return node;
  }
  void RefreshNodeValue(Step step) {TextBlock label;if(nodeValues.TryGetValue(step,out label))label.Text=NodeSummary(step,Catalog.Find(step.Id));}
  static string NodeSummary(Step step,ActionDef def) {
   if(def==null)return Loc.T("Недоступно");
   if(!def.Real)return Loc.T("Только симуляция");
   if(String.IsNullOrWhiteSpace(step.Value))return def.Hint.Length==0?def.Group:Loc.T("Нужно настроить");
   if(step.Id=="app"||step.Id=="folder"||step.Id=="file")return step.Value.Replace('\\','/').TrimEnd('/').Split('/').Last();
   return Loc.ValueLabel(step.Id,step.Value).Replace('\r',' ').Replace('\n',' ')+(step.Id=="delay"?Loc.T(" мс"):"");
  }
  void SelectNode(Step step) {if(running||Object.ReferenceEquals(step,canvasSelection))return;canvasSelection=step;HighlightNodes();DrawOverview();DrawInspector();}
  void HighlightNodes() {foreach(var pair in cards)pair.Value.BorderBrush=B(Object.ReferenceEquals(pair.Key,canvasSelection)?"#79AEED":"#494949");}
  static void Place(UIElement element,double x,double y) {Canvas.SetLeft(element,x);Canvas.SetTop(element,y);}
  void UpdateGraph() {
   if(Current==null||Current.Steps.Count==0||endBlock==null)return;
   lines.Children.Clear();var points=Current.Steps.Where(step=>cards.ContainsKey(step)).Select(step=>cards[step]).ToArray();
   if(points.Length==0)return;
   var last=points[points.Length-1];double endY=points.Max(n=>Canvas.GetTop(n)+NodeHeight)+52;double endX=Canvas.GetLeft(last)+(NodeWidth-110)/2;
   Place(endBlock,endX,endY);
   double right=points.Max(n=>Canvas.GetLeft(n)+NodeWidth);graph.Width=Math.Max(520,right+64);graph.Height=Math.Max(446,endY+TerminalHeight+32);
   Point previous=new Point(StartX+55,StartY+TerminalHeight);
   foreach(var node in points) {var x=Canvas.GetLeft(node)+NodeWidth/2;var y=Canvas.GetTop(node);DrawLink(previous,new Point(x,y));previous=new Point(x,y+NodeHeight);}
   DrawLink(previous,new Point(endX+55,endY));DrawOverview();
  }
  double OverviewScale() {return Math.Min(122/Math.Max(graph.MinWidth,graph.Width),70/Math.Max(graph.MinHeight,graph.Height));}
  void DrawOverview() {
   if(overviewFrame==null)return;
   bool show=cards.Count>0&&graphScroll.ActualWidth>=360&&graphScroll.ActualHeight>=190;
   overviewFrame.Visibility=show?Visibility.Visible:Visibility.Collapsed;if(!show)return;
   overview.Children.Clear();double scale=OverviewScale();
   foreach(var pair in cards){var original=pair.Value;var chip=new Rectangle{Width=NodeWidth*scale,Height=NodeHeight*scale,Fill=B(Object.ReferenceEquals(pair.Key,canvasSelection)?"#80B3ED":"#586A80"),IsHitTestVisible=false};Place(chip,5+Canvas.GetLeft(original)*scale,5+Canvas.GetTop(original)*scale);overview.Children.Add(chip);}
   var frame=new Rectangle {Width=Math.Max(1,graphScroll.ViewportWidth*scale/zoom),Height=Math.Max(1,graphScroll.ViewportHeight*scale/zoom),Stroke=B("#4992E7"),StrokeThickness=1,IsHitTestVisible=false};
   Place(frame,5+graphScroll.HorizontalOffset*scale/zoom,5+graphScroll.VerticalOffset*scale/zoom);overview.Children.Add(frame);
  }
  void DrawLink(Point from,Point to) {
   double bend=Math.Max(20,Math.Abs(from.Y-to.Y)*.5);
   var fig=new PathFigure {StartPoint=from};
   if(to.Y>=from.Y+12)fig.Segments.Add(new BezierSegment(new Point(from.X,from.Y+bend),new Point(to.X,to.Y-bend),to,true));
   else {
    double right=Math.Max(from.X,to.X)+NodeWidth/2+24;
    fig.Segments.Add(new BezierSegment(new Point(from.X,from.Y+24),new Point(right,from.Y+24),new Point(right,from.Y+8),true));
    fig.Segments.Add(new LineSegment(new Point(right,to.Y-16),true));
    fig.Segments.Add(new BezierSegment(new Point(right,to.Y-29),new Point(to.X,to.Y-30),to,true));
   }
   var curve=new System.Windows.Shapes.Path {Data=new PathGeometry(new[]{fig}),Stroke=B("#6794C5"),StrokeThickness=1.6};lines.Children.Add(curve);
  }
  void Relink(Slot slot,int from,int target) {
   if(from<0||target<0||from>=slot.Steps.Count||target>=slot.Steps.Count||from==target)return;
   if(target==from+1)return;
   RecordEdit(Loc.T("Пересвязать блоки"));
   PinPositions(slot);var anchor=slot.Steps[from];var next=slot.Steps[target];slot.Steps.RemoveAt(target);slot.Steps.Insert(slot.Steps.IndexOf(anchor)+1,next);
   canvasSelection=next;Changed();PaintKeys();DrawCanvas();DrawInspector();
  }
 }
}




