using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace NumDeck {
 internal sealed partial class Studio {
  List<Step> blockClipboard=new List<Step>();bool allBlocks;
  static bool Marker(Step s){return s.Id==BlockLogic.End||s.Id==BlockLogic.Else;}
  static int GroupSize(List<Step> list,int i){if(!BlockLogic.IsCondition(list[i].Id))return 1;int depth=0;for(int j=i;j<list.Count;j++){if(BlockLogic.IsCondition(list[j].Id))depth++;else if(list[j].Id==BlockLogic.End&&--depth==0)return j-i+1;}return 1;}
  void AddRoute(Step owner,ActionDef condition){
   if(running||Current==null||branches==null||!BlockLogic.IsCondition(condition.Id))return;
   var list=Current.Steps;int i=list.IndexOf(owner);if(i<0||!BlockLogic.IsCondition(owner.Id))return;
   int end=i+GroupSize(list,i)-1,alt=i+1;while(alt<end&&list[alt].Id!=BlockLogic.Else)alt+=GroupSize(list,alt);
   bool addElse=alt==end;if(list.Count+(addElse?4:3)>24){status.Text=Loc.T("До 24 шагов в сценарии.");return;}
   RecordEdit(Loc.T("Добавить маршрут"));if(addElse){list.Insert(alt,new Step(BlockLogic.Else,""));end++;}
   // Wrap the existing fallback. It still runs when neither condition matches.
   list.Insert(end,new Step(BlockLogic.End,""));var next=condition.Make();list.Insert(alt+1,next);list.Insert(alt+2,new Step(BlockLogic.Else,""));CanvasEditDone(next);
  }
  void CanvasEditDone(Step select){allBlocks=false;canvasSelection=select;Changed();DrawCanvas();DrawInspector();PaintKeys();}
  void BlockCommand(Key key){if(Current==null||running)return;var list=Current.Steps;int i=list.IndexOf(canvasSelection);
   if(key==Key.A){allBlocks=true;HighlightNodes();DrawInspector();return;}
   if(key==Key.V){if(blockClipboard.Count==0)return;if(list.Count+blockClipboard.Count>24){status.Text=Loc.T("До 24 шагов в сценарии.");return;}var copies=blockClipboard.Select(s=>s.Copy()).ToList();foreach(var s in copies){s.CanvasX=null;s.CanvasY=null;s.ThenX=null;s.ThenY=null;}RecordEdit(Loc.T("Вставить"));list.InsertRange(i<0?list.Count:i+1,copies);CanvasEditDone(copies[0]);return;}
   if(i<0||(!allBlocks&&Marker(list[i])&&branches!=null))return;int start=allBlocks?0:i,count=allBlocks?list.Count:GroupSize(list,i);
   if(key==Key.C||key==Key.X)blockClipboard=list.GetRange(start,count).Select(s=>s.Copy()).ToList();
   if(key==Key.X||key==Key.Delete){RecordEdit(Loc.T("Удалить шаг"));list.RemoveRange(start,count);CanvasEditDone(list.ElementAtOrDefault(Math.Min(start,list.Count-1)));}
  }
  bool CanShift(Slot slot,int i,int target){if(target<0||target>=slot.Steps.Count)return false;if(mode!=WorkspaceMode.Canvas||branches==null)return true;var list=slot.Steps;if(Marker(list[i]))return false;return target<i?i>0:i+GroupSize(list,i)<list.Count;}
  void ToggleBlock(Step step){if(running||Marker(step)||BlockLogic.IsCondition(step.Id))return;RecordEdit(Loc.T("Подключение блока"));step.Detached=!step.Detached;step.CanvasX=null;step.CanvasY=null;CanvasEditDone(step);}
  async void SaveScenarioNow(){if(Current==null||running)return;var error=await CommitProfileChange();status.Text=error==null?Loc.T("Сценарий сохранён."):Loc.T("Не удалось сохранить: ")+error.Message;}
  void InitCanvasCommands(){graph.Focusable=true;window.PreviewMouseDown+=(s,e)=>{if(mode!=WorkspaceMode.Canvas||!(Keyboard.FocusedElement is TextBox))return;var v=e.OriginalSource as DependencyObject;while(v is Visual){if(v is TextBox)return;v=VisualTreeHelper.GetParent(v);}graph.Focus();};
   window.PreviewKeyDown+=(s,e)=>{if(mode!=WorkspaceMode.Canvas||running||Current==null)return;var ctrl=Keyboard.Modifiers==ModifierKeys.Control;if(ctrl&&e.Key==Key.S){SaveScenarioNow();e.Handled=true;return;}if(Keyboard.FocusedElement is TextBox){if(e.Key==Key.Escape){graph.Focus();e.Handled=true;}return;}if(ctrl&&(e.Key==Key.C||e.Key==Key.X||e.Key==Key.A||e.Key==Key.V)||Keyboard.Modifiers==ModifierKeys.None&&e.Key==Key.Delete){BlockCommand(e.Key);e.Handled=true;}};
  }
  FrameworkElement TargetEditor(Step step){var panel=new StackPanel();string label=step.MatchPath?Loc.T("Полный путь к EXE"):Loc.T("Имя процесса");Button modeButton=null;modeButton=FieldButton(label,()=>ShowChoices(modeButton,new[]{false,true}.Select(path=>new Choice(path?Loc.T("Полный путь к EXE"):Loc.T("Имя процесса"),null,path==step.MatchPath,()=>{if(path==step.MatchPath)return;RecordEdit(Loc.T("Способ проверки"));step.MatchPath=path;if(!path){var v=step.Value??"";step.Value=v.Substring(Math.Max(v.LastIndexOf('\\'),v.LastIndexOf('/'))+1);}Changed();RefreshNodeValue(step);DrawInspector();})),190));modeButton.Margin=new Thickness(0);modeButton.HorizontalAlignment=HorizontalAlignment.Left;panel.Children.Add(EditField(Loc.T("Способ проверки"),modeButton,null));
   var field=NewField(label,step.Value,v=>{step.Value=v;RefreshNodeValue(step);},false);panel.Children.Add(EditField(label,field,FieldButton(Loc.T("Обзор"),()=>{var selectedPath=new TextBox();PickPath(selectedPath,false,true);if(selectedPath.Text.Length>0)field.Text=step.MatchPath?selectedPath.Text:System.IO.Path.GetFileName(selectedPath.Text);})));Button live=null;live=FieldButton(Loc.T("Выбрать запущенную программу"),()=>{
    var paths=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var proc in System.Diagnostics.Process.GetProcesses()){using(proc){try{if(proc.MainWindowHandle!=IntPtr.Zero)paths.Add(proc.MainModule.FileName);}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}}}
    if(paths.Count==0){status.Text=Loc.T("Нет доступных окон программ.");return;}ShowChoices(live,paths.Select(p=>new Choice(step.MatchPath?p:System.IO.Path.GetFileName(p),null,false,()=>field.Text=step.MatchPath?p:System.IO.Path.GetFileName(p))),step.MatchPath?360:200);});live.HorizontalAlignment=HorizontalAlignment.Left;live.Margin=new Thickness(0,4,0,0);panel.Children.Add(live);return panel;}
 }
}
