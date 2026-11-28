using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace NumDeck {
 internal static class DelayUnits {
  // Value remains integer milliseconds in every runnable configuration, even in seconds mode.
  const string Draft="seconds:";
  internal static bool Valid(string value,out int ms){return int.TryParse((value??"").Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out ms)&&ms<=30000;}
  internal static string StoreSeconds(string text){
   string s=(text??"").Trim().Replace(',','.');decimal seconds;int dot=s.IndexOf('.');
   if(s.Length>0&&(dot<0||s.Length-dot-1<=3)&&decimal.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out seconds)&&seconds<=30)
    return (seconds*1000m).ToString("0",CultureInfo.InvariantCulture);
   return Draft+text;
  }
  internal static string Number(Step step){string value=step.Value??"";if(!step.DelaySeconds)return value;
   if(value.StartsWith(Draft,StringComparison.Ordinal))return value.Substring(Draft.Length);int ms;if(!Valid(value,out ms))return value;
   return (ms/1000m).ToString("0.###",Loc.Language=="en"?CultureInfo.InvariantCulture:CultureInfo.GetCultureInfo(Loc.Language??"ru"));}
  internal static string Label(Step step){return Number(step)+" "+(step.DelaySeconds?Loc.T("с"):Loc.T("мс"));}
 }
 internal sealed partial class Studio {
  void SetDelayUnit(Step step,bool seconds){if(running||step.DelaySeconds==seconds)return;int ms;
   if(!DelayUnits.Valid(step.Value,out ms)){status.Text=step.DelaySeconds?Loc.T("Введи от 0 до 30 секунд, не более трёх знаков после запятой."):Loc.T("Задержка должна быть от 0 до 30 000 мс.");return;}
   RecordEdit(Loc.T("Единица задержки"));step.DelaySeconds=seconds;Changed();RefreshNodeValue(step);DrawInspector();}
  FrameworkElement DelayEditor(Step step){var title=Loc.T("Задержка");bool seconds=step.DelaySeconds;
   var hint=seconds?Loc.T("Введи от 0 до 30 секунд, не более трёх знаков после запятой."):Loc.T("Задержка должна быть от 0 до 30 000 мс.");
   var box=NewField(title,DelayUnits.Number(step),v=>{step.Value=seconds?DelayUnits.StoreSeconds(v):v;RefreshNodeValue(step);});box.ToolTip=hint;
   Button units=null;units=FieldButton(seconds?Loc.T("с"):Loc.T("мс"),()=>ShowChoices(units,new[]{new Choice(Loc.T("Миллисекунды"),null,!seconds,()=>SetDelayUnit(step,false)),new Choice(Loc.T("Секунды"),null,seconds,()=>SetDelayUnit(step,true))},165));units.ToolTip=Loc.T("Единица задержки");
   var pane=new StackPanel();pane.Children.Add(EditField(title,box,units));var warning=Wrap(hint,11,Dim);pane.Children.Add(warning);Action validate=()=>{int ms;warning.Visibility=DelayUnits.Valid(step.Value,out ms)?Visibility.Collapsed:Visibility.Visible;};box.TextChanged+=(s,e)=>validate();validate();return pane;
  }
 }
}
