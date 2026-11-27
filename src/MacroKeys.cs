using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace NumDeck {
 internal static class MacroKeys {
  internal const uint Extended=1, Up=2, Unicode=4;
  [StructLayout(LayoutKind.Sequential)] internal struct Input {public uint Type; public Payload Data;}
  [StructLayout(LayoutKind.Explicit)] internal struct Payload {
   [FieldOffset(0)] public Keyboard K;
   [FieldOffset(0)] public Mouse M; // INPUT's union has the size of its largest member.
  }
  [StructLayout(LayoutKind.Sequential)] internal struct Keyboard {public ushort Vk,Scan; public uint Flags,Time; public UIntPtr Extra;}
  [StructLayout(LayoutKind.Sequential)] internal struct Mouse {public int X,Y; public uint Data,Flags,Time; public UIntPtr Extra;}
  [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint size,[In] Input[] inputs,int inputSize);
  [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
  // Logical token only: keypad Return shares VK_RETURN but has the E0 prefix.
  internal const ushort NumEnter=0x10D;
  static readonly int[] NavVk={0x24,0x26,0x21,0x25,0x0C,0x27,0x23,0x28,0x22,0x2D,0x2E};
  static readonly int[] NavScan={71,72,73,75,76,77,79,80,81,82,83};
  static readonly string[] NavName={"NumHome","NumUp","NumPageUp","NumLeft","NumClear","NumRight","NumEnd","NumDown","NumPageDown","NumInsert","NumDelete"};
  static readonly Dictionary<string,ushort> Modifiers=new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase) {
   {"LeftCtrl",0xA2},{"RightCtrl",0xA3},{"LeftShift",0xA0},{"RightShift",0xA1},
   {"LeftAlt",0xA4},{"RightAlt",0xA5},{"LeftWin",0x5B},{"RightWin",0x5C},
   {"LCtrl",0xA2},{"RCtrl",0xA3},{"LShift",0xA0},{"RShift",0xA1},{"LAlt",0xA4},{"RAlt",0xA5},{"LWin",0x5B},{"RWin",0x5C},
   {"Ctrl",0xA2},{"Control",0xA2},{"Alt",0xA4},{"Shift",0xA0},{"Win",0x5B},{"Windows",0x5B} };
  static readonly Dictionary<string,ushort> Names=new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase) {
   {"Enter",0x0D},{"Tab",9},{"Space",0x20},{"Esc",0x1B},{"Escape",0x1B},{"Backspace",8},
   {"Delete",0x2E},{"Del",0x2E},{"Insert",0x2D},{"Home",0x24},{"End",0x23},{"PageUp",0x21},{"PageDown",0x22},
   {"Left",0x25},{"Up",0x26},{"Right",0x27},{"Down",0x28},{"PrintScreen",0x2C},
   {"Semicolon",0xBA},{"Equals",0xBB},{"Comma",0xBC},{"Minus",0xBD},{"Period",0xBE},{"Slash",0xBF},{"Grave",0xC0},{"OpenBracket",0xDB},{"Backslash",0xDC},{"CloseBracket",0xDD},{"Quote",0xDE},
   {"CapsLock",0x14},{"NumLock",0x90},{"ScrollLock",0x91},{"Pause",0x13},{"Menu",0x5D},{"Clear",0x0C},{"Help",0x2F},
   {"VolumeMute",0xAD},{"VolumeDown",0xAE},{"VolumeUp",0xAF},{"MediaNext",0xB0},{"MediaPrevious",0xB1},{"MediaStop",0xB2},{"MediaPlayPause",0xB3},
   {"BrowserBack",0xA6},{"BrowserForward",0xA7},{"BrowserRefresh",0xA8},{"BrowserStop",0xA9},{"BrowserSearch",0xAA},{"BrowserFavorites",0xAB},{"BrowserHome",0xAC},
   {"LaunchMail",0xB4},{"LaunchMedia",0xB5},{"LaunchApp1",0xB6},{"LaunchApp2",0xB7},{"Oem102",0xE2},{"NumSeparator",0x6C},{"NumEnter",NumEnter},
   {"NumAdd",0x6B},{"NumSubtract",0x6D},{"NumMultiply",0x6A},{"NumDivide",0x6F},{"NumDecimal",0x6E} };
  internal static bool IsModifier(ushort vk){return Modifiers.ContainsValue(vk);}
  static ushort KeyCode(string token) {
   ushort code;
   int nav=Array.FindIndex(NavName,name=>String.Equals(name,token,StringComparison.OrdinalIgnoreCase));if(nav>=0)return (ushort)(0x200+nav);
   if(Names.TryGetValue(token,out code))return code;
   if(token.Length==1) {
    char ch=Char.ToUpperInvariant(token[0]);
    if((ch>='A'&&ch<='Z')||(ch>='0'&&ch<='9'))return ch;
   }
   int n;
   if(token.Length>=2 && (token[0]=='F'||token[0]=='f') && Int32.TryParse(token.Substring(1),out n) && n>=1&&n<=24)return (ushort)(0x6F+n);
   if(token.Length==4 && token.StartsWith("Num",StringComparison.OrdinalIgnoreCase)&&token[3]>='0'&&token[3]<='9')return (ushort)(0x60+token[3]-'0');
   return 0;
  }
  internal static bool TryParse(string value,bool single,out ushort[] keys) {
   keys=null; if(String.IsNullOrWhiteSpace(value))return false;
   string[] parts=value.Split('+').Select(s=>s.Trim()).ToArray();
   if(single?parts.Length!=1:parts.Length>16)return false;
   var sequence=new List<ushort>();
   foreach(var part in parts){ushort code;if(!Modifiers.TryGetValue(part,out code))code=KeyCode(part);if(code==0||sequence.Contains(code))return false;sequence.Add(code);}
   keys=sequence.OrderBy(code=>IsModifier(code)?0:1).ToArray();return true;
  }
  internal static bool TrySequence(string value,out List<ushort[]> chords) {
   chords=new List<ushort[]>();if(String.IsNullOrWhiteSpace(value))return false;
   var parts=value.Split(';');if(parts.Length>32)return false;
   foreach(var part in parts){ushort[] keys;if(!TryParse(part,false,out keys))return false;chords.Add(keys);}return true;
  }
  internal static async Task SendSequenceAsync(string value,CancellationToken token,Action verifyInput,Action<Input[]> send) {
   List<ushort[]> chords;if(!TrySequence(value,out chords))throw new InvalidOperationException(Loc.T("Проверь сочетания клавиш."));
   for(int i=0;i<chords.Count;i++) {
    token.ThrowIfCancellationRequested();
    var events=Chord(chords[i]);
    verifyInput();send(events);
    if(i+1<chords.Count)await Task.Delay(80,token);
   }
  }
  internal static string RecordedName(int vk,int scan,bool extended) {
   // WM_KEYDOWN may report generic modifier VKs; use the physical message bits.
   int nav=Array.IndexOf(NavScan,scan);if(!extended&&nav>=0&&NavVk[nav]==vk)return NavName[nav];
   switch(vk){
    case 0x10: return scan==0x36?"RightShift":scan==0x2A?"LeftShift":null;
    case 0x11: return extended?"RightCtrl":"LeftCtrl";
    case 0x12: return extended?"RightAlt":"LeftAlt";
    case 0xA0:return "LeftShift";case 0xA1:return "RightShift";
    case 0xA2:return "LeftCtrl";case 0xA3:return "RightCtrl";
    case 0xA4:return "LeftAlt";case 0xA5:return "RightAlt";
    case 0x5B:return "LeftWin";case 0x5C:return "RightWin";
    case 0x0D:return extended?"NumEnter":"Enter";
   }
   if(vk>=0x70&&vk<=0x87)return "F"+(vk-0x6F);
   if(vk>=0x60&&vk<=0x69)return "Num"+(vk-0x60);
   if((vk>=0x41&&vk<=0x5A)||(vk>=0x30&&vk<=0x39))return ((char)vk).ToString();
   return Names.FirstOrDefault(p=>p.Value==vk).Key;
  }
  static Input Event(ushort vk,ushort scan,uint flags) {return new Input {Type=1,Data=new Payload {K=new Keyboard {Vk=vk,Scan=scan,Flags=flags}}};}
  static bool IsExtended(ushort vk) {return (vk>=0x21&&vk<=0x28)||vk==0x2C||vk==0x2D||vk==0x2E||(vk>=0x5B&&vk<=0x5D)||vk==0x90||vk==0x6F||vk==0xA3||vk==0xA5||(vk>=0xA6&&vk<=0xB7);}
  static Input KeyEvent(ushort key,uint direction){
   int nav=key-0x200;if(nav>=0&&nav<NavScan.Length)return Event(0,(ushort)NavScan[nav],0x08|direction);
   if(key==NumEnter)return Event(0x0D,0x1C,Extended|direction);
   ushort scan=key==0xA1?(ushort)0x36:key==0xA0?(ushort)0x2A:key==0xA2||key==0xA3?(ushort)0x1D:key==0xA4||key==0xA5?(ushort)0x38:(ushort)0;
   return Event(key,scan,direction|(IsExtended(key)?Extended:0));
  }
  internal static Input[] Chord(ushort[] keys) {
   var output=new List<Input>();
   foreach(var key in keys)output.Add(KeyEvent(key,0));
   for(int i=keys.Length-1;i>=0;i--)output.Add(KeyEvent(keys[i],Up));
   return output.ToArray();
  }
  internal static Input[] TextEvents(string value) {
   var output=new List<Input>();
   foreach(char ch in value.Replace("\r\n","\n").Replace('\r','\n')) {
    if(ch=='\n')output.AddRange(Chord(new ushort[]{0x0D}));
    else if(ch=='\t')output.AddRange(Chord(new ushort[]{0x09}));
    else {output.Add(Event(0,ch,Unicode));output.Add(Event(0,ch,Unicode|Up));}
   }
   return output.ToArray();
  }
  internal static bool AcceptTarget(IntPtr candidate,uint self) {uint process=0;return candidate!=IntPtr.Zero&&GetWindowThreadProcessId(candidate,out process)!=0&&process!=self;}
  internal static bool ModifiersReleased() {return new[]{0x10,0x11,0x12,0x5B,0x5C}.All(key=>(GetAsyncKeyState(key)&0x8000)==0);}
  internal static void Send(Input[] events) {
   if(events.Length==0)return;
   var size=Marshal.SizeOf(typeof(Input));
   uint count=SendInput((uint)events.Length,events,size);
   if(count!=(uint)events.Length) {
    // Best-effort release any keys Windows accepted before an incomplete send.
    var released=new List<Input>();
    for(int i=(int)count-1;i>=0;i--)if((events[i].Data.K.Flags&Up)==0 && !events.Skip(i+1).Take((int)count-i-1).Any(e=>(e.Data.K.Flags&Up)!=0&&e.Data.K.Vk==events[i].Data.K.Vk&&e.Data.K.Scan==events[i].Data.K.Scan&&(e.Data.K.Flags&~Up)==(events[i].Data.K.Flags&~Up))) {
     var k=events[i].Data.K;released.Add(Event(k.Vk,k.Scan,k.Flags|Up));
    }
    if(released.Count>0)SendInput((uint)released.Count,released.ToArray(),size);
    throw new InvalidOperationException(Loc.T("Windows не приняла весь ввод. Проверь фокус и уровень доступа целевого окна."));
   }
  }
 }
}

