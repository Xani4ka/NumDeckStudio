using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
namespace NumDeck {
 internal sealed partial class Studio {
  void TileChain(StackPanel pane,Slot slot,int selectedIndex){
   var hint=Wrap(Loc.T("Порядок выполнения: сверху вниз"),12,Dim);hint.Margin=new Thickness(0,0,0,6);pane.Children.Add(hint);
   for(int i=0;i<slot.Steps.Count;i++){
    int index=i;var step=slot.Steps[i];var def=Catalog.Find(step.Id);bool open=i==selectedIndex;
    var stack=new StackPanel();var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});stack.Children.Add(row);
    string title=def==null?Loc.T("Неизвестное действие"):def.Name;var heading=Btn(Text((open?"▾  ":"▸  ")+(i+1)+".  "+title,12,Ink,true),()=>{inspectorStep=index;DrawInspector();});heading.HorizontalContentAlignment=HorizontalAlignment.Left;heading.Padding=new Thickness(6,0,6,0);heading.Height=28;AutomationProperties.SetName(heading,(i+1)+". "+title);row.Children.Add(heading);
    var controls=new StackPanel{Orientation=Orientation.Horizontal};Grid.SetColumn(controls,1);row.Children.Add(controls);
    var up=SmallButton(Icon("up",Glyph,14),Loc.T("Выше"),()=>Move(slot,index,index-1));up.IsEnabled=!running&&i>0;controls.Children.Add(up);
    var down=SmallButton(Icon("down",Glyph,14),Loc.T("Ниже"),()=>Move(slot,index,index+1));down.IsEnabled=!running&&i+1<slot.Steps.Count;controls.Children.Add(down);
    var del=SmallButton(Icon("close",Glyph,14),Loc.T("Убрать шаг"),()=>RemoveStep(slot,index));del.IsEnabled=!running;controls.Children.Add(del);
    if(open){var details=StepEditor(slot,i,true);details.Margin=new Thickness(4,5,4,0);stack.Children.Add(details);var pause=FieldButton(Loc.T("Добавить задержку"),()=>AddStep(Catalog.Find("delay"),null,index+1));pause.HorizontalAlignment=HorizontalAlignment.Left;pause.Margin=new Thickness(4,6,0,0);stack.Children.Add(pause);}
    var card=Card(stack,"#303030",open?Accent:Line,5);card.Tag=step;card.Margin=new Thickness(0,0,0,4);pane.Children.Add(card);
   }
  }
 }
}
