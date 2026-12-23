using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NumDeck {
 internal sealed partial class Studio {
  // Different keys run side by side. Input and clipboard steps never interleave with another scenario
  // that types, uses the clipboard or opens a window: the later one waits for its turn.
  sealed class ActiveRun {internal readonly CancellationTokenSource Cancel=new CancellationTokenSource();internal string Key;internal int Kind;}
  const int MaxRuns=8,FreeRun=0,WindowRun=1,InputRun=2,LaneWaitMs=10000;
  static readonly HashSet<string> WindowSteps=new HashSet<string>{"app","web","file","folder","builtin","settings","calculator","mail-client",OpenOrShow,AppWindow.Restore};
  readonly List<ActiveRun> runs=new List<ActiveRun>(),lane=new List<ActiveRun>();bool staleEditor;
  bool running {get{return runs.Count>0;}}
  static int RunKind(IEnumerable<Step> steps){
   int kind=FreeRun;foreach(var s in steps){
    if(Catalog.SendsKeys(s.Id)||s.Id.StartsWith("clip",StringComparison.Ordinal)||s.CopyOutput&&CommandActions.IsCommand(s.Id))return InputRun;
    if(WindowSteps.Contains(s.Id))kind=WindowRun;
   }return kind;
  }
  static bool Conflicts(int a,int b){return a==InputRun&&b!=FreeRun||b==InputRun&&a!=FreeRun;}
  bool CanStartRun(string key){return runs.Count<MaxRuns&&!runs.Any(r=>r.Key==key);}
  ActiveRun BeginRun(string key,int kind){var run=new ActiveRun{Key=key,Kind=kind};runs.Add(run);return run;}
  void EndRun(ActiveRun run){lane.Remove(run);runs.Remove(run);run.Cancel.Dispose();}
  void CancelRuns(){dueScenarios.Clear();foreach(var run in runs.ToArray())if(runs.Contains(run))run.Cancel.Cancel();}
  async Task EnterLane(ActiveRun run){
   lane.Add(run);var watch=Stopwatch.StartNew();
   while(lane.TakeWhile(r=>r!=run).Any(r=>Conflicts(r.Kind,run.Kind))){
    if(watch.ElapsedMilliseconds>=LaneWaitMs)throw new InvalidOperationException(Loc.T("Другой сценарий ещё выполняется. Попробуй позже."));
    status.Text=Loc.T("Ожидание другого сценария…");await Task.Delay(30,run.Cancel.Token);
   }
  }
  // A hidden editor is redrawn once when it is opened, not after every key press.
  void DrawAfterRun(bool all){
   if(!EditorReady)return;if(tray!=null&&!window.IsVisible){staleEditor=true;return;}
   if(all)DrawAll();else DrawInspector();
  }
  internal void VerifyConcurrentRuns(){
   Func<string,string,Step> step=(id,value)=>new Step(id,value);
   Check(RunKind(new[]{step("delay","1"),step("volup","")})==FreeRun&&RunKind(new[]{step("app","x")})==WindowRun&&RunKind(new[]{step("app","x"),step("copy","")})==InputRun&&RunKind(new[]{step("clipdate","")})==InputRun,"scenario kinds");
   Check(!Conflicts(FreeRun,InputRun)&&!Conflicts(WindowRun,WindowRun)&&Conflicts(WindowRun,InputRun)&&Conflicts(InputRun,InputRun),"which scenarios wait for each other");
   var slow=new Slot();slow.Steps.Add(step("delay","30000"));var quick=new Slot();quick.Steps.Add(step("delay","0"));
   bool done=false,again=false;
   var first=Run(slow,IntPtr.Zero,"1");var second=Run(quick,IntPtr.Zero,"2",false,()=>done=true);WaitForTest(second);
   Check(done&&!first.IsCompleted&&running,"another key finishes while the first is still running");
   WaitForTest(Run(quick,IntPtr.Zero,"1",false,()=>again=true));Check(!again&&!first.IsCompleted,"the same key does not start twice");
   CancelRuns();WaitForTest(first);Check(!running&&lane.Count==0,"stop cancels every running scenario");
   var a=BeginRun("a",InputRun);var b=BeginRun("b",InputRun);var c=BeginRun("c",FreeRun);WaitForTest(EnterLane(a));
   var waiting=EnterLane(b);WaitForTest(EnterLane(c));Check(!waiting.IsCompleted,"typing waits while media does not");
   EndRun(a);WaitForTest(waiting);EndRun(b);EndRun(c);Check(!running&&lane.Count==0,"waiting scenario continues in order");
   var blocker=BeginRun("a",InputRun);WaitForTest(EnterLane(blocker));var stopped=BeginRun("b",WindowRun);var pending=EnterLane(stopped);CancelRuns();
   bool canceled=false;try{WaitForTest(pending);}catch(OperationCanceledException){canceled=true;}EndRun(stopped);EndRun(blocker);Check(canceled&&!running,"a waiting scenario can be stopped");
  }
 }
}
