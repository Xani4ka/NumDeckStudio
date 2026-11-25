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
    public bool CopyOutput {get;set;}
    public double? CanvasX {get;set;}
    public double? CanvasY {get;set;}
    public Step() {}
    public Step(string id, string value) { Id=id; Value=value; }
    public Step Copy() { return new Step(Id,Value) {Arguments=Arguments,WorkingFolder=WorkingFolder,Interpreter=Interpreter,Timeout=Timeout,CopyOutput=CopyOutput,CanvasX=CanvasX,CanvasY=CanvasY}; }
  }
  public sealed class Slot {
    public string Title {get;set;}
    public string Icon {get;set;}
    public string Image {get;set;}
    public List<Step> Steps {get;set;}
    public Slot() { Title=""; Steps=new List<Step>(); }
    public Slot Copy() {return new Slot {Title=Title,Icon=Icon,Image=Image,Steps=Steps.Select(x=>x.Copy()).ToList()};}
  }
  public sealed class SavedScenario {
    public string Id {get;set;}
    public Slot Content {get;set;}
    public SavedScenario() {}
    public SavedScenario(string name) {Id=Guid.NewGuid().ToString("N");Content=new Slot {Title=name};}
  }
  public sealed class Profile {
    public string Name {get;set;}
    public string Icon {get;set;}
    public string Color {get;set;}
    public string Image {get;set;}
    public Dictionary<string,Slot> Slots {get;set;}
    public Profile() { Slots=new Dictionary<string,Slot>(); }
    public Profile(string name,string icon,string color):this() {Name=name; Icon=icon; Color=color;}
  }
  public sealed class DockPreference {
    public string Side {get;set;}
    public double Width {get;set;}
    public double Height {get;set;}
    public DockPreference() {}
    public DockPreference(string side,double width,double height) {Side=side;Width=width;Height=height;}
  }
  public sealed class StudioState {
    public DockPreference ActionsDock {get;set;}
    public DockPreference InspectorDock {get;set;}
    public List<SavedScenario> Scenarios {get;set;}
    public string ActiveScenario {get;set;}
    public int Layout {get;set;}
    public int Active {get;set;}
    public List<Profile> Profiles {get;set;}
    public StudioState() { Profiles=new List<Profile>(); Scenarios=new List<SavedScenario>(); ActionsDock=new DockPreference("Right",272,248); InspectorDock=new DockPreference("Bottom",332,224); }
    internal StudioState Copy() {
      return new StudioState {
        Layout=Layout,Active=Active,ActiveScenario=ActiveScenario,
        ActionsDock=new DockPreference(ActionsDock.Side,ActionsDock.Width,ActionsDock.Height),
        InspectorDock=new DockPreference(InspectorDock.Side,InspectorDock.Width,InspectorDock.Height),
        Profiles=Profiles.Select(p=>new Profile(p.Name,p.Icon,p.Color) {
          Image=p.Image,Slots=p.Slots.ToDictionary(pair=>pair.Key,pair=>pair.Value.Copy(),p.Slots.Comparer)
        }).ToList(),
        Scenarios=Scenarios.Select(s=>new SavedScenario {Id=s.Id,Content=s.Content.Copy()}).ToList()
      };
    }
    public static StudioState Fresh() { return new StudioState { Profiles=new List<Profile> {
      new Profile("Стрим", "cast", "#B097FF"), new Profile("Игры", "game", "#71DCCB"),
      new Profile("Работа", "brief", "#84AAFB"), new Profile("Медиа", "music", "#F2A5CC") } }; }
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
        throw new InvalidDataException("Нет профилей или повреждены назначения.");
      if(value.Scenarios==null)value.Scenarios=new List<SavedScenario>();
      if(value.Scenarios.Any(x=>x==null||String.IsNullOrWhiteSpace(x.Id)||x.Content==null||x.Content.Steps==null||x.Content.Steps.Any(a=>a==null))||value.Scenarios.Select(x=>x.Id).Distinct().Count()!=value.Scenarios.Count)throw new InvalidDataException("Повреждена библиотека сценариев.");
      value.Layout=value.Layout==1?1:0;
      if(value.Active<0 || value.Active>=value.Profiles.Count) value.Active=0;
      return value;
    }
    public static void Save(string file, StudioState value) {
      Directory.CreateDirectory(Path.GetDirectoryName(file));
      string tmp=file+".tmp";
      File.WriteAllText(tmp,Json.Serialize(value));
      if(File.Exists(file)) File.Replace(tmp,file,null);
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
    public const string Violet="#B097FF", Teal="#71DCCB", Blue="#86ABFF", Pink="#F4A4CF", Amber="#F1BD7B";
    public static readonly string[] Layouts={"Классика · 17 клавиш", "Расширенный · 23 клавиши"};
    public static List<KeySpec> Keys(int layout) {
      var k=new List<KeySpec>();
      int r=0;
      if(layout==1) {
        k.Add(new KeySpec("home","Домой",0,0)); k.Add(new KeySpec("tab","Tab",0,1));
        k.Add(new KeySpec("mail","Почта",0,2)); k.Add(new KeySpec("calc","Кальк.",0,3)); r=1;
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
      new ActionDef("app","Запуск","Открыть программу","launch",Blue,true,"Исполняемый файл (.exe)"),
      new ActionDef("web","Запуск","Открыть сайт","globe",Blue,true,"Адрес HTTP(S)","https://"),
      new ActionDef("file","Запуск","Открыть файл","clipboard",Blue,true,"Путь к файлу"),
      new ActionDef("folder","Запуск","Открыть папку","brief",Blue,true,"Путь к папке"),
      new ActionDef("builtin","Запуск","Приложение Windows","grid",Blue,true,"Приложение","Блокнот"),
      new ActionDef("settings","Запуск","Параметры Windows","tune",Blue,true,"Раздел","Звук"),
      new ActionDef("press","Ввод","Нажать клавишу","keyboard",Blue,true,"Одна клавиша","Enter"),
      new ActionDef("hotkey","Ввод","Сочетание клавиш","keyboard",Blue,true,"Например Ctrl + Shift + S","Ctrl + Shift + S"),
      new ActionDef("type","Ввод","Напечатать текст","clipboard",Blue,true,"Текст для активного окна"),
      new ActionDef("clip","Ввод","Текст в буфер обмена","clipboard",Blue,true,"Текст для копирования"),
      new ActionDef("copy","Ввод","Копировать выделенное","clipboard",Blue,true),
      new ActionDef("paste","Ввод","Вставить из буфера","clipboard",Blue,true),
      new ActionDef("undo","Ввод","Отменить действие","keyboard",Blue,true),
      new ActionDef("selectall","Ввод","Выделить всё","keyboard",Blue,true),
      new ActionDef("redo","Ввод","Повторить действие","keyboard",Blue,true),
      new ActionDef("cuttext","Ввод","Вырезать выделенное","clipboard",Blue,true),
      new ActionDef("pasteplain","Ввод","Вставить без форматирования","clipboard",Blue,true),
      new ActionDef("savefile","Ввод","Сохранить документ","clipboard",Blue,true),
      new ActionDef("printfile","Ввод","Печать","clipboard",Blue,true),
      new ActionDef("capture","Окна и система","Снимок области экрана","grid",Amber,true),
      new ActionDef("searchwin","Окна и система","Поиск Windows","search",Amber,true),
      new ActionDef("taskview","Окна и система","Представление задач","layers",Amber,true),
      new ActionDef("desktop","Окна и система","Показать рабочий стол","grid",Amber,true),
      new ActionDef("windowleft","Окна и система","Закрепить окно слева","grid",Amber,true),
      new ActionDef("windowright","Окна и система","Закрепить окно справа","grid",Amber,true),
      new ActionDef("windowmax","Окна и система","Развернуть окно","up",Amber,true),
      new ActionDef("windowdown","Окна и система","Восстановить / свернуть окно","down",Amber,true),
      new ActionDef("clipboardhistory","Окна и система","История буфера Windows","clipboard",Amber,true),
      new ActionDef("emojipanel","Окна и система","Панель эмодзи","grid",Amber,true),
      new ActionDef("newdesktop","Окна и система","Новый виртуальный стол","layers",Amber,true),
      new ActionDef("play","Медиа","Пауза / играть","play",Pink,true),
      new ActionDef("previous","Медиа","Предыдущий трек","previous",Pink,true),
      new ActionDef("next","Медиа","Следующий трек","next",Pink,true),
      new ActionDef("stop","Медиа","Остановить воспроизведение","stop",Pink,true),
      new ActionDef("volup","Медиа","Громче","increase",Pink,true),
      new ActionDef("voldown","Медиа","Тише","decrease",Pink,true),
      new ActionDef("mute","Медиа","Звук вкл. / выкл.","sound",Pink,true),
      new ActionDef("newtab","Браузер","Новая вкладка","plus",Blue,true),
      new ActionDef("closetab","Браузер","Закрыть вкладку","close",Blue,true),
      new ActionDef("reopentab","Браузер","Вернуть вкладку","previous",Blue,true),
      new ActionDef("address","Браузер","Перейти в адресную строку","globe",Blue,true),
      new ActionDef("reload","Браузер","Обновить страницу","globe",Blue,true),
      new ActionDef("findpage","Браузер","Найти на странице","search",Blue,true),
      new ActionDef("tabnext","Браузер","Следующая вкладка","next",Blue,true),
      new ActionDef("tabprev","Браузер","Предыдущая вкладка","previous",Blue,true),
      new ActionDef("pageback","Браузер","Назад по страницам","previous",Blue,true),
      new ActionDef("pageforward","Браузер","Вперёд по страницам","next",Blue,true),
      new ActionDef("browserhistory","Браузер","История браузера","clock",Blue,true),
      new ActionDef("browserdownloads","Браузер","Загрузки браузера","down",Blue,true),
      new ActionDef("bookmarkpage","Браузер","Добавить в закладки","plus",Blue,true),
      new ActionDef("pagezoomin","Браузер","Увеличить масштаб страницы","increase",Blue,true),
      new ActionDef("pagezoomout","Браузер","Уменьшить масштаб страницы","decrease",Blue,true),
      new ActionDef("pagezoomreset","Браузер","Сбросить масштаб страницы","tune",Blue,true),
      new ActionDef("powershell","Код и команды","Код PowerShell","keyboard",Teal,true,"Код PowerShell","Write-Output 'Привет из PowerShell'"),
      new ActionDef("cmdcommand","Код и команды","Команды CMD / Batch","keyboard",Teal,true,"Команды CMD","echo Hello from CMD"),
      new ActionDef("pythoncode","Код и команды","Код Python","keyboard",Teal,true,"Код Python","print('Привет из Python')"),
      new ActionDef("jscode","Код и команды","Код JavaScript (Node.js)","keyboard",Teal,true,"Код JavaScript","console.log('Привет из JavaScript');"),
      new ActionDef("scriptfile","Код и команды","Запустить файл скрипта","launch",Teal,true,"Путь к скрипту"),
      new ActionDef("consoleexe","Код и команды","Консольная программа с выводом","launch",Teal,true,"Путь к консольному .exe"),
      new ActionDef("clipupper","Буфер и файлы","Буфер: в верхний регистр","clipboard",Blue,true),
      new ActionDef("cliplower","Буфер и файлы","Буфер: в нижний регистр","clipboard",Blue,true),
      new ActionDef("cliptrim","Буфер и файлы","Буфер: обрезать пробелы по краям","clipboard",Blue,true),
      new ActionDef("clipreplace","Буфер и файлы","Буфер: найти и заменить","search",Blue,true,"Что искать"),
      new ActionDef("clipdate","Буфер и файлы","Дата и время в буфер","clock",Blue,true,"Формат даты","yyyy-MM-dd HH:mm"),
      new ActionDef("clipguid","Буфер и файлы","Создать UUID в буфер","clipboard",Blue,true),
      new ActionDef("clipclear","Буфер и файлы","Очистить буфер обмена","close",Blue,true),
      new ActionDef("mkdir","Буфер и файлы","Создать папку","brief",Blue,true,"Путь к новой папке"),
      new ActionDef("createtext","Буфер и файлы","Создать текстовый файл","clipboard",Blue,true,"Путь к новому .txt"),
      new ActionDef("delay","Сценарии","Задержка","clock",Teal,true,"Миллисекунды (0–30 000)","500"),
      new ActionDef("profile","Сценарии","Сменить профиль","layers",Teal,true,"Имя профиля","Работа"),
      new ActionDef("scene","Стрим","Сцена OBS","cast",Violet,false,"Имя сцены","Игровая сцена"),
      new ActionDef("record","Стрим","Запись OBS","record",Violet,false,"Действие","Начать запись"),
      new ActionDef("obsmic","Стрим","Микрофон OBS","mic",Violet,false,"Имя источника","Микрофон"),
      new ActionDef("discord","Стрим","Микрофон Discord","mic",Violet,false,"Действие","Переключить микрофон")
    };
    public static readonly string[] Builtins={"Блокнот","Калькулятор","Проводник"};
    public static readonly string[] Settings={"Звук","Микшер громкости","Экран","Bluetooth","Сеть и Интернет","Приложения"};
    public static readonly string[] SettingsUris={"ms-settings:sound","ms-settings:apps-volume","ms-settings:display","ms-settings:bluetooth","ms-settings:network-status","ms-settings:appsfeatures"};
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
    public static readonly ActionDef ScenarioReference=new ActionDef("scenario-ref","Сценарии","Запустить сценарий","layers",Teal,true);
    public static ActionDef Find(string id) {return id==ScenarioReference.Id?ScenarioReference:Actions.FirstOrDefault(a=>a.Id==id);}
    public static readonly Recipe[] Recipes={
      new Recipe("Начало стрима","СТРИМ","Открыть OBS, подождать и выбрать сцену.","cast",Violet,new Step("app",""),new Step("delay","1500"),new Step("scene","Скоро начнём")),
      new Recipe("Ушёл на паузу","СТРИМ","Сменить сцену и переключить микрофон OBS.","mic",Violet,new Step("scene","Пауза"),new Step("obsmic","Микрофон")),
      new Recipe("Записать геймплей","ИГРЫ","Переключиться на игровую сцену и начать запись OBS.","game",Teal,new Step("scene","Игровая сцена"),new Step("record","Начать запись")),
      new Recipe("Тихий режим","МЕДИА","Пауза и переключатель системного звука. Если звука не было, он включится.","sound",Pink,new Step("play",""),new Step("mute","")),
      new Recipe("Рабочий старт","РАБОТА","Перейти в профиль «Работа» и открыть сайт. Адрес можно заменить.","brief",Blue,new Step("profile","Работа"),new Step("web","https://example.com/")),
      new Recipe("Быстрый ответ","РАБОТА","Скопировать заготовку, чтобы вставить её вручную.","clipboard",Blue,new Step("clip","Привет! Сейчас посмотрю и отвечу.")),
      new Recipe("Два шага тише","МЕДИА","Два нажатия «Тише» с короткой паузой между ними.","decrease",Pink,new Step("voldown",""),new Step("delay","350"),new Step("voldown","")),
      new Recipe("Снимок экрана","УТИЛИТЫ","Отправляет Win + Shift + S в выбранное окно.","keyboard",Amber,new Step("hotkey","Win + Shift + S")),
      new Recipe("Буфер → вставка","РАБОТА","Готовит текст в буфере и вставляет в выбранное окно.","clipboard",Blue,new Step("clip","Привет!"),new Step("paste","")),
      new Recipe("Открыть микшер","УТИЛИТЫ","Сразу открывает микшер громкости Windows.","tune",Blue,new Step("settings","Микшер громкости")),
      new Recipe("Дата → вставка","УТИЛИТЫ","Записывает дату и время в буфер и вставляет их в выбранное окно.","clock",Amber,new Step("clipdate","yyyy-MM-dd HH:mm"),new Step("paste","")),
      new Recipe("Убрать пробелы по краям","УТИЛИТЫ","Копирует выделенное и убирает наружные пробелы. Результат остаётся в буфере.","clipboard",Blue,new Step("copy",""),new Step("delay","200"),new Step("cliptrim","")),
      new Recipe("Вывод PowerShell → буфер","КОД","Запрашивает текущее время. Результат идёт в журнал и буфер.","keyboard",Teal,new Step("powershell","Get-Date -Format 'yyyy-MM-dd HH:mm:ss'") {CopyOutput=true}),
      new Recipe("Блокнот","УТИЛИТЫ","Запускает Блокнот Windows без поиска .exe.","launch",Blue,new Step("builtin","Блокнот")),
      new Recipe("Вернуться в игру","ИГРЫ","Перейти в профиль «Игры» и добавить шаг для микрофона Discord.","game",Teal,new Step("profile","Игры"),new Step("discord","Переключить микрофон"))
    };
    static bool Absolute(string value) {
      return value.Length>=3&&((Char.IsLetter(value[0])&&value[1]==':'&&(value[2]=='\\'||value[2]=='/'))||value.StartsWith(@"\\",StringComparison.Ordinal));
    }
    public static string Validate(Step step, HashSet<string> profileNames) {
      var def=Find(step.Id);
      if(def==null) return "Неизвестное действие.";
      if(!def.Real) return def.Name+": пока доступно только в симуляции.";
      if(CommandActions.IsCommand(step.Id))return CommandActions.Validate(step);
      if(UtilityActions.IsUtility(step.Id))return UtilityActions.Validate(step);
      string value=(step.Value??"").Trim();
      switch(step.Id) {
        case "app":
          if(!Absolute(value)||!File.Exists(value)||!String.Equals(Path.GetExtension(value),".exe",StringComparison.OrdinalIgnoreCase)) return "Выбери существующий файл .exe.";
          if(!String.IsNullOrWhiteSpace(step.WorkingFolder)&&(!Absolute(step.WorkingFolder.Trim())||!Directory.Exists(step.WorkingFolder.Trim())))return "Укажи существующую рабочую папку.";
          if((step.Arguments??"").IndexOfAny(new[]{'\r','\n','\0'})>=0)return "Аргументы должны занимать одну строку.";break;
        case "file": if(!Absolute(value)||!File.Exists(value))return "Выбери существующий файл.";break;
        case "folder": if(!Absolute(value)||!Directory.Exists(value))return "Выбери существующую папку.";break;
        case "builtin": if(!Builtins.Contains(value))return "Выбери приложение из списка.";break;
        case "settings": if(!Settings.Contains(value))return "Выбери раздел настроек из списка.";break;
        case "press":
          ushort[] parsed;if(!MacroKeys.TryParse(value,true,out parsed))return "Введи одну клавишу: Ctrl, Enter или F5.";break;
        case "hotkey":
          List<ushort[]> chords;if(!MacroKeys.TrySequence(value,out chords))return "Запиши сочетание. Несколько сочетаний разделяются точкой с запятой.";break;
        case "type": if(String.IsNullOrEmpty(step.Value)||step.Value.Length>4096||step.Value.Any(c=>Char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))return "Добавь текст до 4096 символов, без управляющих символов.";break;
        case "web": Uri uri; if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || (uri.Scheme!="https" && uri.Scheme!="http") || String.IsNullOrWhiteSpace(uri.Host)) return "Введи корректный HTTP(S)-адрес."; break;
        case "clip": if(String.IsNullOrWhiteSpace(value)) return "Добавь текст для буфера обмена."; break;
        case "delay": int ms; if(!Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out ms) || ms<0 || ms>30000) return "Задержка должна быть от 0 до 30 000 мс."; break;
        case "profile": if(!profileNames.Contains(value)) return "Профиль «"+value+"» не найден."; break;
      }
      return null;
    }
  }
}




