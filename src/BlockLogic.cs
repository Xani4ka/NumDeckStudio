using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace NumDeck {
 internal static class BlockLogic {
  internal const string If="if-process", Else="logic-else", End="logic-end";
  internal static string Name(string value){
   var name=(value??"").Trim();if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);
   return name.Length==0||name=="."||name==".."||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0?null:name;
  }
  internal static bool Running(string name){
   return AppWindow.Match(name,false);
  }
  internal const string Unless="unless-process", Time="if-time", Days="if-days";
  internal const string At="if-minute", Before="if-before-minute", From="if-from-minute", Date="if-date", MonthDay="if-month-day", Weekend="if-weekend";
  internal static bool IsCondition(string id){switch(id){case "if-wait-window":case If:case Unless:case Time:case Days:case At:case Before:case From:case Date:case MonthDay:case Weekend:return true;default:return false;}}
  internal sealed class Plan {
   internal int[] Jump, First, Last;
   internal string[] Names;
   internal Plan(int size){Jump=new int[size];First=new int[size];Last=new int[size];}
  }
  internal static bool Minute(string value,out int minute){
   DateTime t;bool ok=DateTime.TryParseExact(value.Trim(),"HH:mm",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out t);
   minute=t.Hour*60+t.Minute;return ok;
  }
  internal static bool DayMask(string value,out int mask){
   mask=0;foreach(string part in value.Split(',')){var day=part.Trim();if(day.Length!=1||day[0]<'1'||day[0]>'7')return false;mask|=1<<(day[0]-'1');}return true;
  }
  internal static string Compile(IList<Step> steps,out Plan plan){
   plan=null;Stack<int> opens=null;
   for(int i=0;i<steps.Count;i++){
    var s=steps[i];var id=s.Id;
    if(!IsCondition(id)&&id!=Else&&id!=End)continue;
    if(plan==null){plan=new Plan(steps.Count);opens=new Stack<int>();}
    string error=null;var value=s.Value??"";
    switch(id){
     case "if-wait-window":
      int timeout;if(!int.TryParse(s.Timeout??"10",System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out timeout)||timeout<1||timeout>120){error=Loc.T("Тайм-аут: от 1 до 120 секунд.");break;}plan.First[i]=timeout;goto case If;
     case If: case Unless:
      if(plan.Names==null)plan.Names=new string[steps.Count];
      plan.Names[i]=AppWindow.Target(value,s.MatchPath);if(plan.Names[i]==null)error=Loc.T("Проверь имя процесса или путь к EXE.");opens.Push(i);break;
     case Time:
      var parts=value.Split('-');if(parts.Length!=2||!Minute(parts[0],out plan.First[i])||!Minute(parts[1],out plan.Last[i])||plan.First[i]==plan.Last[i])error=Loc.T("Укажи два разных времени в формате 09:00-18:00.");opens.Push(i);break;
     case At:case Before:case From:
      if(!Minute(value,out plan.First[i]))error=Loc.T("Введи время в формате ЧЧ:ММ, например 18:30.");opens.Push(i);break;
     case Date:
      DateTime date;if(!DateTime.TryParseExact(value.Trim(),"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out date))error=Loc.T("Введи дату в формате ГГГГ-ММ-ДД.");
      else plan.First[i]=DateKey(date);opens.Push(i);break;
     case MonthDay:
      if(!int.TryParse(value.Trim(),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out plan.First[i])||plan.First[i]<1||plan.First[i]>31)error=Loc.T("Введи число от 1 до 31.");opens.Push(i);break;
     case Weekend:opens.Push(i);break;
     case Days:
      if(!DayMask(value,out plan.First[i]))error=Loc.T("Укажи дни числами от 1 до 7 через запятую.");opens.Push(i);break;
     case Else:
      if(opens.Count==0||steps[opens.Peek()].Id==Else)error=Loc.T("Лишний блок «Иначе».");
      else{plan.Jump[opens.Pop()]=i+1;opens.Push(i);}break;
     case End:
      if(opens.Count==0)error=Loc.T("Нет открытого условия.");else plan.Jump[opens.Pop()]=i+1;break;
    }
    if(error!=null)return Loc.T("Шаг ")+(i+1)+": "+error;
   }
   return opens==null||opens.Count==0?null:Loc.T("Шаг ")+(opens.Peek()+1)+": "+Loc.T("Добавь блок «Конец условия».");
  }
  static int DateKey(DateTime t){return t.Year*10000+t.Month*100+t.Day;}
  internal static string Validate(IList<Step> steps){Plan plan;return Compile(steps,out plan);}
  internal static IEnumerable<int> Selected(IList<Step> steps,Plan plan,Func<string,bool> running,Func<DateTime> clock){
   for(int i=0;i<steps.Count;){
    if(plan==null||plan.Jump[i]==0){if(steps[i].Id!=End)yield return i;i++;continue;}
    i=Next(steps,plan,i,running,clock);
   }
  }
  internal static int Next(IList<Step> steps,Plan plan,int i,Func<string,bool> running,Func<DateTime> clock){
    bool take=false;switch(steps[i].Id){
     case "if-wait-window":take=AppWindow.Match(plan.Names[i],false,true);break;
     case If:case Unless:take=running(plan.Names[i])==(steps[i].Id==If);break;
     case Days:take=(plan.First[i]&(1<<(((int)clock().DayOfWeek+6)%7)))!=0;break;
     case Date:take=DateKey(clock())==plan.First[i];break;
     case MonthDay:take=clock().Day==plan.First[i];break;
     case Weekend:var day=clock().DayOfWeek;take=day==DayOfWeek.Saturday||day==DayOfWeek.Sunday;break;
     case At:case Before:case From:case Time:
      var t=clock();int now=t.Hour*60+t.Minute,a=plan.First[i],b=plan.Last[i];
      switch(steps[i].Id){case At:take=now==a;break;case Before:take=now<a;break;case From:take=now>=a;break;default:take=a<b?now>=a&&now<b:now>=a||now<b;break;}break;
     // Else reached from the true branch: jump directly past its End.
    }
    return take?i+1:plan.Jump[i];
  }
 }
}
