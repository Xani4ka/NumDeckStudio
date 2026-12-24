using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace NumDeck {
 internal sealed partial class Studio {
  sealed class PadSession:IDisposable {
   internal readonly Guid Id=Guid.NewGuid();internal readonly EventWaitHandle Stop;
   internal readonly TaskCompletionSource<bool> Startup=new TaskCompletionSource<bool>();
   internal bool Ready,Stopping,Switching,Pairing;internal Func<bool,Task<bool>> Lamp;internal string Error,Reason;
   internal PadSession(){Stop=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\NumDeckUsbStop-"+Id.ToString("N"));}
   internal void RequestStop(){Stopping=true;Stop.Set();}
   public void Dispose(){Stop.Dispose();}
  }
  PadSession exclusive;string lastPadError;
  CancellationTokenSource exclusiveRetry;int exclusiveRetryCount;
  static readonly int[] ExclusiveBackoffMs={2000,4000,8000,15000,30000};
  static bool IsTransientBridgeReason(string reason){
   if(String.IsNullOrEmpty(reason))return true;
   switch(reason){
    case "READER_DISCONNECTED":case "ATTACH_FAILED":case "READER_TIMEOUT":case "PAD_MISSING":case "WSL_PREFLIGHT":case "USB_SETUP_FAILED":case "START_READER":case "USB_STATE":case "NO_SERVICE":case "IMPORT_REFUSED":case "USB_REQUEST":return true;
    default:return false;
   }
  }
  // An unknown failure may repeat forever; stop after a few attempts and show the reason.
  static bool MayRetryBridge(string reason,int failures){return IsTransientBridgeReason(reason)&&(!String.IsNullOrEmpty(reason)||failures<ExclusiveBackoffMs.Length);}
  static int ExclusiveRetryDelayMs(int attempt){return ExclusiveBackoffMs[Math.Max(0,Math.Min(attempt,ExclusiveBackoffMs.Length-1))];}
  void CancelExclusiveRetry(){
   // Cancel can resume the delay inline on the WPF dispatcher.
   var retry=exclusiveRetry;
   if(retry==null)return;
   exclusiveRetry=null;
   try{retry.Cancel();}finally{retry.Dispose();}
  }
  async void ScheduleExclusiveReconnect(int delayMs,bool resetBackoff=false){
   if(closing||exitResident||!state.ExclusivePad||String.IsNullOrEmpty(state.PadPath)||padDialog!=null||training!=null||exclusive!=null)return;
   if(resetBackoff)exclusiveRetryCount=0;
   CancelExclusiveRetry();
   var cts=new CancellationTokenSource();exclusiveRetry=cts;
   try{await Task.Delay(delayMs,cts.Token);}catch(TaskCanceledException){return;}
   if(!Object.ReferenceEquals(exclusiveRetry,cts))return;
   exclusiveRetry=null;cts.Dispose();
   if(closing||exitResident||!state.ExclusivePad||String.IsNullOrEmpty(state.PadPath)||padDialog!=null||training!=null||exclusive!=null)return;
   BeginExclusive();
  }
  void OnPowerModeChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e){
   if(e.Mode!=Microsoft.Win32.PowerModes.Resume)return;
   window.Dispatcher.BeginInvoke(new Action(()=>{
    if(closing||exitResident||!state.ExclusivePad||String.IsNullOrEmpty(state.PadPath)||padDialog!=null)return;
    if(exclusive==null)ScheduleExclusiveReconnect(3000,true);
   }));
  }
  void OnExclusiveDeviceArrived(){
   if(closing||exitResident||!state.ExclusivePad||String.IsNullOrEmpty(state.PadPath))return;
   // A verified keyboard back in Windows can no longer be isolated by the old reader.
   if(exclusive!=null){
    if(exclusive.Ready&&!exclusive.Stopping){
     exclusive.Reason="READER_DISCONNECTED";exclusive.Error=BridgeError(exclusive.Reason);exclusive.RequestStop();
    }
    return;
   }
   ScheduleExclusiveReconnect(1500,true);
  }
  static readonly HashSet<string> BridgeCodes=new HashSet<string>(StandardPad().Keys,StringComparer.Ordinal);
  static string UnsupportedBindings(Dictionary<string,string> map){
   if(map==null)return null;
   // The Go reader emits the E0 Num Lock code; its non-E0 Windows alias is not an independent key.
   var missing=map.Where(p=>!BridgeCodes.Contains(p.Key)||p.Key=="S45:0"&&(!map.ContainsKey("S45:2")||map["S45:2"]!=p.Value)).Select(p=>p.Value+" ("+p.Key+")").ToArray();
   return missing.Length==0?null:Loc.T("Эти назначения не поддерживаются в режиме «Только макросы»: ")+String.Join(", ",missing);
  }
  static string BridgeError(string reason){
   switch(reason){
    case "BIND_REQUIRED":return Loc.T("Нет разрешения для USB. В настройках NumPad выбери «Только макросы» для однократного разрешения этого устройства.");
    case "BUSY":return Loc.T("Устройство уже занято другим USB/IP-клиентом. Подключение не изменено.");
    case "BIND_FAILED":return Loc.T("Windows не дала разрешение на USB. Клавиатура остаётся в обычном режиме.");
    case "READER_TIMEOUT":return Loc.T("WSL не успел открыть клавиши. Выполняется возврат NumPad в Windows.");
    case "ATTACH_FAILED":return Loc.T("Не удалось передать NumPad в WSL. Проверь, не отключён ли блок.");
    case "BAD_FRAME":return Loc.T("Мост передал неизвестное сообщение. Сеанс остановлен.");
    case "NO_SERVICE":return Loc.T("Служба usbipd не отвечает. Проверь, что usbipd-win установлен и запущен.");
    case "IMPORT_REFUSED":return Loc.T("usbipd не передал NumPad. Возможно, блок ещё занят.");
    case "NO_KEYPAD":case "USB_REQUEST":return Loc.T("Не удалось прочитать клавиши NumPad без WSL. Можно выбрать подключение через WSL в настройках.");
    case "NO_USBIPD":return Loc.T("Не установлен usbipd-win.");
    case "PAD_MISSING":case "IDENTITY_CHANGED":case "AMBIGUOUS":return Loc.T("Не удалось однозначно определить привязанный блок. Другие устройства не переключались.");
    case "SHARED_USB":return Loc.T("У этого USB-устройства есть другие функции. Выбери обычный режим, чтобы они работали в Windows.");
    case "NO_READER":case "WSL_PREFLIGHT":case "NO_WSL_MODULE":return Loc.T("Не готов компонент чтения клавиш WSL. Проверь комплект bridge и доступность WSL 2.");
    case "READER_DISCONNECTED":return Loc.T("Соединение с NumPad прервано.");
    case "DETACH_FAILED":return Loc.T("Не удалось вернуть блок Windows. Отключи и подключи USB-кабель NumPad.");
    default:return Loc.T("Не удалось открыть режим «Только макросы»: ")+reason;
   }
  }
  static string SlotFromBridge(string line,Dictionary<string,string> map){
   uint elapsed;return SlotFromBridge(line,map,out elapsed);
  }
  static string SlotFromBridge(string line,Dictionary<string,string> map,out uint elapsed){
   elapsed=0;if(line!=null&&line.Length>13){if(line.Length>24||line[13]!=' '||!UInt32.TryParse(line.Substring(14),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out elapsed))return null;line=line.Substring(0,13);}
   if(map==null||line==null||line.Length!=13||!line.StartsWith("RELEASE ",StringComparison.Ordinal))return null;
   string code=line.Substring(8),id;return BridgeCodes.Contains(code)&&map.TryGetValue(code,out id)?id:null;
  }
  internal bool NeedsPairing {get{return String.IsNullOrEmpty(state.PadPath);}}
  internal Task PendingPadStartup {get{return exclusive==null?Task.FromResult(false):exclusive.Startup.Task;}}
  async void BoundAutomaticStart(PadSession session){
   if(await Task.WhenAny(session.Startup.Task,Task.Delay(60000))==session.Startup.Task||exclusive!=session||session.Ready||session.Stopping)return;
   session.Reason="READER_TIMEOUT";session.Error=Loc.T("NumPad не ответил вовремя. Проверь подключение и повтори настройку.");session.RequestStop();status.Text=session.Error;session.Startup.TrySetResult(false);
  }
  async void BeginExclusive(PadBinding pending=null){
   bool allowBind=pending!=null;
   var target=pending??state.ActivePad();
   if(exclusive!=null||closing||exitResident||!target.ExclusivePad||String.IsNullOrEmpty(target.Path))return;
   CancelExclusiveRetry();
   string unsupported=UnsupportedBindings(target.PadKeys);if(unsupported!=null){lastPadError=unsupported;status.Text=unsupported;TrayNotice(unsupported);return;}
   var session=new PadSession{Pairing=allowBind};lastPadError=null;exclusive=session;heldPad.Clear();status.Text=Loc.T("Подключение NumPad в режиме «Только макросы»…");
   if(!allowBind)BoundAutomaticStart(session);
   bool wasReady=false;bool userStopped=false;
   Action<string> receive=line=>{
    if(line.StartsWith("ERROR ",StringComparison.Ordinal)){session.Reason=line.Substring(6);session.Error=BridgeError(session.Reason);session.RequestStop();return;}
    if(session.Stopping||closing||exitResident)return;
    if(!session.Ready&&line=="READY 1"){
     session.Ready=true;wasReady=true;exclusiveRetryCount=0;lastPadError=null;
     if(pending!=null){ApplyPad(pending);SetRegistration();}
     PadStatus();session.Startup.TrySetResult(true);RestorePadLamp();return;
    }
    if(session.Ready)ReceiveBridgeKey(line);
   };
   Action<string> note=text=>window.Dispatcher.BeginInvoke(new Action(()=>{if(journalEnabled)LogLine("Bridge: "+text);}));
   try {
    do{var failure=await FlushAsync();if(failure!=null)throw failure;}while(dirty);
    if(session.Stopping||closing||exitResident)return;
    if(state.PadWithoutWsl){
     // Queued lines run before this continuation, so a final error always follows the last key.
     string reason=await Task.Factory.StartNew(()=>DirectPad.Run(target.Path,allowBind,session.Stop,line=>window.Dispatcher.BeginInvoke(receive,line),note,lamp=>session.Lamp=lamp),CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
     if(reason!=null&&!session.Stopping)receive("ERROR "+reason);
    }else await RunWslBridge(session,target.Path,allowBind,receive,note);
    userStopped=session.Stopping&&session.Error==null;
    if(!session.Stopping&&session.Error==null)session.Error=Loc.T("Соединение с NumPad завершено.");
   }catch(Exception e){session.Error=e.Message;}finally{
    session.Dispose();exclusive=null;heldPad.Clear();if(padProbe!=null)padProbe(null);
    session.Startup.TrySetResult(false);
    if(session.Switching&&!exitResident&&!closing){
     SetRegistration();
     if(pending!=null&&!session.Ready)BeginExclusive(pending);else ScheduleExclusiveReconnect(200,true);
    }else if(!exitResident&&!closing){
     bool canRetry=!userStopped&&state.ExclusivePad&&String.Equals(state.PadPath,target.Path,StringComparison.OrdinalIgnoreCase)&&padDialog==null&&training==null&&MayRetryBridge(session.Reason,wasReady?0:exclusiveRetryCount);
     bool notifyNow=wasReady||exclusiveRetryCount==0;
     if(wasReady)exclusiveRetryCount=0;
     lastPadError=canRetry&&session.Error!=null?session.Error+" "+Loc.T("Повторное подключение…"):session.Error;
     SetRegistration();
     if(lastPadError!=null){
      status.Text=lastPadError;
      if(notifyNow)TrayNotice(lastPadError);
      if(allowBind&&!session.Ready&&window.IsVisible)Notify(Loc.T("Только внешний NumPad"),session.Error);
     }
     if(canRetry){int delay=ExclusiveRetryDelayMs(exclusiveRetryCount);exclusiveRetryCount++;ScheduleExclusiveReconnect(delay);}
    }
   }
  }
  async Task RunWslBridge(PadSession session,string path,bool allowBind,Action<string> receive,Action<string> note){
   string script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bridge","Start-ExclusivePad.ps1");if(!File.Exists(script))throw new FileNotFoundException(Loc.T("Не найден компонент bridge."));
   var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "+CommandActions.QuoteArgument(script)+" -Session "+session.Id.ToString("D")+" -EditorPid "+selfProcess+(allowBind?" -AllowBind":"")) {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
   info.EnvironmentVariables["NUMDECK_PAIRED_PATH"]=path;
   using(var child=Process.Start(info)){
    child.ErrorDataReceived+=(s,e)=>{if(!String.IsNullOrWhiteSpace(e.Data))note(e.Data.Trim());};child.BeginErrorReadLine();string line;
    while((line=await child.StandardOutput.ReadLineAsync())!=null)receive(line);
   }
  }
  // Choosing a method also turns on macros-only mode; the saved mode changes only after READY.
  void SetPadMethod(bool withoutWsl){
   bool changed=state.PadWithoutWsl!=withoutWsl;
   if(changed){state.PadWithoutWsl=withoutWsl;Changed();}
   if(String.IsNullOrEmpty(state.PadPath)&&exclusive==null){OpenPadWizard();return;}
   if(exclusive!=null){
    if(!changed&&!exclusive.Stopping)return;
    if(!exclusive.Pairing||exclusive.Ready)state.ExclusivePad=true;
    exclusive.Switching=true;exclusive.RequestStop();Changed();status.Text=Loc.T("Меняю способ подключения NumPad…");
   }else{var target=state.ActivePad();target.ExclusivePad=true;BeginExclusive(target);}
  }
  void UseOrdinaryPad(){if(exclusive==null&&!state.ExclusivePad)return;bool active=exclusive!=null;if(active)exclusive.Switching=false;StopExclusive();if(!active){lastPadError=null;SetRegistration();}}
  internal void VerifyPadMethod(){
   string path=state.PadPath;bool mode=state.ExclusivePad,method=state.PadWithoutWsl;
   try{
    state.PadPath="diagnostic-device";state.ExclusivePad=false;state.PadWithoutWsl=false;SetPadMethod(true);
    var session=exclusive;Check(session!=null&&session.Pairing&&state.PadWithoutWsl&&!state.ExclusivePad,"choosing a method starts macros-only mode from ordinary mode");
    session.RequestStop();var clock=Stopwatch.StartNew();
    while(exclusive!=null&&clock.ElapsedMilliseconds<10000)WaitForTest(Task.Delay(20));
    Check(exclusive==null&&!state.ExclusivePad,"failed connection leaves the saved mode unchanged");
    state.ExclusivePad=true;UseOrdinaryPad();Check(!state.ExclusivePad&&exclusiveRetry==null,"ordinary mode can be chosen in the same window");
   }finally{CancelExclusiveRetry();state.PadPath=path;state.ExclusivePad=mode;state.PadWithoutWsl=method;Changed();FlushForTest();}
  }
  Window BuildPadMethodDialog(){
   var parts=TupleDialog(Loc.T("Подключение NumPad"),470,430);var dialog=parts.Item1;var body=parts.Item2;
   var hint=Wrap(Loc.T("Выбери, как работает NumPad. Подключение начнётся сразу. В первый раз Windows может запросить права администратора."),12,Dim);hint.Margin=new Thickness(0,0,0,12);body.Children.Add(hint);
   bool isolated=state.ExclusivePad||exclusive!=null&&!exclusive.Stopping;
   Action<bool,Action,string,string> add=(active,select,title,text)=>{
    var box=new StackPanel{Margin=new Thickness(2)};var head=new StackPanel{Orientation=Orientation.Horizontal};
    var dot=Text(active?"●":"○",12,active?Accent:Dim,true);dot.Margin=new Thickness(0,0,6,0);head.Children.Add(dot);head.Children.Add(Text(title,13,Ink,true));box.Children.Add(head);
    var note=Wrap(text,11,Dim);note.Margin=new Thickness(0,4,0,0);box.Children.Add(note);
    var button=Btn(box,()=>{dialog.Close();select();});button.Height=Double.NaN;button.HorizontalContentAlignment=HorizontalAlignment.Left;button.Padding=new Thickness(10,8,10,8);button.Margin=new Thickness(0,0,0,8);
    button.Background=B(active?"#303741":"#282828");button.BorderBrush=B(active?Accent:Line);System.Windows.Automation.AutomationProperties.SetName(button,title);body.Children.Add(button);
   };
   add(isolated&&state.PadWithoutWsl,()=>SetPadMethod(true),Loc.T("Без WSL (новый способ)"),Loc.T("Только макросы, цифры не печатаются. Быстро, не запускает Ubuntu. Нужен только usbipd-win."));
   add(isolated&&!state.PadWithoutWsl,()=>SetPadMethod(false),Loc.T("Через WSL"),Loc.T("Только макросы, цифры не печатаются. Нужны usbipd-win и WSL 2. Подключается дольше и занимает больше памяти."));
   add(!isolated,UseOrdinaryPad,Loc.T("Обычный режим"),Loc.T("Макросы работают, но исходные цифры также попадают в активное окно."));
   return dialog;
  }
  void OpenPadMethod(){BuildPadMethodDialog().ShowDialog();}
  internal FrameworkElement PadMethodPreview(bool direct){state.PadWithoutWsl=direct;state.ExclusivePad=true;return (FrameworkElement)BuildPadMethodDialog().Content;}
  void ReceiveBridgeKey(string frame){
   uint elapsed;string id=SlotFromBridge(frame,state.PadKeys,out elapsed);
   if(padProbe!=null){if(id!=null)padProbe(id);return;}
   DispatchPadRelease(id,elapsed);
  }
  internal async Task VerifyWslPipe(){
   SetJournalEnabled(true);trace.Clear();state.PadKeys=StandardPad();var order=Catalog.Keys(1).OrderBy(k=>k.Row).ThenBy(k=>k.Col).Select(k=>k.Id).ToArray();
   foreach(var id in order){var slot=new Slot();slot.Steps.Add(new Step("delay","0"));Profile.Slots[id]=slot;}
   var alt=new SavedScenario("fixture-hold");alt.Content.Steps.Add(new Step("delay","0"));alt.Content.Steps.Add(new Step("delay","0"));state.Scenarios.Add(alt);Profile.Slots[order[0]].HoldScenario=alt.Id;
   string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"bridge","reader-linux-amd64");
   if(file.Length<3||file[1]!=':')throw new IOException("Test needs a local drive");
   string linux="/mnt/"+Char.ToLowerInvariant(file[0])+file.Substring(2).Replace((char)92,'/');
   var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"wsl.exe"),"--system --exec "+CommandActions.QuoteArgument(linux)+" --test-packets"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true};
   using(var child=Process.Start(start)){
    Check(await child.StandardOutput.ReadLineAsync()=="READY 1","reader ready");
    foreach(string id in order){var line=await child.StandardOutput.ReadLineAsync();Check(SlotFromBridge(line,state.PadKeys)==id,"packet for "+id);trace.Clear();ReceiveBridgeKey(line);var watch=Stopwatch.StartNew();while(running&&watch.ElapsedMilliseconds<5000)await Task.Delay(5);Check(!running&&trace.Count==(id==order[0]?3:2)&&trace[0]=="NumPad · "+id,"WSL release triggers only the expected assignment: "+id);}
    Check(await child.StandardOutput.ReadLineAsync()==null&&child.WaitForExit(3000)&&child.ExitCode==0,"reader clean EOF");
   }
  }
  void StopExclusive(){CancelExclusiveRetry();exclusiveRetryCount=0;state.ExclusivePad=false;Changed();if(exclusive!=null)exclusive.RequestStop();status.Text=Loc.T("Возвращаю NumPad в обычный режим Windows…");}
  internal static void VerifyBridgeFrames(){var m=StandardPad();foreach(var pair in m)Check(SlotFromBridge("RELEASE "+pair.Key,m)==pair.Value,"physical bridge mapping");Check(SlotFromBridge("RELEASE SZZ:0",m)==null&&SlotFromBridge("RELEASE S4C:0 extra",m)==null&&SlotFromBridge("READY 1",m)==null,"bridge ignores non-key frames");Check(IsTransientBridgeReason("READER_DISCONNECTED")&&IsTransientBridgeReason("ATTACH_FAILED")&&IsTransientBridgeReason("READER_TIMEOUT")&&IsTransientBridgeReason("PAD_MISSING")&&IsTransientBridgeReason(null)&&!IsTransientBridgeReason("BIND_REQUIRED")&&!IsTransientBridgeReason("BUSY")&&!IsTransientBridgeReason("NO_USBIPD")&&!IsTransientBridgeReason("BAD_FRAME"),"exclusive bridge transient error classification");DirectPadTest.Run();Check(MayRetryBridge(null,4)&&!MayRetryBridge(null,5)&&MayRetryBridge("PAD_MISSING",99)&&!MayRetryBridge("BUSY",0),"unknown bridge errors stop after five attempts");Check(ExclusiveRetryDelayMs(0)==2000&&ExclusiveRetryDelayMs(4)==30000&&ExclusiveRetryDelayMs(99)==30000,"exclusive bridge reconnect backoff");}
 }
}
