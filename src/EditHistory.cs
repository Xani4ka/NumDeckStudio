using System.Linq;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NumDeck {
 internal sealed partial class Studio {
  const int HistoryLimit=32;
  readonly List<EditEntry> undoEdits=new List<EditEntry>(),redoEdits=new List<EditEntry>();
  TextBox historyText;
  Button undoButton,redoButton;

  long profileNavigation;
  sealed class EditEntry {
   internal string Label,Key;
   internal long Navigation;
   internal WorkspaceMode Mode;
   internal StudioState State;
   internal Slot Clipboard;
  }
  EditEntry CaptureEdit(string label) {
   return new EditEntry {Navigation=profileNavigation,Label=label,Key=selected,Mode=mode,State=state.Copy(),Clipboard=carriedSlot==null?null:carriedSlot.Copy()};
  }
  void RecordEdit(string label,TextBox field=null) {
   if(field!=null&&field==historyText)return;
   historyText=field!=null&&field.IsKeyboardFocusWithin?field:null;
   undoEdits.Add(CaptureEdit(label));
   if(undoEdits.Count>HistoryLimit)undoEdits.RemoveAt(0);
   redoEdits.Clear();RefreshHistory();
  }
  void TrackTextEdit(TextBox field) {
   field.LostKeyboardFocus+=(s,e)=>{if(historyText==field)historyText=null;};
  }
  void InitializeHistory() {
   undoButton=Get<Button>("UndoEdit");redoButton=Get<Button>("RedoEdit");
   undoButton.Click+=(s,e)=>ApplyHistory(false);redoButton.Click+=(s,e)=>ApplyHistory(true);
   window.PreviewKeyDown+=(s,e)=>{
    if(Keyboard.FocusedElement is TextBox)return;
    var mods=Keyboard.Modifiers;
    bool undo=e.Key==Key.Z&&mods==ModifierKeys.Control;
    bool redo=e.Key==Key.Y&&mods==ModifierKeys.Control||e.Key==Key.Z&&mods==(ModifierKeys.Control|ModifierKeys.Shift);
    if(!undo&&!redo)return;
    if(e.IsRepeat)return;
    e.Handled=true;ApplyHistory(redo);
   };
   RefreshHistory();
  }
  void RefreshHistory() {
   if(undoButton==null)return;
   SetHistoryButton(undoButton,undoEdits,Loc.T("Отменить правку"),"Ctrl+Z");
   SetHistoryButton(redoButton,redoEdits,Loc.T("Повторить правку"),"Ctrl+Y");
  }
  void SetHistoryButton(Button button,List<EditEntry> entries,string text,string shortcut) {
   button.IsEnabled=!running&&!closing&&entries.Count>0;
   button.ToolTip=(entries.Count==0?text:text+": "+entries[entries.Count-1].Label)+" · "+shortcut;
  }
  bool ApplyHistory(bool redo) {
   var from=redo?redoEdits:undoEdits;var to=redo?undoEdits:redoEdits;
   if(running||closing||from.Count==0)return false;
   ClosePopup();historyText=null;
   var edit=from[from.Count-1];from.RemoveAt(from.Count-1);to.Add(CaptureEdit(edit.Label));
   // Restore editor content and its context, not workspace docking or the physical layout.
   int keep=edit.Navigation==profileNavigation?-1:edit.State.Profiles.FindIndex(p=>p.HistoryId==Profile.HistoryId);
   state.Profiles=edit.State.Profiles;state.Scenarios=edit.State.Scenarios;
   state.Active=keep>=0?keep:edit.State.Active;state.ActiveScenario=edit.State.ActiveScenario;
   carriedSlot=edit.Clipboard;selected=edit.Key;
   bool changeMode=mode!=edit.Mode;mode=edit.Mode;
   canvasSlot=null;canvasSelection=null;inspectorSlot=null;inspectorStep=0;
   if(changeMode)LayoutDocks();
   Changed();DrawAll();
   status.Text=(redo?Loc.T("Повторено: "):Loc.T("Отменено: "))+edit.Label;
   return true;
  }
  internal void VerifyEditHistory() {
   SetMode(WorkspaceMode.Keys);Select("2",true);string profileName=Profile.Name;
   int origLayout=state.Layout;state.Layout=0;DrawAll();
   Profile.Slots.Remove("2");Profile.Slots.Remove("3");undoEdits.Clear();redoEdits.Clear();RefreshHistory();
   var configured=Catalog.Find("browserdownloads");
   AddStep(configured);AddStep(Catalog.Find("savefile"));
   Check(TileSlot.Steps.Count==2&&undoButton.IsEnabled,"tile actions create undo entries");
   state.Layout=1;DrawAll();
   Check(ApplyHistory(false)&&TileSlot.Steps.Count==1&&state.Layout==1&&Profile.Name==profileName,"undo keeps current layout and restores tile step");
   Check(ApplyHistory(true)&&TileSlot.Steps.Count==2,"redo restores tile step");
   MoveTile("2","3",false);CopyTile("3",true);PasteTile("2");
   Check(HasTile("2")&&!HasTile("3"),"tile move, cut and paste");
   Check(ApplyHistory(false)&&!HasTile("2")&&!HasTile("3"),"undo paste");
   Check(ApplyHistory(false)&&HasTile("3"),"undo cut restores tile");
   Check(ApplyHistory(false)&&HasTile("2")&&!HasTile("3"),"undo move restores both slots");
   DeleteTile("2");Check(!HasTile("2")&&!redoButton.IsEnabled,"new edit discards redo history");
   Check(ApplyHistory(false)&&HasTile("2"),"undo tile deletion");
   TileSlot.Title=Loc.T("Подписанная клавиша");TileSlot.Icon="globe";
   ClearTileActions("2");
   Check(TileSlot.Steps.Count==0&&TileSlot.Title==Loc.T("Подписанная клавиша")&&TileSlot.Icon=="globe","clear actions preserves tile appearance");
   Check(ApplyHistory(false)&&TileSlot.Steps.Count==2&&TileSlot.Icon=="globe","undo clear actions keeps tile appearance");
   var scenario=CreateScenario(Loc.T("Проверка истории"));
   AddStep(Catalog.Find(BlockLogic.At));
   Check(ApplyHistory(false)&&Current.Steps.Count==0&&ApplyHistory(true)&&branches!=null&&branches.Edges.Count==6&&BlockLogic.Validate(Current.Steps)==null,"undo and redo clock block");
   FlushForTest();var restored=Store.Load(settings).Scenarios.Find(x=>x.Id==scenario.Id).Content.Steps;
   Check(restored.Count==3&&restored[0].Id==BlockLogic.At&&restored[0].Value=="18:30"&&restored[1].Id==BlockLogic.Else&&restored[2].Id==BlockLogic.End,"clock blocks survive reload");
   var testScenario=FindScenario(state.ActiveScenario);var monday=new DateTime(2024,1,1,18,30,5);testScenario.ScheduleTime="18:30";testScenario.ScheduleDays="1,2,3,4,5";Check(Due(testScenario,monday)&&!Due(testScenario,monday.AddDays(5))&&!Due(testScenario,monday.AddMinutes(1)),"schedule time and weekdays");testScenario.ScheduleLast="20240101";Check(!Due(testScenario,monday),"once daily");SetSchedule(testScenario,"18:30","1,2,3,4,5");Check(testScenario.ScheduleLast!=null,"unchanged schedule stays completed");SetSchedule(testScenario,"19:00","1,2,3,4,5");Check(Due(testScenario,monday.AddMinutes(30)),"moved schedule runs again today");SetSchedule(testScenario,"18:30","1,2,3,4,5");Changed();FlushForTest();Check(Store.Load(settings).Scenarios.Find(x=>x.Id==scenario.Id).ScheduleDays=="1,2,3,4,5","schedule reload");testScenario.ScheduleTime=null;
   Check(Insertion(0,~0).Item1==1&&Insertion(0,1).Item1==2&&Insertion(1,2).Item1==2,"line insertion on each branch");
   Check(WaitUntil(()=>true,1,System.Threading.CancellationToken.None).Result&&!WaitUntil(()=>false,0,System.Threading.CancellationToken.None).Result,"window ready and timeout");
   var timedScenario=new SavedScenario("clock-fixture"){ScheduleTime="18:30",ScheduleDays="1"};timedScenario.Content.Steps.Add(new Step("delay","0"));state.Scenarios.Add(timedScenario);int fired=0;
   Func<SavedScenario,System.Threading.Tasks.Task> fire=item=>Run(item.Content,IntPtr.Zero,item.Content.Title,true,()=>fired++);
   foreach(int offset in new[]{-1,0,0,1})WaitForTest(ScheduleTick(monday.AddMinutes(offset),()=>true,fire));Check(fired==1,"schedule dispatch executes once at the matching minute");state.Scenarios.Remove(timedScenario);VerifyScheduleQueue(monday);
   Check(QuickLaunch("mail-client").FileName=="mailto:"&&QuickLaunch("mail-client").UseShellExecute&&QuickLaunch("calculator").FileName==System.IO.Path.Combine(Environment.SystemDirectory,"calc.exe"),"mail and calculator launch targets");
   var waitSlot=new Slot();waitSlot.Steps.AddRange(new[]{new Step(WaitWindow,"NumDeck-no-window-"+Guid.NewGuid().ToString("N")){Timeout="1"},new Step("delay","30000"),new Step(BlockLogic.Else,""),new Step("delay","0"),new Step(BlockLogic.End,"")});bool completed=false;WaitForTest(Run(waitSlot,IntPtr.Zero,"test",false,()=>completed=true));Check(completed,"timeout runs else and reports successful completion");
   var savedToggle=new Slot{AlternateScenario=scenario.Id,AlternateNext=true};Check(savedToggle.Copy().AlternateScenario==scenario.Id&&savedToggle.Copy().AlternateNext,"toggle settings survive snapshot");
   var fallback=Catalog.Find("delay").Make();Current.Steps.Insert(2,fallback);fallback.Value="300";DrawCanvas();AddRoute(Current.Steps[0],Catalog.Find(BlockLogic.Before));canvasSelection.Value="20:00";AddStep(Catalog.Find("delay"),null,3);Current.Steps[3].Value="200";AddStep(Catalog.Find("delay"),null,1);Current.Steps[1].Value="100";
   BlockLogic.Plan rp;Check(BlockLogic.Compile(Current.Steps,out rp)==null&&branches!=null,"three valid canvas routes");foreach(int hour in new[]{17,18,21}){var pick=BlockLogic.Selected(Current.Steps,rp,n=>false,()=>new DateTime(2026,1,1,hour,30,0)).Single();Check(Current.Steps[pick].Value==(hour==18?"100":hour==17?"200":"300"),"only the selected delay executes");}
   FlushForTest();Check(Store.Load(settings).Scenarios.Find(x=>x.Id==scenario.Id).Content.Steps.Count==9,"three routes saved");Check(ApplyHistory(false)&&ApplyHistory(false)&&ApplyHistory(false)&&Current.Steps.Count==4,"undo added route preserves fallback");RemoveStep(Current,2);
   var farBranch=Current.Steps[1];SetStepPosition(farBranch,new Point(1056,704));DrawCanvas();Check(CardBox(cards[Current.Steps[2]]).Top>CardBox(cards[farBranch]).Bottom&&!Current.Steps[2].CanvasY.HasValue,"automatic merge follows displaced branch without editing data");AutoArrange();
   var overlap=Current.Steps[2];SetStepPosition(overlap,StepPosition(Current.Steps[1],1));DrawCanvas();Check(!CardBox(cards[overlap]).IntersectsWith(CardBox(cards[Current.Steps[1]]))&&lines.Children.OfType<System.Windows.Shapes.Path>().All(w=>w.StrokeDashArray.Count>0),"separate overlapping merge and dash fixed wires");AutoArrange();
   var fork=Current.Steps[0];SetStepPosition(fork,new Point(99999,99999));fork.ThenX=640;fork.ThenY=192;DrawCanvas();SetGraphRoom(99999,99999);Check(StepPosition(fork,0)==new Point(MaxX,MaxY)&&Canvas.GetLeft(branchNodes[~0])==640&&graph.Width<=MapLimit&&graph.Height<=MapLimit&&graph.MinWidth<=MapLimit&&graph.MinHeight<=MapLimit,"branch layout remains bounded");Changed();FlushForTest();var manual=Store.Load(settings).Scenarios.Find(x=>x.Id==scenario.Id).Content.Steps[0];Check(manual.CanvasX==MaxX&&manual.ThenY==192,"manual branch positions survive reload");AutoArrange();Check(!fork.CanvasX.HasValue&&!fork.ThenX.HasValue,"reset both branch positions");
   SelectNode(Current.Steps[0]);AddStep(Catalog.Find("delay"));var draft=canvasSelection;SetDelayUnit(draft,true);Check(draft.Value=="500"&&draft.DelaySeconds,"switch preserves milliseconds");FlushForTest();var savedDelay=Store.Load(settings).Scenarios.Find(x=>x.Id==scenario.Id).Content.Steps[1];Check(savedDelay.DelaySeconds&&savedDelay.Value=="500","delay unit persists");Check(ApplyHistory(false)&&!Current.Steps[1].DelaySeconds&&ApplyHistory(true)&&Current.Steps[1].DelaySeconds,"undo redo delay unit");draft=Current.Steps[1];SelectNode(draft);ToggleBlock(draft);Check(!ExpandSteps(Current).Contains(draft)&&branches.Edges.All(edge=>edge.Item1!=1&&edge.Item2!=1),"detached block excluded from execution and wires");
   FlushForTest();Check(Store.Load(settings).Scenarios.Find(x=>x.Id==scenario.Id).Content.Steps[1].Detached,"detached survives save");
   SetStepPosition(draft,new Point(688,912));ToggleBlock(draft);Check(StepPosition(draft,1).Y<StepPosition(Current.Steps[3],3).Y,"reconnect above merge");
   Move(Current,1,2);Check(Current.Steps[2]==draft&&branches!=null,"move action across else without breaking condition");Move(Current,2,1);
   BlockCommand(Key.C);BlockCommand(Key.V);Check(Current.Steps.Count==5,"paste independent block");BlockCommand(Key.X);Check(Current.Steps.Count==4&&ExpandSteps(Current).Contains(draft),"cut only selected block");
   BlockCommand(Key.A);BlockCommand(Key.Delete);
   AddStep(Catalog.Find("delay"));AddStep(configured);Move(Current,1,0);
   Check(Current.Steps[0].Id==configured.Id&&ApplyHistory(false)&&Current.Steps[0].Id=="delay","undo canvas reorder");
   Check(ApplyHistory(true)&&Current.Steps[0].Id==configured.Id,"redo canvas reorder");
   RemoveStep(Current,1);Check(ApplyHistory(false)&&Current.Steps.Count==2,"undo canvas removal");
   var beforeArrange=Current.Steps[0].CanvasX;Check(beforeArrange.HasValue,"canvas reorder pins position");
   AutoArrange();Check(!Current.Steps[0].CanvasX.HasValue&&ApplyHistory(false)&&Current.Steps[0].CanvasX==beforeArrange,"undo restores canvas coordinates");
   RemoveUnusedScenario(FindScenario(scenario.Id));
   Check(FindScenario(scenario.Id)==null&&ApplyHistory(false)&&FindScenario(scenario.Id)!=null,"undo scenario deletion");
   SetMode(WorkspaceMode.Keys);Select("3",true);int count=state.Scenarios.Count;
   var template=CreateFromRecipe(Catalog.Recipes[0],true);
   Check(FindScenario(template.Id)!=null&&TileSlot.Steps[0].Value==template.Id,"template creates linked tile");
   Check(ApplyHistory(false)&&!HasTile("3")&&state.Scenarios.Count==count,"undo removes template and link together");
   Check(ApplyHistory(true)&&TileSlot.Steps[0].Value==template.Id&&FindScenario(template.Id)!=null,"redo restores template and link together");
   state.Layout=origLayout;DrawAll();FlushForTest();
   Check(Store.Load(settings).Profiles[state.Active].Slots["3"].Steps[0].Value==template.Id,"redo survives autosave");
  }
 }
}
