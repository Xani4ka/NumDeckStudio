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
    var edit=Btn("Редактор кода…",()=>EditCode(step,action));edit.HorizontalAlignment=HorizontalAlignment.Left;
    edit.Height=29;edit.IsEnabled=!running;body.Children.Add(edit);
    var summary=Wrap(ShortDescription((step.Value??"").Replace('\r',' ').Replace('\n',' ')),11,Dim);
    summary.Margin=new Thickness(0,5,0,4);body.Children.Add(summary);
   } else {
    path=NewField(action.Hint,step.Value,value=>{step.Value=value;RefreshNodeValue(step);});
    body.Children.Add(EditField(action.Hint,path,FieldButton("Обзор",()=>PickPath(path,false,step.Id=="consoleexe"))));
   }
   var arguments=NewField("Аргументы",step.Arguments,value=>step.Arguments=value);
   var argumentsRow=EditField("Аргументы",arguments,null);body.Children.Add(argumentsRow);
   var interpreter=NewField("Интерпретатор (.exe)",step.Interpreter,value=>step.Interpreter=value);
   var interpreterRow=EditField("Интерпретатор",interpreter,FieldButton("Обзор",()=>PickPath(interpreter,false,true)));body.Children.Add(interpreterRow);
   var interpreterTip=Wrap("Необязательно: пустое поле — поиск python.exe или node.exe в PATH.",11,Dim);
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
   var folder=NewField("Рабочая папка",step.WorkingFolder,value=>step.WorkingFolder=value);
   body.Children.Add(EditField("Рабочая папка",folder,FieldButton("Обзор",()=>PickPath(folder,true))));
   var limit=NewField("Время, сек. (1–600)",step.Timeout,value=>step.Timeout=value);limit.MaxLength=4;
   var timeRow=EditField("Время, сек.",limit,null);timeRow.ToolTip="Пустое поле: 30 секунд";body.Children.Add(timeRow);
   var copy=new CheckBox {Content="Вывод в буфер после успеха",IsChecked=step.CopyOutput,IsEnabled=!running,Foreground=B(Ink),Margin=new Thickness(0,8,0,0)};
   copy.Click+=(s,e)=>{bool enabled=copy.IsChecked==true;if(step.CopyOutput==enabled)return;RecordEdit("Копировать вывод команды");step.CopyOutput=enabled;Changed();};
   body.Children.Add(copy);
   return body;
  }
  void EditCode(Step step,ActionDef action) {
   if(!running)BuildCodeDialog(step,action).ShowDialog();
  }
  Window BuildCodeDialog(Step step,ActionDef action) {
   var parts=TupleDialog("Редактор кода",720,520);var dialog=parts.Item1;var body=parts.Item2;
   var explain=Wrap(action.Name+" · до 8 000 символов. Код сохраняется в настройках без шифрования. Вставляй только доверенный код; сохранение не запускает его.",12,Dim);
   explain.Margin=new Thickness(0,0,0,10);body.Children.Add(explain);
   var code=new TextBox {Text=step.Value??"",Height=310,FontSize=14,FontFamily=new FontFamily("Consolas"),VerticalContentAlignment=VerticalAlignment.Top,Padding=new Thickness(10,9,10,9),AcceptsReturn=true,AcceptsTab=true,MaxLength=CommandActions.MaxCode,
    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.NoWrap};
   AutomationProperties.SetName(code,action.Hint);body.Children.Add(code);
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
   var cancel=Btn("Отмена",()=>dialog.Close());cancel.Height=30;buttons.Children.Add(cancel);
   Action save=()=>{
    if(code.Text!=step.Value){RecordEdit("Изменить код");step.Value=code.Text;Changed();RefreshNodeValue(step);DrawInspector();}
    dialog.Close();
   };
   var apply=Btn("Сохранить код",save,true);apply.Height=30;apply.Margin=new Thickness(8,0,0,0);buttons.Children.Add(apply);
   body.Children.Add(buttons);
   dialog.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;save();}};
   dialog.Loaded+=(s,e)=>code.Focus();return dialog;
  }
  internal FrameworkElement CodeEditorPreview() {
   var action=Catalog.Find("powershell");
   var sample=new Step(action.Id,"# Результат появится в журнале сценария.\r\n$stamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'\r\nWrite-Output ('Время: ' + $stamp)");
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
    string title=step.Id=="clipreplace"?"Заменить на":"Текст файла";
    var input=NewField(title,step.Arguments,value=>step.Arguments=value,true);body.Children.Add(EditField(title,input,null));
   }
   string help=step.Id=="createtext"?"Создаёт новый UTF-8 .txt. Существующий файл не заменяется. Папка должна существовать к моменту выполнения.":
    step.Id=="mkdir"?"Создаёт папку и недостающие родительские папки.":
    step.Id=="clipreplace"?"Замена учитывает регистр. Пустое поле «Заменить на» удаляет совпадения.":
    step.Id=="clipdate"?"Пример формата: yyyy-MM-dd HH:mm.":"Действие меняет общий буфер обмена Windows при выполнении, но не в симуляции.";
   var tip=Wrap(help,11,Dim);tip.Margin=new Thickness(0,5,0,0);body.Children.Add(tip);
   return body;
  }
  async Task ExecuteCommand(Step step,CancellationToken token) {
   var result=await CommandActions.RunAsync(step,token);token.ThrowIfCancellationRequested();
   AddCommandOutput("Вывод",result.Output,result.OutputLimited);
   AddCommandOutput("Ошибки",result.Error,result.ErrorLimited);
   if(result.TimedOut)throw new TimeoutException("Команда превысила ограничение времени.");
   if(result.ExitCode!=0)throw new InvalidOperationException("Процесс завершился с кодом "+result.ExitCode+".");
   if(step.CopyOutput) {
    if(result.OutputLimited)trace.Add("Вывод не скопирован: он слишком большой или получен не полностью.");
    else if(result.Output.Length==0)trace.Add("Вывод пуст — буфер не изменён.");
    else if(result.Output.IndexOf('\0')>=0)trace.Add("Вывод содержит двоичные данные — буфер не изменён.");
    else {Clipboard.SetText(result.Output);trace.Add("Вывод скопирован в буфер.");}
   }
  }
  void AddCommandOutput(string title,string output,bool limited) {
   if(output.Length==0&&!limited)return;
   var text=new string(output.Take(2000).Select(c=>Char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t'?'�':c).ToArray());
   trace.Add(title+": "+text+(limited||output.Length>2000?"\n… вывод сокращён":""));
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
     if(!Clipboard.ContainsText())throw new InvalidOperationException("В буфере обмена нет текста.");
     string transformed=UtilityActions.Transform(step,Clipboard.GetText());
     if(transformed.Length==0)Clipboard.Clear();else Clipboard.SetText(transformed);
     break;
   }
  }
 }
}
