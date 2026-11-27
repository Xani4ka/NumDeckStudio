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
