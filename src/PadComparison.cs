using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace NumDeck {
 // A read-only, foreground-only test. Never routes input to the macro runner.
 internal sealed class PadComparison {
  internal int Stage {get;private set;} // main keyboard, external keypad, complete
  internal bool Distinct {get;private set;}
  internal IntPtr External {get;private set;}
  internal bool Compact,LetterReference;
  static bool LetterScan(ushort scan){return scan>=0x10&&scan<=0x19||scan>=0x1e&&scan<=0x26||scan>=0x2c&&scan<=0x32;}
  bool Expected(ushort scan){if(Stage==0&&LetterReference)return LetterScan(scan);return scan==(Compact?(Stage==0?0x1e:0x4e):(Stage==0?0x06:0x4c));}
  IntPtr first,pressed;
  internal string Feedback {get;private set;}
  internal bool Uses(IntPtr device){return device!=IntPtr.Zero&&(device==pressed||device==first||device==External);}
  ushort pressedScan;
  internal void Reset(){Stage=0;Distinct=false;External=first=pressed=IntPtr.Zero;}
  internal void LostFocus(){pressed=IntPtr.Zero;}
  internal bool Sample(IntPtr device,ushort scan,ushort flags,ushort vk) {
   if(Stage==2||device==IntPtr.Zero)return false;
   if((flags&6)!=0||vk==0xff||!Expected(scan)){Feedback=Loc.T("Получена другая физическая клавиша (скан {0:X2}, флаги {1:X}).");return false;}
   if((flags&1)==0){pressed=device;pressedScan=scan;Feedback=Loc.T("Клавиша распознана. Теперь отпусти её.");return false;}
   if(pressed!=device||pressedScan!=scan){Feedback=Loc.T("Отпускание без нажатия с той же клавиатуры. Повтори нажатие в окне мастера.");return false;}
   Feedback=Loc.T("Проверочное нажатие принято.");
   pressed=IntPtr.Zero;
   if(Stage==0){first=device;Stage=1;}else {Distinct=first!=device;External=Distinct?device:IntPtr.Zero;Stage=2;}
   return true;
  }
 }
 internal sealed partial class Studio {
  [StructLayout(LayoutKind.Sequential)] struct PadRegistration {public ushort Page,Usage;public uint Flags;public IntPtr Window;}
  [StructLayout(LayoutKind.Sequential)] struct PadHeader {public uint Type,Size;public IntPtr Device,Param;}
  [StructLayout(LayoutKind.Sequential)] struct PadPacket {public PadHeader Header;public ushort Scan,Flags,Reserved,VKey;public uint Message,Extra;}
  [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterRawInputDevices([In] PadRegistration[] devices,uint count,uint size);
  [DllImport("user32.dll",SetLastError=true)] static extern uint GetRegisteredRawInputDevices([Out] PadRegistration[] devices,ref uint count,uint size);
  [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr packet,uint command,out PadPacket data,ref uint size,uint headerSize);
  static readonly uint PadRegSize=(uint)Marshal.SizeOf(typeof(PadRegistration)),PadHeaderSize=(uint)Marshal.SizeOf(typeof(PadHeader)),PadPacketSize=(uint)Marshal.SizeOf(typeof(PadPacket));
  static bool PadKeyboardAlreadyRegistered() {
   uint count=0;
   if(GetRegisteredRawInputDevices(null,ref count,PadRegSize)==UInt32.MaxValue)return true;
   if(count==0)return false;
   var list=new PadRegistration[count];uint actual=GetRegisteredRawInputDevices(list,ref count,PadRegSize);
   if(actual==UInt32.MaxValue)return true;
   for(int i=0;i<actual;i++)if(list[i].Page==1&&(list[i].Usage==6||list[i].Usage==0))return true;
   return false;
  }
  internal static void VerifyPadComparison() {
   Check(PadPacketSize==PadHeaderSize+16,"raw keyboard packet layout");
   var test=new PadComparison();var a=new IntPtr(1);var b=new IntPtr(2);
   Check(!test.Sample(IntPtr.Zero,76,0,101)&&!test.Sample(a,76,1,101)&&test.Stage==0,"unknown device and stray release are ignored");
   test.Sample(a,6,0,53);Check(!test.Sample(a,76,1,101)&&!test.Sample(b,6,1,53)&&test.Stage==0,"reference key requires its own release on same device");
   Check(test.Sample(a,6,1,53)&&test.Stage==1,"main keyboard pairs with top-row 5 without Fn");
   test.Sample(b,6,0,53);Check(!test.Sample(b,6,1,53)&&test.Stage==1,"top row is not an external numpad key");
   test.Sample(b,76,0,12);Check(test.Sample(b,76,1,12)&&test.External==b,"external Num5 with NumLock off pairs after top-row 5");
   test.Reset();test.Sample(a,6,0,53);test.Sample(a,6,1,53);test.Sample(a,76,0,101);test.Sample(a,76,1,101);
   Check(!test.Distinct&&test.External==IntPtr.Zero,"main keyboard cannot be bound as external pad");test.Reset();
   test.Sample(a,6,0,53);test.LostFocus();Check(!test.Sample(a,6,1,53),"release after focus loss is ignored");
   test.Sample(a,6,0,53);test.Sample(a,6,0,53);Check(test.Sample(a,6,1,53)&&test.Stage==1,"one press and release, not auto-repeat");
   test.Sample(b,76,0,12);Check(test.Sample(b,76,1,12)&&test.Distinct,"separate devices with different NumLock states");
   test.Reset();test.Compact=true;test.Sample(a,0x1e,0,65);test.Sample(a,0x1e,1,65);test.Sample(a,0x4e,0,107);test.Sample(a,0x4e,1,107);Check(!test.Distinct,"compact method rejects same keyboard");
   test.Reset();test.Sample(a,0x1e,0,65);test.Sample(a,0x1e,1,65);test.Sample(b,0x4e,0,107);Check(!test.Sample(a,0x4e,1,107)&&test.Sample(b,0x4e,1,107)&&test.External==b,"compact method accepts only matched external plus");test.Compact=false;
   test.Reset();test.Sample(a,6,0,0x26);Check(test.Uses(a)&&!test.Uses(b)&&test.Sample(a,6,1,0x26)&&test.Stage==1,"physical top-row five with remapped VK");test.Sample(b,76,0,0x35);Check(test.Sample(b,76,1,0x35)&&test.Distinct,"remapped numpad five still needs a separate source");
   test.Reset();test.Sample(a,7,0,0x35);Check(!test.Sample(a,7,1,0x35)&&test.Stage==0,"VK five alone never identifies a keyboard");
   test.Reset();test.LetterReference=true;test.Sample(a,0x1f,0,83);Check(!test.Sample(a,0x20,1,68)&&test.Sample(a,0x1f,1,83)&&test.Stage==1,"recovery: same physical letter down/up");test.Sample(a,76,0,101);test.Sample(a,76,1,101);Check(!test.Distinct,"recovery rejects main keyboard numpad");
   test.Reset();test.Sample(a,0x1f,0,83);test.Sample(a,0x1f,1,83);test.Sample(b,76,0,12);Check(test.Sample(b,76,1,12)&&test.External==b,"recovery pairs positively demonstrated second source");test.LetterReference=false;
   test.Reset();for(int i=0;i<2;i++){test.Sample(a,76,0,12);test.Sample(a,76,1,12);}Check(test.Stage==0&&!test.Distinct,"keypad cannot identify the main keyboard");
  }
 }
}
