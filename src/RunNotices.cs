using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NumDeck {
 internal sealed partial class Studio {
  const int ModifierWaitMs=1000,NoticeGapMinutes=5;
  readonly Dictionary<string,DateTime> runNotices=new Dictionary<string,DateTime>();
  // The same key press problem is announced once in a while; the status bar still shows it every time.
  bool MayNotify(string text,DateTime now){
   foreach(var old in runNotices.Where(n=>now<n.Value||(now-n.Value).TotalMinutes>=NoticeGapMinutes).Select(n=>n.Key).ToArray())runNotices.Remove(old);
   if(runNotices.ContainsKey(text))return false;runNotices[text]=now;return true;
  }
  void RunNotice(string text){if(tray!=null&&!window.IsVisible&&MayNotify(text,DateTime.Now))TrayNotice(text);}
  // A modifier still held on the main keyboard often goes up a moment later. The caller checks the result and the focus again.
  static async Task WaitForModifiers(Func<bool> released,int limitMs,CancellationToken token){
   var watch=Stopwatch.StartNew();while(!released()&&watch.ElapsedMilliseconds<limitMs)await Task.Delay(15,token);
  }
  internal void VerifyRunNotices(){
   var now=new DateTime(2026,1,1,12,0,0);
   Check(MayNotify("a",now)&&!MayNotify("a",now.AddMinutes(4))&&MayNotify("b",now.AddMinutes(4)),"a repeated run notice stays quiet, another one is shown");
   Check(MayNotify("a",now.AddMinutes(5))&&!MayNotify("a",now.AddMinutes(6)),"the notice returns after the pause");runNotices.Clear();
   int polls=0;WaitForTest(WaitForModifiers(()=>++polls>3,5000,CancellationToken.None));Check(polls==4,"input continues once modifiers are released");
   polls=0;WaitForTest(WaitForModifiers(()=>{polls++;return true;},5000,CancellationToken.None));Check(polls==1,"released modifiers add no delay");
   var watch=Stopwatch.StartNew();WaitForTest(WaitForModifiers(()=>false,60,CancellationToken.None));Check(watch.ElapsedMilliseconds<3000,"waiting for modifiers is limited");
  }
 }
}
