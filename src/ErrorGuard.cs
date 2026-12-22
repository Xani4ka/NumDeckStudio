using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace NumDeck {
 internal sealed partial class Studio {
  static readonly string AppVersion=typeof(Studio).Assembly.GetName().Version.ToString(3);
  const int MaxErrors=5;int errorCount;DateTime errorsSince;
  string ErrorLog {get{return Path.Combine(Path.GetDirectoryName(settings),"last-error.log");}}
  // Writes pending edits immediately, without waiting for the UI loop.
  Exception SaveNow(){
   if(settings==null||!dirty&&!IsSaving)return null;
   try{bool background=IsSaving;Store.Save(settings,state.Copy());dirty=background;if(background)Changed();return null;}
   catch(Exception e){return e;}
  }
  // True keeps NumDeck open. Repeated errors in a short time mean the window can no longer be trusted.
  bool RecoverFrom(Exception error,DateTime now){
   var failed=SaveNow();
   if(settings!=null)try{File.WriteAllText(ErrorLog,now.ToString("s")+" "+AppVersion+"\r\n"+error+(failed==null?"":"\r\n\r\n"+failed));}catch(IOException){}catch(UnauthorizedAccessException){}
   if((now-errorsSince).TotalSeconds>10){errorsSince=now;errorCount=0;}
   if(++errorCount>=MaxErrors)return false;
   string text=failed==null?Loc.T("Произошла ошибка. Изменения сохранены, можно продолжать."):Loc.T("Произошла ошибка. Не удалось сохранить: ")+failed.Message;
   status.Text=text;TrayNotice(text);return true;
  }
  internal void GuardErrors(Application app){
   app.DispatcherUnhandledException+=(s,e)=>{
    if(e.Exception is OutOfMemoryException){SaveNow();return;}
    e.Handled=RecoverFrom(e.Exception,DateTime.Now);
   };
   AppDomain.CurrentDomain.UnhandledException+=(s,e)=>{
    // The process is ending. Settings belong to the UI thread, so ask it to save, but never wait forever.
    try{var d=window.Dispatcher;if(d.CheckAccess())SaveNow();else d.Invoke(new Action(()=>SaveNow()),TimeSpan.FromSeconds(3),DispatcherPriority.Send);}catch(Exception){}
   };
  }
  internal void VerifyErrorGuard(){
   string color=Profile.Color;var start=new DateTime(2026,1,1);
   try{
    Profile.Color="#123456";Changed();debounce.Stop();
    Check(RecoverFrom(new InvalidOperationException("fixture"),start)&&!dirty,"an unexpected error keeps the editor open");
    Check(Store.Load(settings).Profiles[state.Active].Color=="#123456"&&File.ReadAllText(ErrorLog).Contains("fixture"),"the latest edit and the reason are saved");
    for(int i=1;i<MaxErrors-1;i++)Check(RecoverFrom(new Exception("fixture"),start),"single errors are tolerated");
    Check(!RecoverFrom(new Exception("fixture"),start),"an error loop closes NumDeck");
    Check(RecoverFrom(new Exception("fixture"),start.AddMinutes(1)),"later errors start a new count");
   }finally{errorCount=0;File.Delete(ErrorLog);Profile.Color=color;Changed();FlushForTest();}
  }
 }
}
