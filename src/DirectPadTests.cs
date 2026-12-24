// A synthetic USB/IP server on a random loopback port. Never contacts usbipd or real hardware.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace NumDeck {
 internal static class DirectPadTest {
  // Boot-style keyboard: modifier bits, padding, LED output, six key slots.
  static readonly byte[] Keyboard={5,1,9,6,0xA1,1,5,7,0x19,0xE0,0x29,0xE7,0x15,0,0x25,1,0x75,1,0x95,8,0x81,2,0x95,1,0x75,8,0x81,1,0x95,3,0x75,1,5,8,0x19,1,0x29,3,0x91,2,0x95,5,0x75,1,0x91,1,0x95,6,0x75,8,0x15,0,0x26,0xFF,0,5,7,0x19,0,0x2A,0xFF,0,0x81,0,0xC0};
  // Numbered reports: consumer usages (ID 1) and system control bits (ID 2).
  static readonly byte[] Consumer={5,12,9,1,0xA1,1,0x85,1,0x19,0,0x2A,0x3C,2,0x15,0,0x26,0x3C,2,0x95,1,0x75,16,0x81,0,0xC0,5,1,9,0x80,0xA1,1,0x85,2,0x19,0x81,0x29,0x83,0x25,1,0x75,1,0x95,3,0x81,2,0x95,5,0x81,1,0xC0};
  static void Check(bool ok,string what){if(!ok)throw new InvalidOperationException("Test failed: "+what);}
  static byte[] Config(byte secondClass){
   var body=new List<byte>();
   body.AddRange(new byte[]{9,4,0,0,1,3,1,1,0, 9,0x21,0x10,1,0,1,0x22,(byte)Keyboard.Length,0, 7,5,0x81,3,8,0,10});
   body.AddRange(new byte[]{9,4,1,0,1,secondClass,0,0,0, 9,0x21,0x10,1,0,1,0x22,(byte)Consumer.Length,0, 7,5,0x82,3,8,0,10});
   int n=body.Count+9;return new byte[]{9,2,(byte)n,0,2,1,0,0xA0,50}.Concat(body).ToArray();
  }
  static void Put(byte[] b,int at,uint v){b[at]=(byte)(v>>24);b[at+1]=(byte)(v>>16);b[at+2]=(byte)(v>>8);b[at+3]=(byte)v;}
  static uint Get(byte[] b,int at){return (uint)(b[at]<<24|b[at+1]<<16|b[at+2]<<8|b[at+3]);}
  static byte[] Take(Stream s,int n){var b=new byte[n];int k=0;while(k<n){int r=s.Read(b,k,n-k);if(r==0)throw new EndOfStreamException();k+=r;}return b;}
  static void Reply(Stream s,uint id,int status,byte[] data){var b=new byte[48+data.Length];Put(b,0,3);Put(b,4,id);Put(b,20,(uint)status);Put(b,24,(uint)data.Length);Buffer.BlockCopy(data,0,b,48,data.Length);
   // Split frames to prove that partial TCP reads are handled.
   s.Write(b,0,5);s.Flush();s.Write(b,5,b.Length-5);}
  static void Serve(TcpListener listener,uint importStatus,byte secondClass,List<KeyValuePair<int,byte[]>> reports,bool auxiliaryFails,List<string> lamps){
   using(var client=listener.AcceptTcpClient())using(var s=client.GetStream()){
    client.NoDelay=true;var q=Take(s,40);Check(Get(q,0)==0x01118003&&Encoding.ASCII.GetString(q,8,3)=="3-2","import request");
    var head=new byte[8];Put(head,0,0x01110003);Put(head,4,importStatus);s.Write(head,0,8);if(importStatus!=0)return;
    var info=new byte[312];Encoding.ASCII.GetBytes("3-2",0,3,info,256);Put(info,288,3);Put(info,292,2);Put(info,296,1);info[300]=0x12;info[301]=0x34;info[302]=0xAB;info[303]=0xCD;s.Write(info,0,312);
    bool configured=false;var waiting=new Dictionary<int,uint>();int next=0;
    try{while(true){
     var h=Take(s,48);Check(Get(h,0)==1&&Get(h,8)==0x30002,"submit header");uint id=Get(h,4);int ep=(int)Get(h,16);
     if(ep==0){int type=h[40],request=h[41],value=h[42]|h[43]<<8,index=h[44],length=h[46]|h[47]<<8;
      if(type==0x80&&request==6)Reply(s,id,0,Config(secondClass).Take(length).ToArray());
      else if(type==0x81&&request==6)Reply(s,id,0,index==0?Keyboard:Consumer);
      else if(type==0x21&&request==9){Check(Get(h,12)==0&&Get(h,24)==length,"lamp transfer direction");var sent=Take(s,length);lamps.Add(value.ToString("X")+":"+index+":"+BitConverter.ToString(sent));var b=new byte[48];Put(b,0,3);Put(b,4,id);Put(b,24,(uint)length);s.Write(b,0,48);}
      else if(type==0&&request==9){configured=value==1;Reply(s,id,0,new byte[0]);}
      else Reply(s,id,request==0x0A?-32:0,new byte[0]); // SET_IDLE is optional and may stall
      continue;
     }
     Check(configured&&Get(h,12)==1,"interrupt transfer after configuration");
     if(ep==2&&auxiliaryFails){auxiliaryFails=false;Reply(s,id,-32,new byte[0]);waiting[2]=0;}else waiting[ep]=id;
     while(waiting.Count==2&&next<reports.Count){int target=reports[next].Key;uint t;if(!waiting.TryGetValue(target,out t))break;var data=reports[next++].Value;waiting.Remove(target);Reply(s,t,0,data);}
     if(next==reports.Count&&waiting.Count==2)return;
    }}catch(EndOfStreamException){}catch(IOException){}
   }
  }
  static List<string> Session(List<KeyValuePair<int,byte[]>> reports,out string error,uint importStatus=0,byte secondClass=3,bool auxiliaryFails=false,int product=0xABCD,List<string> lamps=null,List<Task<bool>> lampResults=null){
   var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var got=new List<string>();error=null;
   var server=Task.Run(()=>Serve(listener,importStatus,secondClass,reports,auxiliaryFails,lamps));
   try{using(var pad=new UsbIpPad()){pad.Import(((IPEndPoint)listener.LocalEndpoint).Port,"3-2",0x1234,product);pad.Open();pad.Run((code,ms)=>{got.Add(code);if(lampResults!=null)lampResults.Add(pad.SetLamp(got.Count==1));});}}
   catch(EndOfStreamException){error="EOF";}catch(IOException e){error=e.InnerException is SocketException?"EOF":e.Message;}
   Check(server.Wait(5000),"server finished");listener.Stop();return got;
  }
  static KeyValuePair<int,byte[]> Keys(params byte[] keys){var b=new byte[8];for(int i=0;i<keys.Length;i++)b[2+i]=keys[i];return new KeyValuePair<int,byte[]>(1,b);}
  static KeyValuePair<int,byte[]> Media(int usage){return new KeyValuePair<int,byte[]>(2,new byte[]{1,(byte)usage,(byte)(usage>>8)});}
  static string Refusal(List<DirectPad.Device> devices){try{DirectPad.Select(devices,@"USB\VID_1234&PID_ABCD\A");return null;}catch(IOException e){return e.Message;}}
  static DirectPad.Device Row(string id,string bus,string client=null){return new DirectPad.Device{InstanceId=id,BusId=bus,ClientIPAddress=client};}
  static void Identity(){
   Check(DirectPad.KeyboardId(@"\\?\HID#VID_1234&PID_ABCD&MI_00#7&1#{884b96c3}")==@"HID\VID_1234&PID_ABCD&MI_00\7&1","paired interface path");
   var pad=Row(@"USB\VID_1234&PID_ABCD\A","3-2");var other=Row(@"USB\VID_9999&PID_ABCD\A","3-4");
   Check(Refusal(new List<DirectPad.Device>{other,pad,Row(@"USB\VID_1234&PID_ABCD\B",null)})==null,"exact keypad selected");
   Check(Refusal(new List<DirectPad.Device>{other})=="PAD_MISSING"&&Refusal(new List<DirectPad.Device>{Row(pad.InstanceId,null)})=="PAD_MISSING","other keyboards are never selected");
   Check(Refusal(new List<DirectPad.Device>{pad,Row(@"USB\VID_1234&PID_ABCD\B","3-5")})=="AMBIGUOUS","two keypads of one model are refused");
   Check(Refusal(new List<DirectPad.Device>{Row(pad.InstanceId,"3-2","127.0.0.1")})=="BUSY","keypad in use is refused");
  }
  internal static void Run(){
   Identity();
   string error;var reports=new List<KeyValuePair<int,byte[]>>();var want=new List<string>();
   foreach(var pair in PadCodes.Scan){int u=pair.Key&0xFFFF;bool media=pair.Key>>16==12;
    if(media){reports.Add(Media(u));reports.Add(Media(0));}else{reports.Add(Keys((byte)u));reports.Add(Keys((byte)u));reports.Add(Keys());}want.Add(pair.Value);}
   Check(want.Distinct().Count()==23,"23 distinct physical codes");
   var got=Session(reports,out error);Check(error=="EOF"&&got.SequenceEqual(want),"every key fires once on release: "+error+" "+String.Join(",",got));
   got=Session(new List<KeyValuePair<int,byte[]>>{Keys(0x5D),Keys(0x5D,0x5C),Keys(1,1,1,1,1,1),Keys(0x5C),Keys(),Keys(4),Keys()},out error);
   Check(got.SequenceEqual(new[]{"S4C:0","S4B:0"}),"overlapping keys, rollover error and unrelated key: "+String.Join(",",got));
   got=Session(new List<KeyValuePair<int,byte[]>>{Keys(0x5D),Keys()},out error,0,3,true);Check(got.SequenceEqual(new[]{"S4C:0"}),"auxiliary interface failure keeps the keypad");
   var lamps=new List<string>();var results=new List<Task<bool>>();
   got=Session(new List<KeyValuePair<int,byte[]>>{Keys(0x5D),Keys(),Keys(0x5C),Keys(),Keys(0x5E),Keys(0x5E)},out error,0,3,false,0xABCD,lamps,results);
   Check(got.SequenceEqual(new[]{"S4C:0","S4B:0"})&&lamps.SequenceEqual(new[]{"200:0:01","200:0:00"})&&results.All(t=>t.IsCompleted&&t.Result),"lamp on and off between key reports: "+error+" "+String.Join(",",lamps));
   Check(!HidLayout.Parse(Consumer).HasLamp,"no lamp on the media interface");
   var numbered=HidLayout.Parse(new byte[]{5,1,9,6,0xA1,1,0x85,3,5,8,0x19,1,0x29,3,0x75,1,0x95,3,0x91,2,0x95,5,0x91,1,0xC0});Check(numbered.HasLamp&&numbered.LampId==3&&numbered.LampReport(true).SequenceEqual(new byte[]{3,1}),"numbered lamp report");
   Session(new List<KeyValuePair<int,byte[]>>(),out error,1);Check(error=="IMPORT_REFUSED","busy device is refused: "+error);
   Session(new List<KeyValuePair<int,byte[]>>(),out error,0,8);Check(error=="SHARED_USB","composite storage device is refused: "+error);
   Session(new List<KeyValuePair<int,byte[]>>(),out error,0,3,false,0x1111);Check(error=="IDENTITY_CHANGED","wrong model is refused: "+error);
  }
 }
}
