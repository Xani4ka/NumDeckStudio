using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NumDeck {
 internal sealed partial class Studio {
  const string TileDrag="NumDeck.Binding";
  uint tileCopySequence;
  Slot carriedSlot;
  bool HasTile(string id) {Slot slot;return Profile.Slots.TryGetValue(id,out slot)&&slot!=null&&(slot.HoldScenario!=null||slot.Steps.Count>0||!String.IsNullOrWhiteSpace(slot.Title)||!String.IsNullOrWhiteSpace(slot.Icon)||!String.IsNullOrWhiteSpace(slot.Image));}
  void ApplyTileEdit(string id,string message) {selected=id;Changed();PaintKeys();DrawInspector();status.Text=message;}
  bool MoveTile(string from,string to,bool copy) {
   if(running||mode!=WorkspaceMode.Keys||from==to||!HasTile(from))return false;
   var source=Profile.Slots[from];Slot target;Profile.Slots.TryGetValue(to,out target);
   if(copy&&HasTile(to)&&!Ask(Loc.T("Заменить назначение?"),Loc.T("На этой клавише уже есть назначение."),Loc.T("Заменить")))return false;
   RecordEdit(copy?Loc.T("Скопировать назначение"):target==null?Loc.T("Переместить назначение"):Loc.T("Поменять назначения местами"));
   if(copy)Profile.Slots[to]=source.Copy();
   else {Profile.Slots[to]=source;if(target==null)Profile.Slots.Remove(from);else Profile.Slots[from]=target;}
   ApplyTileEdit(to,copy?Loc.T("Назначение скопировано"):target==null?Loc.T("Назначение перемещено"):Loc.T("Назначения поменялись местами"));return true;
  }
  void CopyTile(string id,bool cut) {
   if(running||!HasTile(id))return;
   if(cut)RecordEdit(Loc.T("Вырезать назначение"));
   tileCopySequence=GetClipboardSequenceNumber();carriedSlot=Profile.Slots[id].Copy();if(cut){Profile.Slots.Remove(id);ApplyTileEdit(id,Loc.T("Назначение вырезано · выбери другую клавишу"));}else status.Text=Loc.T("Назначение скопировано");
  }
  void PasteTile(string id) {
   if(running||carriedSlot==null)return;
   if(HasTile(id)&&!Ask(Loc.T("Заменить назначение?"),Loc.T("Будут заменены действия, подпись и значок клавиши."),Loc.T("Вставить")))return;
   RecordEdit(Loc.T("Вставить назначение"));
   Profile.Slots[id]=carriedSlot.Copy();ApplyTileEdit(id,Loc.T("Назначение вставлено"));
  }
  void DeleteTile(string id) {if(running||!HasTile(id))return;RecordEdit(Loc.T("Удалить назначение"));Profile.Slots.Remove(id);ApplyTileEdit(id,Loc.T("Назначение удалено"));}
  void ClearTileActions(string id) {
   Slot slot;
   if(running||!Profile.Slots.TryGetValue(id,out slot)||slot.Steps.Count==0)return;
   RecordEdit(Loc.T("Очистить действия клавиши"));slot.Steps.Clear();slot.AlternateScenario=null;slot.AlternateNext=false;ApplyTileEdit(id,Loc.T("Действия очищены · оформление сохранено"));
  }
  async void RunSelectedTile() {await Run();}
  void RenameProfileTargets(string oldName,string newName) {
   var slots=state.Profiles.SelectMany(p=>p.Slots.Values).Concat(state.Scenarios.Select(s=>s.Content));
   if(carriedSlot!=null)slots=slots.Concat(new[]{carriedSlot});
   foreach(var slot in slots)foreach(var step in slot.Steps)
    if(step.Id=="profile"&&String.Equals((step.Value??"").Trim(),oldName,StringComparison.OrdinalIgnoreCase))step.Value=newName;
  }
  void TileMenu(Button button,string id) {
   if(running)return;Select(id,true);var choices=new List<Choice>();
   bool assigned=TileSlot!=null&&TileSlot.Steps.Count>0;
   if(assigned) {
    choices.Add(new Choice(Loc.T("Кнопка-переключатель"),"fork",TileSlot.AlternateScenario!=null,()=>EditToggle(id)));
    if(ExpandSteps(TileSlot).All(IsRunnableStep))choices.Add(new Choice(Loc.T("Выполнить…"),"play",false,RunSelectedTile));
    choices.Add(new Choice(Loc.T("Симуляция"),"list",false,Simulate));
   }
   choices.Add(new Choice(Loc.T("Добавить сценарий…"),"layers",false,()=>BrowseScenarios(true)));
   choices.Add(new Choice(Loc.T("Удержание клавиши…"),"clock",TileSlot!=null&&TileSlot.HoldScenario!=null,()=>EditHold(id)));
   if(HasTile(id)) {
    choices.Add(new Choice(Loc.T("Копировать  ·  Ctrl+C"),"clipboard",false,()=>CopyTile(id,false)));
    choices.Add(new Choice(Loc.T("Вырезать  ·  Ctrl+X"),null,false,()=>CopyTile(id,true)));
   }
   if(carriedSlot!=null)choices.Add(new Choice(Loc.T("Вставить  ·  Ctrl+V"),null,false,()=>PasteTile(id)));
   if(assigned)choices.Add(new Choice(Loc.T("Очистить только действия"),null,false,()=>ClearTileActions(id)));
   if(HasTile(id))choices.Add(new Choice(Loc.T("Удалить  ·  Del"),"close",false,()=>DeleteTile(id)));
   ShowChoices(button,choices,230);
  }
  void WireTile(Button button,KeySpec k) {
   button.AllowDrop=true;
   button.DragOver+=(s,e)=>{
    string from=e.Data.GetData(TileDrag) as string;
    bool copy=(e.KeyStates&DragDropKeyStates.ControlKey)!=0;
    e.Effects=running?DragDropEffects.None:e.Data.GetDataPresent(DragType)?DragDropEffects.Copy:from!=null&&from!=k.Id&&HasTile(from)?(copy?DragDropEffects.Copy:DragDropEffects.Move):DragDropEffects.None;
    e.Handled=true;
   };
   button.Drop+=(s,e)=>{
    e.Effects=DragDropEffects.None;
    if(!running){var action=Catalog.Find(e.Data.GetData(DragType) as string);var from=e.Data.GetData(TileDrag) as string;
     if(action!=null){Select(k.Id,false);AddStep(action);e.Effects=DragDropEffects.Copy;}
     else if(from!=null){bool copy=(e.KeyStates&DragDropKeyStates.ControlKey)!=0;if(MoveTile(from,k.Id,copy))e.Effects=copy?DragDropEffects.Copy:DragDropEffects.Move;}}
    e.Handled=true;
   };
   Point start=new Point();button.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(window);
   button.PreviewMouseMove+=(s,e)=>{
    if(running||!HasTile(k.Id)||e.LeftButton!=MouseButtonState.Pressed||!button.IsMouseCaptured)return;
    var position=e.GetPosition(window);if(Math.Abs(position.X-start.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(position.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    button.ReleaseMouseCapture();ClosePopup();DragDrop.DoDragDrop(button,new DataObject(TileDrag,k.Id),DragDropEffects.Move|DragDropEffects.Copy);e.Handled=true;
   };
   button.PreviewMouseRightButtonUp+=(s,e)=>{TileMenu(button,k.Id);e.Handled=true;};
   button.PreviewKeyDown+=(s,e)=>{
    if(e.Key==Key.Apps||e.Key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift)TileMenu(button,k.Id);
    else if(e.Key==Key.Delete&&Keyboard.Modifiers==ModifierKeys.None)DeleteTile(k.Id);
    else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.C)CopyTile(k.Id,false);
    else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.X)CopyTile(k.Id,true);
    else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.V){
     if(!running){try{var art=carriedSlot!=null&&tileCopySequence==GetClipboardSequenceNumber()?null:ClipboardArt();
      if(art!=null){Select(k.Id,true);EditKeyArt(art);}else PasteTile(k.Id);
     }catch(Exception ex){status.Text=ex.Message;}}
    }
    else return;
    e.Handled=true;
   };
  }
 }
}
