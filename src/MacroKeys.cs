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
  static readonly Dictionary<string,ushort> Modifiers=new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase) {
   {"Ctrl",0xA2},{"Control",0xA2},{"Alt",0xA4},{"Shift",0xA0},{"Win",0x5B},{"Windows",0x5B} };
  static readonly Dictionary<string,ushort> Names=new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase) {
   {"Enter",0x0D},{"Tab",9},{"Space",0x20},{"Esc",0x1B},{"Escape",0x1B},{"Backspace",8},
   {"Delete",0x2E},{"Del",0x2E},{"Insert",0x2D},{"Home",0x24},{"End",0x23},{"PageUp",0x21},{"PageDown",0x22},
   {"Left",0x25},{"Up",0x26},{"Right",0x27},{"Down",0x28},{"PrintScreen",0x2C},
   {"Semicolon",0xBA},{"Equals",0xBB},{"Comma",0xBC},{"Minus",0xBD},{"Period",0xBE},{"Slash",0xBF},{"Grave",0xC0},{"OpenBracket",0xDB},{"Backslash",0xDC},{"CloseBracket",0xDD},{"Quote",0xDE},
   {"NumAdd",0x6B},{"NumSubtract",0x6D},{"NumMultiply",0x6A},{"NumDivide",0x6F},{"NumDecimal",0x6E} };
  static ushort KeyCode(string token) {
   ushort code;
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
   keys=sequence.OrderBy(code=>Modifiers.ContainsValue(code)?0:1).ToArray();return true;
  }
  internal static bool TrySequence(string value,out List<ushort[]> chords) {
   chords=new List<ushort[]>();if(String.IsNullOrWhiteSpace(value))return false;
   var parts=value.Split(';');if(parts.Length>32)return false;
   foreach(var part in parts){ushort[] keys;if(!TryParse(part,false,out keys))return false;chords.Add(keys);}return true;
  }
  internal static async Task SendSequenceAsync(string value,CancellationToken token,Action verifyInput,Action<Input[]> send) {
   List<ushort[]> chords;if(!TrySequence(value,out chords))throw new InvalidOperationException("Проверь сочетания клавиш.");
   for(int i=0;i<chords.Count;i++) {
    token.ThrowIfCancellationRequested();
    var events=Chord(chords[i]);
    verifyInput();send(events);
    if(i+1<chords.Count)await Task.Delay(80,token);
   }
  }
  internal static string KeyName(Key key) {
   switch(key){case Key.LeftCtrl:case Key.RightCtrl:return "Ctrl";case Key.LeftShift:case Key.RightShift:return "Shift";case Key.LeftAlt:case Key.RightAlt:return "Alt";case Key.LWin:case Key.RWin:return "Win";}
   int code=KeyInterop.VirtualKeyFromKey(key);
   if(code>=0x70&&code<=0x87)return "F"+(code-0x6F);
   if(code>=0x60&&code<=0x69)return "Num"+(code-0x60);
   if((code>=0x41&&code<=0x5A)||(code>=0x30&&code<=0x39))return ((char)code).ToString();
   return Names.FirstOrDefault(p=>p.Value==code).Key;
  }
  internal static string Capture(Key key,ModifierKeys mods,bool single) {
   int vk=KeyInterop.VirtualKeyFromKey(key);
   string label=null;
   if(vk>=0x70 && vk<=0x87)label="F"+(vk-0x6F);
   else if(vk>=0x60 && vk<=0x69)label="Num"+(vk-0x60);
   else if((vk>=0x41&&vk<=0x5A)||(vk>=0x30&&vk<=0x39))label=((char)vk).ToString();
   else label=Names.FirstOrDefault(p=>p.Value==vk).Key;
   if(label==null)return null;
   if(single)return mods==ModifierKeys.None?label:null;
   var prefix=new List<string>();
   if((mods&ModifierKeys.Control)!=0)prefix.Add("Ctrl");
   if((mods&ModifierKeys.Alt)!=0)prefix.Add("Alt");
   if((mods&ModifierKeys.Shift)!=0)prefix.Add("Shift");
   if((mods&ModifierKeys.Windows)!=0)prefix.Add("Win");
   if(prefix.Count==0)return null;
   prefix.Add(label);return String.Join(" + ",prefix);
  }
  static Input Event(ushort vk,ushort scan,uint flags) {return new Input {Type=1,Data=new Payload {K=new Keyboard {Vk=vk,Scan=scan,Flags=flags}}};}
  static bool IsExtended(ushort vk) {return (vk>=0x21&&vk<=0x28)||vk==0x2C||vk==0x2D||vk==0x2E||vk==0x5B||vk==0x6F||vk==0xA3||vk==0xA5||(vk>=0xAD&&vk<=0xB3);}
  internal static Input[] Chord(ushort[] keys) {
   var output=new List<Input>();
   foreach(var key in keys)output.Add(Event(key,0,IsExtended(key)?Extended:0));
   for(int i=keys.Length-1;i>=0;i--)output.Add(Event(keys[i],0,Up|(IsExtended(keys[i])?Extended:0)));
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
    for(int i=(int)count-1;i>=0;i--)if((events[i].Data.K.Flags&Up)==0 && !events.Skip(i+1).Take((int)count-i-1).Any(e=>(e.Data.K.Flags&Up)!=0&&e.Data.K.Vk==events[i].Data.K.Vk&&e.Data.K.Scan==events[i].Data.K.Scan)) {
     var k=events[i].Data.K;released.Add(Event(k.Vk,k.Scan,k.Flags|Up));
    }
    if(released.Count>0)SendInput((uint)released.Count,released.ToArray(),size);
    throw new InvalidOperationException("Windows не приняла весь ввод. Проверь фокус и уровень доступа целевого окна.");
   }
  }
 }
}

