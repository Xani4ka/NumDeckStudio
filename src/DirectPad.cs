// Reads one paired keypad from the local usbipd-win service, without WSL and without a driver of its own.
// While the TCP connection is open Windows does not see the keypad; closing it, even by a crash, returns the device.
// Messages match the WSL reader: READY 1, then RELEASE <scan code> <held ms>. Other keys are never reported.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NumDeck {
 internal static class PadCodes {
  // HID usage (page << 16 | id) to the scan code names used by saved key maps.
  internal static readonly Dictionary<int,string> Scan=new Dictionary<int,string>{
   {0x70053,"S45:2"},{0x70054,"S35:2"},{0x70055,"S37:0"},{0x70056,"S4A:0"},{0x70057,"S4E:0"},{0x70058,"S1C:2"},
   {0x70059,"S4F:0"},{0x7005A,"S50:0"},{0x7005B,"S51:0"},{0x7005C,"S4B:0"},{0x7005D,"S4C:0"},{0x7005E,"S4D:0"},
   {0x7005F,"S47:0"},{0x70060,"S48:0"},{0x70061,"S49:0"},{0x70062,"S52:0"},{0x70063,"S53:0"},{0x70085,"S53:0"},
   {0x70028,"S1C:2"},{0x7002A,"S0E:0"},{0x7002B,"S0F:0"},{0x7002C,"S39:0"},{0x7004A,"S47:2"},
   {0xC018A,"S6C:2"},{0xC0192,"S21:2"},{0xC0223,"S47:2"}};
  internal static bool IsDigit(int usage){return usage>=0x70059&&usage<=0x70062;}
 }

 // The subset of HID report descriptors needed for keys: variable bits and usage arrays.
 internal sealed class HidLayout {
  sealed class Field {internal int Id,Bit,Size,Count,Page,Min,Max,LogicalMin;internal bool Array;internal int[] Usages;
   internal int Usage(int index){if(Usages.Length>0)return Usages[Math.Min(index,Usages.Length-1)];int u=Min+index;return u>Max?0:u;}}
  sealed class Globals {internal int Page,Size,Count,Id,LogicalMin;internal Globals Copy(){return (Globals)MemberwiseClone();}}
  readonly List<Field> fields=new List<Field>();bool numbered;int lampId,lampBit=-1;readonly Dictionary<int,int> output=new Dictionary<int,int>();
  internal bool HasLamp {get{return lampBit>=0;}}
  internal int LampId {get{return lampId;}}
  // Output report that sets only the Num Lock lamp.
  internal byte[] LampReport(bool on){int at=numbered?1:0;var r=new byte[at+(output[lampId]+7)/8];if(numbered)r[0]=(byte)lampId;if(on)r[at+lampBit/8]|=(byte)(1<<(lampBit%8));return r;}
  internal bool HasDigits {get{return fields.Any(f=>Enumerable.Range(0,f.Array&&f.Usages.Length==0?Math.Max(0,Math.Min(1024,f.Max-f.Min+1)):f.Array?f.Usages.Length:f.Count).Any(i=>PadCodes.IsDigit(f.Usage(i))));}}
  internal bool HasKeys {get{return fields.Count>0;}}
  internal static HidLayout Parse(byte[] d){
   var result=new HidLayout();var g=new Globals();var stack=new Stack<Globals>();var usages=new List<int>();int min=0,max=0;var bits=new Dictionary<int,int>();
   for(int i=0;i<d.Length;){
    int head=d[i++];if(head==0xFE){if(i>=d.Length)break;i+=2+d[i];continue;}
    int n=head&3;if(n==3)n=4;if(i+n>d.Length)throw new InvalidDataException("HID descriptor");
    uint raw=0;for(int b=0;b<n;b++)raw|=(uint)d[i+b]<<(8*b);i+=n;
    int signed=n==1?(sbyte)raw:n==2?(short)raw:(int)raw;int full=n==4?(int)raw:g.Page<<16|(int)raw;
    switch(head&0xFC){
     case 0x04:g.Page=(int)raw&0xFFFF;break;
     case 0x14:g.LogicalMin=signed;break;
     case 0x74:g.Size=(int)raw;break;
     case 0x94:g.Count=(int)raw;break;
     case 0x84:g.Id=(int)raw;result.numbered=true;break;
     case 0xA4:stack.Push(g.Copy());break;
     case 0xB4:if(stack.Count>0)g=stack.Pop();break;
     case 0x08:usages.Add(full);break;
     case 0x18:min=full;break;
     case 0x28:max=full;break;
     case 0x80:
      if(g.Size<0||g.Size>32||g.Count<0||g.Count>4096)throw new InvalidDataException("HID field");
      int at;bits.TryGetValue(g.Id,out at);
      if((raw&1)==0&&(g.Page==7||g.Page==12)&&g.Size>0)result.fields.Add(new Field{Id=g.Id,Bit=at,Size=g.Size,Count=g.Count,Page=g.Page,Min=min,Max=max,LogicalMin=g.LogicalMin,Array=(raw&2)==0,Usages=usages.ToArray()});
      bits[g.Id]=at+g.Size*g.Count;usages.Clear();min=max=0;break;
     case 0x90:
      if(g.Size<0||g.Size>32||g.Count<0||g.Count>4096)throw new InvalidDataException("HID field");
      int from;result.output.TryGetValue(g.Id,out from);
      if((raw&3)==2&&g.Size==1&&!result.HasLamp){int lamp=usages.Count>0?usages.IndexOf(0x80001):min<=0x80001&&max>=0x80001?0x80001-min:-1;if(lamp>=0&&lamp<g.Count){result.lampId=g.Id;result.lampBit=from+lamp;}}
      result.output[g.Id]=from+g.Size*g.Count;usages.Clear();min=max=0;break;
     case 0xB0:case 0xA0:case 0xC0:usages.Clear();min=max=0;break;
    }
   }
   return result;
  }
  static int Value(byte[] r,int bit,int size){long v=0;for(int i=0;i<size;i++){int p=bit+i;if(p/8>=r.Length)return 0;if((r[p/8]>>(p%8)&1)!=0)v|=1L<<i;}return (int)v;}
  // Updates only the keys described by this report. Returns false for keyboard overflow, whose contents are unknown.
  internal bool Read(byte[] report,Dictionary<int,HashSet<int>> down){
   int id=0,start=0;if(numbered){if(report.Length==0)return false;id=report[0];start=8;}
   var now=new HashSet<int>();bool known=false;
   foreach(var f in fields.Where(x=>x.Id==id)){known=true;
    for(int i=0;i<f.Count;i++){int v=Value(report,start+f.Bit+i*f.Size,f.Size);
     if(!f.Array){if(v!=0)now.Add(f.Usage(i));continue;}
     int index=v-f.LogicalMin;if(index<0)continue;int usage=f.Usages.Length>0?(index<f.Usages.Length?f.Usages[index]:0):f.Usage(index);
     if(usage>=0x70001&&usage<=0x70003)return false;if((usage&0xFFFF)!=0)now.Add(usage);
    }
   }
   if(known)down[id]=now;return known;
  }
 }

 internal sealed class UsbIpPad:IDisposable {
  sealed class Endpoint {internal int Interface,Address,Packet,Interval,ReportLength;internal bool Boot;internal HidLayout Layout;internal readonly Dictionary<int,HashSet<int>> Down=new Dictionary<int,HashSet<int>>();internal HashSet<int> Last=new HashSet<int>();}
  readonly TcpClient tcp=new TcpClient();NetworkStream stream;uint sequence,device;
  readonly Dictionary<uint,Endpoint> pending=new Dictionary<uint,Endpoint>();
  // Lamp commands come from other threads while Run is reading.
  readonly object gate=new object();readonly Dictionary<uint,TaskCompletionSource<bool>> lamps=new Dictionary<uint,TaskCompletionSource<bool>>();Endpoint lampPad;
  static void Put(byte[] b,int at,uint v){b[at]=(byte)(v>>24);b[at+1]=(byte)(v>>16);b[at+2]=(byte)(v>>8);b[at+3]=(byte)v;}
  static uint Get(byte[] b,int at){return (uint)(b[at]<<24|b[at+1]<<16|b[at+2]<<8|b[at+3]);}
  byte[] Take(int count){var b=new byte[count];int n=0;while(n<count){int r=stream.Read(b,n,count-n);if(r==0)throw new EndOfStreamException();n+=r;}return b;}
  internal void Import(int port,string bus,int vendor,int product){
   tcp.NoDelay=true;if(!tcp.ConnectAsync(IPAddress.Loopback,port).Wait(3000))throw new IOException("NO_SERVICE");
   stream=tcp.GetStream();stream.ReadTimeout=10000;stream.WriteTimeout=5000;
   var q=new byte[40];Put(q,0,0x01118003);Encoding.ASCII.GetBytes(bus,0,bus.Length,q,8);stream.Write(q,0,q.Length);
   var head=Take(8);if((Get(head,0)&0xFFFF)!=3||Get(head,4)!=0)throw new IOException("IMPORT_REFUSED");
   var info=Take(312);string got=Encoding.ASCII.GetString(info,256,32).TrimEnd('\0');
   if(got!=bus||(info[300]<<8|info[301])!=vendor||(info[302]<<8|info[303])!=product)throw new IOException("IDENTITY_CHANGED");
   device=Get(info,288)<<16|Get(info,292)&0xFFFF;
  }
  uint Submit(int endpoint,bool input,int length,int interval,byte[] setup,byte[] data=null){
   var b=new byte[48+(data==null?0:data.Length)];uint id=++sequence;Put(b,0,1);Put(b,4,id);Put(b,8,device);Put(b,12,input?1u:0u);Put(b,16,(uint)(endpoint&15));
   Put(b,24,(uint)length);Put(b,36,(uint)interval);if(setup!=null)Buffer.BlockCopy(setup,0,b,40,8);if(data!=null)Buffer.BlockCopy(data,0,b,48,data.Length);
   stream.Write(b,0,b.Length);return id;
  }
  byte[] Reply(out uint id,out int status){
   var h=Take(48);if(Get(h,0)!=3)throw new IOException("BAD_FRAME");id=Get(h,4);status=(int)Get(h,20);int n=(int)Get(h,24);
   TaskCompletionSource<bool> lamp;lock(gate){if(lamps.TryGetValue(id,out lamp))lamps.Remove(id);}
   // An OUT reply reports the sent length but carries no data.
   if(lamp!=null){lamp.TrySetResult(status==0);return null;}
   if(n<0||n>65536)throw new IOException("BAD_FRAME");return n==0?new byte[0]:Take(n);
  }
  byte[] Control(int type,int request,int value,int index,int length,bool optional=false){
   bool input=(type&0x80)!=0;uint want=Submit(0,input,length,0,new[]{(byte)type,(byte)request,(byte)value,(byte)(value>>8),(byte)index,(byte)(index>>8),(byte)length,(byte)(length>>8)});
   // OUT requests used here carry no data, so a reply payload exists only for IN.
   var h=Take(48);if(Get(h,0)!=3||Get(h,4)!=want)throw new IOException("BAD_FRAME");int status=(int)Get(h,20),n=(int)Get(h,24);
   if(n<0||n>65536)throw new IOException("BAD_FRAME");var data=input&&n>0?Take(n):new byte[0];
   if(status!=0&&!optional)throw new IOException("USB_REQUEST");return data;
  }
  internal void Open(){
   var first=Control(0x80,6,0x200,0,9);if(first.Length<9)throw new IOException("USB_REQUEST");int total=first[2]|first[3]<<8;
   var cfg=Control(0x80,6,0x200,0,total);if(cfg.Length<total)throw new IOException("USB_REQUEST");
   var found=new List<Endpoint>();int iface=-1,alternate=0,reportLength=0;bool hid=false,boot=false;
   for(int i=0;i+1<cfg.Length&&cfg[i]>=2&&i+cfg[i]<=cfg.Length;i+=cfg[i]){
    if(cfg[i+1]==4&&cfg[i]>=9){iface=cfg[i+2];alternate=cfg[i+3];hid=cfg[i+5]==3;boot=cfg[i+6]==1;reportLength=0;if(!hid)throw new IOException("SHARED_USB");if(boot&&cfg[i+7]==2)throw new IOException("SHARED_USB");}
    else if(cfg[i+1]==0x21&&hid&&cfg[i]>=9)reportLength=cfg[i+7]|cfg[i+8]<<8;
    else if(cfg[i+1]==5&&cfg[i]>=7&&hid&&alternate==0&&(cfg[i+2]&0x80)!=0&&(cfg[i+3]&3)==3)found.Add(new Endpoint{Interface=iface,Address=cfg[i+2],Packet=(cfg[i+4]|cfg[i+5]<<8)&0x7FF,Interval=cfg[i+6],ReportLength=reportLength,Boot=boot});
   }
   Control(0,9,cfg[5],0,0);
   foreach(var e in found){
    if(e.ReportLength==0||e.Packet==0)continue;
    if(e.Boot)Control(0x21,0x0B,1,e.Interface,0,true);Control(0x21,0x0A,0,e.Interface,0,true);
    e.Layout=HidLayout.Parse(Control(0x81,6,0x2200,e.Interface,e.ReportLength));
   }
   var usable=found.Where(e=>e.Layout!=null&&e.Layout.HasKeys).ToList();
   if(usable.Count(e=>e.Layout.HasDigits)!=1)throw new IOException("NO_KEYPAD");
   lampPad=usable.FirstOrDefault(e=>e.Layout.HasDigits&&e.Layout.HasLamp);
   foreach(var e in usable)Listen(e);
  }
  // Completes with false if the keypad has no lamp, refuses the command or disconnects.
  internal Task<bool> SetLamp(bool on){
   var done=new TaskCompletionSource<bool>();if(lampPad==null){done.SetResult(false);return done.Task;}
   var data=lampPad.Layout.LampReport(on);
   try{lock(gate){
    if(closed){done.SetResult(false);return done.Task;}
    lamps.Add(Submit(0,false,data.Length,0,new byte[]{0x21,9,(byte)lampPad.Layout.LampId,2,(byte)lampPad.Interface,0,(byte)data.Length,0},data),done);
   }}catch(IOException){done.TrySetResult(false);}catch(ObjectDisposedException){done.TrySetResult(false);}
   return done.Task;
  }
  void Listen(Endpoint e){lock(gate)pending.Add(Submit(e.Address,true,e.Packet,e.Interval,null),e);}
  // Blocks until the connection ends. A lost auxiliary interface does not stop the keypad.
  internal void Run(Action<string,long> release){
   stream.ReadTimeout=Timeout.Infinite;var clock=Stopwatch.StartNew();var started=new Dictionary<int,long>();
   while(true){
    uint id;int status;var data=Reply(out id,out status);if(data==null)continue;Endpoint e;if(!pending.TryGetValue(id,out e))throw new IOException("BAD_FRAME");pending.Remove(id);
    if(status!=0){if(e.Layout.HasDigits)throw new IOException("READER_DISCONNECTED");continue;}
    if(data.Length>0&&e.Layout.Read(data,e.Down)){
     var now=new HashSet<int>(e.Down.Values.SelectMany(x=>x));long ms=clock.ElapsedMilliseconds;
     foreach(int u in now)if(!e.Last.Contains(u))started[u]=ms;
     var released=e.Last.Where(u=>!now.Contains(u)).ToArray();e.Last=now;Listen(e);
     foreach(int u in released){long at;string code;if(started.TryGetValue(u,out at)&&PadCodes.Scan.TryGetValue(u,out code))release(code,Math.Min(60000,ms-at));started.Remove(u);}
    }else Listen(e);
   }
  }
  bool closed;
  public void Dispose(){
   tcp.Close();TaskCompletionSource<bool>[] left;lock(gate){closed=true;left=lamps.Values.ToArray();lamps.Clear();}
   foreach(var lamp in left)lamp.TrySetResult(false);
  }
 }

 // Finds the paired keypad and streams its keys. The same identity rules as Start-ExclusivePad.ps1 apply.
 internal static class DirectPad {
  [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node,string id,uint flags);
  [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent,uint node,uint flags);
  [DllImport("cfgmgr32.dll")] static extern int CM_Get_Child(out uint child,uint node,uint flags);
  [DllImport("cfgmgr32.dll")] static extern int CM_Get_Sibling(out uint sibling,uint node,uint flags);
  [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_IDW(uint node,StringBuilder buffer,int length,uint flags);
  [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_DevNode_Registry_PropertyW(uint node,uint property,out uint type,StringBuilder buffer,ref uint bytes,uint flags);
  internal sealed class Device {public string InstanceId {get;set;}public string BusId {get;set;}public string ClientIPAddress {get;set;}public string PersistedGuid {get;set;}}
  sealed class UsbList {public List<Device> Devices {get;set;}}
  static readonly string Usbipd=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"usbipd-win\usbipd.exe");
  static readonly Regex UsbId=new Regex(@"^USB\\VID_([A-F0-9]{4})&PID_([A-F0-9]{4})\\[^\\]+$",RegexOptions.IgnoreCase);
  static IOException Fail(string code){return new IOException(code);}
  static string Class(uint node){uint type,bytes=1024;var b=new StringBuilder(512);return CM_Get_DevNode_Registry_PropertyW(node,8,out type,b,ref bytes,0)==0?b.ToString():null;}
  internal static string KeyboardId(string path){
   var m=Regex.Match(path??"",@"^\\\\\?\\(HID)#([^#]+)#([^#]+)#\{[^}]+\}$",RegexOptions.IgnoreCase);
   if(!m.Success)throw Fail("IDENTITY_CHANGED");return m.Groups[1].Value+"\\"+m.Groups[2].Value+"\\"+m.Groups[3].Value;
  }
  // usbipd transfers the whole USB parent, so anything besides the paired keyboard and plain HID collections is refused.
  static void RequireDedicated(uint root,uint paired){
   var queue=new Queue<uint>();queue.Enqueue(root);bool found=false;int visited=0;
   while(queue.Count>0){
    uint node;int result=CM_Get_Child(out node,queue.Dequeue(),0);
    while(result==0){
     if(++visited>128)throw Fail("AMBIGUOUS");string kind=Class(node);if(String.IsNullOrEmpty(kind))throw Fail("AMBIGUOUS");
     if(node==paired&&kind=="Keyboard")found=true;else if(kind!="HIDClass")throw Fail("SHARED_USB");
     queue.Enqueue(node);uint next;result=CM_Get_Sibling(out next,node,0);node=next;
    }
    if(result!=0x0D)throw Fail("AMBIGUOUS");
   }
   if(!found)throw Fail("IDENTITY_CHANGED");
  }
  static string UsbParent(string keyboard){
   uint node;if(CM_Locate_DevNodeW(out node,keyboard,0)!=0)throw Fail("PAD_MISSING");
   uint paired=node;if(Class(node)!="Keyboard")throw Fail("AMBIGUOUS");
   for(int depth=0;depth<8;depth++){
    uint parent;if(CM_Get_Parent(out parent,node,0)!=0)break;
    var b=new StringBuilder(512);if(CM_Get_Device_IDW(parent,b,b.Capacity,0)!=0)break;node=parent;string id=b.ToString();
    if(id.StartsWith(@"USB\ROOT_HUB",StringComparison.OrdinalIgnoreCase))break;
    if(UsbId.IsMatch(id)){RequireDedicated(node,paired);return id;}
   }
   throw Fail("AMBIGUOUS");
  }
  static List<Device> UsbState(){
   var info=new ProcessStartInfo(Usbipd,"state"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
   using(var child=Process.Start(info)){string text=child.StandardOutput.ReadToEnd();child.WaitForExit();
    if(child.ExitCode!=0)throw Fail("USB_STATE");var list=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<UsbList>(text);
    if(list==null||list.Devices==null)throw Fail("USB_STATE");return list.Devices;}
  }
  internal static Device Select(List<Device> devices,string usb){
   string model=usb.Substring(0,usb.LastIndexOf('\\')+1);
   var same=devices.Where(d=>d.InstanceId!=null&&d.InstanceId.StartsWith(model,StringComparison.OrdinalIgnoreCase)).ToList();
   var exact=same.Where(d=>String.Equals(d.InstanceId,usb,StringComparison.OrdinalIgnoreCase)).ToList();
   if(exact.Count!=1||!Regex.IsMatch(exact[0].BusId??"",@"^\d+-\d+$"))throw Fail("PAD_MISSING");
   // Remembered but unplugged devices of the same model have no bus and cannot be confused with this one.
   if(same.Count(d=>!String.IsNullOrEmpty(d.BusId))!=1||devices.Count(d=>d.BusId==exact[0].BusId)!=1)throw Fail("AMBIGUOUS");
   if(!String.IsNullOrEmpty(exact[0].ClientIPAddress))throw Fail("BUSY");
   return exact[0];
  }
  static Device Find(string keyboard,WaitHandle stop,out string usb){
   // After another session ends, Windows needs a moment to show the keypad again.
   var clock=Stopwatch.StartNew();
   while(true){
    try{usb=UsbParent(keyboard);return Select(UsbState(),usb);}
    catch(IOException e){if(!(e.Message=="PAD_MISSING"&&clock.ElapsedMilliseconds<8000||e.Message=="BUSY"&&clock.ElapsedMilliseconds<3000))throw;}
    if(stop.WaitOne(250))throw new OperationCanceledException();
   }
  }
  static Device Confirm(string keyboard,string usb,string bus){
   if(!String.Equals(UsbParent(keyboard),usb,StringComparison.OrdinalIgnoreCase))throw Fail("IDENTITY_CHANGED");
   var row=Select(UsbState(),usb);if(row.BusId!=bus)throw Fail("IDENTITY_CHANGED");return row;
  }
  static void Bind(string bus){
   try{using(var child=Process.Start(new ProcessStartInfo(Usbipd,"bind --busid "+bus){UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden})){child.WaitForExit();if(child.ExitCode!=0)throw Fail("BIND_FAILED");}}
   catch(System.ComponentModel.Win32Exception){throw Fail("BIND_FAILED");}
  }
  // Blocks a worker thread until stop is signalled or the connection ends. Returns null after a requested stop.
  internal static string Run(string path,bool allowBind,WaitHandle stop,Action<string> line,Action<string> log,Action<Func<bool,Task<bool>>> lamp){
   try{
    if(!File.Exists(Usbipd))throw Fail("NO_USBIPD");
    string keyboard=KeyboardId(path),usb;var row=Find(keyboard,stop,out usb);
    if(String.IsNullOrEmpty(row.PersistedGuid)){
     if(!allowBind)throw Fail("BIND_REQUIRED");Bind(row.BusId);row=Confirm(keyboard,usb,row.BusId);
     if(String.IsNullOrEmpty(row.PersistedGuid))throw Fail("IDENTITY_CHANGED");
    }
    if(stop.WaitOne(0))return null;
    var m=UsbId.Match(usb);var hex=System.Globalization.NumberStyles.AllowHexSpecifier;var culture=System.Globalization.CultureInfo.InvariantCulture;
    using(var pad=new UsbIpPad()){
     var wait=ThreadPool.RegisterWaitForSingleObject(stop,(o,late)=>pad.Dispose(),null,Timeout.Infinite,true);
     try{
      pad.Import(3240,row.BusId,Int32.Parse(m.Groups[1].Value,hex,culture),Int32.Parse(m.Groups[2].Value,hex,culture));
      // The bus number could be reused between the check and the import.
      var taken=UsbState().Where(d=>d.BusId==row.BusId).ToList();
      if(taken.Count!=1||!String.Equals(taken[0].InstanceId,usb,StringComparison.OrdinalIgnoreCase)||taken[0].PersistedGuid!=row.PersistedGuid)throw Fail("IDENTITY_CHANGED");
      pad.Open();lamp(pad.SetLamp);line("READY 1");pad.Run((code,ms)=>line("RELEASE "+code+" "+ms));
     }finally{wait.Unregister(null);}
    }
    return "READER_DISCONNECTED";
   }catch(Exception e){
    if(stop.WaitOne(0))return null;
    var x=e is AggregateException&&e.InnerException!=null?e.InnerException:e;
    if(x is SocketException)return "NO_SERVICE";if(Regex.IsMatch(x.Message,"^[A-Z_]{2,30}$"))return x.Message;
    log(x.Message);return "READER_DISCONNECTED";
   }
  }
 }
}
