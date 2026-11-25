using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace NumDeck {
 internal static class WindowFrame {
  internal const int Height=34;
  internal static Brush Brush(string color) {return (Brush)new BrushConverter().ConvertFromString(color);}
  internal static Grid Wrap(Window window,UIElement content,bool dialog,FrameworkElement toolbar=null) {
   window.WindowStyle=WindowStyle.None;
   WindowChrome.SetWindowChrome(window,new WindowChrome {CaptionHeight=Height,ResizeBorderThickness=new Thickness(dialog?0:6),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
   var root=new Grid {Background=Brush("#272727"),UseLayoutRounding=true,SnapsToDevicePixels=true};
   root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(Height)});root.RowDefinitions.Add(new RowDefinition());
   var caption=new Grid {Background=Brush("#212121")};caption.ColumnDefinitions.Add(new ColumnDefinition());caption.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});root.Children.Add(caption);
   var left=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center};
   var mark=Mark();left.Children.Add(mark);
   var title=new TextBlock {Text=window.Title,Foreground=Brush("#E5E5E5"),FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0),TextTrimming=TextTrimming.CharacterEllipsis};left.Children.Add(title);caption.Children.Add(left);
   if(toolbar!=null) {
    toolbar.HorizontalAlignment=HorizontalAlignment.Center;toolbar.VerticalAlignment=VerticalAlignment.Center;toolbar.Margin=new Thickness(126,0,0,0);
    WindowChrome.SetIsHitTestVisibleInChrome(toolbar,true);caption.Children.Add(toolbar);
   }
   var buttons=new StackPanel {Orientation=Orientation.Horizontal};Grid.SetColumn(buttons,1);caption.Children.Add(buttons);
   if(!dialog) {
    buttons.Children.Add(CaptionButton("Свернуть","M2 7 H12",false,()=>SystemCommands.MinimizeWindow(window)));
    var max=CaptionButton("Развернуть","M2 2 H12 V12 H2 Z",false,()=>{if(window.WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(window);else SystemCommands.MaximizeWindow(window);});
    window.StateChanged+=(s,e)=>{
     bool restored=window.WindowState==WindowState.Maximized;
     max.Content=Glyph(restored?"M4 2 H12 V10 M2 4 H10 V12 H2 Z":"M2 2 H12 V12 H2 Z");
     max.ToolTip=restored?"Восстановить":"Развернуть";AutomationProperties.SetName(max,(string)max.ToolTip);
     root.Margin=new Thickness(restored?6:0);
    };buttons.Children.Add(max);
   }
   buttons.Children.Add(CaptionButton("Закрыть","M3 3 L11 11 M11 3 L3 11",true,()=>SystemCommands.CloseWindow(window)));
   Grid.SetRow(content,1);root.Children.Add(content);return root;
  }
  static FrameworkElement Mark() {
   var b=new Border {Width=17,Height=17,Background=Brush("#2A4160"),BorderBrush=Brush("#4B729D"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4)};
   var g=new UniformGrid {Rows=2,Columns=2,Margin=new Thickness(2)};
   for(int i=0;i<4;i++)g.Children.Add(new Border {Margin=new Thickness(1),Background=Brush(i==1?"#7CB7FF":"#CDDDEF"),CornerRadius=new CornerRadius(1)});
   b.Child=g;return b;
  }
  internal static void SetIcon(Window window) {
   var mark=Mark();mark.Measure(new Size(17,17));mark.Arrange(new Rect(0,0,17,17));
   var pixels=new RenderTargetBitmap(34,34,192,192,PixelFormats.Pbgra32);pixels.Render(mark);pixels.Freeze();window.Icon=pixels;
  }
  static System.Windows.Shapes.Path Glyph(string data) {return new System.Windows.Shapes.Path {Data=Geometry.Parse(data),Stroke=Brush("#DFDFDF"),StrokeThickness=1,Stretch=Stretch.None};}
  static Button CaptionButton(string name,string path,bool close,Action action) {
   var button=new Button {Content=Glyph(path),Width=42,Height=Height,ToolTip=name,Focusable=false};
   var style=new Style(typeof(Button));
   var frame=new FrameworkElementFactory(typeof(Border));frame.Name="Surface";frame.SetValue(Border.BackgroundProperty,Brush("#212121"));
   var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);frame.AppendChild(presenter);
   var template=new ControlTemplate(typeof(Button));template.VisualTree=frame;
   var hover=new Trigger {Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,Brush(close?"#943846":"#383838"),"Surface"));template.Triggers.Add(hover);
   var press=new Trigger {Property=Button.IsPressedProperty,Value=true};press.Setters.Add(new Setter(Border.BackgroundProperty,Brush(close?"#AF4251":"#484848"),"Surface"));template.Triggers.Add(press);
   style.Setters.Add(new Setter(Control.TemplateProperty,template));button.Style=style;
   AutomationProperties.SetName(button,name);WindowChrome.SetIsHitTestVisibleInChrome(button,true);button.Click+=(s,e)=>action();return button;
  }
 }
}


