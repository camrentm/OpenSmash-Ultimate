# four starters to -To, "(before)" to -Before; only while no launcher is open
param([int]$To,[int]$Before)
$ErrorActionPreference='Stop';$root='D:\OpenSmash\menu-sounds-test';$keep="$PSScriptRoot\starters-before$To"
$open=@(Get-Process OpenSmash* -EA SilentlyContinue);if($open){"NOT SWITCHED, open: $(($open|%{"$($_.Id) $($_.Path)"}) -join ', ')";exit 10}
foreach($n in $To,$Before){if(@(Get-ChildItem "$root\launcher-$n" -Recurse -File).Count -ne 64){"launcher-$n is not whole";exit 6}}
$all=@(Get-ChildItem $root -Filter *.cmd -File);if($all.Count -ne 5){"$($all.Count) starters";exit 6};if(@($all|?{$_.Name -like '*(before)*'}).Count -ne 1){'not one (before)';exit 6}
[void](New-Item -ItemType Directory -Force $keep);foreach($c in $all){if(!(Test-Path "$keep\$($c.Name)")){Copy-Item $c.FullName $keep}}
foreach($c in $all){$old=[IO.File]::ReadAllText($c.FullName);$n=if($c.Name -like '*(before)*'){$Before}else{$To}
 $new=$old -replace 'menu-sounds-test\\launcher-\d+\\',"menu-sounds-test\launcher-$n\";[IO.File]::WriteAllText($c.FullName,$new,(New-Object Text.UTF8Encoding $false))
 $back=[IO.File]::ReadAllText($c.FullName);$t=[regex]::Match($back,'menu-sounds-test\\launcher-(\d+)\\').Groups[1].Value
 "$($c.Name) -> launcher-$t, exe there $(Test-Path "$root\launcher-$t\OpenSmash.Avalonia.exe"), update lines $($back.Contains('set "OPENSMASH_FORCED_UPDATE=0"') -and $back.Contains('set "OPENSMASH_UPDATE=off"')), nothing else changed $(($back -replace 'launcher-\d+','') -eq ($old -replace 'launcher-\d+',''))"}
"$(Get-Date -f HH:mm:ss) switched"
