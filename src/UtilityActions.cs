using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace NumDeck {
 internal static class UtilityActions {
  internal const int TextLimit=65536;
  internal static bool IsUtility(string id) {
   switch(id) {
    case "clipupper":case "cliplower":case "cliptrim":case "clipreplace":case "clipdate":case "clipguid":case "clipclear":case "mkdir":case "createtext":return true;
    default:return false;
   }
  }
  internal static string Validate(Step step) {
   string value=step.Value??"";
   switch(step.Id) {
    case "clipreplace":
     if(value.Length==0)return "Укажи текст, который нужно найти. Регистр учитывается.";
     if(value.Length>4096||(step.Arguments??"").Length>4096)return "Поля замены ограничены 4 096 символами.";
     break;
    case "clipdate":
     if(value.Length>80)return "Формат даты не должен превышать 80 символов.";
     try {FormatDate(value,DateTime.Now);}catch(FormatException){return "Укажи корректный формат, например yyyy-MM-dd HH:mm.";}
     break;
    case "mkdir":case "createtext":
     string path=value.Trim();
     if(!CommandActions.IsLocalPath(path))return "Укажи абсолютный локальный путь, например C:\\Users\\Public\\Notes.";
     if(step.Id=="createtext") {
      if(!String.Equals(Path.GetExtension(path),".txt",StringComparison.OrdinalIgnoreCase))return "Имя нового текстового файла должно оканчиваться на .txt.";
      if(File.Exists(path)||Directory.Exists(path))return "Этот путь уже занят. Существующие файлы не заменяются.";
      if((step.Arguments??"").Length>4096)return "Текст файла ограничен 4 096 символами.";
     }
     break;
   }
   return null;
  }
  internal static string FormatDate(string format,DateTime now) {
   return now.ToString(String.IsNullOrWhiteSpace(format)?"yyyy-MM-dd HH:mm":format,CultureInfo.InvariantCulture);
  }
  internal static string Transform(Step step,string input) {
   if(input.Length>TextLimit)throw new InvalidOperationException("Текст в буфере превышает 65 536 символов.");
   switch(step.Id) {
    case "clipupper":return input.ToUpper(CultureInfo.CurrentCulture);
    case "cliplower":return input.ToLower(CultureInfo.CurrentCulture);
    case "cliptrim":return input.Trim();
    case "clipreplace":return Replace(input,step.Value,step.Arguments??"");
    default:throw new InvalidOperationException("Неизвестная операция с текстом.");
   }
  }
  static string Replace(string input,string search,string replacement) {
   if(String.IsNullOrEmpty(search))throw new ArgumentException("Не указан текст для поиска.");
   var result=new StringBuilder(input.Length);int offset=0,match;
   while((match=input.IndexOf(search,offset,StringComparison.Ordinal))>=0) {
    if(result.Length+match-offset+replacement.Length>TextLimit)throw new InvalidOperationException("Результат замены превышает 65 536 символов.");
    result.Append(input,offset,match-offset).Append(replacement);offset=match+search.Length;
   }
   if(result.Length+input.Length-offset>TextLimit)throw new InvalidOperationException("Результат замены превышает 65 536 символов.");
   return result.Append(input,offset,input.Length-offset).ToString();
  }
  internal static void CreateText(string path,string value) {
   using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
   using(var writer=new StreamWriter(file,new UTF8Encoding(false)))writer.Write(value??"");
  }
 }
}
