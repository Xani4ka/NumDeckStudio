using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NumDeck {
 internal static class StartupSplash {
  internal static Window Create(){
   Window splash;using(var stream=typeof(StartupSplash).Assembly.GetManifestResourceStream("NumDeck.StartupSplash.xaml"))splash=Loc.LoadWindow(stream);
   WindowFrame.SetIcon(splash);((Image)splash.FindName("Brand")).Source=splash.Icon;
   var drag=(Border)splash.FindName("DragArea");drag.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed)splash.DragMove();};
   var buttons=(StackPanel)splash.FindName("CaptionActions");
   buttons.Children.Add(WindowFrame.CaptionButton(Loc.T("Свернуть"),"M2 7 H12",false,()=>splash.WindowState=WindowState.Minimized,true));
   buttons.Children.Add(WindowFrame.CaptionButton(Loc.T("Скрыть в трей"),"M3 3 L11 11 M11 3 L3 11",true,()=>splash.Hide(),true));
   var keys=(Canvas)splash.FindName("Keys");
   for(int i=0;i<9;i++){
    if(i==5)continue; // One empty cell gives each key room to slide without overlapping.
    string fill=i==4?"#5088C9":i==2?"#425977":i==7?"#394D66":"#303B49";
    var tile=new Border{Tag=i,Width=24,Height=24,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),BorderBrush=WindowFrame.Brush(i==4?"#A2CEFF":"#566983"),Background=WindowFrame.Brush(fill),RenderTransform=new TranslateTransform()};
    Canvas.SetLeft(tile,2+28*(i%3));Canvas.SetTop(tile,2+28*(i/3));keys.Children.Add(tile);
   }
   return splash;
  }
  static Storyboard KeyMotion(Window splash){
   var board=new Storyboard{RepeatBehavior=RepeatBehavior.Forever};var keys=(Canvas)splash.FindName("Keys");
   int[] route={4,1,2,5,8,7,4,5};const int beat=440,slide=320;
   // Reverse the path in the second half so every colored tile reaches its original position.
   foreach(Border tile in keys.Children){int initial=(int)tile.Tag,pos=initial,empty=5;
    var x=new DoubleAnimationUsingKeyFrames();var y=new DoubleAnimationUsingKeyFrames();
    for(int n=0;n<2*route.Length;n++){
     int next=n<route.Length?route[n]:n==2*route.Length-1?5:route[2*route.Length-2-n];
     if(pos==next){foreach(bool horizontal in new[]{true,false}){
      var frames=horizontal?x:y;double origin=horizontal?initial%3:initial/3;
      frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(28*((horizontal?pos%3:pos/3)-origin),KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(n*beat))));
      frames.KeyFrames.Add(new EasingDoubleKeyFrame(28*((horizontal?empty%3:empty/3)-origin),KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(n*beat+slide)),new CubicEase{EasingMode=EasingMode.EaseInOut}));
     }pos=empty;}empty=next;
    }
    foreach(var frames in new[]{x,y})if(frames.KeyFrames.Count>0){Storyboard.SetTarget(frames,tile);Storyboard.SetTargetProperty(frames,new PropertyPath("(0).(1)",UIElement.RenderTransformProperty,frames==x?TranslateTransform.XProperty:TranslateTransform.YProperty));board.Children.Add(frames);}
   }
   board.Duration=TimeSpan.FromMilliseconds(2*route.Length*beat);return board;
  }
  internal static void VerifyMotion(){var w=Create();var board=KeyMotion(w);var tile=(Border)((Canvas)w.FindName("Keys")).Children[4];var move=(TranslateTransform)tile.RenderTransform;
   board.Begin(w,true);board.SeekAlignedToLastTick(w,TimeSpan.FromMilliseconds(350),TimeSeekOrigin.BeginTime);Studio.Check(Math.Abs(move.X-28)<.01&&move.Y==0,"splash key slides into vacant cell: "+move.X+", "+move.Y+" time="+board.GetCurrentTime(w)+" animated="+move.HasAnimatedProperties);
   board.SeekAlignedToLastTick(w,TimeSpan.FromMilliseconds(7020),TimeSeekOrigin.BeginTime);Studio.Check(move.X==0&&move.Y==0,"splash loop returns home");board.Remove(w);w.Close();}
  internal static void Run(Application app,string config,Action<Studio> ready,Action<string> failed){
   var splash=Create();bool committed=false,closed=false;app.ShutdownMode=ShutdownMode.OnExplicitShutdown;app.MainWindow=splash;
   splash.Closed+=(s,e)=>{closed=true;if(!committed)app.Shutdown();};
   EventHandler first=null;first=async(s,e)=>{
    splash.ContentRendered-=first;
    try{
     var pulse=(Border)splash.FindName("Pulse");if(SystemParameters.ClientAreaAnimation){var dance=KeyMotion(splash);dance.Begin(splash,true);splash.Closed+=(o,args)=>dance.Remove(splash);var motion=new DoubleAnimation(0,Math.Max(0,((FrameworkElement)pulse.Parent).ActualWidth-pulse.Width),TimeSpan.FromSeconds(1.35)){AutoReverse=true,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},RepeatBehavior=RepeatBehavior.Forever};((TranslateTransform)pulse.RenderTransform).BeginAnimation(TranslateTransform.XProperty,motion);}
     StudioState state=null;Exception loadError=null;try{state=await Task.Run(()=>Store.Load(config));}catch(Exception ex){loadError=ex;}
     if(closed)return;((TextBlock)splash.FindName("Stage")).Text=Loc.T("Подготовка редактора…");await Dispatcher.Yield(DispatcherPriority.Background);if(closed)return;
     var studio=new Studio(config,state,loadError);var root=(FrameworkElement)studio.Window.Content;var size=new Size(studio.Window.Width,studio.Window.Height);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
     if(closed)return;
     ready(studio);new System.Windows.Interop.WindowInteropHelper(studio.Window).EnsureHandle();var pad=studio.PendingPadStartup;
     if(!pad.IsCompleted)((TextBlock)splash.FindName("Stage")).Text=Loc.T("Подключение внешнего NumPad…");if(closed)return;
     app.MainWindow=studio.Window;committed=true;app.ShutdownMode=ShutdownMode.OnMainWindowClose;
     if(!splash.IsVisible||splash.WindowState==WindowState.Minimized){splash.Close();return;}
     EventHandler shown=null;shown=(sender,args)=>{studio.Window.ContentRendered-=shown;if(!closed)splash.Close();};studio.Window.ContentRendered+=shown;studio.Window.Show();
    }catch(Exception ex){Environment.ExitCode=1;committed=true;try{System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(config),"last-error.log"),DateTime.Now.ToString("s")+"\r\n"+ex);}catch{}if(!closed)splash.Close();try{failed(ex.Message);}finally{app.Shutdown(1);}}
   };
   splash.ContentRendered+=first;app.Run(splash);
  }
 }
}
