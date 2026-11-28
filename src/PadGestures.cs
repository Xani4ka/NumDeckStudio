using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace NumDeck {
 internal sealed partial class Studio {
  static readonly int[] HoldTimes={300,500,700,1000,1500};
  static int HoldThreshold(Slot slot){return slot!=null&&HoldTimes.Contains(slot.HoldMs)?slot.HoldMs:700;}
  Slot GestureSlot(Slot slot,uint elapsed){
   if(slot==null||String.IsNullOrEmpty(slot.HoldScenario)||elapsed<HoldThreshold(slot))return slot;
   var scenario=FindScenario(slot.HoldScenario);return scenario==null?null:scenario.Content;
  }
  void DispatchPadRelease(string id,uint elapsed){
   Slot slot;if(id==null||running||closing||training!=null||padProbe!=null||!window.IsEnabled||!Profile.Slots.TryGetValue(id,out slot))return;
   var target=GestureSlot(slot,elapsed);if(target==null||target.Steps.Count==0)return;
   if(target==slot&&slot.AlternateScenario!=null){var other=FindScenario(slot.AlternateScenario);if(other!=null){StartPadSlot(slot.AlternateNext?other.Content:slot,MacroKeys.GetForegroundWindow(),id,()=>{slot.AlternateNext=!slot.AlternateNext;Changed();});return;}}StartPadSlot(target,MacroKeys.GetForegroundWindow(),id);
  }
  void SaveHold(string id,string scenario,int ms){
   Slot slot;Profile.Slots.TryGetValue(id,out slot);
   if(running||(scenario!=null&&FindScenario(scenario)==null)||(slot==null?scenario==null:slot.HoldScenario==scenario&&(scenario==null||HoldThreshold(slot)==ms)))return;
   RecordEdit(Loc.T("Удержание"));if(slot==null)Profile.Slots[id]=slot=new Slot();slot.HoldScenario=scenario;slot.HoldMs=scenario==null?0:ms;
   ApplyTileEdit(id,Loc.T("Назначение сохранено"));
  }
  void EditHold(string id){
   if(running)return;Slot slot;Profile.Slots.TryGetValue(id,out slot);
   var parts=TupleDialog(Loc.T("Удержание клавиши…"),470,330);var dialog=parts.Item1;var body=parts.Item2;
   body.Children.Add(Wrap(Loc.T("Короткое нажатие выполняет обычное назначение. При удержании вместо него запускается выбранный сценарий. Оба срабатывают при отпускании.")));
   var options=state.Scenarios.ToArray();var names=new[]{Loc.T("Без отдельного действия")}.Concat(options.Select(x=>String.IsNullOrWhiteSpace(x.Content.Title)?Loc.T("Без названия"):x.Content.Title)).ToArray();
   var picker=new ComboBox{ItemsSource=names,SelectedIndex=1+Array.FindIndex(options,x=>slot!=null&&x.Id==slot.HoldScenario),Margin=new Thickness(0,10,0,8)};AutomationProperties.SetName(picker,Loc.T("Сценарий"));body.Children.Add(picker);
   if(options.Length==0)body.Children.Add(Wrap(Loc.T("Сначала создай сценарий в разделе «Мои сценарии».")));
   var delay=new ComboBox{ItemsSource=HoldTimes.Select(t=>t+" "+Loc.T("мс")).ToArray(),SelectedIndex=Array.IndexOf(HoldTimes,HoldThreshold(slot))};body.Children.Add(Text(Loc.T("Порог удержания"),12));body.Children.Add(delay);delay.IsEnabled=picker.SelectedIndex>0;picker.SelectionChanged+=(s,e)=>delay.IsEnabled=picker.SelectedIndex>0;
   var apply=Btn(Loc.T("Применить"),()=>{SaveHold(id,picker.SelectedIndex<=0?null:options[picker.SelectedIndex-1].Id,HoldTimes[delay.SelectedIndex]);dialog.Close();},true);apply.HorizontalAlignment=HorizontalAlignment.Right;apply.Margin=new Thickness(0,10,0,0);body.Children.Add(apply);dialog.ShowDialog();
  }
 }
}
