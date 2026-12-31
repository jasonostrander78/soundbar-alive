# Builds and runs all checks at the same time. No audible sound is played.
# Give the names of two different sound outputs, for example: run-tests.ps1 'My soundbar' 'Speakers'
param([Parameter(Mandatory=$true)][string]$Output, [Parameter(Mandatory=$true)][string]$SecondOutput)
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$t = Join-Path $env:TEMP 'soundbar-alive-tests'; New-Item -ItemType Directory -Force $t | Out-Null
$core = 'Signal','Settings','Ladder','TestResult','CoreAudio','Engine' | ForEach-Object { "$PSScriptRoot\src\$_.cs" }
foreach ($n in 'LogicTests','OutputTest') { & $csc /nologo /platform:x64 "/out:$t\$n.exe" /r:System.Core.dll $core "$PSScriptRoot\tests\$n.cs"; if ($LASTEXITCODE) { exit 1 } }
$runs = @(@('LogicTests',''), @('OutputTest',"`"$Output`" steady"), @('OutputTest',"`"$SecondOutput`" pulse"))
$i = 0; $ps = foreach ($r in $runs) { $i++; $a = @{ FilePath="$t\$($r[0]).exe"; NoNewWindow=$true; PassThru=$true; RedirectStandardOutput="$t\$i.txt"; RedirectStandardError="$t\$i.err" }; if ($r[1]) { $a.ArgumentList = $r[1] }; $p = Start-Process @a; $null = $p.Handle; $p }
$ps | Wait-Process; $bad = 0; $i = 0
foreach ($p in $ps) { $i++; "--- $($runs[$i-1] -join ' ')"; Get-Content "$t\$i.txt","$t\$i.err"; if ($p.ExitCode) { $bad++ } }
exit $bad
