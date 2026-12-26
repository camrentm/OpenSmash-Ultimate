param([double]$TestHours=$(if($env:TEST_HOURS){[double]$env:TEST_HOURS}else{3}))   # how long the checks may wait for a free PC, counted from the start
# after everything else: start times, does the trimmed build work, card timing. Same rules: idle PC only, stops when somebody is back.
$ErrorActionPreference='Stop';. "$PSScriptRoot\libn.ps1" -TestHours $TestHours;$M=$PSScriptRoot;$O="$M\$Folder";[void](New-Item -ItemType Directory -Force $O);$until=$FreeUntil
[void][W]::SetProcessDpiAwarenessContext([IntPtr](-4))
function Still-Free{if([W]::InputTick() -ne $script:began){throw 'somebody is back'}}
function Rest($s){for($k=0;$k -lt $s*4;$k++){Start-Sleep -Milliseconds 250;Still-Free}}
function Turn($name,[scriptblock]$do){
 for($n=1;$n -le 12;$n++){
  while(!(Free 240)){if((Get-Date) -gt $until){"${name}: the PC was never free";exit 3};Start-Sleep 15}
  $script:began=[W]::InputTick();$script:app=$null
  try{& $do;return}catch{"${name}: $_ (try $n)"}finally{Close-It}}
}
function Close-It{$a=$script:app;if($a -and !$a.HasExited){[void]$a.CloseMainWindow();if(!$a.WaitForExit(6000)){Stop-Process -Id $a.Id -Force -EA SilentlyContinue}};$script:app=$null}
function Fixture($f){
 foreach($d in 'tools','runtime','build','mods','settings','settings\fighter-icons'){[void](New-Item -ItemType Directory -Force "$f\$d")};Copy-Item "$env:LOCALAPPDATA\OpenSmash\fighter-icons\opensmash-fighter-icons.zip" "$f\settings\fighter-icons\"
 [IO.File]::WriteAllText("$f\tools\os_mods.py",'print(''{"mods":[]}'')');[IO.File]::WriteAllText("$f\tools\shader_aot.py",'');[IO.File]::WriteAllText("$f\tools\install_opensmash.ps1",'');[IO.File]::WriteAllText("$f\build\ssbu.exe",'');Copy-Item 'D:\OpenSmash\settings-main\build\SDL3.dll' "$f\build\SDL3.dll"
 [IO.File]::WriteAllText("$f\build\menu_sounds.txt","off`n");[IO.File]::WriteAllText("$f\display.ini","volume = 0`n")}
function Launch($exe,$f,$unpack){
 $i=New-Object Diagnostics.ProcessStartInfo $exe,"--project `"$f`"";$i.UseShellExecute=$false;$i.WorkingDirectory=$f;$i.RedirectStandardError=$true;$v=$i.EnvironmentVariables;$v.Remove('OPENSMASH_RENDERER');$v.Remove('OPENSMASH_PRESENT');if($script:gpu){$v['OPENSMASH_RENDERER']='gpu'};if($script:cpu){$v['OPENSMASH_RENDERER']='cpu'};if($script:way -ne 'default'){$v['OPENSMASH_PRESENT']=$script:way}
 $v['OPENSMASH_SETTINGS_DIR']="$f\settings";$v['WEBVIEW2_USER_DATA_FOLDER']="$f\web";$v['DOTNET_BUNDLE_EXTRACT_BASE_DIR']=$unpack;$v['OPENSMASH_UPDATE']='off';$v['OPENSMASH_FORCED_UPDATE']='0';$v['OPENSMASH_SETUP_REPORTS']='0';$v['SSBU_DISCORD']='0';$v['OPENSMASH_ARENA_INSTALL_PATH_FILE']="$f\none.txt"
 $script:app=[Diagnostics.Process]::Start($i);$script:err=$app.StandardError.ReadToEndAsync()}
function Window($max){$h=[IntPtr]::Zero;$w=[Diagnostics.Stopwatch]::StartNew();while($h -eq [IntPtr]::Zero){if($app.HasExited){throw "it ended by itself, exit $($app.ExitCode): $($err.Result)"};if($w.Elapsed.TotalSeconds -gt $max){throw 'no window'};Start-Sleep -Milliseconds 10;$h=[W]::Biggest($app.Id)};$h}
function Gpu{$s=0;foreach($x in (New-Object Diagnostics.PerformanceCounterCategory 'GPU Engine').ReadCategory()['Utilization Percentage'].Values){if($x.InstanceName -like "pid_$($app.Id)_*"){$s+=$x.RawValue}};$s/1e7}

Add-Type -ReferencedAssemblies System.Drawing @"
using System;using System.Drawing;using System.Runtime.InteropServices;
public static class S{[DllImport("user32.dll")]public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int t,bool r);[DllImport("user32.dll")]public static extern bool IsIconic(IntPtr h);
 public static void Pic(int x,int y,int w,int h,string f){using(var b=new Bitmap(w,h)){using(var g=Graphics.FromImage(b))g.CopyFromScreen(x,y,0,0,b.Size);b.Save(f);}}}
"@
Add-Type -AssemblyName System.Windows.Forms
"screens connected: $([Windows.Forms.Screen]::AllScreens.Count)"
$cards=@{};Get-ChildItem 'HKLM:\SOFTWARE\Microsoft\DirectX' -EA SilentlyContinue|%{$p=Get-ItemProperty $_.PSPath;if($p.AdapterLuid){$cards[('0x{0:x8}_0x{1:x8}' -f [int64]($p.AdapterLuid -shr 32),[int64]($p.AdapterLuid -band 0xffffffffL))]=$p.Description}}
function In-Front($h){$f=[uint32]0;[void][W]::GetWindowThreadProcessId([W]::GetForegroundWindow(),[ref]$f);$f -eq $app.Id}
function Pic($h,$name){$r=New-Object W+R;[void][W]::GetWindowRect($h,[ref]$r);[S]::Pic($r.L,$r.T,$r.Rr-$r.L,$r.B-$r.T,"$O\$script:way-$name.png");"$script:way ${name}: $($r.L),$($r.T) $($r.Rr-$r.L)x$($r.B-$r.T), in front $(In-Front $h)"}
function Raw{$g=@{};foreach($x in (New-Object Diagnostics.PerformanceCounterCategory 'GPU Engine').ReadCategory()['Utilization Percentage'].Values){$g[$x.InstanceName]=$x.Sample};$g}
function Cost($label,$h,[bool]$move){
 $app.Refresh();$dw=Get-Process dwm|select -First 1;$g0=Raw;$c0=$app.TotalProcessorTime.TotalSeconds;$sw=[Diagnostics.Stopwatch]::StartNew();$n=0;$front=0;$looks=0
 while($sw.Elapsed.TotalSeconds -lt 10){if($move){[W]::Key($h,$(if($n%4 -lt 2){0x27}else{0x25}))};$n++;Start-Sleep -Milliseconds 190;Still-Free;$looks++;if(In-Front $h){$front++}}
 $t=$sw.Elapsed.TotalSeconds;$app.Refresh();$cpu=$app.TotalProcessorTime.TotalSeconds-$c0;$g1=Raw;$mine=@{};$dwm=@{}
 foreach($k in $g1.Keys){if($g0[$k] -and $k -match '^pid_(\d+)_luid_(0x[0-9a-f]+_0x[0-9a-f]+)_phys_\d+_eng_(\d+)_engtype_(.*)$'){$q=[int]$matches[1];$e="$($matches[4]) on $($cards[$matches[2].ToLower()])";$c=[Diagnostics.CounterSample]::Calculate($g0[$k],$g1[$k]);if($q -eq $app.Id){$mine[$e]+=$c}elseif($q -eq $dw.Id){$dwm[$e]+=$c}}}
 $say={param($z)($z.GetEnumerator()|?{$_.Value -ge .05}|sort Value -Descending|%{'{0:0.0}% {1}' -f $_.Value,$_.Key}) -join '; '}
 "COST $script:way ${label}: processor $([math]::Round(100*$cpu/$t,1))% of one core ($([math]::Round(100*$cpu/$t/[Environment]::ProcessorCount,2))% of the PC) | launcher card: $(& $say $mine) | dwm card: $(& $say $dwm) | memory $([int]($app.WorkingSet64/1MB)) MB | front $front/$looks"}
