using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace NumDeck {
 internal sealed partial class Studio {
  // Set the base value first, so an interrupted animation always ends at the latest target.
  static void Transition(IAnimatable target,DependencyProperty property,double from,double to,bool visible,int ms){
   var obj=(DependencyObject)target;target.BeginAnimation(property,null);obj.SetValue(property,to);
   if(!visible||!SystemParameters.ClientAreaAnimation||Math.Abs(from-to)<.001)return;
   var anim=new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
   target.BeginAnimation(property,anim,HandoffBehavior.SnapshotAndReplace);
  }
  static void FadeIn(FrameworkElement element){Transition(element,UIElement.OpacityProperty,.55,1,element.IsVisible,145);}
  string paletteGroup=Loc.T("Запуск");
  internal static int PaletteColumns(double width) {return Math.Max(1,Math.Min(5,(int)Math.Floor(width/178)));}
  void DrawPalette(List<ActionDef> items,bool search) {
   var headings=Get<StackPanel>("PaletteCategories");var grid=Get<UniformGrid>("PaletteActions");
   headings.Children.Clear();grid.Children.Clear();
   string library=Loc.T("Мои сценарии");foreach(string label in Catalog.Actions.Select(a=>a.Group).Distinct().Concat(new[]{library})) {
    string group=label;bool active=!search&&group==paletteGroup;
    var button=Btn(IconLabel(CategoryIcon(group),active?"#D5E7FD":Glyph,group),()=>{if(active)return;paletteGroup=group;var field=Get<TextBox>("ActionSearch");if(field.Text.Length>0)field.Clear();else DrawCatalog();Get<ScrollViewer>("PaletteScroll").ScrollToTop();FadeIn(grid);});
    button.Padding=new Thickness(9,0,9,0);button.Margin=new Thickness(0,0,5,5);button.Height=24;
    button.Background=B(active?"#333E4C":"#2E2E2E");button.BorderBrush=B(active?"#547092":"#3D3D3D");
    AutomationProperties.SetName(button,Loc.T("Действия: ")+group);headings.Children.Add(button);
   }
   var filter=Get<TextBox>("ActionSearch").Text.Trim();bool showLibrary=search?(library+" "+Loc.T("Библиотека сценариев")).IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0:paletteGroup==library;
   if(showLibrary)grid.Children.Add(PaletteAction(Loc.T("Библиотека сценариев"),"library-shelf",false,OpenPersonalLibrary));
   var filtered=(search?items:items.Where(a=>a.Group==paletteGroup)).ToArray();
   foreach(var a in filtered) {
    var b=PaletteAction(a.Name,a.Icon,!a.Real,()=>AddStep(a));b.ToolTip=a.Name+(a.Real?Loc.T(" · добавить или перетащить"):Loc.T(" · только симуляция"));EnableActionDrag(b,a);grid.Children.Add(b);
   }
   if(filtered.Length==0&&!showLibrary)grid.Children.Add(PaletteAction(Loc.T("Ничего не найдено"),"search",false,null));
  }
  Button PaletteAction(string label,string icon,bool preview,Action click) {
   var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(27)});row.ColumnDefinitions.Add(new ColumnDefinition());
   row.Children.Add(Icon(icon,Glyph,16));var words=Text(label+(preview?" ◇":""),12);Grid.SetColumn(words,1);row.Children.Add(words);
   var b=SidebarRow(row,click,29,new Thickness(5,0,6,0));b.Background=B("#303030");b.Margin=new Thickness(0,0,4,4);b.IsEnabled=click!=null;
   AutomationProperties.SetName(b,label);return b;
  }
  void EnableActionDrag(Button button,ActionDef action) {
   Point start=new Point();button.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(window);
   button.PreviewMouseMove+=(s,e)=>{
    if(running||e.LeftButton!=MouseButtonState.Pressed||!button.IsMouseCaptured)return;
    var p=e.GetPosition(window);if(Math.Abs(p.X-start.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(p.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    button.ReleaseMouseCapture();DragDrop.DoDragDrop(button,new DataObject(DragType,action.Id),DragDropEffects.Copy);e.Handled=true;
   };
  }
 }
}

