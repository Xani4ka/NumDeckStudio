using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    VerifyMultiActionChain(folder);
    foreach(var ext in new[]{".LNK",".url"}){
     // Only exercise selection, validation and launch configuration; never follow the fixture.
     string link=Path.Combine(folder,"Test shortcut"+ext);File.WriteAllText(link,"");
     try{var chosen=new Step("app",link);var launch=ProgramStart(chosen);
      Check(Pickable(link,PickKind.Program)&&!Pickable(link,PickKind.Exe)&&!Pickable(link,PickKind.Picture)&&Catalog.Validate(chosen,knownProfiles)==null,"shortcut selection and validation: "+ext);
      Check(launch.UseShellExecute&&launch.FileName==link&&launch.Arguments.Length==0,"shell opens original shortcut: "+ext);
      chosen.Arguments="custom";Check(Catalog.Validate(chosen,knownProfiles)!=null,"do not silently drop shortcut overrides");
     }finally{File.Delete(link);}
    }
    var exePath=Path.Combine(Environment.SystemDirectory,"cmd.exe");var explicitApp=ProgramStart(new Step("app",exePath){Arguments="/d",WorkingFolder=folder});
    Check(Pickable(exePath,PickKind.Program)&&Pickable(exePath,PickKind.Exe)&&!explicitApp.UseShellExecute&&explicitApp.Arguments=="/d"&&explicitApp.WorkingDirectory==folder,"ordinary executable preserves launch options");
    UtilityActions.CreateText(text,newText.Arguments);
    Check(File.ReadAllText(text)==newText.Arguments&&Catalog.Validate(newText,knownProfiles)!=null,"UTF-8 file written; overwrite validation rejects existing files");
    bool collision=false;
    try {UtilityActions.CreateText(text,"replacement");}catch(IOException){collision=true;}
    Check(collision&&File.ReadAllText(text)==newText.Arguments,"execution cannot overwrite a file");

    var cmd=TestCommand(new Step("cmdcommand","echo Їжак\necho second") {WorkingFolder=folder});
    Check(cmd.ExitCode==0&&cmd.Output.Contains("Їжак")&&cmd.Output.Contains("second"),"CMD inline UTF-8 / multiline invocation: "+cmd.Output+cmd.Error);
    File.WriteAllText(batch,"@echo off\r\necho external batch\r\n",System.Text.Encoding.ASCII);
    // Preflight the entire catalog using test-only values, without sending system input.
    knownProfiles.Add(Profile.Name);
    foreach(var action in Catalog.Actions){
     var sample=action.Make();switch(sample.Id){
      case OpenOrShow:case "app":case "consoleexe":sample.Value=Path.Combine(Environment.SystemDirectory,"cmd.exe");break;
      case "file":sample.Value=text;break;case "folder":case "mkdir":sample.Value=folder;break;
      case "web":sample.Value="https://example.com/";break;case "scriptfile":sample.Value=batch;break;
      case "createtext":sample.Value=Path.Combine(folder,"new.txt");break;case "profile":sample.Value=Profile.Name;break;
      case "clipreplace":case "clip":case "type":sample.Value="test";break;
     }
     string error=Catalog.Validate(sample,knownProfiles);
     bool missing=(action.Id=="pythoncode"||action.Id=="jscode")&&CommandActions.Interpreter(action.Id,null)==null;
     Check((error==null)==(action.Real&&!missing),"catalog preflight: "+action.Id+" / "+error);
     var slot=new Slot();slot.Steps.Add(sample);Check(ExpandSteps(slot).Single()==sample&&!String.IsNullOrWhiteSpace(Describe(sample)),"simulation description: "+action.Id);
    }
    Check(Catalog.Validate(new Step("mkdir",text),knownProfiles)!=null,"mkdir rejects file collisions before execution");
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
    SetJournalEnabled(true);trace.Clear();Simulate();Check(trace.Count==2&&trace[0].StartsWith(Loc.T("Симуляция")),"safe simulation describes command without execution");
   } finally {
    if(Directory.Exists(folder)){File.Delete(batch);File.Delete(text);Directory.Delete(folder);}
   }
  }
  void VerifyMultiActionChain(string folder){
   var names=new HashSet<string>(state.Profiles.Select(p=>p.Name));var late=Path.Combine(folder,"chain-produced.txt");var deferred=new HashSet<int>();
   var checks=new List<Step>{new Step("createtext",late),new Step("file",late)};
   Check(ValidateRun(checks,names,CancellationToken.None,deferred)==null&&deferred.SetEquals(new[]{1})&&Catalog.Validate(checks[1],names)!=null,"file created by preceding step checked at execution");
   var choice=new Slot();choice.Steps.AddRange(new[]{new Step(BlockLogic.If,"NumDeck-missing-fixture"),new Step("file",late),new Step(BlockLogic.Else,""),new Step("delay","0"),new Step(BlockLogic.End,"")});bool chose=false;WaitForTest(Run(choice,IntPtr.Zero,"chain-test",false,()=>chose=true));Check(chose,"missing file on skipped branch must not stop run");
   foreach(bool scheduled in new[]{false,true}){
    var first=Path.Combine(folder,"chain-first.txt");var last=Path.Combine(folder,"chain-last.txt");
    var nested=new SavedScenario("chain-fixture");nested.Content.Steps.Add(new Step("delay","1"));nested.Content.Steps.Add(new Step("createtext",last){Arguments="last"});
    var tile=new Slot();tile.Steps.Add(new Step("createtext",first){Arguments="first"});tile.Steps.Add(new Step(ScenarioRef,nested.Id));state.Scenarios.Add(nested);
    try{bool completed=false;WaitForTest(Run(tile,IntPtr.Zero,"test",scheduled,()=>completed=true));Check(completed&&File.ReadAllText(first)=="first"&&File.ReadAllText(last)=="last","multi-action dispatch with nested scenario: "+scheduled);}
    finally{state.Scenarios.Remove(nested);File.Delete(first);File.Delete(last);}
   }
  }
  static CommandResult TestCommand(Step step) {
   var task=CommandActions.RunAsync(step,CancellationToken.None);WaitForTest(task);return task.Result;
  }
 }
}
