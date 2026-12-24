using System;
using System.Threading;
using System.Threading.Tasks;

namespace NumDeck {
 internal sealed partial class Studio {
  // The keypad's Num Lock lamp. In macros-only mode without WSL Windows does not control it, so scenarios can.
  bool lampOn;
  async Task SetPadLamp(bool on){
   var session=exclusive;var send=session==null||!session.Ready||session.Stopping?null:session.Lamp;
   if(send==null)throw new InvalidOperationException(Loc.T("Лампочка NumPad работает только в режиме «Только макросы» без WSL."));
   var sent=Task.Run(()=>send(on));
   if(await Task.WhenAny(sent,Task.Delay(2000))!=sent||!await sent)throw new InvalidOperationException(Loc.T("NumPad не принял команду для лампочки."));
   lampOn=on;
  }
  // A reconnected keypad starts in an unknown state; bring back the last one chosen.
  async void RestorePadLamp(){if(exclusive==null||exclusive.Lamp==null)return;try{await SetPadLamp(lampOn);}catch(InvalidOperationException){}}
  internal void VerifyPadLamp(){
   Func<string,string> run=id=>{try{WaitForTest(Execute(new Step(id,""),CancellationToken.None,IntPtr.Zero));return null;}catch(InvalidOperationException e){return e.Message;}};
   var before=exclusive;bool lamp=lampOn;string sent="";bool accept=true;
   try{
    exclusive=null;lampOn=false;Check(run("lampon")!=null&&!lampOn,"lamp needs a direct connection");
    using(var session=new PadSession{Ready=true}){
     exclusive=session;Check(run("lampon")!=null,"the WSL bridge has no lamp control");
     session.Lamp=on=>{sent+=on?"1":"0";return Task.FromResult(accept);};
     Check(run("lampon")==null&&run("lamptoggle")==null&&run("lamptoggle")==null&&run("lampoff")==null&&sent=="1010"&&!lampOn,"lamp on, toggle and off");
     accept=false;Check(run("lamptoggle")!=null&&!lampOn,"a refused command keeps the known state");
    }
   }finally{exclusive=before;lampOn=lamp;}
  }
 }
}
