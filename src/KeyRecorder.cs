using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace NumDeck {
 internal sealed partial class Studio {
  void RecordKeys(TextBox destination,bool single) {BuildKeyRecorder(destination,single,false).ShowDialog();}
  internal FrameworkElement KeyRecorderPreview() {return (FrameworkElement)BuildKeyRecorder(new TextBox(),false,true).Content;}
  Window BuildKeyRecorder(TextBox destination,bool single,bool preview) {
   var modal=TupleDialog(single?Loc.T("Записать клавишу"):Loc.T("Записать сочетание"),510,334,null,false);var dialog=modal.Item1;var body=modal.Item2;
   var note=Wrap(single?Loc.T("Нажми нужную клавишу. Левая и правая стороны записываются отдельно."):Loc.T("Нажимай клавиши по очереди: держать их вместе не нужно. «Следующее» начнёт отдельное сочетание."));body.Children.Add(note);
   var list=new List<List<string>> {new List<string>()};
   if(preview){list[0].AddRange(new[]{"Ctrl","Shift","K"});list.Add(new List<string>{"Ctrl","U"});}
   var tokens=new WrapPanel();
   var chipScroll=new ScrollViewer {Content=tokens,MaxHeight=92,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
   var area=Card(chipScroll,"#222222","#4D6A89",8);area.MinHeight=58;area.Margin=new Thickness(0,10,0,9);area.Focusable=true;body.Children.Add(area);AutomationProperties.SetName(area,Loc.T("Поле записи клавиш"));
   var count=Text("",11,Dim);body.Children.Add(count);
   var row=new WrapPanel {Margin=new Thickness(0,4,0,0)};body.Children.Add(row);
   Button undo=null,next=null,save=null;
   Action refresh=()=>{
    tokens.Children.Clear();
    foreach(var chord in list){if(chord!=list[0])tokens.Children.Add(Text(" → ",12,Dim));if(chord.Count==0)tokens.Children.Add(Text(Loc.T("Ожидаю клавишу…"),12,Dim));foreach(string key in chord){var block=Card(Text(key,12,Ink,true),"#354354","#57718F",4);block.Margin=new Thickness(0,0,4,4);tokens.Children.Add(block);}}
    undo.IsEnabled=list.Count>1||list[0].Count>0;next.IsEnabled=list.Last().Count>0&&list.Count<32;save.IsEnabled=list.Any(c=>c.Count>0);
    count.Text=single?Loc.T("Клавиша: ")+list[0].Count+" / 1":Loc.T("Сочетание ")+list.Count+Loc.T(" / 32   ·   Клавиш в нём: ")+list.Last().Count+" / 16";chipScroll.ScrollToEnd();
   };
   undo=Btn(Loc.T("Убрать последнюю"),()=>{var tail=list.Last();if(tail.Count>0)tail.RemoveAt(tail.Count-1);else if(list.Count>1)list.RemoveAt(list.Count-1);refresh();area.Focus();});
   next=Btn(Loc.T("Следующее"),()=>{if(list.Last().Count>0){list.Add(new List<string>());refresh();area.Focus();}});
   save=Btn(Loc.T("Применить"),()=>{destination.Text=String.Join(" ; ",list.Where(c=>c.Count>0).Select(c=>String.Join(" + ",c)));dialog.Close();},true);
   var cancel=Btn(Loc.T("Отмена"),()=>dialog.Close());
   foreach(var b in single?new[]{undo,save,cancel}:new[]{undo,next,save,cancel}){b.Height=30;b.Margin=new Thickness(0,0,8,5);row.Children.Add(b);}
   var help=Wrap(Loc.T("Щёлкни по тёмному полю, чтобы продолжить запись. Системные комбинации, которые перехватывает Windows, можно ввести вручную."),11,Dim);help.Margin=new Thickness(0,7,0,0);body.Children.Add(help);
   area.MouseLeftButtonDown+=(s,e)=>{area.Focus();e.Handled=true;};
   // Scoped to the focused recording area of this modal dialog, never a global hook.
   IntPtr hwnd=IntPtr.Zero;
   ThreadMessageEventHandler record=delegate(ref MSG msg,ref bool handled){
    if(handled||msg.hwnd!=hwnd||!dialog.IsActive||!area.IsKeyboardFocusWithin)return;
    if(msg.message!=0x100&&msg.message!=0x104)return; // WM_KEYDOWN / WM_SYSKEYDOWN
    long bits=msg.lParam.ToInt64();handled=true;if((bits&(1L<<30))!=0)return;
    string key=MacroKeys.RecordedName(msg.wParam.ToInt32(),(int)((bits>>16)&255),(bits&(1L<<24))!=0);
    if(key==null){count.Text=Loc.T("Эта клавиша не распознана.");return;}
    var chord=list.Last();if(single)chord.Clear();if(chord.Count>=16||chord.Contains(key))return;chord.Add(key);refresh();
   };
   dialog.SourceInitialized+=(s,e)=>{hwnd=new WindowInteropHelper(dialog).Handle;ComponentDispatcher.ThreadFilterMessage+=record;};
   dialog.Closed+=(s,e)=>ComponentDispatcher.ThreadFilterMessage-=record;
   dialog.ContentRendered+=(s,e)=>area.Focus();refresh();return dialog;
  }
 }
}
