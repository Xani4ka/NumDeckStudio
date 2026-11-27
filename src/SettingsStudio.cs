using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace NumDeck {
 internal sealed partial class Studio {
  readonly DispatcherTimer debounce;
  bool dirty,closing,closeApproved;
  Task<Exception> saveInFlight;
  bool IsSaving {get{return saveInFlight!=null&&!saveInFlight.IsCompleted;}}

  async Task<Exception> CommitProfileChange(){
   debounce.Stop();Exception error;do{error=await FlushAsync();}while(error==null&&dirty);return error;
  }
  async void SaveProfileChange(){var error=await CommitProfileChange();if(error!=null)status.Text=Loc.T("Не удалось сохранить: ")+error.Message;}
  void Changed() {
   dirty=true;
   if(settings!=null&&!closing){debounce.Stop();debounce.Start();}
  }
  Task<Exception> FlushAsync(Action<StudioState> write=null) {
   if(IsSaving)return saveInFlight;
   if(!dirty)return Task.FromResult<Exception>(null);
   if(settings==null)return Task.FromResult<Exception>(new IOException(Loc.T("Сохранение отключено: не удалось прочитать настройки и создать резервную копию.")));
   return saveInFlight=SaveChangesAsync(write??(snapshot=>Store.Save(settings,snapshot)));
  }
  async Task<Exception> SaveChangesAsync(Action<StudioState> write) {
   do {
    try {
     // The UI owns the mutable state; only the detached snapshot goes to the worker.
     var snapshot=state.Copy();dirty=false;
     await Task.Run(()=>write(snapshot));
    } catch(Exception ex) {
     dirty=true;status.Text=Loc.T("Не удалось сохранить: ")+ex.Message;return ex;
    }
    // If the timer already elapsed while we were writing, save the newest edit now.
   } while(dirty&&!debounce.IsEnabled);
   return null;
  }
  async void OnClosing(object sender,CancelEventArgs e) {
   if(closeApproved)return;
   if(tray!=null&&!exitResident){e.Cancel=true;HideResident();return;}
   if(closing){e.Cancel=true;return;}
   if(cancelRun!=null)cancelRun.Cancel();
   debounce.Stop();
   if(!dirty&&!IsSaving)return;
   e.Cancel=true;closing=true;window.IsEnabled=false;
   await CloseAfterSave(error=>Ask(Loc.T("Не удалось сохранить настройки"),error.Message+Loc.T("\n\nВыйти без сохранения последних изменений?"),Loc.T("Выйти без сохранения")));
  }
  async Task CloseAfterSave(Func<Exception,bool> discard){
   // Return from the original Closing event before invoking Close again.
   await Dispatcher.Yield();
   var error=await FlushAsync();
   if(error!=null) {
    window.IsEnabled=true;
    if(!discard(error)) {
     exitResident=false;closing=false;return;
    }
   }
   closeApproved=true;window.Close();
  }

  internal static void WaitForTest(Task task) {
   if(!task.IsCompleted) {
    var frame=new DispatcherFrame();
    task.GetAwaiter().OnCompleted(()=>frame.Continue=false);
    Dispatcher.PushFrame(frame);
   }
   task.GetAwaiter().GetResult();
  }
  void FlushForTest() {
   debounce.Stop();var save=FlushAsync();WaitForTest(save);
   Check(save.Result==null,"settings write: "+save.Result);
  }
  internal void VerifySettingsPipeline() {
   using(var first=SettingsLease.TryAcquire(settings)) {
    Check(first!=null,"first editor acquires settings lock");
    using(var duplicate=SettingsLease.TryAcquire(settings))Check(duplicate==null,"second editor cannot open same settings");
   }
   using(var reopened=SettingsLease.TryAcquire(settings))Check(reopened!=null,"settings lock releases on exit");
   File.Delete(settings+".lock");

   var profile=Profile;var original=profile.Color;
   string firstColor="#112233",secondColor="#445566";
   int writes=0;
   using(var entered=new ManualResetEventSlim())using(var release=new ManualResetEventSlim()) {
    int uiThread=Thread.CurrentThread.ManagedThreadId;
    profile.Color=firstColor;Changed();debounce.Stop();
    var pending=FlushAsync(snapshot=>{
     Check(Thread.CurrentThread.ManagedThreadId!=uiThread,"settings are written off the UI thread");
     if(Interlocked.Increment(ref writes)==1) {
      entered.Set();Check(release.Wait(10000),"unblock background save");
      Check(snapshot.Profiles[snapshot.Active].Color==firstColor,"in-flight settings are independent of edits");
     } else Check(snapshot.Profiles[snapshot.Active].Color==secondColor,"queued save receives the new snapshot");
     Store.Save(settings,snapshot);
    });
    try {
     Check(entered.Wait(10000),"background save started");
     profile.Color=secondColor;Changed();debounce.Stop();
     Check(Object.ReferenceEquals(FlushAsync(),pending)&&writes==1,"concurrent flushes share a single writer");
    } finally {release.Set();WaitForTest(pending);}
    Check(pending.Result==null&&writes==2&&Store.Load(settings).Profiles[state.Active].Color==secondColor,"latest edit persists before flush returns");
   }
   profile.Color=original;Changed();debounce.Stop();
   var failed=FlushAsync(snapshot=>{throw new IOException("test write failure");});WaitForTest(failed);
   Check(failed.Result is IOException&&dirty,"failed save keeps edits marked for retry");
   FlushForTest();Check(Store.Load(settings).Profiles[state.Active].Color==original,"a later flush retries the failed save");

   var closed=new TaskCompletionSource<bool>();
   window.Closed+=(s,e)=>closed.TrySetResult(true);
   using(var release=new ManualResetEventSlim()) {
    profile.Color=firstColor;Changed();debounce.Stop();
    var pending=FlushAsync(snapshot=>{
     Check(release.Wait(10000),"unblock save during window close");
     Store.Save(settings,snapshot);
    });
    profile.Color=secondColor;Changed();
    try {
     window.Close();
     Check(closing&&!closed.Task.IsCompleted,"closing waits for the pending save");
    } finally {release.Set();WaitForTest(pending);}
    var end=Task.WhenAny(closed.Task,Task.Delay(10000));WaitForTest(end);
    Check(end.Result==closed.Task&&Store.Load(settings).Profiles[state.Active].Color==secondColor,"window closes only after the latest edit is written");
   }
  }
 }
}
