# Drives the real program: hidden start, second launch, cancelled shutdown, quit and quick restart.
param([Parameter(Mandatory=$true)][string]$Exe, [string]$Output = 'Realtek Digital Output (Realtek(R) Audio)')
# Works on a copy with its own settings, on an output nothing else is using.
$dir = Join-Path $env:TEMP 'soundbar-alive-window'; New-Item -ItemType Directory -Force $dir | Out-Null
Remove-Item "$dir\*" -Force; Copy-Item $Exe $dir; $Exe = Join-Path $dir (Split-Path $Exe -Leaf)
Add-Type 'using System;using System.Text;using System.Runtime.InteropServices;public class U{public delegate bool E(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumWindows(E e,IntPtr l);[DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);[DllImport("user32.dll")]public static extern bool IsWindowVisible(IntPtr h);[DllImport("user32.dll")]public static extern bool IsIconic(IntPtr h);[DllImport("user32.dll")]public static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);public static IntPtr Find(int pid){IntPtr r=IntPtr.Zero;EnumWindows((h,l)=>{uint p;GetWindowThreadProcessId(h,out p);var s=new StringBuilder(99);GetWindowText(h,s,99);if(p==pid&&s.ToString()=="Soundbar Alive!")r=h;return true;},IntPtr.Zero);return r;}}'
function Wait-For([scriptblock]$ready) { $end = (Get-Date).AddSeconds(10); while (-not (& $ready) -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 100 }; [bool](& $ready) }
$script:bad = 0; function Test-That($ok, $what) { if ($ok) { "pass $what" } else { "FAIL $what"; $script:bad++ } }
$first = Start-Process $Exe '--tray' -PassThru; $null = Wait-For { [U]::Find($first.Id) -ne 0 -and (Test-Path "$dir\settings.txt") }; Start-Process $Exe '--quit' -Wait; $null = $first.WaitForExit(6000)
Test-That ((Get-Content "$dir\settings.txt" -Raw) -match 'Target=Chosen\r\nDeviceId=\{.+\r\nDeviceName=.+') 'first start picks the output in use'
Set-Content "$dir\settings.txt" "Target=Chosen`r`nDeviceName=$Output"
$p = Start-Process $Exe '--tray' -PassThru; Start-Sleep 3; $h = [U]::Find($p.Id)
Test-That ($h -ne 0 -and -not [U]::IsWindowVisible($h)) 'starts hidden in the tray'
$q = Start-Process $Exe -PassThru; $null = $q.WaitForExit(5000); Test-That ($q.HasExited -and [U]::IsWindowVisible($h)) 'a second launch opens the first one''s window'
$ask = [U]::SendMessage($h, 0x11, 0, 0); $null = [U]::SendMessage($h, 0x16, 0, 0); Start-Sleep 2; Test-That (-not $p.HasExited -and $ask -ne 0) 'keeps running after a cancelled Windows shutdown'
$null = [U]::SendMessage($h, 0x112, 0xF060, 0); Start-Sleep 1; Test-That (-not $p.HasExited -and -not [U]::IsWindowVisible($h)) 'X only hides the window'
foreach ($i in 1,2) {
  Start-Process $Exe -Wait; Test-That (Wait-For { [U]::IsWindowVisible($h) -and -not [U]::IsIconic($h) }) "opens at full size from the tray, time $i"
  $null = [U]::SendMessage($h, 0x112, 0xF020, 0); Test-That ((Wait-For { -not [U]::IsWindowVisible($h) }) -and -not $p.HasExited) "minimize hides it in the tray, time $i"
}
Start-Process $Exe -Wait; Test-That (Wait-For { [U]::IsWindowVisible($h) -and -not [U]::IsIconic($h) }) 'opens at full size after minimizing twice'
Start-Process $Exe '--quit' -Wait; Start-Sleep -Milliseconds 300; $n = Start-Process $Exe '--tray' -PassThru; Start-Sleep 6
Test-That ($p.HasExited -and -not $n.HasExited) 'starting again while it closes still leaves it running'
$h = [U]::Find($n.Id); $null = [U]::SendMessage($h, 0x11, 0, 0); $null = [U]::SendMessage($h, 0x16, 1, 0); $null = $n.WaitForExit(6000); Test-That $n.HasExited 'closes on a real Windows shutdown'
if ($bad) { "$bad FAILED" } else { 'ALL PASSED' }; exit $bad
