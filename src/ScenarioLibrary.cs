using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace NumDeck {
 internal sealed partial class Studio {
  const string ScenarioRef="scenario-ref";
  SavedScenario FindScenario(string id) {return String.IsNullOrEmpty(id)?null:state.Scenarios.Find(s=>s.Id==id);}
  Slot TileSlot {get {Slot s;return Profile.Slots.TryGetValue(selected,out s)?s:null;}}
  Slot ScenarioSlot {get {var s=FindScenario(state.ActiveScenario);return s==null?null:s.Content;}}
  SavedScenario CreateScenario(string name) {RecordEdit(Loc.T("Создать сценарий"));var scenario=new SavedScenario(name);state.Scenarios.Add(scenario);OpenScenario(scenario);return scenario;}
  void OpenScenario(SavedScenario scenario) {
   if(running)return;
   state.ActiveScenario=scenario.Id;canvasSelection=null;canvasSlot=null;Changed();
   if(mode!=WorkspaceMode.Canvas)SetMode(WorkspaceMode.Canvas);else{DrawCanvas();DrawInspector();}
   graphScroll.ScrollToHome();
  }
  SavedScenario CreateFromRecipe(Recipe recipe,bool assign) {
   var scenario=new SavedScenario(recipe.Name);
   foreach(var step in recipe.Steps){var copy=step.Copy();if(copy.Id=="profile"){
     copy.Value=Loc.ResolveDefaultProfile(step.Value,state.Profiles,null);
     if(copy.Value==null){var modal=TupleDialog(Loc.T("Сменить профиль"),400,235);
      modal.Item2.Children.Add(Wrap(Loc.T("Профиль «")+step.Value+Loc.T("» не найден.")));
      var targets=new ComboBox{ItemsSource=state.Profiles.Select(p=>p.Name).ToList(),SelectedIndex=state.Active};modal.Item2.Children.Add(targets);
      modal.Item2.Children.Add(Btn(Loc.T("Применить"),()=>modal.Item1.DialogResult=true));
      if(modal.Item1.ShowDialog()!=true)return null;copy.Value=(string)targets.SelectedItem;
     }
    }scenario.Content.Steps.Add(copy);
   }
   RecordEdit(assign?Loc.T("Создать и назначить сценарий"):Loc.T("Создать сценарий из шаблона"));
   state.Scenarios.Add(scenario);
   if(assign)AttachScenario(scenario,false);else OpenScenario(scenario);
   return scenario;
  }
  void NewScenario() {
   var modal=TupleDialog(Loc.T("Новый сценарий"),430,222);var dialog=modal.Item1;var body=modal.Item2;
   body.Children.Add(Wrap(Loc.T("Сценарий хранится сам по себе. Его можно добавить на несколько клавиш в разных профилях.")));
   var name=new TextBox {Height=30,MaxLength=80,Margin=new Thickness(0,8,0,0)};AutomationProperties.SetName(name,Loc.T("Название сценария"));body.Children.Add(name);
   var create=Btn(Loc.T("Создать"),()=>{string title=name.Text.Trim();if(title.Length==0){name.Focus();return;}dialog.Close();CreateScenario(title);},true);create.Height=30;create.IsDefault=true;create.HorizontalAlignment=HorizontalAlignment.Right;create.Margin=new Thickness(0,10,0,0);body.Children.Add(create);
   dialog.Loaded+=(s,e)=>name.Focus();dialog.ShowDialog();
  }
  void AttachScenario(SavedScenario scenario,bool record=true) {
   if(running||mode!=WorkspaceMode.Keys)return;
   var slot=TileSlot;if(slot!=null&&slot.Steps.Count>=24){status.Text=Loc.T("До 24 действий на клавишу.");return;}
   if(record)RecordEdit(Loc.T("Назначить сценарий"));
   if(slot==null)Profile.Slots[selected]=slot=new Slot();
   slot.Steps.Add(new Step(ScenarioRef,scenario.Id));inspectorSlot=slot;inspectorStep=slot.Steps.Count-1;Changed();PaintKeys();DrawInspector();status.Text=Loc.T("На клавишу добавлен сценарий: ")+scenario.Content.Title;
  }
  IEnumerable<Step> ExpandSteps(Slot slot) {
   if(slot==null)yield break;
   foreach(var step in slot.Steps) {
    if(step.Detached)continue;
    if(step.Id!=ScenarioRef){yield return step;continue;}
    var match=FindScenario(step.Value);
    if(match==null||match.Content.Steps.Count==0||match.Content.Steps.Any(x=>x.Id==ScenarioRef)){yield return step;continue;}
    foreach(var member in match.Content.Steps)if(!member.Detached)yield return member;
   }
  }
  string ScenarioLabel(Step step) {var item=FindScenario(step.Value);return item==null?Loc.T("Сценарий недоступен"):String.IsNullOrWhiteSpace(item.Content.Title)?Loc.T("Без названия"):item.Content.Title;}
  int ScenarioUsers(SavedScenario item) {return state.Profiles.Sum(p=>p.Slots.Values.Count(k=>k.AlternateScenario==item.Id||k.HoldScenario==item.Id||k.Steps.Any(a=>a.Id==ScenarioRef&&a.Value==item.Id)));}
  void ManageScenario(Button button) {
   var scenario=FindScenario(state.ActiveScenario);if(running||scenario==null)return;
   ShowChoices(button,new[]{
    new Choice(Loc.T("Когда наступит время"),"clock",scenario.ScheduleTime!=null,()=>EditSchedule(scenario)),
    new Choice(Loc.T("Сохранить"),"save",false,SaveScenarioNow),
    new Choice(Loc.T("Дублировать"),"clipboard",false,()=>{RecordEdit(Loc.T("Дублировать сценарий"));var copy=new SavedScenario(scenario.Content.Title+Loc.T(" (копия)"));copy.Content=scenario.Content.Copy();copy.Content.Title=scenario.Content.Title+Loc.T(" (копия)");state.Scenarios.Add(copy);OpenScenario(copy);}),
    new Choice(Loc.T("Удалить…"),"close",false,()=>{
     if(ScenarioUsers(scenario)>0){Notify(Loc.T("Сценарий используется"),Loc.T("Сначала убери его из назначений клавиш. Другие сценарии не изменятся."));return;}
     if(!Ask(Loc.T("Удалить сценарий?"),scenario.Content.Title,Loc.T("Удалить")))return;
     RemoveUnusedScenario(scenario);
    })},180);
  }
  void RemoveUnusedScenario(SavedScenario scenario) {
   if(ScenarioUsers(scenario)>0)return;
   RecordEdit(Loc.T("Удалить сценарий"));
   bool cleared=carriedSlot!=null&&(carriedSlot.HoldScenario==scenario.Id||carriedSlot.AlternateScenario==scenario.Id||carriedSlot.Steps.Any(a=>a.Id==ScenarioRef&&a.Value==scenario.Id));
   if(cleared)carriedSlot=null;
   state.Scenarios.Remove(scenario);if(state.ActiveScenario==scenario.Id)state.ActiveScenario=null;
   Changed();DrawCanvas();DrawInspector();
   status.Text=cleared?Loc.T("Сценарий удалён. Копия клавиши со ссылкой на него тоже очищена."):Loc.T("Сценарий удалён.");
  }
  void BrowseScenarios(bool attach) {BuildScenarioLibrary(attach).ShowDialog();}
  Window BuildScenarioLibrary(bool attach) {
   var modal=TupleDialog(attach?Loc.T("Добавить сценарий на клавишу"):Loc.T("Мои сценарии"),535,608);var dialog=modal.Item1;var body=modal.Item2;
   var bar=new DockPanel {Margin=new Thickness(0,0,0,9)};body.Children.Add(bar);
   var create=Btn(Loc.T("Новый…"),()=>{dialog.Close();NewScenario();},true);create.Height=30;create.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(create,Dock.Right);bar.Children.Add(create);
   var query=new TextBox {Height=30,Padding=new Thickness(26,3,8,3)};AutomationProperties.SetName(query,Loc.T("Поиск по сценариям"));AutomationProperties.SetAutomationId(query,"ScenarioSearch");
   var searchBox=new Grid();searchBox.Children.Add(query);var glass=Icon("search",Dim,15);glass.HorizontalAlignment=HorizontalAlignment.Left;glass.Margin=new Thickness(7,0,0,0);glass.IsHitTestVisible=false;searchBox.Children.Add(glass);
   var prompt=Text(Loc.T("Поиск по сценариям"),12,Dim);prompt.Margin=new Thickness(27,0,0,0);prompt.IsHitTestVisible=false;searchBox.Children.Add(prompt);bar.Children.Add(searchBox);
   var listing=new StackPanel();AutomationProperties.SetAutomationId(listing,"ScenarioResults");var scroll=new ScrollViewer {Height=374,Content=listing,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};body.Children.Add(scroll);
   int page=0;const int pageSize=12;var info=Text("",11,Dim);var footer=new DockPanel {Margin=new Thickness(0,10,0,0)};body.Children.Add(footer);
   Action render=null;
   var controls=new StackPanel {Orientation=Orientation.Horizontal};DockPanel.SetDock(controls,Dock.Right);footer.Children.Add(controls);footer.Children.Add(info);
   var previous=Btn(Loc.T("Назад"),()=>{page--;render();});var next=Btn(Loc.T("Далее"),()=>{page++;render();});AutomationProperties.SetName(previous,Loc.T("Предыдущая страница"));AutomationProperties.SetName(next,Loc.T("Следующая страница"));AutomationProperties.SetAutomationId(next,"ScenarioNextPage");previous.Height=27;next.Height=27;next.Margin=new Thickness(4,0,0,0);controls.Children.Add(previous);controls.Children.Add(next);
   var templates=Btn(Loc.T("Шаблоны сценариев…"),()=>{dialog.Close();ShowRecipes(attach);});templates.HorizontalAlignment=HorizontalAlignment.Left;templates.Margin=new Thickness(0,10,0,0);body.Children.Add(templates);
   render=()=>{
    prompt.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;var term=query.Text.Trim();var items=state.Scenarios.AsEnumerable().Reverse().Where(s=>(s.Content.Title??"").IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();int pages=Math.Max(1,(items.Length+pageSize-1)/pageSize);page=Math.Max(0,Math.Min(page,pages-1));
    listing.Children.Clear();previous.IsEnabled=page>0;next.IsEnabled=page+1<pages;info.Text=Loc.T("Найдено: ")+items.Length+Loc.T("    ·    Страница ")+(page+1)+Loc.T(" из ")+pages;scroll.ScrollToTop();
    if(items.Length==0){var empty=Wrap(state.Scenarios.Count==0?Loc.T("Библиотека пуста. Создай первый сценарий."):Loc.T("По этому запросу ничего не найдено."));empty.Margin=new Thickness(0,8,0,0);listing.Children.Add(empty);}
    foreach(var scenario in items.Skip(page*pageSize).Take(pageSize)) {
     var label=String.IsNullOrWhiteSpace(scenario.Content.Title)?Loc.T("Без названия"):scenario.Content.Title;
     var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(26)});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
     row.Children.Add(Icon("layers",scenario.Id==state.ActiveScenario?Accent:Glyph,15));
     var title=Text(label,12,Ink,scenario.Id==state.ActiveScenario);Grid.SetColumn(title,1);row.Children.Add(title);
     var steps=Text(Loc.T("Шагов: ")+scenario.Content.Steps.Count,11,Dim);steps.Margin=new Thickness(12,0,0,0);Grid.SetColumn(steps,2);row.Children.Add(steps);
     var b=SidebarRow(row,()=>{dialog.Close();if(attach)AttachScenario(scenario);else OpenScenario(scenario);},30,new Thickness(7,0,8,0));b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.ToolTip=label;
     AutomationProperties.SetName(b,(attach?Loc.T("Добавить: "):Loc.T("Открыть: "))+label);listing.Children.Add(b);
    }
   };
   query.TextChanged+=(s,e)=>{page=0;render();};dialog.ContentRendered+=(s,e)=>query.Focus();render();return dialog;
  }
 }
}
