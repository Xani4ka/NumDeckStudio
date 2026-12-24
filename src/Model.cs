using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace NumDeck {
  public sealed class Step {
    public string Id {get;set;}
    public string Value {get;set;}
    public string Arguments {get;set;}
    public string WorkingFolder {get;set;}
    public string Interpreter {get;set;}
    public string Timeout {get;set;}
    public bool DelaySeconds {get;set;}
    public bool Detached {get;set;}
    public bool MatchPath {get;set;}
    public bool CopyOutput {get;set;}
    public double? ThenX {get;set;}
    public double? ThenY {get;set;}
    public double? CanvasX {get;set;}
    public double? CanvasY {get;set;}
    public Step() {}
    public Step(string id, string value) { Id=id; Value=value; }
    public Step Copy() { return new Step(Id,Value) {DelaySeconds=DelaySeconds,Detached=Detached,MatchPath=MatchPath,Arguments=Arguments,WorkingFolder=WorkingFolder,Interpreter=Interpreter,Timeout=Timeout,CopyOutput=CopyOutput,CanvasX=CanvasX,CanvasY=CanvasY,ThenX=ThenX,ThenY=ThenY}; }
  }
  public sealed class Slot {
    public string Title {get;set;}
    public string Icon {get;set;}
    public string Image {get;set;}
    public string HoldScenario {get;set;}
    public string AlternateScenario {get;set;}
    public bool AlternateNext {get;set;}
    public int HoldMs {get;set;}
    public double IconScale {get;set;}
    public List<Step> Steps {get;set;}
    public Slot() { Title=""; Steps=new List<Step>(); }
    public Slot Copy() {return new Slot {Title=Title,AlternateScenario=AlternateScenario,AlternateNext=AlternateNext,HoldScenario=HoldScenario,HoldMs=HoldMs,IconScale=IconScale,Icon=Icon,Image=Image,Steps=Steps.Select(x=>x.Copy()).ToList()};}
  }
  public sealed class SavedScenario {
    public string Id {get;set;}
    public Slot Content {get;set;}
    public string ScheduleTime {get;set;}
    public string ScheduleDays {get;set;}
    public string ScheduleLast {get;set;}
    public SavedScenario() {}
    public SavedScenario(string name) {Id=Guid.NewGuid().ToString("N");Content=new Slot {Title=name};}
  }
  public sealed class Profile {
    internal Guid HistoryId=Guid.NewGuid();
    public bool OpenOnStartup {get;set;}
    public string Name {get;set;}
    public string Icon {get;set;}
    public string Color {get;set;}
    public string Image {get;set;}
    public Dictionary<string,Slot> Slots {get;set;}
    public Profile() { Slots=new Dictionary<string,Slot>(); }
    public Profile(string name,string icon,string color):this() {Name=name; Icon=icon; Color=color;}
  }
  public sealed class PadBinding {
    public string Path {get;set;}
    public bool ExclusivePad {get;set;}
    public Dictionary<string,string> PadKeys {get;set;}
    public PadBinding() {PadKeys=new Dictionary<string,string>();}
    public PadBinding(string path,Dictionary<string,string> keys,bool exclusive) {Path=path;ExclusivePad=exclusive;PadKeys=keys==null?null:new Dictionary<string,string>(keys);}
    internal PadBinding Copy(){return new PadBinding(Path,PadKeys,ExclusivePad);}
  }
  public sealed class DockPreference {
    internal DockPreference Copy(){return new DockPreference(Side,Width,Height);}
    public string Side {get;set;}
    public double Width {get;set;}
    public double Height {get;set;}
    public DockPreference() {}
    public DockPreference(string side,double width,double height) {Side=side;Width=width;Height=height;}
  }
  public sealed class StudioState {
    public bool ProfileCardView {get;set;}
    public DockPreference JournalDock {get;set;}
    public DockPreference ActionsDock {get;set;}
    public DockPreference InspectorDock {get;set;}
    public List<SavedScenario> Scenarios {get;set;}
    public string ActiveScenario {get;set;}
    public string PadPath {get;set;}
    public bool ExclusivePad {get;set;}
    // False keeps the WSL bridge used by existing installations.
    public bool PadWithoutWsl {get;set;}
    public Dictionary<string,string> PadKeys {get;set;}
    // The legacy fields above remain the active binding. Only inactive maps are archived.
    public List<PadBinding> PadBindings {get;set;}
    public int Layout {get;set;}
    public int Active {get;set;}
    public List<Profile> Profiles {get;set;}
    public StudioState() { Profiles=new List<Profile>(); Scenarios=new List<SavedScenario>(); PadBindings=new List<PadBinding>(); JournalDock=new DockPreference("Bottom",245,146); ActionsDock=new DockPreference("Right",320,248); InspectorDock=new DockPreference("Bottom",332,224); }
    internal StudioState Copy() {
      return new StudioState {
        ExclusivePad=ExclusivePad,PadWithoutWsl=PadWithoutWsl,PadPath=PadPath,PadKeys=PadKeys==null?null:new Dictionary<string,string>(PadKeys),Layout=Layout,Active=Active,ActiveScenario=ActiveScenario,
        PadBindings=PadBindings.Select(p=>p.Copy()).ToList(),
        ProfileCardView=ProfileCardView,JournalDock=JournalDock.Copy(),ActionsDock=ActionsDock.Copy(),
        InspectorDock=InspectorDock.Copy(),
        Profiles=Profiles.Select(p=>new Profile(p.Name,p.Icon,p.Color) {
          HistoryId=p.HistoryId,OpenOnStartup=p.OpenOnStartup,Image=p.Image,Slots=p.Slots.ToDictionary(pair=>pair.Key,pair=>pair.Value.Copy(),p.Slots.Comparer)
        }).ToList(),
        Scenarios=Scenarios.Select(s=>new SavedScenario {Id=s.Id,ScheduleTime=s.ScheduleTime,ScheduleDays=s.ScheduleDays,ScheduleLast=s.ScheduleLast,Content=s.Content.Copy()}).ToList()
      };
    }
    internal PadBinding ActivePad(){return new PadBinding(PadPath,PadKeys,ExclusivePad);}
    internal PadBinding FindPad(string path){
      if(String.IsNullOrEmpty(path))return null;
      if(String.Equals(path,PadPath,StringComparison.OrdinalIgnoreCase))return ActivePad();
      var saved=PadBindings.FirstOrDefault(p=>String.Equals(p.Path,path,StringComparison.OrdinalIgnoreCase));
      return saved==null?null:saved.Copy();
    }
    internal void SelectPad(PadBinding next){
      PadBindings.RemoveAll(p=>String.Equals(p.Path,next.Path,StringComparison.OrdinalIgnoreCase));
      if(!String.IsNullOrEmpty(PadPath)&&PadKeys!=null&&!String.Equals(PadPath,next.Path,StringComparison.OrdinalIgnoreCase))PadBindings.Add(ActivePad());
      PadPath=next.Path;PadKeys=next.PadKeys;ExclusivePad=next.ExclusivePad;
    }
    internal void SelectStartupProfile(){int pinned=Profiles.FindIndex(p=>p.OpenOnStartup);if(pinned>=0)Active=pinned;}
    public static StudioState Fresh() { return new StudioState { Profiles=new List<Profile> {
      new Profile(Loc.T("Стрим"), "cast", "#B097FF"), new Profile(Loc.T("Игры"), "game", "#71DCCB"),
      new Profile(Loc.T("Работа"), "brief", "#84AAFB"), new Profile(Loc.T("Медиа"), "music", "#F2A5CC") } }; }
  }
  internal static class SettingsLease {
    internal static FileStream TryAcquire(string settingsFile) {
      Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
      // Keep the sidecar on disk: Windows releases the handle on exit, including after a crash.
      try { return new FileStream(settingsFile+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
      catch(IOException ex) {
        int error=ex.HResult&0xffff;
        if(error==32||error==33)return null; // sharing or lock violation
        throw;
      }
    }
  }
  internal static class Store {
    private static readonly JavaScriptSerializer Json=new JavaScriptSerializer {MaxJsonLength=64*1024*1024};
    public static StudioState Load(string file) {
      if(!File.Exists(file)) return StudioState.Fresh();
      var value=Json.Deserialize<StudioState>(File.ReadAllText(file));
      if(value==null || value.Profiles==null || value.Profiles.Count==0 || value.Profiles.Any(p=>p==null || p.Slots==null || p.Slots.Values.Any(s=>s==null || s.Steps==null || s.Steps.Any(x=>x==null))))
        throw new InvalidDataException(Loc.T("Нет профилей или повреждены назначения."));
      if(value.Scenarios==null)value.Scenarios=new List<SavedScenario>();
      if(value.Scenarios.Any(x=>x==null||String.IsNullOrWhiteSpace(x.Id)||x.Content==null||x.Content.Steps==null||x.Content.Steps.Any(a=>a==null))||value.Scenarios.Select(x=>x.Id).Distinct().Count()!=value.Scenarios.Count)throw new InvalidDataException(Loc.T("Повреждена библиотека сценариев."));
      if(value.PadBindings==null)value.PadBindings=new List<PadBinding>();
      if(value.PadBindings.Any(x=>x==null||String.IsNullOrWhiteSpace(x.Path)||x.PadKeys==null)||value.PadBindings.Select(x=>x.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=value.PadBindings.Count)throw new InvalidDataException(Loc.T("Повреждены привязки NumPad."));
      value.PadBindings.RemoveAll(p=>String.Equals(p.Path,value.PadPath,StringComparison.OrdinalIgnoreCase));
      value.Layout=value.Layout==1?1:0;
      if(value.Active<0 || value.Active>=value.Profiles.Count) value.Active=0;
      return value;
    }
    static readonly object Gate=new object();
    public static void Save(string file, StudioState value) { lock(Gate)Write(file,value); }
    static void Write(string file, StudioState value) {
      Directory.CreateDirectory(Path.GetDirectoryName(file));
      string tmp=file+".tmp";
      File.WriteAllText(tmp,Json.Serialize(value));
      if(File.Exists(file)) File.Replace(tmp,file,file+".previous");
      else File.Move(tmp,file);
    }
  }
  internal sealed class KeySpec {
    public readonly string Id, Label;
    public readonly int Row, Col, Wide, Tall;
    public KeySpec(string id,string label,int row,int col,int wide=1,int tall=1) {Id=id; Label=label; Row=row; Col=col; Wide=wide; Tall=tall;}
  }
  internal sealed class ActionDef {
    public readonly string Id, Group, Name, Icon, Color, Hint, DefaultValue;
    public readonly bool Real;
    public ActionDef(string id,string group,string name,string icon,string color,bool real,string hint="",string value="") {
      Id=id;Group=group;Name=name;Icon=icon;Color=color;Real=real;Hint=hint;DefaultValue=value;
    }
    public Step Make() { return new Step(Id,DefaultValue); }
  }
  internal sealed class Recipe {
    public readonly string Name, Group, Description, Icon, Color;
    public readonly List<Step> Steps;
    public Recipe(string name,string group,string description,string icon,string color,params Step[] steps) {
      Name=name;Group=group;Description=description;Icon=icon;Color=color;Steps=steps.ToList();
    }
  }
  internal static class Catalog {
    static Catalog(){}
    public const string Violet="#B097FF", Teal="#71DCCB", Blue="#86ABFF", Pink="#F4A4CF", Amber="#F1BD7B";
    public static readonly string[] Layouts={Loc.T("Классика · 17 клавиш"), Loc.T("Расширенный · 23 клавиши")};
    public static List<KeySpec> Keys(int layout) {
      var k=new List<KeySpec>();
      int r=0;
      if(layout==1) {
        k.Add(new KeySpec("home",Loc.T("Домой"),0,0)); k.Add(new KeySpec("tab","Tab",0,1));
        k.Add(new KeySpec("mail",Loc.T("Почта"),0,2)); k.Add(new KeySpec("calc",Loc.T("Кальк."),0,3)); r=1;
      }
      k.Add(new KeySpec("num","Num Lock",r,0)); k.Add(new KeySpec("div","/",r,1)); k.Add(new KeySpec("mul","*",r,2));
      k.Add(new KeySpec(layout==1?"back":"sub",layout==1?"Backspace":"−",r,3));
      for(int y=0;y<3;y++) for(int x=0;x<3;x++) {string digit=(7-y*3+x).ToString(); k.Add(new KeySpec(digit,digit,r+1+y,x));}
      if(layout==1) {k.Add(new KeySpec("sub","−",r+1,3));k.Add(new KeySpec("add","+",r+2,3));}
      else k.Add(new KeySpec("add","+",r+1,3,1,2));
      k.Add(new KeySpec("enter","Enter",r+3,3,1,2)); k.Add(new KeySpec("0","0",r+4,0,layout==1?1:2));
      if(layout==1) k.Add(new KeySpec("space","Space",r+4,1));
      k.Add(new KeySpec("dot",".",r+4,2));
      return k;
    }
    public static readonly ActionDef[] Actions={
      new ActionDef("app",Loc.T("Запуск"),Loc.T("Открыть программу"),"app-window",Blue,true,Loc.T("Программа или ярлык")),
      new ActionDef("web",Loc.T("Запуск"),Loc.T("Открыть сайт"),"globe",Blue,true,Loc.T("Адрес HTTP(S)"),"https://"),
      new ActionDef("file",Loc.T("Запуск"),Loc.T("Открыть файл"),"file",Blue,true,Loc.T("Путь к файлу")),
      new ActionDef("folder",Loc.T("Запуск"),Loc.T("Открыть папку"),"folder",Blue,true,Loc.T("Путь к папке")),
      new ActionDef("builtin",Loc.T("Запуск"),Loc.T("Приложение Windows"),"grid",Blue,true,Loc.T("Приложение"),"Блокнот"),
      new ActionDef("settings",Loc.T("Запуск"),Loc.T("Параметры Windows"),"tune",Blue,true,Loc.T("Раздел"),SettingsHome),
      new ActionDef("press",Loc.T("Ввод"),Loc.T("Нажать клавишу"),"keycap",Blue,true,Loc.T("Одна клавиша"),"Enter"),
      new ActionDef("hotkey",Loc.T("Ввод"),Loc.T("Сочетание клавиш"),"keyboard",Blue,true,Loc.T("Например Ctrl + Shift + S"),"Ctrl + Shift + S"),
      new ActionDef("type",Loc.T("Ввод"),Loc.T("Напечатать текст"),"text-lines",Blue,true,Loc.T("Текст для активного окна")),
      new ActionDef("clip",Loc.T("Ввод"),Loc.T("Текст в буфер обмена"),"clipboard",Blue,true,Loc.T("Текст для копирования")),
      new ActionDef("copy",Loc.T("Ввод"),Loc.T("Копировать выделенное"),"copy-pages",Blue,true),
      new ActionDef("paste",Loc.T("Ввод"),Loc.T("Вставить из буфера"),"clipboard",Blue,true),
      new ActionDef("undo",Loc.T("Ввод"),Loc.T("Отменить действие"),"back-turn",Blue,true),
      new ActionDef("selectall",Loc.T("Ввод"),Loc.T("Выделить всё"),"select-area",Blue,true),
      new ActionDef("redo",Loc.T("Ввод"),Loc.T("Повторить действие"),"forward-turn",Blue,true),
      new ActionDef("cuttext",Loc.T("Ввод"),Loc.T("Вырезать выделенное"),"cut",Blue,true),
      new ActionDef("pasteplain",Loc.T("Ввод"),Loc.T("Вставить без форматирования"),"clipboard",Blue,true),
      new ActionDef("savefile",Loc.T("Ввод"),Loc.T("Сохранить документ"),"save",Blue,true),
      new ActionDef("printfile",Loc.T("Ввод"),Loc.T("Печать"),"print",Blue,true),
      new ActionDef("capture",Loc.T("Окна и система"),Loc.T("Снимок области экрана"),"camera",Amber,true),
      new ActionDef("searchwin",Loc.T("Окна и система"),Loc.T("Поиск Windows"),"search",Amber,true),
      new ActionDef("taskview",Loc.T("Окна и система"),Loc.T("Представление задач"),"layers",Amber,true),
      new ActionDef("desktop",Loc.T("Окна и система"),Loc.T("Показать рабочий стол"),"monitor",Amber,true),
      new ActionDef("windowleft",Loc.T("Окна и система"),Loc.T("Закрепить окно слева"),"split-left",Amber,true),
      new ActionDef("windowright",Loc.T("Окна и система"),Loc.T("Закрепить окно справа"),"split-right",Amber,true),
      new ActionDef("windowmax",Loc.T("Окна и система"),Loc.T("Развернуть окно"),"up",Amber,true),
      new ActionDef("windowdown",Loc.T("Окна и система"),Loc.T("Восстановить / свернуть окно"),"down",Amber,true),
      new ActionDef("clipboardhistory",Loc.T("Окна и система"),Loc.T("История буфера Windows"),"clipboard",Amber,true),
      new ActionDef("emojipanel",Loc.T("Окна и система"),Loc.T("Панель эмодзи"),"grid",Amber,true),
      new ActionDef("newdesktop",Loc.T("Окна и система"),Loc.T("Новый виртуальный стол"),"layers",Amber,true),
      new ActionDef("lampon",Loc.T("Окна и система"),Loc.T("Лампочка NumPad: включить"),"bulb",Amber,true),
      new ActionDef("lampoff",Loc.T("Окна и система"),Loc.T("Лампочка NumPad: выключить"),"bulb",Amber,true),
      new ActionDef("lamptoggle",Loc.T("Окна и система"),Loc.T("Лампочка NumPad: вкл. / выкл."),"bulb",Amber,true),
      new ActionDef("play",Loc.T("Медиа"),Loc.T("Пауза / играть"),"play",Pink,true),
      new ActionDef("previous",Loc.T("Медиа"),Loc.T("Предыдущий трек"),"previous",Pink,true),
      new ActionDef("next",Loc.T("Медиа"),Loc.T("Следующий трек"),"next",Pink,true),
      new ActionDef("stop",Loc.T("Медиа"),Loc.T("Остановить воспроизведение"),"stop",Pink,true),
      new ActionDef("volup",Loc.T("Медиа"),Loc.T("Громче"),"increase",Pink,true),
      new ActionDef("voldown",Loc.T("Медиа"),Loc.T("Тише"),"decrease",Pink,true),
      new ActionDef("mute",Loc.T("Медиа"),Loc.T("Звук вкл. / выкл."),"sound",Pink,true),
      new ActionDef("newtab",Loc.T("Браузер"),Loc.T("Новая вкладка"),"plus",Blue,true),
      new ActionDef("closetab",Loc.T("Браузер"),Loc.T("Закрыть вкладку"),"close",Blue,true),
      new ActionDef("reopentab",Loc.T("Браузер"),Loc.T("Вернуть вкладку"),"back-turn",Blue,true),
      new ActionDef("address",Loc.T("Браузер"),Loc.T("Перейти в адресную строку"),"compass",Blue,true),
      new ActionDef("reload",Loc.T("Браузер"),Loc.T("Обновить страницу"),"refresh-page",Blue,true),
      new ActionDef("findpage",Loc.T("Браузер"),Loc.T("Найти на странице"),"search",Blue,true),
      new ActionDef("tabnext",Loc.T("Браузер"),Loc.T("Следующая вкладка"),"next",Blue,true),
      new ActionDef("tabprev",Loc.T("Браузер"),Loc.T("Предыдущая вкладка"),"previous",Blue,true),
      new ActionDef("pageback",Loc.T("Браузер"),Loc.T("Назад по страницам"),"previous",Blue,true),
      new ActionDef("pageforward",Loc.T("Браузер"),Loc.T("Вперёд по страницам"),"next",Blue,true),
      new ActionDef("browserhistory",Loc.T("Браузер"),Loc.T("История браузера"),"clock",Blue,true),
      new ActionDef("browserdownloads",Loc.T("Браузер"),Loc.T("Загрузки браузера"),"download",Blue,true),
      new ActionDef("bookmarkpage",Loc.T("Браузер"),Loc.T("Добавить в закладки"),"bookmark",Blue,true),
      new ActionDef("pagezoomin",Loc.T("Браузер"),Loc.T("Увеличить масштаб страницы"),"increase",Blue,true),
      new ActionDef("pagezoomout",Loc.T("Браузер"),Loc.T("Уменьшить масштаб страницы"),"decrease",Blue,true),
      new ActionDef("pagezoomreset",Loc.T("Браузер"),Loc.T("Сбросить масштаб страницы"),"tune",Blue,true),
      new ActionDef("powershell",Loc.T("Код и команды"),Loc.T("Код PowerShell"),"terminal",Teal,true,Loc.T("Код PowerShell"),Loc.T("Write-Output 'Привет из PowerShell'")),
      new ActionDef("cmdcommand",Loc.T("Код и команды"),Loc.T("Команды CMD / Batch"),"terminal",Teal,true,Loc.T("Команды CMD"),"echo Hello from CMD"),
      new ActionDef("pythoncode",Loc.T("Код и команды"),Loc.T("Код Python"),"code-brackets",Teal,true,Loc.T("Код Python"),Loc.T("print('Привет из Python')")),
      new ActionDef("jscode",Loc.T("Код и команды"),Loc.T("Код JavaScript (Node.js)"),"code-brackets",Teal,true,Loc.T("Код JavaScript"),Loc.T("console.log('Привет из JavaScript');")),
      new ActionDef("scriptfile",Loc.T("Код и команды"),Loc.T("Запустить файл скрипта"),"file",Teal,true,Loc.T("Путь к скрипту")),
      new ActionDef("consoleexe",Loc.T("Код и команды"),Loc.T("Консольная программа с выводом"),"terminal",Teal,true,Loc.T("Путь к консольному .exe")),
      new ActionDef("clipupper",Loc.T("Буфер и файлы"),Loc.T("Буфер: в верхний регистр"),"clipboard",Blue,true),
      new ActionDef("cliplower",Loc.T("Буфер и файлы"),Loc.T("Буфер: в нижний регистр"),"clipboard",Blue,true),
      new ActionDef("cliptrim",Loc.T("Буфер и файлы"),Loc.T("Буфер: обрезать пробелы по краям"),"clipboard",Blue,true),
      new ActionDef("clipreplace",Loc.T("Буфер и файлы"),Loc.T("Буфер: найти и заменить"),"search",Blue,true,Loc.T("Что искать")),
      new ActionDef("clipdate",Loc.T("Буфер и файлы"),Loc.T("Дата и время в буфер"),"clock",Blue,true,Loc.T("Формат даты"),"yyyy-MM-dd HH:mm"),
      new ActionDef("clipguid",Loc.T("Буфер и файлы"),Loc.T("Создать UUID в буфер"),"clipboard",Blue,true),
      new ActionDef("clipclear",Loc.T("Буфер и файлы"),Loc.T("Очистить буфер обмена"),"close",Blue,true),
      new ActionDef("mkdir",Loc.T("Буфер и файлы"),Loc.T("Создать папку"),"brief",Blue,true,Loc.T("Путь к новой папке")),
      new ActionDef("createtext",Loc.T("Буфер и файлы"),Loc.T("Создать текстовый файл"),"clipboard",Blue,true,Loc.T("Путь к новому .txt")),
      new ActionDef("mail-client",Loc.T("Запуск"),Loc.T("Почта"),"mail",Blue,true),
      new ActionDef("calculator",Loc.T("Запуск"),Loc.T("Калькулятор"),"keycap",Blue,true),
      new ActionDef("app-open-or-show",Loc.T("Запуск"),Loc.T("Открыть или развернуть"),"app-window",Blue,true,Loc.T("Полный путь к EXE")),
      new ActionDef("if-wait-window",Loc.T("Логика"),Loc.T("Ждать появления окна"),"hourglass",Amber,true,Loc.T("Имя процесса"),"notepad.exe"),
      new ActionDef(AppWindow.Restore,Loc.T("Запуск"),Loc.T("Развернуть окно программы"),"monitor",Blue,true,Loc.T("Имя процесса"),"notepad.exe"),
      new ActionDef(BlockLogic.If,Loc.T("Логика"),Loc.T("Если запущена программа"),"fork",Amber,true,Loc.T("Имя процесса, например notepad.exe"),"notepad.exe"),
      new ActionDef(BlockLogic.Unless,Loc.T("Логика"),Loc.T("Если программа не запущена"),"fork",Amber,true,Loc.T("Имя процесса, например notepad.exe"),"notepad.exe"),
      new ActionDef(BlockLogic.Time,Loc.T("Логика"),Loc.T("Если время в интервале"),"clock",Amber,true,Loc.T("Местное время, например 22:00-06:00"),"09:00-18:00"),
      new ActionDef(BlockLogic.Days,Loc.T("Логика"),Loc.T("Если сегодня день недели"),"calendar",Amber,true,Loc.T("Дни через запятую: 1 (пн), 7 (вс)"),"1,2,3,4,5"),
      new ActionDef(BlockLogic.At,Loc.T("Логика"),Loc.T("Если сейчас ровно"),"clock",Amber,true,Loc.T("Местное время (ЧЧ:ММ)"),"18:30"),
      new ActionDef(BlockLogic.Before,Loc.T("Логика"),Loc.T("Если время раньше"),"clock",Amber,true,Loc.T("Местное время (ЧЧ:ММ)"),"09:00"),
      new ActionDef(BlockLogic.From,Loc.T("Логика"),Loc.T("Если время не раньше"),"clock",Amber,true,Loc.T("Местное время (ЧЧ:ММ)"),"18:00"),
      new ActionDef(BlockLogic.Date,Loc.T("Логика"),Loc.T("Если сегодня дата"),"calendar",Amber,true,Loc.T("Дата (ГГГГ-ММ-ДД)"),"2027-01-01"),
      new ActionDef(BlockLogic.MonthDay,Loc.T("Логика"),Loc.T("Если сегодня число месяца"),"calendar",Amber,true,Loc.T("Число месяца (1–31)"),"1"),
      new ActionDef(BlockLogic.Weekend,Loc.T("Логика"),Loc.T("Если сегодня выходной (сб/вс)"),"calendar",Amber,true),
      new ActionDef(BlockLogic.Else,Loc.T("Логика"),Loc.T("Иначе"),"fork",Amber,true),
      new ActionDef(BlockLogic.End,Loc.T("Логика"),Loc.T("Конец условия"),"merge",Amber,true),
      new ActionDef("delay",Loc.T("Сценарии"),Loc.T("Задержка"),"hourglass",Teal,true,Loc.T("Миллисекунды (0-30 000)"),"500"),
      new ActionDef("profile",Loc.T("Сценарии"),Loc.T("Сменить профиль"),"layers",Teal,true,Loc.T("Имя профиля"),Loc.T("Работа")),
    };
    // Resolve old assignments without advertising simulation-only presets.
    static readonly ActionDef[] legacyStream={
      new ActionDef("scene",Loc.T("Стрим"),Loc.T("Сцена OBS"),"cast",Violet,false,Loc.T("Имя сцены"),Loc.T("Игровая сцена")),
      new ActionDef("record",Loc.T("Стрим"),Loc.T("Запись OBS"),"record",Violet,false,Loc.T("Действие"),Loc.T("Начать запись")),
      new ActionDef("obsmic",Loc.T("Стрим"),Loc.T("Микрофон OBS"),"mic",Violet,false,Loc.T("Имя источника"),Loc.T("Микрофон")),
      new ActionDef("discord",Loc.T("Стрим"),Loc.T("Микрофон Discord"),"mic",Violet,false,Loc.T("Действие"),Loc.T("Переключить микрофон"))
    };
    public static readonly string[] Builtins={"Блокнот","Калькулятор","Проводник"};
    public const string SettingsHome="Главная страница";
    public static readonly string[] Settings={SettingsHome,"Звук","Микшер громкости","Экран","Bluetooth","Сеть и Интернет","Приложения"};
    public static readonly string[] SettingsUris={"ms-settings:","ms-settings:sound","ms-settings:apps-volume","ms-settings:display","ms-settings:bluetooth","ms-settings:network-status","ms-settings:appsfeatures"};
    public static readonly Dictionary<string,string> PresetKeys=new Dictionary<string,string> {{"copy","Ctrl + C"},{"paste","Ctrl + V"},{"undo","Ctrl + Z"},{"desktop","Win + D"},
      {"selectall","Ctrl + A"},{"redo","Ctrl + Y"},{"capture","Win + Shift + S"},{"searchwin","Win + S"},{"taskview","Win + Tab"},
      {"cuttext","Ctrl + X"},{"pasteplain","Ctrl + Shift + V"},{"savefile","Ctrl + S"},{"printfile","Ctrl + P"},
      {"windowleft","Win + Left"},{"windowright","Win + Right"},{"windowmax","Win + Up"},{"windowdown","Win + Down"},
      {"clipboardhistory","Win + V"},{"emojipanel","Win + Period"},{"newdesktop","Win + Ctrl + D"},
      {"newtab","Ctrl + T"},{"closetab","Ctrl + W"},{"reopentab","Ctrl + Shift + T"},{"address","Ctrl + L"},{"reload","F5"},{"findpage","Ctrl + F"},
      {"tabnext","Ctrl + Tab"},{"tabprev","Ctrl + Shift + Tab"},{"pageback","Alt + Left"},{"pageforward","Alt + Right"},
      {"browserhistory","Ctrl + H"},{"browserdownloads","Ctrl + J"},{"bookmarkpage","Ctrl + D"},
      {"pagezoomin","Ctrl + Equals"},{"pagezoomout","Ctrl + Minus"},{"pagezoomreset","Ctrl + 0"}};
    public static bool SendsKeys(string id) {return id!=null&&(id=="hotkey"||id=="press"||id=="type"||PresetKeys.ContainsKey(id));}
    public static readonly ActionDef ScenarioReference=new ActionDef("scenario-ref",Loc.T("Сценарии"),Loc.T("Запустить сценарий"),"layers",Teal,true);
    public static ActionDef Find(string id) {return id==ScenarioReference.Id?ScenarioReference:Actions.FirstOrDefault(a=>a.Id==id)??legacyStream.FirstOrDefault(a=>a.Id==id);}
    public static readonly Recipe[] Recipes={
      new Recipe(Loc.T("Тихий режим"),Loc.T("МЕДИА"),Loc.T("Пауза и переключатель системного звука. Если звука не было, он включится."),"sound",Pink,new Step("play",""),new Step("mute","")),
      new Recipe(Loc.T("Рабочий старт"),Loc.T("РАБОТА"),Loc.T("Перейти в профиль «Работа» и открыть сайт. Адрес можно заменить."),"brief",Blue,new Step("profile",Loc.T("Работа")),new Step("web","https://example.com/")),
      new Recipe(Loc.T("Быстрый ответ"),Loc.T("РАБОТА"),Loc.T("Скопировать заготовку, чтобы вставить её вручную."),"clipboard",Blue,new Step("clip",Loc.T("Привет! Сейчас посмотрю и отвечу."))),
      new Recipe(Loc.T("Два шага тише"),Loc.T("МЕДИА"),Loc.T("Два нажатия «Тише» с короткой паузой между ними."),"decrease",Pink,new Step("voldown",""),new Step("delay","350"),new Step("voldown","")),
      new Recipe(Loc.T("Снимок экрана"),Loc.T("УТИЛИТЫ"),Loc.T("Отправляет Win + Shift + S в выбранное окно."),"keyboard",Amber,new Step("hotkey","Win + Shift + S")),
      new Recipe(Loc.T("Вставить заготовку"),Loc.T("РАБОТА"),Loc.T("Готовит текст в буфере и вставляет в выбранное окно."),"clipboard",Blue,new Step("clip",Loc.T("Привет!")),new Step("paste","")),
      new Recipe(Loc.T("Открыть микшер"),Loc.T("УТИЛИТЫ"),Loc.T("Сразу открывает микшер громкости Windows."),"tune",Blue,new Step("settings","Микшер громкости")),
      new Recipe(Loc.T("Вставить дату и время"),Loc.T("УТИЛИТЫ"),Loc.T("Записывает дату и время в буфер и вставляет их в выбранное окно."),"clock",Amber,new Step("clipdate","yyyy-MM-dd HH:mm"),new Step("paste","")),
      new Recipe(Loc.T("Убрать пробелы по краям"),Loc.T("УТИЛИТЫ"),Loc.T("Копирует выделенное и убирает наружные пробелы. Результат остаётся в буфере."),"clipboard",Blue,new Step("copy",""),new Step("delay","200"),new Step("cliptrim","")),
      new Recipe(Loc.T("Скопировать вывод PowerShell"),Loc.T("КОД"),Loc.T("Запрашивает текущее время. Результат идёт в журнал и буфер."),"keyboard",Teal,new Step("powershell","Get-Date -Format 'yyyy-MM-dd HH:mm:ss'") {CopyOutput=true}),
      new Recipe(Loc.T("Открыть Блокнот, если он закрыт"),Loc.T("Логика"),Loc.T("Если Блокнот уже запущен, ничего не делает. Иначе открывает его."),"layers",Amber,new Step(BlockLogic.If,"notepad.exe"),new Step(BlockLogic.Else,""),new Step("builtin","Блокнот"),new Step(BlockLogic.End,"")),
      new Recipe(Loc.T("Блокнот"),Loc.T("УТИЛИТЫ"),Loc.T("Запускает Блокнот Windows без поиска .exe."),"launch",Blue,new Step("builtin","Блокнот")),
    };
    internal static bool IsShortcut(string path){return path!=null&&(path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".url",StringComparison.OrdinalIgnoreCase));}
    static bool Absolute(string value) {
      return value.Length>=3&&((Char.IsLetter(value[0])&&value[1]==':'&&(value[2]=='\\'||value[2]=='/'))||value.StartsWith(@"\\",StringComparison.Ordinal));
    }
    public static string Validate(Step step, HashSet<string> profileNames) {
      var def=Find(step.Id);
      if(def==null) return Loc.T("Неизвестное действие.");
      if(!def.Real) return def.Name+Loc.T(": пока доступно только в симуляции.");
      if(CommandActions.IsCommand(step.Id))return CommandActions.Validate(step);
      if(UtilityActions.IsUtility(step.Id))return UtilityActions.Validate(step);
      string value=(step.Value??"").Trim();
      if(step.Id==AppWindow.Restore&&AppWindow.Target(value,step.MatchPath)==null)return Loc.T("Проверь имя процесса или путь к EXE.");
      if(step.Id=="app-open-or-show"&&(AppWindow.Target(value,true)==null||!File.Exists(value)))return Loc.T("Выбери существующий EXE.");
      switch(step.Id) {
        case "app":
          if(!Absolute(value)||!File.Exists(value)||(!IsShortcut(value)&&!value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)))return Loc.T("Выбери программу (.exe) или ярлык (.lnk, .url).");
          if(IsShortcut(value)&&(!String.IsNullOrWhiteSpace(step.Arguments)||!String.IsNullOrWhiteSpace(step.WorkingFolder)))return Loc.T("Для ярлыка очисти аргументы и рабочую папку: используются свойства самого ярлыка.");
          if(!String.IsNullOrWhiteSpace(step.WorkingFolder)&&(!Absolute(step.WorkingFolder.Trim())||!Directory.Exists(step.WorkingFolder.Trim())))return Loc.T("Укажи существующую рабочую папку.");
          if((step.Arguments??"").IndexOfAny(new[]{'\r','\n','\0'})>=0)return Loc.T("Аргументы должны занимать одну строку.");break;
        case "file": if(!Absolute(value)||!File.Exists(value))return Loc.T("Выбери существующий файл.");break;
        case "folder": if(!Absolute(value)||!Directory.Exists(value))return Loc.T("Выбери существующую папку.");break;
        case "builtin": if(!Builtins.Contains(value))return Loc.T("Выбери приложение из списка.");break;
        case "settings": if(!Settings.Contains(value))return Loc.T("Выбери раздел настроек из списка.");break;
        case "press":
          ushort[] parsed;if(!MacroKeys.TryParse(value,true,out parsed))return Loc.T("Введи одну клавишу: Ctrl, Enter или F5.");break;
        case "hotkey":
          List<ushort[]> chords;if(!MacroKeys.TrySequence(value,out chords))return Loc.T("Запиши сочетание. Несколько сочетаний разделяются точкой с запятой.");break;
        case "type": if(String.IsNullOrEmpty(step.Value)||step.Value.Length>4096||step.Value.Any(c=>Char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))return Loc.T("Добавь текст до 4096 символов, без управляющих символов.");break;
        case "web": Uri uri; if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || (uri.Scheme!="https" && uri.Scheme!="http") || String.IsNullOrWhiteSpace(uri.Host)) return Loc.T("Введи корректный HTTP(S)-адрес."); break;
        case "clip": if(String.IsNullOrWhiteSpace(value)) return Loc.T("Добавь текст для буфера обмена."); break;
        case "delay": int ms; if(!DelayUnits.Valid(value,out ms)) return step.DelaySeconds?Loc.T("Введи от 0 до 30 секунд, не более трёх знаков после запятой."):Loc.T("Задержка должна быть от 0 до 30 000 мс."); break;
        case "profile": if(!profileNames.Contains(value)) return Loc.T("Профиль «")+value+Loc.T("» не найден."); break;
      }
      return null;
    }
  }
}




