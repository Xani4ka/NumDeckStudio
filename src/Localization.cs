using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml;

namespace NumDeck {
 internal static class Loc {
  internal static readonly string[] Codes={"uk","en","ru"};
  internal static readonly string[] Names={"Українська","English","Русский"};
  static readonly Dictionary<string,Dictionary<string,string>> strings=Load();
  internal static string Language {get;private set;}
  internal static string Selected {get;private set;}
  static string file;
  static Dictionary<string,Dictionary<string,string>> Load(){using(var stream=typeof(Loc).Assembly.GetManifestResourceStream("NumDeck.Interface.json"))using(var reader=new StreamReader(stream))return new JavaScriptSerializer().Deserialize<Dictionary<string,Dictionary<string,string>>>(reader.ReadToEnd());}
  internal static void Initialize(string config,string diagnosticLanguage){
   file=Path.Combine(Path.GetDirectoryName(config),"language.txt");string code=diagnosticLanguage;
   if(code==null){code=File.Exists(config)?"ru":CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    try{if(File.Exists(file))code=File.ReadAllText(file).Trim();}catch(IOException){}catch(UnauthorizedAccessException){} }
   Language=Selected=Codes.Contains(code)?code:"ru";
   Thread.CurrentThread.CurrentUICulture=CultureInfo.GetCultureInfo(Language);
  }
  internal static string T(string source){Dictionary<string,string> row;return source!=null&&Language!=null&&Language!="ru"&&strings.TryGetValue(source,out row)?row[Language]:source;}
  internal static void Save(string code){if(!Codes.Contains(code))throw new ArgumentOutOfRangeException("code");Directory.CreateDirectory(Path.GetDirectoryName(file));string tmp=file+".tmp";File.WriteAllText(tmp,code);if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);Selected=code;}
  // Only app-owned XAML is translated. Never scan controls that contain user input.
  internal static Window LoadWindow(Stream source){var doc=new XmlDocument{XmlResolver=null};doc.Load(source);foreach(XmlAttribute a in doc.SelectNodes("//@Text | //@Content | //@ToolTip | //@AutomationProperties.Name"))a.Value=T(a.Value);using(var r=new XmlNodeReader(doc))return (Window)XamlReader.Load(r);}
  internal static string ValueLabel(string id,string value){return id=="builtin"||id=="settings"?T(value):value;}
  internal static string ResolveDefaultProfile(string name,IEnumerable<Profile> profiles,string fallback){
   if(profiles.Any(p=>p.Name==name))return name;
   foreach(var key in new[]{"Работа","Игры"}){var labels=new[]{key,strings[key]["uk"],strings[key]["en"]};if(labels.Contains(name)){var other=profiles.FirstOrDefault(p=>labels.Contains(p.Name));if(other!=null)return other.Name;}}
   return fallback;
  }
 }
 internal sealed partial class Studio {
  // Static labels must not initialize before the language preference is loaded.
  static Studio(){}
  internal void VerifyLocalization(){
   Check((string)Get<Button>("ChooseLanguage").Content==Loc.T("Язык"),"XAML language label");
   Check((string)Get<Button>("TestNumPad").Content==Loc.T("Настроить NumPad"),"XAML pairing label");
   Check(Catalog.Find("app").Name==Loc.T("Открыть программу"),"localized catalog initialized before first use");
   Check(Catalog.Find("builtin").Make().Value=="Блокнот"&&Catalog.Settings.Contains("Микшер громкости"),"stored Windows options are language independent");
   Check(Loc.ValueLabel("type","Блокнот")=="Блокнот"&&Loc.ValueLabel("builtin","Блокнот")==Loc.T("Блокнот"),"only built-in choice values are translated");
   var original=Loc.Language;var next=original=="en"?"uk":"en";Loc.Save(next);Loc.Initialize(settings,null);Check(Loc.Language==next,"language preference survives reload");
   File.Delete(Path.Combine(Path.GetDirectoryName(settings),"language.txt"));Loc.Initialize(settings,original);
  }
  void ChooseLanguage(){var button=Get<Button>("ChooseLanguage");var options=Loc.Codes.Select((code,i)=>new Choice(Loc.Names[i],null,code==Loc.Selected,()=>{
   if(code==Loc.Selected)return;
   try{Loc.Save(code);}catch(Exception ex){Notify(Loc.T("Не удалось сохранить настройки"),ex.Message);return;}
   Notify(Loc.T("Язык"),Loc.T("Выбранный язык появится при следующем запуске. Выйди через меню в трее и снова открой NumDeck Studio."));
  }));ShowChoices(button,options,165);}
 }
}
