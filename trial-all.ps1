powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\trial-copy.ps1" -AfterOther -KeepMark
if($LASTEXITCODE -ne 0){"copy ended with $LASTEXITCODE, no build";exit 5}
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\trial-build.ps1"
exit $LASTEXITCODE
