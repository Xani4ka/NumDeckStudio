using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace NumDeck {
 internal sealed partial class Studio {
  [StructLayout(LayoutKind.Sequential)] struct PadDevice {internal IntPtr Handle;internal uint Type;}
  [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] PadDevice[] devices,ref uint count,uint size);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr device,uint command,StringBuilder name,ref uint size);
  [DllImport("user32.dll",EntryPoint="GetRawInputData")] static extern uint ReadPadHeader(IntPtr packet,uint command,out PadHeader header,ref uint size,uint headerSize);
  static string DevicePath(IntPtr handle) {
   if(handle==IntPtr.Zero)return null;uint n=0;
   if(GetRawInputDeviceInfo(handle,0x20000007,null,ref n)==UInt32.MaxValue||n==0||n>32768)return null;
   var b=new StringBuilder((int)n);return GetRawInputDeviceInfo(handle,0x20000007,b,ref n)==UInt32.MaxValue?null:b.ToString();
  }
  static IntPtr ResolvePad(string path) {
   if(String.IsNullOrEmpty(path))return IntPtr.Zero;
   uint count=0,size=(uint)Marshal.SizeOf(typeof(PadDevice));
   if(GetRawInputDeviceList(null,ref count,size)==UInt32.MaxValue||count==0)return IntPtr.Zero;
   var devices=new PadDevice[count];uint actual=GetRawInputDeviceList(devices,ref count,size);if(actual==UInt32.MaxValue)return IntPtr.Zero;
   IntPtr found=IntPtr.Zero;
   for(int i=0;i<actual;i++)if(devices[i].Type==1&&String.Equals(DevicePath(devices[i].Handle),path,StringComparison.OrdinalIgnoreCase)) {
    if(found!=IntPtr.Zero)return IntPtr.Zero;found=devices[i].Handle;
   }
   return found;
  }
  // Physical make codes, not virtual digits: navigation mode and Num Lock share a mapping.
  static string PadCode(ushort scan,ushort flags,ushort vk) {
   if(vk==255||scan==255||(scan==0&&vk==0))return null;
   return (scan==0?"V"+vk.ToString("X2"):"S"+scan.ToString("X2"))+":"+(flags&6);
  }
  static Dictionary<string,string> StandardPad() {
   var map=new Dictionary<string,string>();
   string[] ids={"num","div","mul","sub","7","8","9","add","4","5","6","1","2","3","enter","0","dot","home","tab","mail","calc","back","space"};
   int[] scans={0x45,0x35,0x37,0x4a,0x47,0x48,0x49,0x4e,0x4b,0x4c,0x4d,0x4f,0x50,0x51,0x1c,0x52,0x53,0x47,0xf,0x6c,0x21,0xe,0x39};
   for(int i=0;i<ids.Length;i++)map[PadCode((ushort)scans[i],(ushort)(i==0||i==1||i==14||i==17||i==19||i==20?2:0),1)]=ids[i];
   map[PadCode(0x45,0,1)]="num";return map;
  }
  [DllImport("user32.dll")] static extern int GetMessageTime();
  readonly Dictionary<string,uint> heldPad=new Dictionary<string,uint>();
  IntPtr padHandle;HwndSource padSource;bool rawActive,exitResident;
  Forms.NotifyIcon tray;Action<IntPtr,PadPacket> training;
  Window padDialog;Action<IntPtr> padDeviceRemoved;
  void TrayNotice(string text){if(tray!=null&&!window.IsVisible)tray.ShowBalloonTip(3000,"NumDeck Studio",text,Forms.ToolTipIcon.Info);}
  async void HideResident(){await HideResidentAsync(TrayNotice);}
  async System.Threading.Tasks.Task HideResidentAsync(Action<string> notify){window.Hide();if(dirty||IsSaving){debounce.Stop();var error=await FlushAsync();if(error!=null)notify(Loc.T("Не удалось сохранить настройки."));}}
  void RestoreResident(){EnsureEditor();if(staleEditor){staleEditor=false;DrawAll();}window.Show();if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();}
  internal void ShowFromSecondLaunch(){if(closing||exitResident)return;RestoreResident();foreach(Window child in window.OwnedWindows)if(child.IsVisible){child.Activate();break;}}
  string logonKey=LogonStart.RunKey;
  string LogonMarker {get{return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settings),"logon-choice.seen");}}
  void LogonError(){string error=Loc.T("Не удалось изменить автозапуск.");status.Text=error;TrayNotice(error);}
  internal void OfferLogon(){
   if(settings==null)return;
   try{Get<Border>("LogonOffer").Visibility=!System.IO.File.Exists(LogonMarker)&&!LogonStart.Registered(logonKey)?Visibility.Visible:Visibility.Collapsed;}
   catch(Exception){LogonError();}
  }
  void ApplyLogonChoice(bool? enable){
   try{if(enable.HasValue)LogonStart.Set(logonKey,typeof(Studio).Assembly.Location,enable.Value);
    if(settings!=null){System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(settings));System.IO.File.WriteAllText(LogonMarker,"");}
    Get<Border>("LogonOffer").Visibility=Visibility.Collapsed;
   }catch(Exception){LogonError();}
  }
  Choice[] SettingsChoices(bool enabled){return new[]{new Choice(Loc.T("Автозапуск при входе"),null,enabled,()=>ApplyLogonChoice(!enabled)),new Choice(Loc.T("Язык"),null,false,ChooseLanguage),new Choice(Loc.T("Настроить NumPad"),null,false,OpenPadWizard),new Choice(Loc.T("Подключение NumPad"),null,false,OpenPadMethod)};}
  void OpenLogonSettings(){try{bool enabled=LogonStart.Registered(logonKey);
   ShowChoices(Get<Button>("AppSettings"),SettingsChoices(enabled),220,compactLabels:true);
   }catch(Exception){LogonError();}}
  internal void VerifyLogonOffer(string testKey){
   logonKey=testKey;try{
    var offer=Get<Border>("LogonOffer");Check(offer.Visibility==Visibility.Collapsed,"no automatic tray prompt");OfferLogon();Check(offer.Visibility==Visibility.Visible,"first interactive launch offers logon");
    Get<Button>("DeclineLogon").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));OfferLogon();Check(offer.Visibility==Visibility.Collapsed&&!LogonStart.Registered(testKey),"decline persists without enabling");
    System.IO.File.Delete(LogonMarker);OfferLogon();Get<Button>("EnableLogon").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(LogonStart.Registered(testKey)&&offer.Visibility==Visibility.Collapsed,"accept enables");
    ToggleLogon();OfferLogon();Check(!LogonStart.Registered(testKey)&&offer.Visibility==Visibility.Collapsed,"disable without another offer");
   }finally{System.IO.File.Delete(LogonMarker);logonKey=LogonStart.RunKey;}
  }
  void ToggleLogon(){
   try{ApplyLogonChoice(!LogonStart.Registered(logonKey));}catch(Exception){LogonError();}
  }
  internal void InitializeResident() {
   StartClock();
   var menu=new DeckTrayMenu(ShowFromSecondLaunch,()=>{RestoreResident();OpenPadWizard();},CancelRuns,ToggleLogon,()=>{if(!window.IsEnabled){RestoreResident();return;}exitResident=true;RestoreResident();window.Close();if(window.IsVisible&&!closing&&!closeApproved)exitResident=false;});
   menu.Opening+=(s,e)=>{try{menu.Logon.Checked=LogonStart.Registered(LogonStart.RunKey);menu.Logon.Enabled=true;}catch(UnauthorizedAccessException){menu.Logon.Enabled=false;}catch(System.Security.SecurityException){menu.Logon.Enabled=false;}bool isolated=exclusive!=null&&exclusive.Ready&&!exclusive.Stopping;bool online=isolated||exclusive==null&&!state.ExclusivePad&&rawActive&&padHandle!=IntPtr.Zero;menu.UpdateStatus(Profile.Name,online,isolated?Loc.T("NumPad · только макросы"):online?Loc.T("NumPad подключён"):String.IsNullOrEmpty(state.PadPath)?Loc.T("NumPad не настроен"):Loc.T("NumPad не подключён"),running);};
   var trayIcon=DeckBrand.IconAt(Forms.SystemInformation.SmallIconSize.Width);
   tray=new Forms.NotifyIcon{Icon=trayIcon,Text="NumDeck Studio "+AppVersion,ContextMenuStrip=menu,Visible=true};tray.DoubleClick+=(s,e)=>RestoreResident();
   window.SourceInitialized+=(s,e)=>{padSource=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);padSource.AddHook(PhysicalHook);SetRegistration();Microsoft.Win32.SystemEvents.PowerModeChanged+=OnPowerModeChanged;if(state.ExclusivePad)BeginExclusive();};
   window.StateChanged+=(s,e)=>{if(window.WindowState==WindowState.Minimized&&tray!=null)HideResident();};
   window.Closed+=(s,e)=>{Microsoft.Win32.SystemEvents.PowerModeChanged-=OnPowerModeChanged;CancelExclusiveRetry();if(exclusive!=null)exclusive.RequestStop();DropRegistration();tray.Visible=false;tray.Dispose();tray=null;menu.Dispose();trayIcon.Dispose();};
   Application.Current.SessionEnding+=(s,e)=>{exitResident=true;SaveNow();};
  }
  void DropRegistration(){if(rawActive)RegisterRawInputDevices(new[]{new PadRegistration{Page=1,Usage=6,Flags=1}},1,PadRegSize);rawActive=false;heldPad.Clear();padHandle=IntPtr.Zero;}
  bool SetRegistration(IntPtr target=default(IntPtr)) {
   if(padSource==null)return false;
   if(training==null&&String.IsNullOrEmpty(state.PadPath)){DropRegistration();return true;}
   if(!rawActive&&PadKeyboardAlreadyRegistered()){status.Text=Loc.T("Регистрация клавиатуры уже занята в приложении.");return false;}
   // During pairing we need dialog messages (same process); the hook ignores every other foreground window.
   if(!RegisterRawInputDevices(new[]{new PadRegistration{Page=1,Usage=6,Flags=0x2100,Window=target==IntPtr.Zero?padSource.Handle:target}},1,PadRegSize))return false;rawActive=true;
   padHandle=ResolvePad(state.PadPath);heldPad.Clear();if(rawActive)PadStatus();return rawActive;
  }
  void PadStatus(){if(exclusive==null&&state.ExclusivePad&&lastPadError!=null){status.Text=lastPadError;return;}status.Text=exclusive!=null&&exclusive.Stopping&&exclusive.Error!=null?exclusive.Error:exclusive!=null?(exclusive.Ready?Loc.T("Только макросы · профиль: ")+Profile.Name:Loc.T("Подключение внешнего NumPad…")):!rawActive?Loc.T("NumPad выключен"):padHandle==IntPtr.Zero?Loc.T("NumPad не подключён или не выбран"):Loc.T("Внешний NumPad подключён · профиль: ")+Profile.Name;}
  IntPtr PhysicalHook(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled) {
   if(msg==0xfe){
    if(w.ToInt64()==2&&padDeviceRemoved!=null)padDeviceRemoved(l);
    if(w.ToInt64()==2&&l==padHandle||w.ToInt64()==1&&!String.IsNullOrEmpty(state.PadPath)&&String.Equals(DevicePath(l),state.PadPath,StringComparison.OrdinalIgnoreCase)){
     heldPad.Clear();padHandle=w.ToInt64()==2?IntPtr.Zero:ResolvePad(state.PadPath);
     if(w.ToInt64()==1&&padHandle==l)OnExclusiveDeviceArrived();
     PadStatus();
    }
    return IntPtr.Zero;
   }
   if(msg!=0xff||!rawActive||exclusive!=null||(state.ExclusivePad&&training==null))return IntPtr.Zero;
   bool pairing=training!=null;
   if(pairing&&(padDialog==null||!padDialog.IsActive))return IntPtr.Zero;
   uint n=PadHeaderSize;PadHeader h;
   if(ReadPadHeader(l,0x10000005,out h,ref n,PadHeaderSize)!=PadHeaderSize||h.Type!=1||h.Device==IntPtr.Zero||(!pairing&&h.Device!=padHandle))return IntPtr.Zero;
   PadPacket p;n=PadPacketSize;if(GetRawInputData(l,0x10000003,out p,ref n,PadHeaderSize)!=PadPacketSize)return IntPtr.Zero;
   if(pairing){training(h.Device,p);return IntPtr.Zero;}
   if(closing||!window.IsEnabled){heldPad.Clear();return IntPtr.Zero;}
   uint elapsed;string id=PadRelease(h.Device,p.Scan,p.Flags,p.VKey,unchecked((uint)GetMessageTime()),out elapsed);
   DispatchPadRelease(id,elapsed);
   return IntPtr.Zero;
  }
  static string[] AliasCodes(string code){return code=="S45:0"||code=="S45:2"?new[]{"S45:0","S45:2"}:new[]{code};}
  static void LearnBinding(Dictionary<string,string> map,string code,string target){
   foreach(var old in map.Where(p=>p.Value==target).Select(p=>p.Key).ToArray())map.Remove(old);
   foreach(string alias in AliasCodes(code))map[alias]=target;
  }
  string PadRelease(IntPtr device,ushort scan,ushort flags,ushort vk) {
   uint ignored;return PadRelease(device,scan,flags,vk,0,out ignored);
  }
  string PadRelease(IntPtr device,ushort scan,ushort flags,ushort vk,uint stamp,out uint elapsed){
   elapsed=0;if(device==IntPtr.Zero||device!=padHandle||state.PadKeys==null)return null;
   string code=PadCode(scan,flags,vk),id;if(code==null||!state.PadKeys.TryGetValue(code,out id))return null;
   if((flags&1)==0){if(!heldPad.ContainsKey(code))heldPad.Add(code,stamp);return null;}
   uint start;if(!heldPad.TryGetValue(code,out start))return null;heldPad.Remove(code);elapsed=unchecked(stamp-start);return id;
  }
  async void StartPadSlot(Slot slot,IntPtr target,string key,Action success=null){await Run(slot,target,key,false,success);}
  internal void VerifyResidentPad() {
   var before=state.Copy();var pad=new IntPtr(45);var other=new IntPtr(52);
   try {
    state.Layout=1;state.Active=state.Profiles.Count-1;state.PadPath="diagnostic-device";state.PadKeys=StandardPad();padHandle=pad;
    var keys=Catalog.Keys(1);Check(keys.Count==23&&keys.All(k=>state.PadKeys.Values.Contains(k.Id)),"all 23 hardware bindings");
    foreach(var pair in state.PadKeys){var parts=pair.Key.Split(':');ushort scan=Convert.ToUInt16(parts[0].Substring(1),16),flags=UInt16.Parse(parts[1]);
     Check(PadRelease(other,scan,flags,1)==null&&PadRelease(other,scan,(ushort)(flags|1),1)==null,"main keyboard excluded");
     Check(PadRelease(pad,scan,flags,1)==null&&PadRelease(pad,scan,flags,1)==null&&PadRelease(pad,scan,(ushort)(flags|1),1)==pair.Value&&PadRelease(pad,scan,(ushort)(flags|1),1)==null,"external key fires once on release");
    }
    uint dt;PadRelease(pad,76,0,101,100,out dt);PadRelease(pad,76,0,101,700,out dt);Check(PadRelease(pad,76,1,101,800,out dt)=="5"&&dt==700,"raw hold starts on first down despite repeat");
    bool handled=false;PadRelease(pad,76,0,101,100,out dt);
    PhysicalHook(IntPtr.Zero,0xfe,new IntPtr(2),other,ref handled);
    Check(PadRelease(pad,76,1,101,800,out dt)=="5"&&dt==700,"unplugging another device preserves held pad keys");
    state.PadKeys["S7F:0"]="calc";var recovered=PairingMap("diagnostic-device");Check(recovered.ContainsKey("S7F:0")&&!PairingMap("different-device").ContainsKey("S7F:0"),"re-pair keeps learned codes only for the same device");Check(PairingMap("different-device",true).ContainsKey("S7F:0"),"explicit move preserves custom bindings");recovered.Clear();Check(state.PadKeys.ContainsKey("S7F:0"),"cancelled pairing leaves prior map untouched");state.PadKeys.Remove("S7F:0");
    state.SelectPad(new PadBinding("second-device",StandardPad(),true));
    LearnBinding(state.PadKeys,"S4C:0","calc");
    state.SelectPad(state.FindPad("diagnostic-device"));
    PairingMap("second-device").Clear();
    Check(PairingMap("SECOND-DEVICE")["S4C:0"]=="calc"&&state.PadKeys["S4C:0"]=="5"&&!state.ExclusivePad,"switching devices restores separate key maps and modes");
    var modifier=new List<Step>{new Step("press","RightCtrl")};
    Check(CanTapModifierInEditor(modifier,pad,pad)&&!CanTapModifierInEditor(modifier,other,pad)&&!CanTapModifierInEditor(modifier,IntPtr.Zero,IntPtr.Zero),"physical modifier requires the exact nonzero main window");
    foreach(var unsafeStep in new[]{new Step("press","Enter"),new Step("hotkey","RightCtrl + S"),new Step("type","text")})Check(!CanTapModifierInEditor(new List<Step>{unsafeStep},pad,pad),"no arbitrary editor input: "+unsafeStep.Id);
    modifier.Add(new Step("delay","0"));Check(!CanTapModifierInEditor(modifier,pad,pad),"no editor exception for multi-step sequences");
    var binding=new Slot {Title=Loc.T("Тест внешней 5")};binding.Steps.Add(new Step("delay","0"));Profile.Slots["5"]=binding;Changed();FlushForTest();
    var alt=new SavedScenario("hold-test");state.Scenarios.Add(alt);SaveHold("5",alt.Id,500);Check(GestureSlot(binding,499)==binding&&GestureSlot(binding,500)==alt.Content&&ScenarioUsers(alt)>0,"exclusive tap/hold at threshold");FlushForTest();
    var restored=Store.Load(settings);Check(restored.Profiles[restored.Active].Slots["5"].HoldScenario==alt.Id&&restored.Profiles[restored.Active].Slots["5"].HoldMs==500,"hold config persists");Check(restored.Active==state.Active&&restored.Layout==1&&restored.PadPath==state.PadPath&&restored.PadKeys.Count==state.PadKeys.Count&&restored.Profiles[restored.Active].Slots["5"].Steps[0].Id=="delay","last profile, device, map and binding survive restart");
    Check(!restored.PadWithoutWsl&&!new StudioState().PadWithoutWsl,"existing settings keep the WSL bridge");restored.PadWithoutWsl=true;Check(restored.Copy().PadWithoutWsl,"connection method survives a copy");Store.Save(settings,restored);restored=Store.Load(settings);Check(restored.PadWithoutWsl,"connection method survives restart");
    restored.SelectPad(new PadBinding());
    Check(restored.PadPath==null&&restored.PadBindings.Count==2,"disable keeps learned maps without an active device");
    restored.SelectPad(restored.FindPad("second-device"));
    Check(restored.ExclusivePad&&restored.PadKeys["S4C:0"]=="calc"&&restored.FindPad("diagnostic-device").PadKeys["S4C:0"]=="5","inactive pad survives save and reload");
    VerifyProbeRecovery();
    SetJournalEnabled(true);trace.Clear();WaitForTest(Run(binding,IntPtr.Zero,"5"));Check(trace.Count==2&&trace[0].Contains("NumPad")&&status.Text.StartsWith(Loc.T("Выполнено шагов: 1")),"physical runner completes assigned action without manual countdown");
   }finally {state.Scenarios=before.Scenarios;state.PadPath=before.PadPath;state.PadKeys=before.PadKeys;state.PadBindings=before.PadBindings;state.ExclusivePad=before.ExclusivePad;state.Layout=before.Layout;state.Active=before.Active;state.Profiles=before.Profiles;padHandle=IntPtr.Zero;heldPad.Clear();DrawAll();Changed();}
  }
  Action<string> padProbe;
  void VerifyProbeRecovery(){
   bool previous=state.ExclusivePad;state.ExclusivePad=true;
   try{
    ScheduleExclusiveReconnect(30000);
    bool detached=false;
    using(exclusiveRetry.Token.Register(()=>{detached=exclusiveRetry==null;})){
     OnExclusiveDeviceArrived();
     Check(detached&&exclusiveRetry!=null,"device arrival replaces the retry even when cancellation resumes inline");
    }
    CancelExclusiveRetry();CancelExclusiveRetry();
    Check(exclusiveRetry==null,"repeat cancellation leaves no retry");
    using(var old=new PadSession()){
     exclusive=old;OnExclusiveDeviceArrived();
     Check(!old.Stopping,"arrival during attach leaves startup intact");
     old.Ready=true;OnExclusiveDeviceArrived();
     Check(old.Stop.WaitOne(0)&&old.Reason=="READER_DISCONNECTED"&&exclusiveRetry==null,"Windows reclaimed paired keypad: stop stale reader before retry");
     exclusive=null;
    }
    foreach(string reason in new[]{"READER_DISCONNECTED","SHARED_USB","IDENTITY_CHANGED","NO_WSL_MODULE"}){
     using(var session=new PadSession {Ready=true,Reason=reason}){
      exclusive=session;
      window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
       exclusive=null;padProbe(null);padDialog.Close();
      }));
      OpenIsolatedPadTest();
      Check((exclusiveRetry!=null)==(reason=="READER_DISCONNECTED"),"probe reconnect policy: "+reason);
      CancelExclusiveRetry();
     }
    }
   }finally{exclusive=null;CancelExclusiveRetry();state.ExclusivePad=previous;}
  }
  void OpenIsolatedPadTest(){
   var parts=TupleDialog(Loc.T("Проверка внешнего NumPad"),440,490);var dlg=parts.Item1;var body=parts.Item2;
   body.Children.Add(Wrap(Loc.T("Нажимай кнопки внешнего блока. Здесь они только подсвечиваются: макросы не запускаются, назначения не меняются.")));
   var keys=Catalog.Keys(1);var seen=new HashSet<string>();var labels=new Dictionary<string,Border>();
   var count=Text("0 / "+keys.Count,15,Ink,true);count.Margin=new Thickness(0,8,0,6);body.Children.Add(count);
   var grid=new Grid();for(int i=0;i<4;i++)grid.ColumnDefinitions.Add(new ColumnDefinition());for(int i=0;i<6;i++)grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(38)});body.Children.Add(grid);
   foreach(var key in keys){var tile=Card(Text(key.Label,12),"#303030","#474747",5);tile.Margin=new Thickness(2);Grid.SetRow(tile,key.Row);Grid.SetColumn(tile,key.Col);Grid.SetRowSpan(tile,key.Tall);Grid.SetColumnSpan(tile,key.Wide);grid.Children.Add(tile);labels[key.Id]=tile;}
   var close=Btn(Loc.T("Готово"),()=>dlg.Close(),true);close.Margin=new Thickness(0,12,0,3);body.Children.Add(close);
   var release=Btn(Loc.T("Вернуть Windows"),()=>{if(Ask(Loc.T("Режим «Только макросы»"),Loc.T("Внешний NumPad управляет только NumDeck. Вернуть его обычной клавиатурой Windows?"),Loc.T("Вернуть Windows"),dlg)){StopExclusive();dlg.Close();}});body.Children.Add(release);
   padDialog=dlg;padProbe=id=>{if(id==null){count.Text=Loc.T("Соединение с NumPad прервано.");release.IsEnabled=false;return;}Border tile;if(labels.TryGetValue(id,out tile)){seen.Add(id);tile.Background=B("#29466A");tile.BorderBrush=B("#8CBEFD");count.Text=seen.Count+" / "+keys.Count+"  ·  "+keys.First(k=>k.Id==id).Label;}};
   var session=exclusive;
   try{dlg.ShowDialog();}finally{
    padProbe=null;padDialog=null;
    if(exclusive==null&&IsTransientBridgeReason(session.Reason))ScheduleExclusiveReconnect(1500,true);
   }
  }
  Dictionary<string,string> PairingMap(string path,bool confirmedTransfer=false){
   var saved=state.FindPad(path);
   if(saved!=null)return saved.PadKeys??StandardPad();
   return confirmedTransfer&&!String.IsNullOrEmpty(path)&&!String.IsNullOrEmpty(state.PadPath)&&state.PadKeys!=null?new Dictionary<string,string>(state.PadKeys):StandardPad();
  }
  internal void VerifyWizardRegistration(){
   bool targeted=false;window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
    if(padDialog==null)return;uint count=0;GetRegisteredRawInputDevices(null,ref count,PadRegSize);if(count>0&&count<1024){var registrations=new PadRegistration[count];uint found=GetRegisteredRawInputDevices(registrations,ref count,PadRegSize);var hwnd=new WindowInteropHelper(padDialog).Handle;targeted=found!=UInt32.MaxValue&&hwnd!=IntPtr.Zero&&registrations.Any(r=>r.Page==1&&r.Usage==6&&r.Window==hwnd);}
    padDialog.Close();}));OpenPadWizard();Check(targeted&&!rawActive&&training==null,"wizard owns raw keyboard registration and releases it when unpaired");
  }
  internal void OpenPadWizard() {
   if(running||closing||padSource==null||padDialog!=null)return;
   if(exclusive!=null){if(exclusive.Ready&&!exclusive.Stopping)OpenIsolatedPadTest();else Notify(Loc.T("Настроить NumPad"),status.Text);return;}
   CancelExclusiveRetry();
   var parts=TupleDialog(Loc.T("Настройка отдельного NumPad"),580,520);padDialog=parts.Item1;var body=parts.Item2;
   var tabRail=new Grid{Margin=new Thickness(0,0,0,10)};
   tabRail.ColumnDefinitions.Add(new ColumnDefinition());tabRail.ColumnDefinitions.Add(new ColumnDefinition());
   int wizardTab=0;bool exclusiveChoice=padHandle!=IntPtr.Zero&&state.ExclusivePad;
   PadBinding pendingPad=null;
   Button pairTabBtn=null,learnTabBtn=null;
   var pairPage=new StackPanel();var learnPage=new StackPanel{Visibility=Visibility.Collapsed};
   Action paintTabs=()=>{
    pairPage.Visibility=wizardTab==0?Visibility.Visible:Visibility.Collapsed;
    learnPage.Visibility=wizardTab==1?Visibility.Visible:Visibility.Collapsed;
    pairTabBtn.Background=B(wizardTab==0?"#343B46":"#282828");pairTabBtn.BorderBrush=B(wizardTab==0?Accent:Line);
    learnTabBtn.Background=B(wizardTab==1?"#343B46":"#282828");learnTabBtn.BorderBrush=B(wizardTab==1?Accent:Line);
   };
   pairTabBtn=Btn(Loc.T("1. Привязка и режим"),()=>{wizardTab=0;paintTabs();},true);pairTabBtn.Margin=new Thickness(0,0,4,0);pairTabBtn.Height=32;
   learnTabBtn=Btn(Loc.T("2. Обучение клавиш"),()=>{wizardTab=1;paintTabs();});learnTabBtn.Margin=new Thickness(4,0,0,0);learnTabBtn.Height=32;
   Grid.SetColumn(pairTabBtn,0);Grid.SetColumn(learnTabBtn,1);
   tabRail.Children.Add(pairTabBtn);tabRail.Children.Add(learnTabBtn);
   body.Children.Add(tabRail);

   var test=new PadComparison();string candidate=null;IntPtr candidateHandle=IntPtr.Zero;
   var methodNames=new[]{Loc.T("Две клавиши 5"),Loc.T("Компактная клавиатура: A и Num +"),Loc.T("Другой USB-порт: буква и Num 5")};
   int methodIndex=(!String.IsNullOrEmpty(state.PadPath)&&ResolvePad(state.PadPath)==IntPtr.Zero)?2:0;
   Func<string,Tuple<Button,TextBlock>> makePicker=initial=>{
    var label=Text(initial,12,Ink);label.VerticalAlignment=VerticalAlignment.Center;
    var chevron=Text("▾",11,Dim);chevron.VerticalAlignment=VerticalAlignment.Center;chevron.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(chevron,Dock.Right);
    var inner=new DockPanel();inner.Children.Add(chevron);inner.Children.Add(label);
    var btn=Btn(inner,()=>{});btn.Height=32;btn.Background=B("#303030");btn.BorderBrush=B(Line);btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;btn.Padding=new Thickness(10,0,10,0);
    return Tuple.Create(btn,label);
   };
   var methodParts=makePicker(methodNames[methodIndex]);var method=methodParts.Item1;var methodLabel=methodParts.Item2;method.Margin=new Thickness(0,4,0,8);
   test.LetterReference=methodIndex==2;
   var prompt=Wrap("",13,Ink);prompt.Margin=new Thickness(0,2,0,4);
   var inputState=Wrap(Loc.T("Ожидание ввода от клавиатуры…"),11,Dim);
   var transfer=new CheckBox{Content=Loc.T("Это тот же NumPad: перенести обученные клавиши"),Foreground=B(Ink),Visibility=Visibility.Collapsed,Margin=new Thickness(0,8,0,0)};
   var map=StandardPad();var keys=Catalog.Keys(1);
   transfer.Checked+=(s,e)=>{if(candidate!=null)map=PairingMap(candidate,true);};
   transfer.Unchecked+=(s,e)=>{if(candidate!=null)map=PairingMap(candidate);};

   var step1Box=new StackPanel();
   var step1Head=new DockPanel{Margin=new Thickness(0,0,0,4)};
   var retry=Btn(Loc.T("Проверить заново"),()=>{});retry.Height=26;retry.Padding=new Thickness(10,0,10,0);DockPanel.SetDock(retry,Dock.Right);
   step1Head.Children.Add(retry);
   step1Head.Children.Add(Text(Loc.T("Шаг 1. Выбор устройства"),12,Ink,true));
   step1Box.Children.Add(step1Head);
   step1Box.Children.Add(method);
   step1Box.Children.Add(prompt);
   step1Box.Children.Add(inputState);
   step1Box.Children.Add(transfer);
   var step1Card=Card(step1Box,"#2B2B2B",Line,10);step1Card.Margin=new Thickness(0,0,0,10);
   pairPage.Children.Add(step1Card);

   var step2Box=new StackPanel();
   step2Box.Children.Add(Text(Loc.T("Шаг 2. Режим работы"),12,Ink,true));
   var modeGrid=new Grid{Margin=new Thickness(0,8,0,0)};
   modeGrid.ColumnDefinitions.Add(new ColumnDefinition());modeGrid.ColumnDefinitions.Add(new ColumnDefinition());
   Button modeOnlyBtn=null,modeRawBtn=null;
   var onlyDot=Text("●",12,Accent,true);var rawDot=Text("○",12,Dim,true);
   Func<TextBlock,string,string,StackPanel> makeModeContent=(dot,title,desc)=>{
    var sp=new StackPanel{Margin=new Thickness(2)};
    var h=new StackPanel{Orientation=Orientation.Horizontal};
    dot.Margin=new Thickness(0,0,6,0);h.Children.Add(dot);h.Children.Add(Text(title,12,Ink,true));
    sp.Children.Add(h);
    var d=Wrap(desc,11,Dim);d.Margin=new Thickness(0,4,0,0);sp.Children.Add(d);
    return sp;
   };
   modeOnlyBtn=Btn(makeModeContent(onlyDot,Loc.T("Только макросы"),Loc.T("Кнопки блока управляют только NumDeck, без ввода цифр в Windows.")),()=>{});
   modeRawBtn=Btn(makeModeContent(rawDot,Loc.T("Обычный режим"),Loc.T("Макросы работают, но исходные цифры также попадают в активное окно.")),()=>{});
   modeOnlyBtn.HorizontalContentAlignment=HorizontalAlignment.Left;modeOnlyBtn.VerticalContentAlignment=VerticalAlignment.Top;modeOnlyBtn.Padding=new Thickness(10,8,10,8);modeOnlyBtn.Margin=new Thickness(0,0,4,0);
   modeRawBtn.HorizontalContentAlignment=HorizontalAlignment.Left;modeRawBtn.VerticalContentAlignment=VerticalAlignment.Top;modeRawBtn.Padding=new Thickness(10,8,10,8);modeRawBtn.Margin=new Thickness(4,0,0,0);
   Grid.SetColumn(modeOnlyBtn,0);Grid.SetColumn(modeRawBtn,1);
   modeGrid.Children.Add(modeOnlyBtn);modeGrid.Children.Add(modeRawBtn);
   step2Box.Children.Add(modeGrid);
   var step2Card=Card(step2Box,"#2B2B2B",Line,10);step2Card.Margin=new Thickness(0,0,0,10);
   pairPage.Children.Add(step2Card);

   var learnBox=new StackPanel();
   var learnHint=Wrap(Loc.T("Выбери клавишу на схеме, нажми «Обучить выбранную клавишу», затем нажми и отпусти физическую кнопку на внешнем NumPad."),12,Dim);
   learnHint.Margin=new Thickness(0,0,0,10);learnBox.Children.Add(learnHint);
   learnBox.Children.Add(Text(Loc.T("Клавиша на схеме"),12,Ink,true));
   int keyIndex=0;
   var listParts=makePicker(keys[keyIndex].Label);var list=listParts.Item1;var listLabel=listParts.Item2;list.Margin=new Thickness(0,6,0,10);
   list.Click+=(s,e)=>ShowChoices(list,keys.Select((k,i)=>new Choice(k.Label,null,i==keyIndex,()=>{keyIndex=i;listLabel.Text=keys[i].Label;})),Math.Max(240,list.ActualWidth),compactLabels:true);
   learnBox.Children.Add(list);
   string learnId=null,down=null;
   var learnStatus=Wrap("",12,Ink);learnStatus.Margin=new Thickness(0,8,0,0);
   var learn=Btn(Loc.T("Обучить выбранную клавишу"),()=>{learnId=keys[keyIndex].Id;down=null;learnStatus.Text=Loc.T("Нажми и отпусти соответствующую кнопку ВНЕШНЕГО блока.");});
   learn.Height=32;
   learnBox.Children.Add(learn);learnBox.Children.Add(learnStatus);
   var learnCard=Card(learnBox,"#2B2B2B",Line,10);learnCard.Margin=new Thickness(0,0,0,10);
   learnPage.Children.Add(learnCard);

   body.Children.Add(pairPage);
   body.Children.Add(learnPage);

   var footer=new DockPanel{Margin=new Thickness(0,4,0,0)};
   var connect=Btn(Loc.T("Подключить NumPad"),()=>{
    if(candidateHandle==IntPtr.Zero||ResolvePad(candidate)!=candidateHandle){prompt.Text=Loc.T("Устройство изменилось. Повтори проверку.");return;}
    if(exclusiveChoice){
     string unsupported=UnsupportedBindings(map);if(unsupported!=null){Notify(Loc.T("Настроить NumPad"),unsupported,padDialog);return;}
     if(!Ask(Loc.T("Только внешний NumPad"), Loc.T("Windows перестанет видеть кнопки этого блока; их получит только NumDeck. Первое разрешение USB может запросить права администратора. Пока устройство разрешено для usbipd, оно доступно для USB/IP согласно правилам твоего брандмауэра. Повторные подключения уже разрешённого блока не требуют UAC. Выход возвращает блок Windows; разрешение общего доступа при этом сохраняется."), Loc.T("Подключить"),padDialog))return;
     if(candidateHandle==IntPtr.Zero||ResolvePad(candidate)!=candidateHandle){prompt.Text=Loc.T("Устройство изменилось. Повтори проверку.");return;}
    }
    var selectedPad=new PadBinding(candidate,map,exclusiveChoice);
    if(exclusiveChoice)pendingPad=selectedPad;
    else ApplyPad(selectedPad);
    padDialog.Close();
   },true);
   connect.Height=36;connect.Padding=new Thickness(16,0,16,0);connect.Background=B("#29466A");connect.BorderBrush=B(Accent);
   DockPanel.SetDock(connect,Dock.Right);
   var off=Btn(Loc.T("Отключить назначения"),()=>{state.SelectPad(new PadBinding());Changed();padDialog.Close();});
   off.Height=36;off.Padding=new Thickness(12,0,12,0);
   DockPanel.SetDock(off,Dock.Left);
   footer.Children.Add(connect);footer.Children.Add(off);
   body.Children.Add(footer);

   Action paintModes=()=>{
    modeOnlyBtn.Background=B(exclusiveChoice?"#303741":"#282828");modeOnlyBtn.BorderBrush=B(exclusiveChoice?Accent:Line);
    modeRawBtn.Background=B(!exclusiveChoice?"#303741":"#282828");modeRawBtn.BorderBrush=B(!exclusiveChoice?Accent:Line);
    onlyDot.Text=exclusiveChoice?"●":"○";onlyDot.Foreground=B(exclusiveChoice?Accent:Dim);
    rawDot.Text=!exclusiveChoice?"●":"○";rawDot.Foreground=B(!exclusiveChoice?Accent:Dim);
    connect.Content=exclusiveChoice?Loc.T("Подключить · Только макросы"):Loc.T("Подключить · Обычный режим");
   };
   modeOnlyBtn.Click+=(s,e)=>{exclusiveChoice=true;paintModes();};
   modeRawBtn.Click+=(s,e)=>{exclusiveChoice=false;paintModes();};

   Action refresh=()=>{
    bool ready=candidate!=null;
    connect.IsEnabled=learn.IsEnabled=list.IsEnabled=ready;
    connect.Opacity=ready?1.0:0.45;
    prompt.Text=ready?Loc.T("Устройство выбрано. Выбери режим работы ниже и нажми «Подключить»."):test.LetterReference&&test.Stage==0?Loc.T("1/2: нажми и отпусти любую букву на ОСНОВНОЙ клавиатуре, например S."):test.Compact&&test.Stage<2?(test.Stage==0?Loc.T("1/2: нажми и отпусти клавишу A (Ф) на основной клавиатуре."):Loc.T("2/2: нажми и отпусти плюс на отдельном NumPad.")):test.Stage==0?Loc.T("1/2: на ОСНОВНОЙ клавиатуре нажми и отпусти 5 в верхнем ряду, над буквами. Fn не нужен."):test.Stage==1?Loc.T("2/2: нажми и отпусти 5 на ОТДЕЛЬНОМ NumPad."):Loc.T("Источники не различены. Начни заново.");
    learnStatus.Text=ready?(learnId!=null?Loc.T("Нажми и отпусти соответствующую кнопку ВНЕШНЕГО блока."):Loc.T("Устройство готово. Выбери клавишу и нажми «Обучить выбранную клавишу».")):Loc.T("Сначала определи внешний NumPad на вкладке «1. Привязка и режим».");
   };
   Action reset=()=>{transfer.Visibility=Visibility.Collapsed;transfer.IsChecked=false;inputState.Text=Loc.T("Ожидание ввода от клавиатуры…");test.Reset();candidate=null;candidateHandle=IntPtr.Zero;map=StandardPad();learnId=down=null;exclusiveChoice=false;paintModes();refresh();};
   method.Click+=(s,e)=>ShowChoices(method,methodNames.Select((name,i)=>new Choice(name,null,i==methodIndex,()=>{if(methodIndex==i)return;methodIndex=i;methodLabel.Text=name;test.Compact=i==1;test.LetterReference=i==2;reset();})),Math.Max(280,method.ActualWidth),compactLabels:true);
   retry.Click+=(s,e)=>reset();
   padDeviceRemoved=device=>{if(test.Uses(device)||device==candidateHandle)reset();};
   // The saved path was originally chosen with the two-device gesture; never guess by VID/PID.
   if(padHandle!=IntPtr.Zero){candidate=state.PadPath;candidateHandle=padHandle;map=PairingMap(candidate);}
   paintTabs();paintModes();refresh();
   training=(device,p)=>{
    if(candidate==null){
     if(test.Stage==2)return;
     bool advanced=test.Sample(device,p.Scan,p.Flags,p.VKey);inputState.Text=String.Format(test.Feedback,p.Scan,p.Flags&6);
     if(!advanced)return;
     if(test.Distinct){
      candidate=DevicePath(device);
      if(String.IsNullOrEmpty(candidate)||ResolvePad(candidate)!=device){reset();inputState.Text=Loc.T("Устройство изменилось. Повтори проверку.");return;}
      candidateHandle=device;var saved=state.FindPad(candidate);map=PairingMap(candidate);
      exclusiveChoice=saved!=null&&saved.ExclusivePad;paintModes();
      if(saved==null&&test.LetterReference&&state.PadKeys!=null&&!String.IsNullOrEmpty(state.PadPath)&&ResolvePad(state.PadPath)==IntPtr.Zero)transfer.Visibility=Visibility.Visible;
     }
     refresh();return;
    }
    if(device!=candidateHandle)return;
    string code=PadCode(p.Scan,p.Flags,p.VKey);if(code==null)return;
    if((p.Flags&1)==0){down=code;return;}if(down!=code)return;down=null;
    if(learnId!=null){string target=learnId;learnId=null;var conflicts=AliasCodes(code).Where(map.ContainsKey).Select(c=>map[c]).Where(x=>x!=target).Distinct().ToArray();
     if(conflicts.Length>0){var source=candidateHandle;var oldMap=map;
      if(!Ask(Loc.T("Переназначить физическую кнопку?"),String.Format(Loc.T("Сейчас: {0}. Новое назначение: {1}."),String.Join(", ",conflicts.Select(x=>keys.Where(k=>k.Id==x).Select(k=>k.Label).FirstOrDefault()??x)),keys.First(k=>k.Id==target).Label),Loc.T("Применить"),padDialog)||source!=candidateHandle||oldMap!=map)return;
     }LearnBinding(map,code,target);
    }
    string id;string recognized=map.TryGetValue(code,out id)?Loc.T("Распознана внешняя клавиша: ")+keys.First(k=>k.Id==id).Label:Loc.T("Код не назначен. Выбери плитку и нажми «Обучить».");
    if(wizardTab==1)learnStatus.Text=recognized;else inputState.Text=recognized;
   };
   padDialog.PreviewKeyDown+=(s,e)=>{if(learnId!=null)e.Handled=true;};
   padDialog.Deactivated+=(s,e)=>{test.LostFocus();down=null;};
   var dialog=padDialog;HwndSource wizardSource=null;
   // Register the modal HWND itself: the editor is disabled while ShowDialog runs.
   dialog.SourceInitialized+=(s,e)=>{wizardSource=HwndSource.FromHwnd(new WindowInteropHelper(dialog).Handle);wizardSource.AddHook(PhysicalHook);
    if(!SetRegistration(wizardSource.Handle)){reset();method.IsEnabled=retry.IsEnabled=false;padDeviceRemoved=null;inputState.Text=Loc.T("Windows не разрешила регистрацию. Назначения не запущены.");}};
   try {dialog.ShowDialog();}
   finally {
    ClosePopup();if(wizardSource!=null&&!wizardSource.IsDisposed)wizardSource.RemoveHook(PhysicalHook);
    training=null;padDeviceRemoved=null;padDialog=null;SetRegistration();
    if(pendingPad!=null)BeginExclusive(pendingPad);
    else if(String.IsNullOrEmpty(state.PadPath))status.Text=Loc.T("Физические назначения отключены");
    else if(state.ExclusivePad&&exclusive==null&&!closing&&!exitResident)ScheduleExclusiveReconnect(1500,true);
   }
  }
  void ApplyPad(PadBinding binding){
   state.SelectPad(binding);state.Layout=1;Changed();DrawAll();
  }
 }
}
