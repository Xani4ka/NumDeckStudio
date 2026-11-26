using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NumDeck {
 internal sealed class CommandResult {
  internal int ExitCode;
  internal string Output,Error;
  internal bool TimedOut,OutputLimited,ErrorLimited;
 }
 internal static class CommandActions {
  internal const int MaxCode=8000,DefaultSeconds=30,MaxSeconds=600;
  internal const int OutputBytes=16384;
  const string BatchVariable="NUMDECK_BATCH_FILE";
  static readonly Encoding Utf8=new UTF8Encoding(false);
  static readonly Encoding StrictUtf8=new UTF8Encoding(false,true);
  internal static bool IsCommand(string id) {
   return IsInline(id)||id=="scriptfile"||id=="consoleexe";
  }
  internal static bool IsInline(string id) {return id=="powershell"||id=="cmdcommand"||id=="pythoncode"||id=="jscode";}
  internal static string Language(string id,string path) {
   if(IsInline(id))return id;
   if(id=="consoleexe")return id;
   if(id!="scriptfile")return null;
   switch(Path.GetExtension((path??"").Trim()).ToLowerInvariant()) {
    case ".ps1":return "powershell";
    case ".cmd":case ".bat":return "cmdcommand";
    case ".py":return "pythoncode";
    case ".js":case ".cjs":case ".mjs":return "jscode";
    default:return null;
   }
  }
  internal static bool IsLocalPath(string value) {
   if(String.IsNullOrEmpty(value)||value.Length<3||value[1]!=':'||(value[2]!='\\'&&value[2]!='/')||value.IndexOf(':',2)>=0)return false;
   char drive=Char.ToUpperInvariant(value[0]);
   return drive>='A'&&drive<='Z'&&value.IndexOfAny(Path.GetInvalidPathChars())<0;
  }
  static bool TryTimeout(string raw,out int value) {
   if(String.IsNullOrWhiteSpace(raw)){value=DefaultSeconds;return true;}
   return Int32.TryParse(raw.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out value)&&value>=1&&value<=MaxSeconds;
  }
  internal static string Validate(Step step) {
   string value=(step.Value??"").Trim();
   if(IsInline(step.Id)) {
    if(value.Length==0)return Loc.T("Введи код или команду.");
    if(step.Value.Length>MaxCode||step.Value.IndexOf('\0')>=0)return Loc.T("Код должен содержать не более 8 000 символов и не содержать нулевых символов.");
   } else if(!IsLocalPath(value)||!File.Exists(value)) return Loc.T("Выбери существующий локальный файл.");
   if(step.Id=="consoleexe"&&!String.Equals(Path.GetExtension(value),".exe",StringComparison.OrdinalIgnoreCase))return Loc.T("Выбери консольный файл .exe.");
   string lang=Language(step.Id,value);
   if(lang==null)return Loc.T("Поддерживаются файлы .ps1, .cmd, .bat, .py, .js, .cjs и .mjs.");
   string folder=(step.WorkingFolder??"").Trim();
   if(folder.Length>0&&(!IsLocalPath(folder)||!Directory.Exists(folder)))return Loc.T("Укажи существующую локальную рабочую папку.");
   int seconds;if(!TryTimeout(step.Timeout,out seconds))return Loc.T("Ограничение времени должно быть от 1 до 600 секунд.");
   string args=step.Arguments??"";
   if(args.Length>4096||args.IndexOfAny(new[]{'\r','\n','\0'})>=0)return Loc.T("Введи аргументы в одну строку длиной до 4 096 символов.");
   if(!String.IsNullOrWhiteSpace(args)&&!AcceptsArguments(step.Id,lang))return Loc.T("Этот режим не принимает отдельные аргументы.");
   if(lang=="pythoncode"||lang=="jscode") {
    string interpreter=(step.Interpreter??"").Trim();
    if(interpreter.Length>0&&(!IsLocalPath(interpreter)||!String.Equals(Path.GetExtension(interpreter),".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(interpreter)))
     return Loc.T("Укажи существующий локальный .exe интерпретатора.");
    if(Interpreter(lang,interpreter)==null)return lang=="pythoncode"?Loc.T("Не найден python.exe. Укажи путь к установленному Python или добавь его в PATH."):Loc.T("Не найден node.exe. Укажи путь к установленному Node.js или добавь его в PATH.");
   } else if((lang=="powershell"||lang=="cmdcommand")&&!File.Exists(Interpreter(lang,null)))return Loc.T("Системный интерпретатор Windows не найден.");
   return null;
  }
  internal static bool AcceptsArguments(string id,string lang) {
   return lang=="pythoncode"||lang=="jscode"||id=="consoleexe"||id=="scriptfile"&&lang=="powershell";
  }
  internal static string Interpreter(string lang,string custom) {
   switch(lang) {
    case "powershell":return Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
    case "cmdcommand":return Path.Combine(Environment.SystemDirectory,"cmd.exe");
    case "pythoncode":case "jscode":
     if(!String.IsNullOrWhiteSpace(custom))return custom.Trim();
     string exe=lang=="pythoncode"?"python.exe":"node.exe";
     foreach(var part in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
      string folder=Environment.ExpandEnvironmentVariables(part.Trim().Trim('"'));
      if(!IsLocalPath(folder))continue;
      // A Store alias is not proof that the interpreter is installed.
      if(String.Equals(folder.TrimEnd('\\','/'),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WindowsApps"),StringComparison.OrdinalIgnoreCase))continue;
      string candidate=Path.Combine(folder,exe);if(File.Exists(candidate))return candidate;
     }
     return null;
    default:return null;
   }
  }
  // Windows argument quoting for direct launches, not cmd.exe shell syntax.
  internal static string QuoteArgument(string value) {
   var output=new StringBuilder("\"");int slashes=0;
   foreach(char ch in value) {
    if(ch=='\\'){slashes++;continue;}
    if(ch=='"')output.Append('\\',slashes+1);
    output.Append('\\',slashes).Append(ch);slashes=0;
   }
   return output.Append('\\',slashes*2).Append('"').ToString();
  }
  static string ArgumentSuffix(Step step) {return String.IsNullOrWhiteSpace(step.Arguments)?"":" "+step.Arguments;}
  static ProcessStartInfo Prepare(Step step,ref string temporaryBatch) {
   bool inline=IsInline(step.Id);string value=inline?step.Value:step.Value.Trim();string lang=Language(step.Id,value);
   var info=new ProcessStartInfo {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
   info.WorkingDirectory=String.IsNullOrWhiteSpace(step.WorkingFolder)?inline?Environment.GetFolderPath(Environment.SpecialFolder.UserProfile):Path.GetDirectoryName(value):step.WorkingFolder.Trim();
   info.FileName=lang=="consoleexe"?value:Interpreter(lang,step.Interpreter);
   switch(lang) {
    case "powershell":
     info.Arguments="-NoLogo -NoProfile -NonInteractive -OutputFormat Text ";
     if(inline) {
      string source="$ProgressPreference = 'SilentlyContinue'\r\n[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)\r\n$ErrorActionPreference = 'Stop'\r\n"+value;
      info.Arguments+="-EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(source));
     } else info.Arguments+="-File "+QuoteArgument(value)+ArgumentSuffix(step);
     break;
    case "cmdcommand":
     if(inline) {
      string path=Path.Combine(Path.GetTempPath(),"NumDeck-"+Guid.NewGuid().ToString("N")+".cmd");
      using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
       temporaryBatch=path;
       using(var writer=new StreamWriter(file,Utf8))writer.Write("@echo off\r\n@chcp 65001 >nul\r\n"+value.Replace("\r\n","\n").Replace("\r","\n").Replace("\n","\r\n")+"\r\n");
      }
      value=path;
     }
     info.EnvironmentVariables[BatchVariable]=value;
     info.Arguments="/D /V:OFF /S /C \"\"%"+BatchVariable+"%\"\"";
     break;
    case "pythoncode":
     info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
     info.Arguments=(inline?"-u -c ":"-u ")+QuoteArgument(value)+ArgumentSuffix(step);
     break;
    case "jscode":
     info.Arguments=(inline?"-e ":"")+QuoteArgument(value)+(inline?" --":"")+ArgumentSuffix(step);
     break;
    case "consoleexe":info.Arguments=step.Arguments??"";break;
   }
   return info;
  }
  sealed class Capture {
   readonly Stream stream;
   readonly byte[] bytes=new byte[OutputBytes];
   readonly object gate=new object();
   int length;bool limited,incomplete;
   internal Capture(Stream stream){this.stream=stream;}
   internal async Task Read() {
    var chunk=new byte[4096];
    try {
     int read;
     while((read=await stream.ReadAsync(chunk,0,chunk.Length).ConfigureAwait(false))!=0) {
      lock(gate) {
       int take=Math.Min(read,bytes.Length-length);
       if(take>0){Buffer.BlockCopy(chunk,0,bytes,length,take);length+=take;}
       if(take<read)limited=true;
      }
     }
    } catch(IOException){lock(gate)incomplete=true;}
      catch(ObjectDisposedException){lock(gate)incomplete=true;}
   }
   internal string Text(bool finished,out bool shortened) {
    lock(gate) {
     shortened=limited||incomplete||!finished;
     try {return StrictUtf8.GetString(bytes,0,length).TrimStart('\uFEFF');}
     catch(DecoderFallbackException) {
      // If UTF-8 is cut mid-character, don't reinterpret the entire text as OEM.
      if(shortened)for(int n=1;n<=3&&n<=length;n++)try{return StrictUtf8.GetString(bytes,0,length-n).TrimStart('\uFEFF');}catch(DecoderFallbackException){}
      return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage).GetString(bytes,0,length);
     }
    }
   }
  }
  static void TryStop(Process child) {
   try {if(!child.HasExited)child.Kill();}catch(InvalidOperationException){}catch(Win32Exception){}
  }
  internal static Task<CommandResult> RunAsync(Step step,CancellationToken token) {return Task.Run(()=>Run(step,token),token);}
  static CommandResult Run(Step step,CancellationToken token) {
   string temporaryBatch=null;
   try {
    var issue=Validate(step);if(issue!=null)throw new InvalidOperationException(issue);
    int limit;TryTimeout(step.Timeout,out limit);
    var info=Prepare(step,ref temporaryBatch);
    token.ThrowIfCancellationRequested();
    using(var child=new Process {StartInfo=info}) {
     if(!child.Start())throw new InvalidOperationException(Loc.T("Не удалось запустить процесс."));
     using(token.Register(()=>TryStop(child))) {
      try {
       var timer=Stopwatch.StartNew();
       var output=new Capture(child.StandardOutput.BaseStream);var error=new Capture(child.StandardError.BaseStream);
       var writeOut=output.Read();var writeErr=error.Read();
       child.StandardInput.Close(); // command steps do not accept interactive input
       bool timeout=false;
       while(!child.WaitForExit(40)) {
        token.ThrowIfCancellationRequested();
        if(timer.Elapsed.TotalSeconds>=limit){timeout=true;TryStop(child);break;}
       }
       token.ThrowIfCancellationRequested();
       var result=new CommandResult {TimedOut=timeout,ExitCode=timeout?-1:child.ExitCode};
       // A descendant can inherit the pipes; don't wait forever after the main process exits.
       Task.WaitAll(new[]{writeOut,writeErr},700,token);
       result.Output=output.Text(writeOut.IsCompleted,out result.OutputLimited);
       result.Error=error.Text(writeErr.IsCompleted,out result.ErrorLimited);
       return result;
      } finally {TryStop(child);}
     }
    }
   } finally {
    if(temporaryBatch!=null)try{File.Delete(temporaryBatch);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
 }
}
