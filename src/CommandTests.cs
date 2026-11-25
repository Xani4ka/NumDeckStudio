using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace NumDeck {
 internal sealed partial class Studio {
  internal void VerifyCommandActions() {
   var knownProfiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var root=Path.GetDirectoryName(settings);
   var folder=Path.Combine(root,"command QA & 100%!");
   var batch=Path.Combine(folder,"echo content.cmd");
   var text=Path.Combine(folder,"hello.txt");
   try {
    Check(Catalog.Validate(new Step("powershell",""),knownProfiles)!=null,"blank code is rejected");
    Check(Catalog.Validate(new Step("cmdcommand","echo test") {Timeout="0"},knownProfiles)!=null,"invalid command timeout is rejected");
    Check(Catalog.Validate(new Step("pythoncode","print(1)") {Interpreter="relative.exe"},knownProfiles)!=null,"relative interpreter path is rejected");
    Check(Catalog.Validate(new Step("consoleexe","cmd.exe"),knownProfiles)!=null,"console executable requires a local absolute path");
    Check(Catalog.Validate(new Step("scriptfile","relative.py"),knownProfiles)!=null,"script file requires an existing absolute path");
    Check(Catalog.Validate(new Step("clipreplace",""),knownProfiles)!=null,"clipboard replacement needs a search term");
    Check(UtilityActions.Transform(new Step("clipupper",""),"test")=="TEST","clipboard uppercase");
    Check(UtilityActions.Transform(new Step("cliptrim","")," sample \n")=="sample","clipboard trim");
    Check(UtilityActions.Transform(new Step("clipreplace","Aa") {Arguments="X"},"Aaa Aa AA")=="Xa X AA","clipboard replacement preserves case sensitivity");
    Check(UtilityActions.FormatDate("yyyy-MM-dd",new DateTime(2024,2,29))=="2024-02-29","date formatting");
    var newText=new Step("createtext",text) {Arguments="Привет, файл!"};
    Check(Catalog.Validate(newText,knownProfiles)==null,"a prior step may create the new text file's parent folder");
    Directory.CreateDirectory(folder);
    UtilityActions.CreateText(text,newText.Arguments);
    Check(File.ReadAllText(text)==newText.Arguments&&Catalog.Validate(newText,knownProfiles)!=null,"UTF-8 file written; overwrite validation rejects existing files");
    bool collision=false;
    try {UtilityActions.CreateText(text,"replacement");}catch(IOException){collision=true;}
    Check(collision&&File.ReadAllText(text)==newText.Arguments,"execution cannot overwrite a file");

    var cmd=TestCommand(new Step("cmdcommand","echo Їжак\necho second") {WorkingFolder=folder});
    Check(cmd.ExitCode==0&&cmd.Output.Contains("Їжак")&&cmd.Output.Contains("second"),"CMD inline UTF-8 / multiline invocation: "+cmd.Output+cmd.Error);
    File.WriteAllText(batch,"@echo off\r\necho external batch\r\n",System.Text.Encoding.ASCII);
    cmd=TestCommand(new Step("scriptfile",batch));
    Check(cmd.ExitCode==0&&cmd.Output.Contains("external batch"),"batch file path with spaces, percent and metacharacters: "+cmd.Output+cmd.Error);
    cmd=TestCommand(new Step("consoleexe",Path.Combine(Environment.SystemDirectory,"cmd.exe")) {Arguments="/d /c echo direct"});
    Check(cmd.ExitCode==0&&cmd.Output.Trim()=="direct","console executable output and arguments");
    var ps=new Step("powershell","Write-Output 'Привет'; [Console]::Error.WriteLine('ошибка'); exit 7") {WorkingFolder=folder};
    cmd=TestCommand(ps);
    Check(cmd.ExitCode==7&&cmd.Output.Trim()=="Привет"&&cmd.Error.Trim()=="ошибка","separate Unicode output, stderr and exit code: "+cmd.Output+cmd.Error);
    cmd=TestCommand(new Step("powershell","[Console]::Write(('A' * 40000)); [Console]::Error.Write(('B' * 40000))"));
    Check(cmd.ExitCode==0&&!cmd.TimedOut&&cmd.OutputLimited&&cmd.ErrorLimited&&cmd.Output.Length==CommandActions.OutputBytes&&cmd.Error.Length==CommandActions.OutputBytes,"both streams drain beyond log limit without blocking");
    var watch=Stopwatch.StartNew();
    cmd=TestCommand(new Step("powershell","Start-Sleep -Seconds 30") {Timeout="1"});
    Check(cmd.TimedOut&&watch.Elapsed.TotalSeconds<10,"timeout stops interpreter promptly");
    using(var stop=new CancellationTokenSource(400)) {
     var longTask=CommandActions.RunAsync(new Step("powershell","Start-Sleep -Seconds 30"),stop.Token);
     bool canceled=false;try{WaitForTest(longTask);}catch(OperationCanceledException){canceled=true;}
     Check(canceled,"manual cancellation stops the command task");
    }
    if(CommandActions.Interpreter("pythoncode",null)!=null) {
     cmd=TestCommand(new Step("pythoncode","import sys\nprint('Привет',sys.argv[1])") {Arguments=CommandActions.QuoteArgument("a \"b\" \\")});
     Check(cmd.ExitCode==0&&cmd.Output.Trim()=="Привет a \"b\" \\","Python code, Unicode, multiline and quoted argument: "+cmd.Output+cmd.Error);
     File.Delete(batch);batch=Path.Combine(folder,"script with space.py");
     File.WriteAllText(batch,"print('external Python')\n");
     cmd=TestCommand(new Step("scriptfile",batch));
     Check(cmd.ExitCode==0&&cmd.Output.Trim()=="external Python","Python file execution");
    }
    if(CommandActions.Interpreter("jscode",null)!=null) {
     cmd=TestCommand(new Step("jscode","console.log(`Привет ${process.argv[1]}`)") {Arguments=CommandActions.QuoteArgument("two words")});
     Check(cmd.ExitCode==0&&cmd.Output.Trim()=="Привет two words","JavaScript code uses Node.js with optional arguments: "+cmd.Output+cmd.Error);
    }
    SetMode(WorkspaceMode.Keys);Select("5",true);Profile.Slots.Remove("5");
    AddStep(Catalog.Find("powershell"));var edited=TileSlot.Steps[0];
    edited.Value="Write-Output 'Saved'";edited.Timeout="12";edited.Interpreter="remembered path";edited.CopyOutput=true;edited.WorkingFolder=folder;
    Changed();FlushForTest();
    var saved=Store.Load(settings).Profiles[state.Active].Slots["5"].Steps[0];
    Check(saved.Value==edited.Value&&saved.Timeout=="12"&&saved.CopyOutput&&saved.Interpreter==edited.Interpreter&&saved.WorkingFolder==folder,"script settings survive snapshot and JSON round-trip");
    Simulate();Check(trace.Count==2&&trace[0].StartsWith("Симуляция"),"safe simulation describes command without execution");
   } finally {
    if(Directory.Exists(folder)){File.Delete(batch);File.Delete(text);Directory.Delete(folder);}
   }
  }
  static CommandResult TestCommand(Step step) {
   var task=CommandActions.RunAsync(step,CancellationToken.None);WaitForTest(task);return task.Result;
  }
 }
}
