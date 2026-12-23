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
  readonly List<KeyValuePair<DateTime,string>> dueScenarios=new List<KeyValuePair<DateTime,string>>();
  bool dispatching;DateTime lastScheduleMinute=DateTime.MinValue;
  // Minutes are still collected while a scheduled run is busy or waits for an answer, so the next scenario is late instead of lost.
  Task ScheduleTick(DateTime now,Func<bool> ready,Func<SavedScenario,Task> run){
   var minute=now.Date.AddMinutes(now.Hour*60+now.Minute);
   if(minute!=lastScheduleMinute&&!closing&&!closeApproved&&(dispatching||ready())){
    lastScheduleMinute=minute;
    foreach(var item in state.Scenarios.Where(x=>Due(x,now)&&!dueScenarios.Any(d=>d.Value==x.Id&&d.Key.Date==now.Date)).ToArray())dueScenarios.Add(new KeyValuePair<DateTime,string>(now,item.Id));
   }
   return dispatching||dueScenarios.Count==0?Task.FromResult(0):DispatchSchedule(ready,run);
  }
  async Task DispatchSchedule(Func<bool> ready,Func<SavedScenario,Task> run){
   dispatching=true;
   try{while(dueScenarios.Count>0&&!closing&&!closeApproved){
    if(!ready()){await Task.Delay(100);continue;}
    var next=dueScenarios[0];dueScenarios.RemoveAt(0);
    // Found by ID: undo replaces the objects. A schedule changed or switched off meanwhile no longer matches.
    var item=FindScenario(next.Value);if(!Due(item,next.Key))continue;
    item.ScheduleLast=next.Key.ToString("yyyyMMdd",CultureInfo.InvariantCulture);Changed();await run(item);
   }}finally{dispatching=false;}
  }
  void StartClock(){var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
   timer.Tick+=async(s,e)=>await ScheduleTick(DateTime.Now,()=>training==null&&padProbe==null&&window.IsEnabled,item=>Run(item.Content,IntPtr.Zero,item.Content.Title,true));
   window.Closed+=(s,e)=>timer.Stop();timer.Start();}
  // A new time or day set may still run today even if the previous one already did.
  static void SetSchedule(SavedScenario item,string time,string days){if(item.ScheduleTime!=time||item.ScheduleDays!=days)item.ScheduleLast=null;item.ScheduleTime=time;item.ScheduleDays=days;}
  void EditSchedule(SavedScenario item){var d=TupleDialog(Loc.T("Когда наступит время"),440,310);var body=d.Item2;var enabled=new CheckBox{Content=Loc.T("Запуск по расписанию"),IsChecked=!String.IsNullOrEmpty(item.ScheduleTime),Foreground=B(Ink)};body.Children.Add(enabled);var time=new TextBox{Text=item.ScheduleTime??"18:30"};var days=new TextBox{Text=item.ScheduleDays??"1,2,3,4,5"};body.Children.Add(EditField(Loc.T("Местное время (ЧЧ:ММ)"),time,null));body.Children.Add(EditField(Loc.T("Дни через запятую: 1 (пн), 7 (вс)"),days,null));var msg=Wrap("",11,Dim);body.Children.Add(msg);body.Children.Add(FieldButton(Loc.T("Сохранить"),()=>{int m,mask;bool on=enabled.IsChecked==true;if(on&&(!BlockLogic.Minute(time.Text,out m)||!BlockLogic.DayMask(days.Text,out mask))){msg.Text=Loc.T("Проверь время и дни недели.");return;}RecordEdit(Loc.T("Когда наступит время"));SetSchedule(item,on?time.Text.Trim():null,days.Text.Trim());Changed();d.Item1.DialogResult=true;}));d.Item1.ShowDialog();}
  void EditToggle(string key){var slot=TileSlot;if(slot==null||slot.Steps.Count==0)return;var d=TupleDialog(Loc.T("Кнопка-переключатель"),440,250);var body=d.Item2;body.Children.Add(Wrap(Loc.T("Первое нажатие выполняет назначение клавиши. Для второго выбери сценарий.")));var options=state.Scenarios.ToArray();var picker=new ComboBox{ItemsSource=new[]{Loc.T("Без отдельного действия")}.Concat(options.Select(x=>ScenarioLabel(new Step(ScenarioRef,x.Id)))).ToArray(),SelectedIndex=1+Array.FindIndex(options,x=>x.Id==slot.AlternateScenario)};body.Children.Add(picker);body.Children.Add(FieldButton(Loc.T("Сохранить"),()=>{RecordEdit(Loc.T("Кнопка-переключатель"));slot.AlternateScenario=picker.SelectedIndex>0?options[picker.SelectedIndex-1].Id:null;slot.AlternateNext=false;ApplyTileEdit(key,Loc.T("Назначение сохранено"));d.Item1.DialogResult=true;}));d.Item1.ShowDialog();}
  void VerifyScheduleQueue(DateTime start){
   Func<string,string,SavedScenario> add=(name,time)=>{var x=new SavedScenario(name){ScheduleTime=time,ScheduleDays="1"};state.Scenarios.Add(x);return x;};
   var items=new[]{add("q1","18:30"),add("q2","18:30"),add("q3","18:31"),add("q4","18:32"),add("q5","18:33")};var order=new List<string>();
   var gate=new TaskCompletionSource<bool>();bool free=true;
   Func<SavedScenario,Task> run=x=>{order.Add(x.Content.Title);return order.Count==1?(Task)gate.Task:Task.FromResult(0);};
   Func<int,Task> tick=m=>ScheduleTick(start.AddMinutes(m),()=>free,run);
   lastScheduleMinute=DateTime.MinValue;var busy=tick(0);tick(0);free=false;tick(1);tick(2);items[3].ScheduleTime=null;
   Check(order.Count==1&&!busy.IsCompleted,"scheduled runs wait for the current one");free=true;gate.SetResult(true);WaitForTest(busy);
   Check(String.Join(",",order)=="q1,q2,q3"&&dueScenarios.Count==0,"late scheduled runs keep their order, a switched off one is skipped");
   WaitForTest(tick(2));Check(order.Count==3,"a scheduled run is not repeated");
   free=false;WaitForTest(tick(3));free=true;Check(order.Count==3,"an open dialog alone does not queue a run");WaitForTest(tick(3));Check(order.Count==4,"the same minute runs once the dialog closes");
   order.Clear();gate=new TaskCompletionSource<bool>();foreach(var x in items)x.ScheduleLast=null;
   lastScheduleMinute=DateTime.MinValue;busy=tick(0);tick(1);CancelRuns();gate.SetResult(true);WaitForTest(busy);Check(order.Count==1,"stop also clears waiting scheduled runs");
   foreach(var x in items)state.Scenarios.Remove(x);lastScheduleMinute=DateTime.MinValue;
  }
 }
}
