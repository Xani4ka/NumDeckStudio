using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;

namespace NumDeck {
 internal sealed partial class Studio {
  internal void VerifyAuditFixes(){
   var originalProfiles=state.Profiles;var originalScenarios=state.Scenarios;int active=state.Active;state.Profiles=StudioState.Fresh().Profiles;state.Active=0;state.Scenarios=new List<SavedScenario>();undoEdits.Clear();redoEdits.Clear();
   try{
    string baseDir=Path.Combine(Path.GetDirectoryName(settings),"save-failure");Directory.CreateDirectory(baseDir);
    string config=Path.Combine(baseDir,"profile.json");var resident=new Studio(config);string blockedTmp=config+".tmp";Directory.CreateDirectory(blockedTmp);
    try{resident.Changed();string notice=null;WaitForTest(resident.HideResidentAsync(s=>notice=s));Check(notice!=null&&resident.dirty,"failed hidden write notifies and retains dirty state");
     resident.exitResident=resident.closing=true;resident.window.IsEnabled=false;bool asked=false;WaitForTest(resident.CloseAfterSave(e=>{asked=true;return false;}));
     Check(asked&&!resident.exitResident&&!resident.closing&&resident.window.IsEnabled&&!resident.closeApproved,"cancel exit after a write error restores resident mode");
    }finally{Directory.Delete(blockedTmp);resident.FlushForTest();resident.window.Close();File.Delete(config);Directory.Delete(baseDir);}
    var blank=new SavedScenario("unused");blank.Content.Title=null;state.Scenarios.Add(blank);
    var slot=new Slot();slot.Steps.Add(new Step(ScenarioRef,blank.Id));Profile.Slots["7"]=slot;
    string path=Path.Combine(Path.GetDirectoryName(settings),"legacy-scenario.json");
    try{Store.Save(path,state);var loaded=Store.Load(path);state.Profiles=loaded.Profiles;state.Scenarios=loaded.Scenarios;DrawAll();Check(SlotLabel(Profile.Slots["7"])==Loc.T("Без названия"),"null scenario title survives load and paints a tile");}finally{File.Delete(path);}
    Profile.Icon="no-such-icon";Check(ChoiceSurface(ProfileChoices(),218)!=null,"old profile icons fall back");
    var moved=state.Profiles[1];RecordEdit("tile title");Profile.Slots["7"].Title="edited";
    WaitForTest(Execute(new Step("profile",moved.Name),CancellationToken.None,IntPtr.Zero));
    Check(ApplyHistory(false)&&Profile.HistoryId==moved.HistoryId&&state.Profiles[0].Slots["7"].Title!="edited","undo keeps macro-selected profile");
    Check(ApplyHistory(true)&&Profile.HistoryId==moved.HistoryId&&state.Profiles[0].Slots["7"].Title=="edited","redo keeps macro-selected profile");
    var renamed=new[]{new Profile("custom","layers",Catalog.Blue)};
    Check(Loc.ResolveDefaultProfile("Работа",renamed,"custom")=="custom"&&Loc.ResolveDefaultProfile("Работа",renamed,null)==null,"new step defaults to existing target; recipe needs a choice");
    ushort[] keys;Check(MacroKeys.RecordedName(45,82,false)=="NumInsert"&&MacroKeys.RecordedName(45,82,true)=="Insert"&&MacroKeys.TryParse("NumInsert",true,out keys)&&MacroKeys.Chord(keys)[0].Data.K.Scan==82&&MacroKeys.Chord(keys)[0].Data.K.Flags==8,"physical keypad Insert survives recording");
    var map=StandardPad();Check(UnsupportedBindings(map)==null,"standard reader map");LearnBinding(map,"S45:0","5");Check(map["S45:0"]=="5"&&map["S45:2"]=="5"&&!map.ContainsKey("S4C:0")&&UnsupportedBindings(map)==null,"learned Num Lock aliases agree");
    LearnBinding(map,"S70:0","5");Check(UnsupportedBindings(map).Contains("S70:0"),"unknown learned code is reported before USB transfer");
    var chain=Enumerable.Range(0,8).Select(i=>new Step("delay","0")).ToList();string code=new string('x',180)+"END";
    chain.Add(new Step("powershell",code){WorkingFolder="dir-qa"});chain.Add(new Step("consoleexe","qa.exe"){Arguments="arg-qa"});var text=CommandDetails(chain);
    Check(new[]{"9. ","10. ",code,"dir-qa","qa.exe","arg-qa"}.All(text.Contains),"confirmation contains every command and untruncated parameters");
    WaitForTest(WaitForClipboardChange(1,()=>2,CancellationToken.None,0));bool stopped=false;
    try{WaitForTest(WaitForClipboardChange(1,()=>1,CancellationToken.None,0));}catch(InvalidOperationException){stopped=true;}Check(stopped,"old clipboard is not consumed");
    Check(new[]{"cliptrim","clipupper","cliplower","clipreplace"}.All(UtilityActions.ReadsClipboard)&&!new[]{"clipdate","clipguid","clipclear","clip"}.Any(UtilityActions.ReadsClipboard)&&CopiesSelection("copy")&&CopiesSelection("cuttext")&&!CopiesSelection("paste"),"every text change waits for copied or cut text");
    int countBefore=state.Profiles.Count;var doomed=state.Profiles[0];Check(RemoveProfile(doomed)&&state.Profiles.Count==countBefore-1&&!state.Profiles.Contains(doomed),"delete profile removes target and keeps valid active index");
    Check(ApplyHistory(false)&&state.Profiles.Count==countBefore,"undo restores deleted profile");
    while(state.Profiles.Count>1)Check(RemoveProfile(state.Profiles[state.Profiles.Count-1]),"delete down to last profile");
    Check(!RemoveProfile(state.Profiles[0])&&state.Profiles.Count==1,"last remaining profile cannot be deleted");
   }finally{state.Profiles=originalProfiles;state.Scenarios=originalScenarios;state.Active=active;undoEdits.Clear();redoEdits.Clear();DrawAll();}
  }
 }
}
