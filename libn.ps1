param([double]$TestHours=$(if($env:TEST_HOURS){[double]$env:TEST_HOURS}else{3}))   # how long the checks may wait for a free PC, counted from the start
$FreeUntil=(Get-Date).AddHours($TestHours)
Add-Type -ReferencedAssemblies System.Drawing @'
using System;using System.Text;using System.Drawing;using System.Collections.Generic;using System.Runtime.InteropServices;
public static class W{
 public struct R{public int L,T,Rr,B;} public struct LI{public uint s,t;}
 delegate bool E(IntPtr h,IntPtr p);
 [DllImport("user32.dll")]static extern bool EnumWindows(E e,IntPtr p);
 [DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);
 [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")]static extern bool AttachThreadInput(uint a,uint b,bool on);
 [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")]public static extern bool ShowWindow(IntPtr h,int c);
 [DllImport("user32.dll")]public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr h,IntPtr dc,uint f);
 [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LI i);
 [DllImport("shell32.dll")]static extern int SHQueryUserNotificationState(out int s);
 public static int Busy(){int s;SHQueryUserNotificationState(out s);return s;}
 [DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 public static void Key(IntPtr h,int vk){PostMessage(h,0x100,(IntPtr)vk,(IntPtr)1);System.Threading.Thread.Sleep(60);PostMessage(h,0x101,(IntPtr)vk,(IntPtr)0xC0000001L);}
 public static int Colours(IntPtr h){R r;GetWindowRect(h,out r);if(r.Rr-r.L<100)return 0;var c=new HashSet<int>();using(var b=new Bitmap(r.Rr-r.L,r.B-r.T)){using(var g=Graphics.FromImage(b)){IntPtr d=g.GetHdc();PrintWindow(h,d,2);g.ReleaseHdc(d);}for(int x=1;x<60;x++)for(int y=1;y<34;y++)c.Add(b.GetPixel(b.Width*x/60,b.Height*y/34).ToArgb());}return c.Count;}
 [StructLayout(LayoutKind.Sequential)]public struct XS{public uint n;public ushort b;public byte lt,rt;public short lx,ly,rx,ry;}
 [DllImport("xinput1_4.dll")]static extern uint XInputGetState(uint i,out XS s);
 public static volatile uint PadTick;public static volatile int Pads;static bool watching;
 // controllers count as somebody being here too: a button, a trigger or a stick that moved (small stick drift does not)
 public static void WatchPads(uint since){if(watching)return;watching=true;PadTick=since;var t=new System.Threading.Thread(()=>{var a=new XS[4];var on=new bool[4];int k=0;while(true){int c=0;for(uint i=0;i<4;i++){if(!on[i]&&k%100!=0)continue;XS s;if(XInputGetState(i,out s)!=0){on[i]=false;continue;}c++;if(!on[i]){on[i]=true;a[i]=s;continue;}
  if(s.b!=a[i].b||Math.Abs(s.lt-a[i].lt)>25||Math.Abs(s.rt-a[i].rt)>25||Math.Abs(s.lx-a[i].lx)>5000||Math.Abs(s.ly-a[i].ly)>5000||Math.Abs(s.rx-a[i].rx)>5000||Math.Abs(s.ry-a[i].ry)>5000){a[i]=s;PadTick=unchecked((uint)Environment.TickCount);}}Pads=c;k++;System.Threading.Thread.Sleep(40);}});t.IsBackground=true;t.Start();}
 public static uint InputTick(){var i=new LI();i.s=8;GetLastInputInfo(ref i);return unchecked((int)(PadTick-i.t))>0?PadTick:i.t;}
 public static IntPtr Biggest(uint pid){IntPtr best=IntPtr.Zero;long area=40000;EnumWindows((h,p)=>{uint q;GetWindowThreadProcessId(h,out q);R r;if(q==pid&&IsWindowVisible(h)&&GetWindowRect(h,out r)){long a=(long)(r.Rr-r.L)*(r.B-r.T);if(a>area){area=a;best=h;}}return true;},IntPtr.Zero);return best;}
 public static void Front(IntPtr h){uint p;uint f=GetWindowThreadProcessId(GetForegroundWindow(),out p),me=GetCurrentThreadId();AttachThreadInput(me,f,true);BringWindowToTop(h);SetForegroundWindow(h);AttachThreadInput(me,f,false);}
 public static void Shot(IntPtr h,string file){R r;GetWindowRect(h,out r);using(var b=new Bitmap(r.Rr-r.L,r.B-r.T)){using(var g=Graphics.FromImage(b)){IntPtr d=g.GetHdc();PrintWindow(h,d,2);g.ReleaseHdc(d);}b.Save(file);}}
}
'@
[void][W]::SetProcessDpiAwarenessContext([IntPtr](-4))
# never while somebody uses this PC: no input for a while, nothing in full screen, no game, not locked (5: ordinary desktop)
# (a script started by another one takes over how long the controllers have been quiet)
$since=[BitConverter]::ToUInt32([BitConverter]::GetBytes([Environment]::TickCount),0);if($env:PAD_SINCE){$since=[uint32]$env:PAD_SINCE};[W]::WatchPads($since)
function Free([int]$IdleSeconds=600){$idle=[long]([BitConverter]::ToUInt32([BitConverter]::GetBytes([Environment]::TickCount),0))-[long][W]::InputTick();($idle -ge $IdleSeconds*1000)-and([W]::Busy() -eq 5)-and ((Get-Date) -lt $FreeUntil)-and !(Test-Path "$PSScriptRoot\building")-and !(Get-Process OpenSmash* -EA SilentlyContinue)-and !(Get-Process ssbu,ssbu_native*,SSBU-Arena,'League of Legends' -EA SilentlyContinue)}
