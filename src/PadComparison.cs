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
  internal bool Compact;
  IntPtr first,pressed;
  ushort pressedScan;
  internal void Reset(){Stage=0;Distinct=false;External=first=pressed=IntPtr.Zero;}
  internal void LostFocus(){pressed=IntPtr.Zero;}
  internal bool Sample(IntPtr device,ushort scan,ushort flags,ushort vk) {
   if(Stage==2||device==IntPtr.Zero||(flags&6)!=0)return false;
   bool padFive=Stage==1&&scan==0x4c&&(vk==0x65||vk==0x0c);
   bool topFive=Stage==0&&scan==0x06&&vk==0x35;
   if(Compact){if(!(Stage==0&&scan==0x1e&&vk!=0xff||Stage==1&&scan==0x4e&&vk==0x6b))return false;}
   else if(!padFive&&!topFive)return false;
   if((flags&1)==0){pressed=device;pressedScan=scan;return false;}
   if(pressed!=device||pressedScan!=scan)return false;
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
   test.Reset();for(int i=0;i<2;i++){test.Sample(a,76,0,12);test.Sample(a,76,1,12);}Check(test.Stage==0&&!test.Distinct,"keypad cannot identify the main keyboard");
  }
 }
}
