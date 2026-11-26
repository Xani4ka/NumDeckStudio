using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NumDeck {
 internal sealed partial class Studio {
  FrameworkElement CommandEditor(Step step,ActionDef action) {
   var body=new StackPanel();bool inline=CommandActions.IsInline(step.Id);
   TextBox path=null;
   if(inline) {
    var edit=Btn(Loc.T("Редактор кода…"),()=>EditCode(step,action));edit.HorizontalAlignment=HorizontalAlignment.Left;
    edit.Height=29;edit.IsEnabled=!running;body.Children.Add(edit);
    var summary=Wrap(ShortDescription((step.Value??"").Replace('\r',' ').Replace('\n',' ')),11,Dim);
    summary.Margin=new Thickness(0,5,0,4);body.Children.Add(summary);
   } else {
    path=NewField(action.Hint,step.Value,value=>{step.Value=value;RefreshNodeValue(step);});
    body.Children.Add(EditField(action.Hint,path,FieldButton(Loc.T("Обзор"),()=>PickPath(path,false,step.Id=="consoleexe"))));
   }
   var arguments=NewField(Loc.T("Аргументы"),step.Arguments,value=>step.Arguments=value);
   var argumentsRow=EditField(Loc.T("Аргументы"),arguments,null);body.Children.Add(argumentsRow);
   var interpreter=NewField(Loc.T("Интерпретатор (.exe)"),step.Interpreter,value=>step.Interpreter=value);
   var interpreterRow=EditField(Loc.T("Интерпретатор"),interpreter,FieldButton(Loc.T("Обзор"),()=>PickPath(interpreter,false,true)));body.Children.Add(interpreterRow);
   var interpreterTip=Wrap(Loc.T("Оставь поле пустым для поиска python.exe или node.exe в PATH."),11,Dim);
   interpreterTip.Margin=new Thickness(0,4,0,1);body.Children.Add(interpreterTip);
   Action showFields=()=>{
    string lang=null;
    try {lang=CommandActions.Language(step.Id,step.Value);}catch(ArgumentException){}
    bool custom=lang=="pythoncode"||lang=="jscode";
    interpreterRow.Visibility=interpreterTip.Visibility=custom?Visibility.Visible:Visibility.Collapsed;
    argumentsRow.Visibility=(CommandActions.AcceptsArguments(step.Id,lang)||!String.IsNullOrEmpty(arguments.Text))?Visibility.Visible:Visibility.Collapsed;
   };
   if(path!=null)path.TextChanged+=(s,e)=>showFields();
   showFields();
   var folder=NewField(Loc.T("Рабочая папка"),step.WorkingFolder,value=>step.WorkingFolder=value);
   body.Children.Add(EditField(Loc.T("Рабочая папка"),folder,FieldButton(Loc.T("Обзор"),()=>PickPath(folder,true))));
   var limit=NewField(Loc.T("Время, сек. (1-600)"),step.Timeout,value=>step.Timeout=value);limit.MaxLength=4;
   var timeRow=EditField(Loc.T("Время, сек."),limit,null);timeRow.ToolTip=Loc.T("Пустое поле: 30 секунд");body.Children.Add(timeRow);
   var copy=new CheckBox {Content=Loc.T("Вывод в буфер после успеха"),IsChecked=step.CopyOutput,IsEnabled=!running,Foreground=B(Ink),Margin=new Thickness(0,8,0,0)};
   copy.Click+=(s,e)=>{bool enabled=copy.IsChecked==true;if(step.CopyOutput==enabled)return;RecordEdit(Loc.T("Копировать вывод команды"));step.CopyOutput=enabled;Changed();};
   body.Children.Add(copy);
   return body;
  }
  void EditCode(Step step,ActionDef action) {
   if(!running)BuildCodeDialog(step,action).ShowDialog();
  }
  Window BuildCodeDialog(Step step,ActionDef action) {
   var parts=TupleDialog(Loc.T("Редактор кода"),720,520);var dialog=parts.Item1;var body=parts.Item2;
   var explain=Wrap(action.Name+Loc.T(" · до 8 000 символов. Код сохраняется в настройках без шифрования. Вставляй только доверенный код; сохранение не запускает его."),12,Dim);
   explain.Margin=new Thickness(0,0,0,10);body.Children.Add(explain);
   var code=new TextBox {Text=step.Value??"",Height=310,FontSize=14,FontFamily=new FontFamily("Consolas"),VerticalContentAlignment=VerticalAlignment.Top,Padding=new Thickness(10,9,10,9),AcceptsReturn=true,AcceptsTab=true,MaxLength=CommandActions.MaxCode,
    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.NoWrap};
   AutomationProperties.SetName(code,action.Hint);body.Children.Add(code);
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
   var cancel=Btn(Loc.T("Отмена"),()=>dialog.Close());cancel.Height=30;buttons.Children.Add(cancel);
   Action save=()=>{
    if(code.Text!=step.Value){RecordEdit(Loc.T("Изменить код"));step.Value=code.Text;Changed();RefreshNodeValue(step);DrawInspector();}
    dialog.Close();
   };
   var apply=Btn(Loc.T("Сохранить код"),save,true);apply.Height=30;apply.Margin=new Thickness(8,0,0,0);buttons.Children.Add(apply);
   body.Children.Add(buttons);
   dialog.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;save();}};
   dialog.Loaded+=(s,e)=>code.Focus();return dialog;
  }
  internal FrameworkElement CodeEditorPreview() {
   var action=Catalog.Find("powershell");
   var sample=new Step(action.Id,Loc.T("# Результат появится в журнале сценария.\r\n$stamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'\r\nWrite-Output ('Время: ' + $stamp)"));
   return (FrameworkElement)BuildCodeDialog(sample,action).Content;
  }
  FrameworkElement UtilityEditor(Step step,ActionDef action) {
   var body=new StackPanel();
   if(action.Hint.Length>0){
    var input=NewField(action.Hint,step.Value,value=>{step.Value=value;RefreshNodeValue(step);});
    if(step.Id=="clipdate")input.MaxLength=80;
    body.Children.Add(EditField(action.Hint,input,null));
   }
   if(step.Id=="clipreplace"||step.Id=="createtext") {
    string title=step.Id=="clipreplace"?Loc.T("Заменить на"):Loc.T("Текст файла");
    var input=NewField(title,step.Arguments,value=>step.Arguments=value,true);body.Children.Add(EditField(title,input,null));
   }
   string help=step.Id=="createtext"?Loc.T("Создаёт новый UTF-8 .txt. Существующий файл не заменяется. Папка должна существовать к моменту выполнения."):
    step.Id=="mkdir"?Loc.T("Создаёт папку и недостающие родительские папки."):
    step.Id=="clipreplace"?Loc.T("Замена учитывает регистр. Пустое поле «Заменить на» удаляет совпадения."):
    step.Id=="clipdate"?Loc.T("Пример формата: yyyy-MM-dd HH:mm."):Loc.T("Действие меняет общий буфер обмена Windows при выполнении, но не в симуляции.");
   var tip=Wrap(help,11,Dim);tip.Margin=new Thickness(0,5,0,0);body.Children.Add(tip);
   return body;
  }
  async Task ExecuteCommand(Step step,CancellationToken token) {
   var result=await CommandActions.RunAsync(step,token);token.ThrowIfCancellationRequested();
   AddCommandOutput(Loc.T("Вывод"),result.Output,result.OutputLimited);
   AddCommandOutput(Loc.T("Ошибки"),result.Error,result.ErrorLimited);
   if(result.TimedOut)throw new TimeoutException(Loc.T("Команда превысила ограничение времени."));
   if(result.ExitCode!=0)throw new InvalidOperationException(Loc.T("Процесс завершился с кодом ")+result.ExitCode+".");
   if(step.CopyOutput) {
    if(result.OutputLimited)LogLine(Loc.T("Вывод не скопирован: он слишком большой или получен не полностью."));
    else if(result.Output.Length==0)LogLine(Loc.T("Вывод пуст. Буфер не изменён."));
    else if(result.Output.IndexOf('\0')>=0)LogLine(Loc.T("Вывод содержит двоичные данные. Буфер не изменён."));
    else {Clipboard.SetText(result.Output);LogLine(Loc.T("Вывод скопирован в буфер."));}
   }
  }
  void AddCommandOutput(string title,string output,bool limited) {
   if(!journalEnabled||(output.Length==0&&!limited))return;
   var text=new string(output.Take(2000).Select(c=>Char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t'?'�':c).ToArray());
   LogLine(title+": "+text+(limited||output.Length>2000?Loc.T("\n… вывод сокращён"):""));
  }
  async Task ExecuteUtility(Step step,CancellationToken token) {
   string value=step.Value??"";
   switch(step.Id) {
    case "mkdir":await Task.Run(()=>{token.ThrowIfCancellationRequested();Directory.CreateDirectory(value.Trim());},token);break;
    case "createtext":await Task.Run(()=>{token.ThrowIfCancellationRequested();UtilityActions.CreateText(value.Trim(),step.Arguments);},token);break;
    case "clipdate":Clipboard.SetText(UtilityActions.FormatDate(value,DateTime.Now));break;
    case "clipguid":Clipboard.SetText(Guid.NewGuid().ToString("D"));break;
    case "clipclear":Clipboard.Clear();break;
    default:
     if(!Clipboard.ContainsText())throw new InvalidOperationException(Loc.T("В буфере обмена нет текста."));
     string transformed=UtilityActions.Transform(step,Clipboard.GetText());
     if(transformed.Length==0)Clipboard.Clear();else Clipboard.SetText(transformed);
     break;
   }
  }
 }
}
