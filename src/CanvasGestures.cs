using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NumDeck {
 internal sealed partial class Studio {
  System.Windows.Controls.Primitives.Thumb MoveHandle(){var skin=new FrameworkElementFactory(typeof(Border));skin.SetValue(Border.BackgroundProperty,Brushes.Transparent);return new System.Windows.Controls.Primitives.Thumb{Cursor=System.Windows.Input.Cursors.SizeAll,Template=new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb)){VisualTree=skin}};}
  void BindMove(System.Windows.Controls.Primitives.Thumb grip,FrameworkElement node,Action<Point> save){
   Point origin=new Point(),start=new Point();bool moved=false;var clock=new System.Diagnostics.Stopwatch();
   grip.DragStarted+=(s,e)=>{if(running){grip.CancelDrag();return;}origin=new Point(Canvas.GetLeft(node),Canvas.GetTop(node));start=System.Windows.Input.Mouse.GetPosition(graph);moved=false;clock.Reset();};
   grip.DragDelta+=(s,e)=>{if(running)return;var delta=System.Windows.Input.Mouse.GetPosition(graph)-start;if(!moved&&Math.Abs(delta.X)*zoom<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)*zoom<SystemParameters.MinimumVerticalDragDistance)return;
    moved=true;var p=Bound(origin+delta);Place(node,p.X,p.Y);node.Opacity=.78;System.Windows.Controls.Panel.SetZIndex(node,5);if(!clock.IsRunning||clock.ElapsedMilliseconds>=16){UpdateGraph();clock.Restart();}GestureLayer();gestureBox.Width=node.Width;gestureBox.Height=node.Height;gestureWire.Visibility=insertion.Visibility=Visibility.Collapsed;gestureBox.Visibility=Visibility.Visible;var snap=Snapped(p);Place(gestureBox,snap.X,snap.Y);};
   grip.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape&&grip.IsDragging){grip.CancelDrag();e.Handled=true;}};
   grip.DragCompleted+=(s,e)=>{if(!moved)return;moved=false;clock.Stop();var p=Snapped(new Point(Canvas.GetLeft(node),Canvas.GetTop(node)));if(e.Canceled||running)p=origin;else p=FreeDrop(node,p,origin);if(p!=origin){RecordEdit(Loc.T("Переместить блок"));save(p);}Place(node,p.X,p.Y);node.Opacity=1;System.Windows.Controls.Panel.SetZIndex(node,0);ClearGesture();UpdateGraph();};
  }
  Canvas gestureLayer;Rectangle gestureBox;Polyline insertion;Path gestureWire;BezierSegment gestureBend;PathFigure gestureFigure;
  void ClearGesture(){if(gestureLayer!=null)graph.Children.Remove(gestureLayer);gestureLayer=null;}
  void GestureLayer(){if(gestureLayer!=null)return;gestureLayer=new Canvas{IsHitTestVisible=false};System.Windows.Controls.Panel.SetZIndex(gestureLayer,20);graph.Children.Add(gestureLayer);
   var brush=B(Accent);gestureBox=new Rectangle{Width=NodeWidth,Height=NodeHeight,RadiusX=6,RadiusY=6,Stroke=brush,StrokeThickness=2,StrokeDashArray=new DoubleCollection{4,3}};gestureLayer.Children.Add(gestureBox);
   gestureFigure=new PathFigure();gestureBend=new BezierSegment();gestureBend.IsStroked=true;gestureFigure.Segments.Add(gestureBend);gestureWire=new Path{Data=new PathGeometry(new[]{gestureFigure}),Stroke=brush,StrokeThickness=2.5,StrokeDashArray=new DoubleCollection{4,2},StrokeDashCap=PenLineCap.Round};gestureLayer.Children.Add(gestureWire);
   insertion=new Polyline{Stroke=brush,StrokeThickness=3,StrokeLineJoin=PenLineJoin.Round};gestureLayer.Children.Add(insertion);
  }
  int CardAt(Point p){var hit=graph.InputHitTest(p) as DependencyObject;while(hit is Visual&&hit!=graph){var b=hit as Border;if(b!=null&&b.Tag is Step)return Current.Steps.IndexOf((Step)b.Tag);hit=VisualTreeHelper.GetParent(hit);}return -1;}
  bool CanRelink(int from,int target){if(Current==null||from<0||target<0||from>=Current.Steps.Count||target>=Current.Steps.Count||from==target)return false;var move=Current.Steps[target];return (target!=from+1||move.Detached)&&(branches==null||!Marker(move)&&!BlockLogic.IsCondition(move.Id));}
  void ShowGuide(Point cursor,int source,int target,bool wire){GestureLayer();gestureWire.Visibility=wire?Visibility.Visible:Visibility.Collapsed;gestureBox.Visibility=target<0?Visibility.Collapsed:Visibility.Visible;insertion.Visibility=target>=0&&!wire?Visibility.Visible:Visibility.Collapsed;
   if(target>=0){var card=cards[Current.Steps[target]];double x=Canvas.GetLeft(card),y=Canvas.GetTop(card);Place(gestureBox,x,y);if(wire)cursor=new Point(x+NodeWidth/2,y);else insertion.Points=new PointCollection{new Point(x,y+NodeHeight+4),new Point(x+NodeWidth,y+NodeHeight+4)};}
   if(wire){var card=cards[Current.Steps[source]];var p=new Point(Canvas.GetLeft(card)+NodeWidth/2,Canvas.GetTop(card)+NodeHeight);double d=Math.Max(24,Math.Abs(cursor.Y-p.Y)*.45);gestureFigure.StartPoint=p;gestureBend.Point1=new Point(p.X,p.Y+d);gestureBend.Point2=new Point(cursor.X,cursor.Y-d);gestureBend.Point3=cursor;}
  }
 }
}
