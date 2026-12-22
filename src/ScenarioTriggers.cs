using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace NumDeck {
 internal sealed partial class Studio {
  const string OpenOrShow="app-open-or-show", WaitWindow="if-wait-window";
  internal static async Task<bool> WaitUntil(Func<bool> probe,int seconds,CancellationToken token){var t=Stopwatch.StartNew();while(true){token.ThrowIfCancellationRequested();if(probe())return true;var left=seconds*1000-t.ElapsedMilliseconds;if(left<=0)return false;await Task.Delay((int)Math.Min(250,left),token);}}
  static bool Due(SavedScenario s,DateTime now){int minutes,mask;return s!=null&&!String.IsNullOrEmpty(s.ScheduleTime)&&BlockLogic.Minute(s.ScheduleTime,out minutes)&&BlockLogic.DayMask(s.ScheduleDays??"",out mask)&&minutes==now.Hour*60+now.Minute&&(mask&(1<<(((int)now.DayOfWeek+6)%7)))!=0&&s.ScheduleLast!=now.ToString("yyyyMMdd",CultureInfo.InvariantCulture);}
  async Task DispatchSchedule(DateTime now,Func<DateTime> clock,Func<SavedScenario,Task> run){
   var expires=now.Date.AddMinutes(now.Hour*60+now.Minute+1);
   foreach(var item in state.Scenarios.Where(x=>Due(x,now)).ToArray()){
    if(closing||closeApproved||clock()>=expires)break;if(!state.Scenarios.Contains(item)||!Due(item,now))continue;
    item.ScheduleLast=now.ToString("yyyyMMdd",CultureInfo.InvariantCulture);Changed();await run(item);
   }
  }
  void StartClock(){var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};bool ticking=false;DateTime last=DateTime.MinValue;
   timer.Tick+=async(s,e)=>{var now=DateTime.Now;var minute=now.Date.AddMinutes(now.Hour*60+now.Minute);if(ticking||last==minute||closing||closeApproved||training!=null||padProbe!=null||!window.IsEnabled)return;
    last=minute;ticking=true;try{await DispatchSchedule(now,()=>DateTime.Now,item=>Run(item.Content,IntPtr.Zero,item.Content.Title,true));}finally{ticking=false;}};
   window.Closed+=(s,e)=>timer.Stop();timer.Start();}
  // A new time or day set may still run today even if the previous one already did.
  static void SetSchedule(SavedScenario item,string time,string days){if(item.ScheduleTime!=time||item.ScheduleDays!=days)item.ScheduleLast=null;item.ScheduleTime=time;item.ScheduleDays=days;}
  void EditSchedule(SavedScenario item){var d=TupleDialog(Loc.T("Когда наступит время"),440,310);var body=d.Item2;var enabled=new CheckBox{Content=Loc.T("Запуск по расписанию"),IsChecked=!String.IsNullOrEmpty(item.ScheduleTime),Foreground=B(Ink)};body.Children.Add(enabled);var time=new TextBox{Text=item.ScheduleTime??"18:30"};var days=new TextBox{Text=item.ScheduleDays??"1,2,3,4,5"};body.Children.Add(EditField(Loc.T("Местное время (ЧЧ:ММ)"),time,null));body.Children.Add(EditField(Loc.T("Дни через запятую: 1 (пн), 7 (вс)"),days,null));var msg=Wrap("",11,Dim);body.Children.Add(msg);body.Children.Add(FieldButton(Loc.T("Сохранить"),()=>{int m,mask;bool on=enabled.IsChecked==true;if(on&&(!BlockLogic.Minute(time.Text,out m)||!BlockLogic.DayMask(days.Text,out mask))){msg.Text=Loc.T("Проверь время и дни недели.");return;}RecordEdit(Loc.T("Когда наступит время"));SetSchedule(item,on?time.Text.Trim():null,days.Text.Trim());Changed();d.Item1.DialogResult=true;}));d.Item1.ShowDialog();}
  void EditToggle(string key){var slot=TileSlot;if(slot==null||slot.Steps.Count==0)return;var d=TupleDialog(Loc.T("Кнопка-переключатель"),440,250);var body=d.Item2;body.Children.Add(Wrap(Loc.T("Первое нажатие выполняет назначение клавиши. Для второго выбери сценарий.")));var options=state.Scenarios.ToArray();var picker=new ComboBox{ItemsSource=new[]{Loc.T("Без отдельного действия")}.Concat(options.Select(x=>ScenarioLabel(new Step(ScenarioRef,x.Id)))).ToArray(),SelectedIndex=1+Array.FindIndex(options,x=>x.Id==slot.AlternateScenario)};body.Children.Add(picker);body.Children.Add(FieldButton(Loc.T("Сохранить"),()=>{RecordEdit(Loc.T("Кнопка-переключатель"));slot.AlternateScenario=picker.SelectedIndex>0?options[picker.SelectedIndex-1].Id:null;slot.AlternateNext=false;ApplyTileEdit(key,Loc.T("Назначение сохранено"));d.Item1.DialogResult=true;}));d.Item1.ShowDialog();}
 }
}
