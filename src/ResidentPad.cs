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
  void RestoreResident(){EnsureEditor();window.Show();if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();}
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
  Choice[] SettingsChoices(bool enabled){return new[]{new Choice(Loc.T("Автозапуск при входе"),null,enabled,()=>ApplyLogonChoice(!enabled)),new Choice(Loc.T("Язык"),null,false,ChooseLanguage),new Choice(Loc.T("Настроить NumPad"),null,false,OpenPadWizard)};}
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
   var menu=new DeckTrayMenu(ShowFromSecondLaunch,()=>{RestoreResident();OpenPadWizard();},()=>{if(cancelRun!=null)cancelRun.Cancel();},ToggleLogon,()=>{if(!window.IsEnabled){RestoreResident();return;}exitResident=true;RestoreResident();window.Close();if(window.IsVisible&&!closing&&!closeApproved)exitResident=false;});
   menu.Opening+=(s,e)=>{try{menu.Logon.Checked=LogonStart.Registered(LogonStart.RunKey);menu.Logon.Enabled=true;}catch(UnauthorizedAccessException){menu.Logon.Enabled=false;}catch(System.Security.SecurityException){menu.Logon.Enabled=false;}bool isolated=exclusive!=null&&exclusive.Ready&&!exclusive.Stopping;bool online=isolated||exclusive==null&&!state.ExclusivePad&&rawActive&&padHandle!=IntPtr.Zero;menu.UpdateStatus(Profile.Name,online,isolated?Loc.T("NumPad · только макросы"):online?Loc.T("NumPad подключён"):String.IsNullOrEmpty(state.PadPath)?Loc.T("NumPad не настроен"):Loc.T("NumPad не подключён"),cancelRun!=null);};
   var trayIcon=DeckBrand.IconAt(Forms.SystemInformation.SmallIconSize.Width);
   tray=new Forms.NotifyIcon{Icon=trayIcon,Text="NumDeck Studio",ContextMenuStrip=menu,Visible=true};tray.DoubleClick+=(s,e)=>RestoreResident();
   window.SourceInitialized+=(s,e)=>{padSource=HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);padSource.AddHook(PhysicalHook);SetRegistration();if(state.ExclusivePad)BeginExclusive(false);};
   window.StateChanged+=(s,e)=>{if(window.WindowState==WindowState.Minimized&&tray!=null)HideResident();};
   window.Closed+=(s,e)=>{if(exclusive!=null)exclusive.RequestStop();DropRegistration();tray.Visible=false;tray.Dispose();tray=null;menu.Dispose();trayIcon.Dispose();};
   Application.Current.SessionEnding+=(s,e)=>{exitResident=true;};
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
   if(msg==0xfe){heldPad.Clear();padHandle=ResolvePad(state.PadPath);if(w.ToInt64()==2&&padDeviceRemoved!=null)padDeviceRemoved(l);PadStatus();return IntPtr.Zero;}
   if(msg!=0xff||!rawActive||exclusive!=null||(state.ExclusivePad&&training==null))return IntPtr.Zero;
   bool pairing=training!=null;
   if(pairing&&(padDialog==null||!padDialog.IsActive))return IntPtr.Zero;
   uint n=PadHeaderSize;PadHeader h;
   if(ReadPadHeader(l,0x10000005,out h,ref n,PadHeaderSize)!=PadHeaderSize||h.Type!=1||h.Device==IntPtr.Zero||(!pairing&&h.Device!=padHandle))return IntPtr.Zero;
   PadPacket p;n=PadPacketSize;if(GetRawInputData(l,0x10000003,out p,ref n,PadHeaderSize)!=PadPacketSize)return IntPtr.Zero;
   if(pairing){training(h.Device,p);return IntPtr.Zero;}
   if(running||closing||!window.IsEnabled){heldPad.Clear();return IntPtr.Zero;}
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
    state.PadKeys["S7F:0"]="calc";var recovered=PairingMap("diagnostic-device");Check(recovered.ContainsKey("S7F:0")&&!PairingMap("different-device").ContainsKey("S7F:0"),"re-pair keeps learned codes only for the same device");Check(PairingMap("different-device",true).ContainsKey("S7F:0"),"explicit move preserves custom bindings");recovered.Clear();Check(state.PadKeys.ContainsKey("S7F:0"),"cancelled pairing leaves prior map untouched");state.PadKeys.Remove("S7F:0");
    var modifier=new List<Step>{new Step("press","RightCtrl")};
    Check(CanTapModifierInEditor(modifier,pad,pad)&&!CanTapModifierInEditor(modifier,other,pad)&&!CanTapModifierInEditor(modifier,IntPtr.Zero,IntPtr.Zero),"physical modifier requires the exact nonzero main window");
    foreach(var unsafeStep in new[]{new Step("press","Enter"),new Step("hotkey","RightCtrl + S"),new Step("type","text")})Check(!CanTapModifierInEditor(new List<Step>{unsafeStep},pad,pad),"no arbitrary editor input: "+unsafeStep.Id);
    modifier.Add(new Step("delay","0"));Check(!CanTapModifierInEditor(modifier,pad,pad),"no editor exception for multi-step sequences");
    var binding=new Slot {Title=Loc.T("Тест внешней 5")};binding.Steps.Add(new Step("delay","0"));Profile.Slots["5"]=binding;Changed();FlushForTest();
    var alt=new SavedScenario("hold-test");state.Scenarios.Add(alt);SaveHold("5",alt.Id,500);Check(GestureSlot(binding,499)==binding&&GestureSlot(binding,500)==alt.Content&&ScenarioUsers(alt)>0,"exclusive tap/hold at threshold");FlushForTest();
    var restored=Store.Load(settings);Check(restored.Profiles[restored.Active].Slots["5"].HoldScenario==alt.Id&&restored.Profiles[restored.Active].Slots["5"].HoldMs==500,"hold config persists");Check(restored.Active==state.Active&&restored.Layout==1&&restored.PadPath==state.PadPath&&restored.PadKeys.Count==state.PadKeys.Count&&restored.Profiles[restored.Active].Slots["5"].Steps[0].Id=="delay","last profile, device, map and binding survive restart");
    SetJournalEnabled(true);trace.Clear();WaitForTest(Run(binding,IntPtr.Zero,"5"));Check(trace.Count==2&&trace[0].Contains("NumPad")&&status.Text.StartsWith(Loc.T("Выполнено шагов: 1")),"physical runner completes assigned action without manual countdown");
   }finally {state.Scenarios=before.Scenarios;state.PadPath=before.PadPath;state.PadKeys=before.PadKeys;state.Layout=before.Layout;state.Active=before.Active;state.Profiles=before.Profiles;padHandle=IntPtr.Zero;heldPad.Clear();DrawAll();Changed();}
  }
  Action<string> padProbe;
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
   try{dlg.ShowDialog();}finally{padProbe=null;padDialog=null;}
  }
  Dictionary<string,string> PairingMap(string path,bool confirmedTransfer=false){
   return !String.IsNullOrEmpty(path)&&(String.Equals(path,state.PadPath,StringComparison.OrdinalIgnoreCase)||confirmedTransfer&&!String.IsNullOrEmpty(state.PadPath))&&state.PadKeys!=null?new Dictionary<string,string>(state.PadKeys):StandardPad();
  }
  internal void VerifyWizardRegistration(){
   bool targeted=false;window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
    if(padDialog==null)return;uint count=0;GetRegisteredRawInputDevices(null,ref count,PadRegSize);if(count>0&&count<1024){var registrations=new PadRegistration[count];uint found=GetRegisteredRawInputDevices(registrations,ref count,PadRegSize);var hwnd=new WindowInteropHelper(padDialog).Handle;targeted=found!=UInt32.MaxValue&&hwnd!=IntPtr.Zero&&registrations.Any(r=>r.Page==1&&r.Usage==6&&r.Window==hwnd);}
    padDialog.Close();}));OpenPadWizard();Check(targeted&&!rawActive&&training==null,"wizard owns raw keyboard registration and releases it when unpaired");
  }
  internal void OpenPadWizard() {
   if(running||closing||padSource==null||padDialog!=null)return;
   if(exclusive!=null){if(exclusive.Ready&&!exclusive.Stopping)OpenIsolatedPadTest();else Notify(Loc.T("Настроить NumPad"),status.Text);return;}
   var parts=TupleDialog(Loc.T("Настройка отдельного NumPad"),565,480);padDialog=parts.Item1;var body=parts.Item2;
   body.Children.Add(Wrap(Loc.T("23 клавиши · сначала укажи основную клавиатуру, потом внешний блок. Макросы работают и в трее. Обычный ввод Windows не блокируется: исходная цифра тоже может попасть в активное окно."),12,Dim));
   var prompt=Wrap("",15,Ink);prompt.Margin=new Thickness(0,12,0,10);body.Children.Add(prompt);
   var inputState=Wrap(Loc.T("Ожидание ввода от клавиатуры…"),12,Dim);body.Children.Add(inputState);
   var test=new PadComparison();string candidate=null;IntPtr candidateHandle=IntPtr.Zero;
   var method=new ComboBox{ItemsSource=new[]{Loc.T("Две клавиши 5"),Loc.T("Компактная клавиатура: A и Num +"),Loc.T("Другой USB-порт: буква и Num 5")},SelectedIndex=(!String.IsNullOrEmpty(state.PadPath)&&ResolvePad(state.PadPath)==IntPtr.Zero)?2:0,Margin=new Thickness(0,0,0,8)};body.Children.Insert(1,method);
   var map=StandardPad();var keys=Catalog.Keys(1);var list=new ComboBox{ItemsSource=keys.Select(k=>k.Label).ToList(),SelectedIndex=0};body.Children.Add(list);
   test.LetterReference=method.SelectedIndex==2;
   var transfer=new CheckBox{Content=Loc.T("Это тот же NumPad: перенести обученные клавиши"),Foreground=B(Ink),Visibility=Visibility.Collapsed};body.Children.Add(transfer);
   transfer.Checked+=(s,e)=>{if(candidate!=null)map=PairingMap(candidate,true);};transfer.Unchecked+=(s,e)=>{if(candidate!=null)map=PairingMap(candidate);};
   string learnId=null,down=null;
   var learn=Btn(Loc.T("Обучить выбранную клавишу"),()=>{learnId=keys[list.SelectedIndex].Id;down=null;prompt.Text=Loc.T("Нажми и отпусти соответствующую кнопку ВНЕШНЕГО блока.");});body.Children.Add(learn);
   var apply=Btn(Loc.T("Включить назначения · 23 клавиши"),()=>{if(candidateHandle==IntPtr.Zero||ResolvePad(candidate)!=candidateHandle){prompt.Text=Loc.T("Устройство изменилось. Повтори проверку.");return;}state.ExclusivePad=false;state.PadPath=candidate;state.PadKeys=map;state.Layout=1;Changed();DrawAll();padDialog.Close();},true);body.Children.Add(apply);
   var only=Btn(Loc.T("Только макросы · без ввода в Windows…"),()=>{
    string unsupported=UnsupportedBindings(map);if(unsupported!=null){Notify(Loc.T("Настроить NumPad"),unsupported,padDialog);return;}
    if(!Ask(Loc.T("Только внешний NumPad"), Loc.T("Windows перестанет видеть кнопки этого блока; их получит только NumDeck. Первое разрешение USB может запросить права администратора. Пока устройство разрешено для usbipd, оно доступно для USB/IP согласно правилам твоего брандмауэра. Повторные подключения уже разрешённого блока не требуют UAC. Выход возвращает блок Windows; разрешение общего доступа при этом сохраняется."), Loc.T("Подключить"),padDialog))return;
    if(candidateHandle==IntPtr.Zero||ResolvePad(candidate)!=candidateHandle){prompt.Text=Loc.T("Устройство изменилось. Повтори проверку.");return;}
    state.PadPath=candidate;state.PadKeys=map;state.Layout=1;Changed();DrawAll();padDialog.Close();window.Dispatcher.BeginInvoke(new Action(()=>BeginExclusive(true)));
   });only.IsEnabled=false;body.Children.Add(only);
   var off=Btn(Loc.T("Отключить физические назначения"),()=>{state.ExclusivePad=false;state.PadPath=null;state.PadKeys=null;Changed();padDialog.Close();});body.Children.Add(off);
   Action refresh=()=>{bool ready=candidate!=null;only.IsEnabled=learn.IsEnabled=list.IsEnabled=apply.IsEnabled=ready;prompt.Text=ready?Loc.T("Устройство выбрано. Схема заполнена. Выбери «Включить назначения» (обычный ввод сохранится) или «Только макросы» (без ввода и Num Lock в Windows)."):test.LetterReference&&test.Stage==0?Loc.T("1/2: нажми и отпусти любую букву на ОСНОВНОЙ клавиатуре, например S."):test.Compact&&test.Stage<2?(test.Stage==0?Loc.T("1/2: нажми и отпусти клавишу A (Ф) на основной клавиатуре."):Loc.T("2/2: нажми и отпусти плюс на отдельном NumPad.")):test.Stage==0?Loc.T("1/2: на ОСНОВНОЙ клавиатуре нажми и отпусти 5 в верхнем ряду, над буквами. Fn не нужен."):test.Stage==1?Loc.T("2/2: нажми и отпусти 5 на ОТДЕЛЬНОМ NumPad."):Loc.T("Источники не различены. Начни заново.");};
   Action reset=()=>{transfer.Visibility=Visibility.Collapsed;transfer.IsChecked=false;inputState.Text=Loc.T("Ожидание ввода от клавиатуры…");test.Reset();candidate=null;candidateHandle=IntPtr.Zero;map=StandardPad();learnId=down=null;refresh();};
   method.SelectionChanged+=(s,e)=>{test.Compact=method.SelectedIndex==1;test.LetterReference=method.SelectedIndex==2;reset();};
   var retry=Btn(Loc.T("Начать заново"),reset);body.Children.Add(retry);padDeviceRemoved=device=>{if(test.Uses(device)||device==candidateHandle)reset();};
   // The saved path was originally chosen with the two-device gesture; never guess by VID/PID.
   if(padHandle!=IntPtr.Zero){candidate=state.PadPath;candidateHandle=padHandle;map=PairingMap(candidate);}
   refresh();training=(device,p)=>{
    if(candidate==null){if(test.Stage==2)return;bool advanced=test.Sample(device,p.Scan,p.Flags,p.VKey);inputState.Text=String.Format(test.Feedback,p.Scan,p.Flags&6);if(advanced){if(test.Distinct){candidate=DevicePath(device);if(String.IsNullOrEmpty(candidate)||ResolvePad(candidate)!=device){reset();inputState.Text=Loc.T("Устройство изменилось. Повтори проверку.");return;}candidateHandle=device;map=PairingMap(candidate);if(test.LetterReference&&state.PadKeys!=null&&!String.IsNullOrEmpty(state.PadPath)&&!String.Equals(candidate,state.PadPath,StringComparison.OrdinalIgnoreCase)&&ResolvePad(state.PadPath)==IntPtr.Zero)transfer.Visibility=Visibility.Visible;}refresh();}return;}
    if(device!=candidateHandle)return;
    string code=PadCode(p.Scan,p.Flags,p.VKey);if(code==null)return;
    if((p.Flags&1)==0){down=code;return;}if(down!=code)return;down=null;
    if(learnId!=null){string target=learnId;learnId=null;var conflicts=AliasCodes(code).Where(map.ContainsKey).Select(c=>map[c]).Where(x=>x!=target).Distinct().ToArray();
     if(conflicts.Length>0){var source=candidateHandle;var oldMap=map;
      if(!Ask(Loc.T("Переназначить физическую кнопку?"),String.Format(Loc.T("Сейчас: {0}. Новое назначение: {1}."),String.Join(", ",conflicts.Select(x=>keys.Where(k=>k.Id==x).Select(k=>k.Label).FirstOrDefault()??x)),keys.First(k=>k.Id==target).Label),Loc.T("Применить"),padDialog)||source!=candidateHandle||oldMap!=map)return;
     }LearnBinding(map,code,target);
    }
    string id;prompt.Text=map.TryGetValue(code,out id)?Loc.T("Распознана внешняя клавиша: ")+keys.First(k=>k.Id==id).Label:Loc.T("Код не назначен. Выбери плитку и нажми «Обучить».");
   };
   padDialog.PreviewKeyDown+=(s,e)=>{if(learnId!=null)e.Handled=true;};
   padDialog.Deactivated+=(s,e)=>{test.LostFocus();down=null;};
   var dialog=padDialog;HwndSource wizardSource=null;
   // Register the modal HWND itself: the editor is disabled while ShowDialog runs.
   dialog.SourceInitialized+=(s,e)=>{wizardSource=HwndSource.FromHwnd(new WindowInteropHelper(dialog).Handle);wizardSource.AddHook(PhysicalHook);
    if(!SetRegistration(wizardSource.Handle)){reset();method.IsEnabled=retry.IsEnabled=false;padDeviceRemoved=null;inputState.Text=Loc.T("Windows не разрешила регистрацию. Назначения не запущены.");}};
   try {dialog.ShowDialog();}
   finally {if(wizardSource!=null&&!wizardSource.IsDisposed)wizardSource.RemoveHook(PhysicalHook);training=null;padDeviceRemoved=null;padDialog=null;SetRegistration();if(String.IsNullOrEmpty(state.PadPath))status.Text=Loc.T("Физические назначения отключены");}
  }
 }
}
