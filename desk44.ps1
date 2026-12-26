# runs check44.ps1 with the given rounds on a desktop of its own that is never made the visible one, and prints what it says
param([string]$Rounds)
Add-Type @"
using System;using System.Text;using System.Runtime.InteropServices;
public static class Dk{
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct SI{public int cb;public string a,desktop,c;public int x,y,w,h,cx,cy,fill,flags;public short show,r2;public IntPtr r,i,o,e;}
 [StructLayout(LayoutKind.Sequential)]struct PI{public IntPtr p,t;public int pid,tid;}
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateDesktopW(string n,IntPtr d,IntPtr m,uint f,uint access,IntPtr s);
 [DllImport("user32.dll")]public static extern bool CloseDesktop(IntPtr d);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcessW(string app,StringBuilder cmd,IntPtr a,IntPtr b,bool inh,uint fl,IntPtr env,string dir,ref SI si,out PI pi);
 public static IntPtr Make(string n){IntPtr d=CreateDesktopW(n,IntPtr.Zero,IntPtr.Zero,0,0x10000000,IntPtr.Zero);if(d==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();return d;}
 public static int Start(string cmd,string desktop){var s=new SI();s.cb=Marshal.SizeOf(typeof(SI));s.desktop=desktop;PI p;if(!CreateProcessW(null,new StringBuilder(cmd),IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,null,ref s,out p))throw new System.ComponentModel.Win32Exception();return p.pid;}}
"@
$out="$PSScriptRoot\own-desktop-$PID.txt";$d=[Dk]::Make("OpenSmashCheck$PID")
$env:OPENSMASH_CHECK_DESKTOP='1'
try{$p=[Diagnostics.Process]::GetProcessById([Dk]::Start("powershell.exe -NoProfile -ExecutionPolicy Bypass -Command `"& '$PSScriptRoot\check44.ps1' $Rounds *>&1 | Out-File -Encoding utf8 -Width 400 '$out'`"","OpenSmashCheck$PID"));$null=$p.Handle;$p.WaitForExit()}finally{[void][Dk]::CloseDesktop($d);$env:OPENSMASH_CHECK_DESKTOP=$null}
Get-Content $out
