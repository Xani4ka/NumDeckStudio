using System;
using System.Linq;
using System.Windows.Automation;
using System.Windows;
using System.Windows.Controls;

namespace NumDeck {
 internal sealed partial class Studio {
  internal void SetupWorkspacePreview(string display) {
   SetupPreview(display);
   if(display.EndsWith("-outlier")){SetupWorkspacePreview(display.Replace("-outlier","-branches"));SetStepPosition(Current.Steps[3],new Point(1056,704));DrawCanvas();SetZoom(.45);}
   else if(display.EndsWith("-assigned")){Select("7",true);var item=new SavedScenario("123");item.Content.Steps.Add(new Step("delay","500"));state.Scenarios.Add(item);AttachScenario(item);expandedGroups.Clear();expandedGroups.Add(Loc.T("Мои сценарии"));DrawCatalog();}
   else if(display.EndsWith("-wire")){SetupWorkspacePreview(display.Replace("-wire","-branches"));ShowGuide(new Point(),0,3,true);}
   else if(display.EndsWith("-delay")){CreateScenario(Loc.T("Задержка"));AddStep(Catalog.Find("delay"));SetDelayUnit(canvasSelection,true);} else if(display.EndsWith("-branches")){
    CreateScenario(Loc.T("Если запущена программа"));AddStep(Catalog.Find(BlockLogic.If));AddStep(Catalog.Find("delay"));SelectNode(Current.Steps[2]);AddStep(Catalog.Find("builtin"));SelectNode(Current.Steps[0]);SetZoom(display.Contains("compact")?.50:.65);
   } else if(display=="--render-canvas") {
    var scenario=CreateScenario(Loc.T("Открыть рабочую заметку"));var slot=scenario.Content;slot.Steps.Add(new Step("builtin","Блокнот"));slot.Steps.Add(new Step("delay","800"));slot.Steps.Add(new Step("type",Loc.T("План на сегодня")));
    DrawCanvas();SetZoom(.8);expandedGroups.Add(Loc.T("Сценарии"));
    canvasSelection=slot.Steps[1];HighlightNodes();DrawInspector();
   } else if(display=="--render-library") {
    foreach(var title in new[]{Loc.T("Рабочая заметка"),Loc.T("Звуки на паузу"),Loc.T("Открыть инструменты"),Loc.T("Подготовить рабочий стол"),Loc.T("Сменить профиль на Игры")})state.Scenarios.Add(new SavedScenario(title));
    state.Scenarios[0].Content.Steps.Add(new Step("builtin","Блокнот"));
   } else if(display=="--render-profiles"||display=="--render-compact-profiles")SetMode(WorkspaceMode.Profiles);
   else if(display=="--render-docked") {SetDock("actions",Dock.Bottom);Pref("actions").Height=184;SetDock("inspector",Dock.Right);Pref("inspector").Width=350;SizeDocks();}
   if(display.EndsWith("-journal")){SetJournalEnabled(true);Simulate();}
   if(display=="--render-dock-targets")Get<Grid>("DockOverlay").Visibility=Visibility.Visible;
   DrawCatalog();
  }
  internal void PreviewArrange(){AutoArrange();}
  internal FrameworkElement ArtWindowPreview(bool editor){var dialog=editor?BuildArtEditor(null,"launch",null,new ArtFrame(1),true,v=>{}):BuildArtDialog(null,null,"launch",(a,b,c)=>{},null,null,1,v=>{},()=>null);return (FrameworkElement)dialog.Content;}
  internal FrameworkElement ScenarioLibraryPreview() {return (FrameworkElement)BuildScenarioLibrary(false).Content;}
  internal FrameworkElement ProfileDialogPreview() {return (FrameworkElement)BuildProfileDialog(false).Content;}
  internal void PutChoicePreview(bool settingsMenu=false) {
   var anchor=Get<Button>(settingsMenu?"AppSettings":"Profiles");var origin=anchor.TranslatePoint(new Point(0,anchor.ActualHeight+3),shell);
   var overlay=new Canvas {IsHitTestVisible=false};Grid.SetRowSpan(overlay,2);System.Windows.Controls.Panel.SetZIndex(overlay,10);shell.Children.Add(overlay);
   var choices=settingsMenu?ChoiceSurface(SettingsChoices(true),220,compactLabels:true):ChoiceSurface(ProfileChoices(),218);if(settingsMenu)origin.Y-=136+anchor.ActualHeight;Canvas.SetLeft(choices,origin.X);Canvas.SetTop(choices,origin.Y);overlay.Children.Add(choices);
  }
  internal void VerifyWorkspaceTools() {
   SetupPreview("--render-example");var root=(FrameworkElement)window.Content;root.Width=920;root.Height=824;
   Action layout=()=>{root.Measure(new Size(920,824));root.Arrange(new Rect(0,0,920,824));root.UpdateLayout();};
   var overlay=Get<Grid>("DockOverlay");var labels=overlay.Children.OfType<Border>().Where(b=>b.AllowDrop).Select(b=>((TextBlock)b.Child).Text);
   Check(overlay.Visibility==Visibility.Collapsed&&labels.SequenceEqual(DockNames),"four localized docking targets, hidden until dragging");
   foreach(Dock side in new[]{Dock.Left,Dock.Right,Dock.Top,Dock.Bottom}) {
    SetDock("actions",side);layout();var band=dockBands["actions"];
    Check(DockPanel.GetDock(band.Root)==side&&Get<Border>("ActionsPane").Parent!=null,"dock reparent "+side);
    Check(center.ActualWidth>=300&&center.ActualHeight>=190,"minimum workspace preserved");
   }
   SetJournalEnabled(true);
   foreach(Dock side in new[]{Dock.Left,Dock.Top,Dock.Right,Dock.Bottom}){SetDock("journal",side);layout();Check(DockPanel.GetDock(dockBands["journal"].Root)==side,"journal reparent "+side);}
   SetDock("actions",Dock.Right);Pref("journal").Height=182;SizeDocks();layout();Changed();FlushForTest();Check(Math.Abs(dockBands["journal"].Root.ActualHeight-182)<1&&Store.Load(settings).JournalDock.Height==182,"journal resize persists");SetJournalEnabled(false);SetDock("actions",Dock.Bottom);
   SetDock("inspector",Dock.Right);Pref("inspector").Width=325;SizeDocks();layout();Check(Math.Abs(dockBands["inspector"].Root.ActualWidth-325)<1,"dock resize");
   Check(Get<Grid>("HorizontalCatalog").Visibility==Visibility.Visible&&Get<System.Windows.Controls.Primitives.UniformGrid>("PaletteActions").Children.Count==Catalog.Actions.Count(a=>a.Group==Loc.T("Запуск")),"horizontal palette");
   Check(Grid.GetRow(Get<StackPanel>("InspectorTools"))==1,"narrow inspector toolbar");
   var q=Get<TextBox>("ActionSearch");q.Text=Catalog.Find("hotkey").Name;Check(Get<System.Windows.Controls.Primitives.UniformGrid>("PaletteActions").Children.Count==1,"horizontal palette searches other groups");q.Clear();
   SetMode(WorkspaceMode.Profiles);layout();Check(profileCards.Children.Count==state.Profiles.Count&&dockBands.Count==0,"profile workspace");
   Check(profileCards.Columns==1&&profileCards.ActualHeight<=state.Profiles.Count*58+1,"compact profile list by default");var activeBefore=Profile;SetProfileView(true);layout();FlushForTest();Check(Profile==activeBefore&&Store.Load(settings).ProfileCardView&&profileCards.Columns==2,"card preference persists without switching profiles");
   Check(profileCards.ActualHeight<=Math.Ceiling(state.Profiles.Count/2.0)*119+1,"profile grid packed at top");SetProfileView(false);layout();
   var choices=ChoiceSurface(ProfileChoices(),218);choices.Measure(new Size(218,400));Check(choices.DesiredSize.Width==218&&choices.DesiredSize.Height>90,"themed selector geometry");
   var prior=TileSlot;var scenario=CreateScenario(Loc.T("Независимый сценарий"));AddStep(Catalog.Find("app"));AddStep(Catalog.Find("delay"),new Point(169,231));AddStep(Catalog.Find("press"));layout();
   var slot=Current;var firstCard=cards[slot.Steps[0]];var header=((Grid)((Grid)firstCard.Child).Children[0]).Children[0];header.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent});Check(canvasSelection==slot.Steps[0],"header selects before Thumb handles click");ShowGuide(new Point(),0,2,true);Check(gestureLayer!=null&&!gestureLayer.IsHitTestVisible&&slot.Steps[1].Id=="delay","link preview does not edit");ClearGesture();Check(slot.Steps.Count==3&&cards.Count==3&&lines.Children.Count==4,"canvas nodes and edges");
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
   var old=TileSlot;old.Icon="game";old.Steps.Add(new Step("profile",Loc.T("Игры")));CopyTile(selected,false);PasteTile("1");var pasted=TileSlot;
   Check(pasted!=old&&pasted.Icon=="game"&&pasted.Steps[1].Value==scenario.Id,"copy preserves art and reference without mutable alias");
   CutAndSwap(pasted);
   scenario.Content.Steps.Add(new Step("profile",Loc.T("Игры")));
   RenameProfileTargets(Loc.T("Игры"),Loc.T("Вечер"));
   Check(Profile.Slots["8"].Steps.Last().Value==Loc.T("Вечер")&&carriedSlot.Steps.Last().Value==Loc.T("Вечер")&&scenario.Content.Steps.Last().Value==Loc.T("Вечер"),"rename updates live tiles, independent scenarios and clipboard");
   for(int i=0;i<1000;i++)state.Scenarios.Add(new SavedScenario(Loc.T("Проверка библиотеки ")+i));
   var final=state.Scenarios.Last();final.Content.Steps.Add(new Step("hotkey","Ctrl + Shift + K ; Ctrl + U"));Changed();FlushForTest();
   var saved=Store.Load(settings);Check(saved.Scenarios.Count==1001&&saved.Scenarios.Last().Id==final.Id&&saved.Scenarios.Last().Content.Steps.Count==1,"1000+ persisted independent scenarios");
   var library=ScenarioLibraryPreview();
   var results=FindByAutomationId<StackPanel>(library,"ScenarioResults");var search=FindByAutomationId<TextBox>(library,"ScenarioSearch");var next=FindByAutomationId<Button>(library,"ScenarioNextPage");
   Check(results!=null&&results.Children.Count==12&&next.IsEnabled&&AutomationProperties.GetName(results.Children[0]).EndsWith("999"),"library displays a bounded first page");
   next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(AutomationProperties.GetName(results.Children[0]).EndsWith("987"),"library opens next page");
   search.Text="  "+(Loc.T("Проверка библиотеки ")+"999").ToUpperInvariant()+"  ";
   Check(results.Children.Count==1&&!next.IsEnabled&&AutomationProperties.GetName(results.Children[0]).EndsWith("999"),"library filters without case/space sensitivity and resets pagination");
   search.Text=Loc.T("нет совпадений");Check(results.Children.Count==1&&results.Children[0] is TextBlock,"library shows an empty-search state");
   var artPath=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settings),"test-art.png");
   var marker=System.Windows.Media.Imaging.BitmapSource.Create(12,120,96,96,System.Windows.Media.PixelFormats.Bgra32,null,Enumerable.Repeat((byte)255,12*120*4).ToArray(),12*4);
   var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(marker));
   using(var stream=System.IO.File.Create(artPath))encoder.Save(stream);
   var draft=PrepareArt(artPath);var id=draft.Id;Check(!System.IO.File.Exists(System.IO.Path.Combine(ArtDirectory,id+".png")),"preview does not persist uncommitted artwork");CommitArt(draft);Check(SafeArtId(id)&&GetArt(id).PixelWidth==12&&GetArt(id).PixelHeight==120,"local image imports and decodes");
   var data=new DataObject(DataFormats.Bitmap,marker);var pastedArt=ReadArtData(data);Check(pastedArt.Preview.PixelHeight==120,"decode clipboard bitmap without touching system clipboard");
   ArtDraft applied=null;double chosenScale=1;
   Window child=null;var editor=BuildArtDialog(null,null,"layers",(ic,img,d)=>applied=d,null,null,1,v=>chosenScale=v,()=>ReadArtData(data),w=>child=w);
   var ui=(FrameworkElement)editor.Content;
   var collection=FindByAutomationId<System.Windows.Controls.Primitives.UniformGrid>(ui,"ArtCollection");Check(collection.Rows==9&&collection.Columns==8&&collection.Children.Count==72&&FindByAutomationId<CheckBox>(ui,"SquareCrop")==null,"picker has nine complete icon rows; framing controls live in child editor");
   var gallery=(ScrollViewer)collection.Parent;gallery.Measure(new Size(400,192));gallery.Arrange(new Rect(0,0,400,192));gallery.UpdateLayout();Check(gallery.ScrollableHeight>0,"icon gallery overflows without growing the dialog");Check(Math.Abs(gallery.ScrollableHeight+gallery.ViewportHeight-collection.ActualHeight)<1,"gallery scroll range covers every row");
   FindByAutomationId<Button>(ui,"PasteArt").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Action<string,DependencyObject> click=(id2,node)=>FindByAutomationId<Button>(node,id2).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   click("EditArtFrame",ui);var inner=(FrameworkElement)child.Content;click("ArtSizePlus",inner);child.Close();click("EditArtFrame",ui);inner=(FrameworkElement)child.Content;
   var crop=FindByAutomationId<CheckBox>(inner,"SquareCrop");Check(crop.IsEnabled&&applied==null,"paste only previews image");crop.IsChecked=true;
   for(int z=0;z<4;z++)click("CropZoomPlus",inner);for(int z=0;z<5;z++)click("ArtSizePlus",inner);click("AcceptFrame",inner);Check(applied==null,"editor only updates preview");
   FindByAutomationId<Button>(ui,"ApplyArt").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(applied!=null&&applied.Preview.PixelWidth==6&&applied.Preview.PixelHeight==6&&chosenScale==1.5,"editor applies square crop and tile size together");
   var rect=SquareCrop(pastedArt.Preview,2,1,1);Check(rect==new Int32Rect(6,114,6,6),"pan and zoom square to bottom right");
   var cropped=EncodeArt(new System.Windows.Media.Imaging.CroppedBitmap(marker,rect));Check(cropped.Preview.PixelWidth==6&&cropped.Preview.PixelHeight==6&&cropped.Id!=id,"square crop encoded independently");
   Profile.Slots["8"].IconScale=1.6;var resized=TileContent(Catalog.Keys(state.Layout).First(k=>k.Id=="8"),Profile.Slots["8"],80,68);Check(((FrameworkElement)resized.Children[1]).Width>30&&Profile.Slots["8"].Copy().IconScale==1.6,"enlarged icon rendered and copied");
   Profile.Image=id;Profile.Icon="game";Profile.Slots["8"].Image=id;Changed();FlushForTest();
   saved=Store.Load(settings);var profile=saved.Profiles[state.Active];
   Check(profile.Slots["8"].IconScale==1.6&&profile.Image==id&&profile.Icon=="game"&&profile.Slots["8"].Image==id&&profile.Slots["8"].Icon=="game","images and icons survive reload on profiles and tiles");
   artCache.Clear();Check(GetArt(profile.Image)!=null&&GetArt(profile.Slots["8"].Image)!=null,"saved art reopens from disk");
   Check(ScenarioUsers(scenario)>0,"referenced scenario is protected");RemoveUnusedScenario(scenario);
   Check(FindScenario(scenario.Id)!=null&&carriedSlot!=null,"deletion rejects referenced scenario");
   var unused=new SavedScenario(Loc.T("Вырезанная цепочка"));state.Scenarios.Add(unused);carriedSlot=new Slot();carriedSlot.Steps.Add(new Step(ScenarioRef,unused.Id));RemoveUnusedScenario(unused);
   Check(FindScenario(unused.Id)==null&&carriedSlot==null,"deletion invalidates only a copied assignment referring to the deleted scenario");
   var second=new SavedScenario("second");state.Scenarios.Add(second);carriedSlot=new Slot{AlternateScenario=second.Id};RemoveUnusedScenario(second);Check(carriedSlot==null,"deletion invalidates a copied toggle key");
   System.IO.File.Delete(artPath);System.IO.File.Delete(System.IO.Path.Combine(ArtDirectory,id+".png"));System.IO.Directory.Delete(ArtDirectory);
  }
  static T FindByAutomationId<T>(DependencyObject node,string id) where T:DependencyObject {
   var match=node as T;if(match!=null&&AutomationProperties.GetAutomationId(match)==id)return match;
   foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) {
    var found=FindByAutomationId<T>(child,id);if(found!=null)return found;
   }
   return null;
  }
  internal void VerifyProfilePriority(){
   Check(ProfileInsertIndex(0,2,false)==1&&ProfileInsertIndex(0,2,true)==2&&ProfileInsertIndex(2,0,false)==0&&ProfileInsertIndex(2,0,true)==1,"profile insertion on either side in both directions");
   var original=Profile;var dialog=BuildProfileDialog(true);var name="QA - custom";
   var field=FindByAutomationId<TextBox>(dialog,"ProfileName");var save=FindByAutomationId<Button>(dialog,"ProfileSave");
   field.Text=name;save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));WaitForTest(CommitProfileChange());
   var fresh=Profile;var saved=Store.Load(settings);Check(fresh.Name==name&&saved.Profiles[saved.Active].Name==name,"new profile saved and active after creation");dialog.Close();
   MoveProfile(fresh,0);SwitchProfile(state.Profiles.IndexOf(original));ToggleStartupProfile(fresh);FlushForTest();saved=Store.Load(settings);
   Check(saved.Profiles[0].Name==name&&ProfileChoices()[0].Label==name&&saved.Profiles[saved.Active].Name==original.Name,"order used in dropdown without switching active profile");
   saved.SelectStartupProfile();Check(saved.Profiles[saved.Active].Name==name,"pinned profile opens on launch");
   MoveProfile(fresh,1);Check(Profile==original,"moving other profile across active index preserves identity");
   ToggleStartupProfile(fresh);FlushForTest();saved=Store.Load(settings);saved.SelectStartupProfile();Check(saved.Profiles[saved.Active].Name==original.Name,"unpin restores last-used behavior");
   Check(Store.Load(settings+".previous").Profiles.Any(p=>p.Name==name),"recoverable previous settings contain the custom profile");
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



