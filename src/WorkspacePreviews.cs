using System;
using System.Linq;
using System.Windows.Automation;
using System.Windows;
using System.Windows.Controls;

namespace NumDeck {
 internal sealed partial class Studio {
  internal void SetupWorkspacePreview(string display) {
   SetupPreview(display);
   if(display=="--render-canvas") {
    var scenario=CreateScenario("Открыть рабочую заметку");var slot=scenario.Content;slot.Steps.Add(new Step("builtin","Блокнот"));slot.Steps.Add(new Step("delay","800"));slot.Steps.Add(new Step("type","План на сегодня"));
    DrawCanvas();SetZoom(.8);expandedGroups.Add("Сценарии");
    canvasSelection=slot.Steps[1];HighlightNodes();DrawInspector();
   } else if(display=="--render-library") {
    foreach(var title in new[]{"Рабочая заметка","Звуки на паузу","Открыть инструменты","Подготовить рабочий стол","Сменить профиль на Игры"})state.Scenarios.Add(new SavedScenario(title));
    state.Scenarios[0].Content.Steps.Add(new Step("builtin","Блокнот"));
   } else if(display=="--render-profiles")SetMode(WorkspaceMode.Profiles);
   else if(display=="--render-docked") {SetDock("actions",Dock.Bottom);Pref("actions").Height=184;SetDock("inspector",Dock.Right);Pref("inspector").Width=350;SizeDocks();}
   if(display=="--render-dock-targets")Get<Grid>("DockOverlay").Visibility=Visibility.Visible;
   DrawCatalog();
  }
  internal FrameworkElement ScenarioLibraryPreview() {return (FrameworkElement)BuildScenarioLibrary(false).Content;}
  internal FrameworkElement ProfileDialogPreview() {return (FrameworkElement)BuildProfileDialog(false).Content;}
  internal void PutChoicePreview() {
   var anchor=Get<Button>("Profiles");var origin=anchor.TranslatePoint(new Point(0,anchor.ActualHeight+3),shell);
   var overlay=new Canvas {IsHitTestVisible=false};Grid.SetRowSpan(overlay,2);System.Windows.Controls.Panel.SetZIndex(overlay,10);shell.Children.Add(overlay);
   var choices=ChoiceSurface(ProfileChoices(),218);Canvas.SetLeft(choices,origin.X);Canvas.SetTop(choices,origin.Y);overlay.Children.Add(choices);
  }
  internal void VerifyWorkspaceTools() {
   SetupPreview("--render-example");var root=(FrameworkElement)window.Content;root.Width=920;root.Height=824;
   Action layout=()=>{root.Measure(new Size(920,824));root.Arrange(new Rect(0,0,920,824));root.UpdateLayout();};
   foreach(Dock side in new[]{Dock.Left,Dock.Right,Dock.Top,Dock.Bottom}) {
    SetDock("actions",side);layout();var band=dockBands["actions"];
    Check(DockPanel.GetDock(band.Root)==side&&Get<Border>("ActionsPane").Parent!=null,"dock reparent "+side);
    Check(center.ActualWidth>=300&&center.ActualHeight>=190,"minimum workspace preserved");
   }
   SetDock("inspector",Dock.Right);Pref("inspector").Width=325;SizeDocks();layout();Check(Math.Abs(dockBands["inspector"].Root.ActualWidth-325)<1,"dock resize");
   Check(Get<Grid>("HorizontalCatalog").Visibility==Visibility.Visible&&Get<System.Windows.Controls.Primitives.UniformGrid>("PaletteActions").Children.Count==Catalog.Actions.Count(a=>a.Group=="Запуск"),"horizontal palette");
   Check(Grid.GetRow(Get<StackPanel>("InspectorTools"))==1,"narrow inspector toolbar");
   var q=Get<TextBox>("ActionSearch");q.Text="Discord";Check(Get<System.Windows.Controls.Primitives.UniformGrid>("PaletteActions").Children.Count==1,"horizontal palette searches other groups");q.Clear();
   SetMode(WorkspaceMode.Profiles);layout();Check(profileCards.Children.Count==state.Profiles.Count&&dockBands.Count==0,"profile workspace");
   Check(profileCards.ActualHeight<=Math.Ceiling(state.Profiles.Count/2.0)*119+1,"profile grid packed at top");
   var choices=ChoiceSurface(ProfileChoices(),218);choices.Measure(new Size(218,400));Check(choices.DesiredSize.Width==218&&choices.DesiredSize.Height>90,"themed selector geometry");
   var prior=TileSlot;var scenario=CreateScenario("Независимый сценарий");AddStep(Catalog.Find("app"));AddStep(Catalog.Find("delay"),new Point(169,231));AddStep(Catalog.Find("press"));layout();
   var slot=Current;Check(slot.Steps.Count==3&&cards.Count==3&&lines.Children.Count==4,"canvas nodes and edges");
   Check(graphScroll.ExtentWidth>graphScroll.ViewportWidth&&graphScroll.ExtentHeight>graphScroll.ViewportHeight,"canvas has working scroll range even with few nodes");
   graphScroll.ScrollToHorizontalOffset(49);graphScroll.ScrollToVerticalOffset(64);layout();
   Check(graphScroll.HorizontalOffset>0&&graphScroll.VerticalOffset>0,"scrolling moves viewport in both axes");
   var delay=slot.Steps[1];Check(delay.CanvasX==176&&delay.CanvasY==224,"canvas grid snapping");
   Relink(slot,0,2);Check(slot.Steps[1].Id=="press"&&slot.Steps[2]==delay,"canvas execution order");
   var extra=new Step("next","");PlaceNewStep(slot,extra,StepPosition(delay,2));var placed=StepPosition(extra,3);
   Check(slot.Steps.Select((step,i)=>StepPosition(step,i)).All(p=>!new Rect(placed.X,placed.Y,NodeWidth,NodeHeight).IntersectsWith(new Rect(p.X,p.Y,NodeWidth,NodeHeight))),"canvas insert avoids overlapping nodes");
   FlushForTest();var saved=Store.Load(settings);
   Check(saved.ActionsDock.Side=="Bottom"&&saved.InspectorDock.Side=="Right"&&saved.InspectorDock.Width==325,"dock preference persistence");
   var loaded=saved.Scenarios.Single(x=>x.Id==scenario.Id).Content;Check(loaded.Steps[1].Id=="press"&&loaded.Steps[2].CanvasX==176,"canvas persistence");
   var stock=Catalog.Recipes.First();var fromTemplate=CreateFromRecipe(stock,false);
   Check(fromTemplate.Content.Steps.Count==stock.Steps.Count&&fromTemplate.Content.Steps[0]!=stock.Steps[0]&&slot.Steps.Count==3,"template creates its own scenario without changing the open scenario");
   state.Scenarios.Remove(fromTemplate);OpenScenario(scenario);
   SetMode(WorkspaceMode.Keys);layout();Check(TileSlot==prior&&prior.Steps.Count==1,"canvas does not affect tile");
   AttachScenario(scenario);Check(TileSlot.Steps[1].Id==ScenarioRef&&ExpandSteps(TileSlot).Count()==4,"scenario expands from tile reference");
   scenario.Content.Steps.Add(new Step("mute",""));Check(ExpandSteps(TileSlot).Count()==5,"references track changes");
   Check(Get<Grid>("BoardPane").Visibility==Visibility.Visible,"return to keyboard");
   VerifyLibraryAndBindings(scenario);
  }
  void VerifyLibraryAndBindings(SavedScenario scenario) {
   var old=TileSlot;old.Icon="game";old.Steps.Add(new Step("profile","Игры"));CopyTile(selected,false);PasteTile("1");var pasted=TileSlot;
   Check(pasted!=old&&pasted.Icon=="game"&&pasted.Steps[1].Value==scenario.Id,"copy preserves art and reference without mutable alias");
   CutAndSwap(pasted);
   scenario.Content.Steps.Add(new Step("profile","Игры"));
   RenameProfileTargets("Игры","Вечер");
   Check(Profile.Slots["8"].Steps.Last().Value=="Вечер"&&carriedSlot.Steps.Last().Value=="Вечер"&&scenario.Content.Steps.Last().Value=="Вечер","rename updates live tiles, independent scenarios and clipboard");
   for(int i=0;i<1000;i++)state.Scenarios.Add(new SavedScenario("Проверка библиотеки "+i));
   var final=state.Scenarios.Last();final.Content.Steps.Add(new Step("hotkey","Ctrl + Shift + K ; Ctrl + U"));Changed();FlushForTest();
   var saved=Store.Load(settings);Check(saved.Scenarios.Count==1001&&saved.Scenarios.Last().Id==final.Id&&saved.Scenarios.Last().Content.Steps.Count==1,"1000+ persisted independent scenarios");
   var library=ScenarioLibraryPreview();
   var results=FindByAutomationId<StackPanel>(library,"ScenarioResults");var search=FindByAutomationId<TextBox>(library,"ScenarioSearch");var next=FindByAutomationId<Button>(library,"ScenarioNextPage");
   Check(results!=null&&results.Children.Count==12&&next.IsEnabled&&AutomationProperties.GetName(results.Children[0]).EndsWith("999"),"library displays a bounded first page");
   next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(AutomationProperties.GetName(results.Children[0]).EndsWith("987"),"library opens next page");
   search.Text="  библиотЕКИ 999 ";
   Check(results.Children.Count==1&&!next.IsEnabled&&AutomationProperties.GetName(results.Children[0]).EndsWith("999"),"library filters without case/space sensitivity and resets pagination");
   search.Text="нет совпадений";Check(results.Children.Count==1&&results.Children[0] is TextBlock,"library shows an empty-search state");
   var artPath=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settings),"test-art.png");
   var marker=System.Windows.Media.Imaging.BitmapSource.Create(2,2,96,96,System.Windows.Media.PixelFormats.Bgra32,null,Enumerable.Repeat((byte)255,16).ToArray(),8);
   var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(marker));
   using(var stream=System.IO.File.Create(artPath))encoder.Save(stream);
   var id=ImportArt(artPath);Check(SafeArtId(id)&&GetArt(id)!=null,"local image imports and decodes");
   Profile.Image=id;Profile.Icon="game";Profile.Slots["8"].Image=id;Changed();FlushForTest();
   saved=Store.Load(settings);var profile=saved.Profiles[state.Active];
   Check(profile.Image==id&&profile.Icon=="game"&&profile.Slots["8"].Image==id&&profile.Slots["8"].Icon=="game","images and icons survive reload on profiles and tiles");
   artCache.Clear();Check(GetArt(profile.Image)!=null&&GetArt(profile.Slots["8"].Image)!=null,"saved art reopens from disk");
   Check(ScenarioUsers(scenario)>0,"referenced scenario is protected");RemoveUnusedScenario(scenario);
   Check(FindScenario(scenario.Id)!=null&&carriedSlot!=null,"deletion rejects referenced scenario");
   var unused=new SavedScenario("Вырезанная цепочка");state.Scenarios.Add(unused);carriedSlot=new Slot();carriedSlot.Steps.Add(new Step(ScenarioRef,unused.Id));RemoveUnusedScenario(unused);
   Check(FindScenario(unused.Id)==null&&carriedSlot==null,"deletion invalidates only a copied assignment referring to the deleted scenario");
   System.IO.File.Delete(artPath);System.IO.File.Delete(System.IO.Path.Combine(ArtDirectory,id+".png"));System.IO.Directory.Delete(ArtDirectory);
  }
  static T FindByAutomationId<T>(DependencyObject node,string id) where T:DependencyObject {
   var match=node as T;if(match!=null&&AutomationProperties.GetAutomationId(match)==id)return match;
   foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) {
    var found=FindByAutomationId<T>(child,id);if(found!=null)return found;
   }
   return null;
  }
  void CutAndSwap(Slot pasted) {
   CopyTile("1",true);Check(!HasTile("1"),"cut clears original");PasteTile("2");
   Check(HasTile("2")&&TileSlot.Steps.Count==pasted.Steps.Count,"paste restores cut assignment");
   var before=Profile.Slots["2"];var other=Profile.Slots["8"];
   Check(MoveTile("2","8",false)&&Profile.Slots["8"]==before&&Profile.Slots["2"]==other,"swap occupied keys without losing assignment");
   DeleteTile("2");Check(!HasTile("2")&&HasTile("8"),"delete only one tile");
  }
 }
}



