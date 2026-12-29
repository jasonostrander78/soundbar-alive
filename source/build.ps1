# Builds Soundbar Alive.exe with the C# compiler that comes with Windows. Nothing is downloaded.
param([string]$Out = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -ItemType Directory -Force $Out | Out-Null
$src = Join-Path $PSScriptRoot 'src'
Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 64, 64; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
$g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(24,128,78))), 0, 0, 63, 63)
$g.FillRectangle([Drawing.Brushes]::White, 10, 34, 44, 14)
$pen = New-Object Drawing.Pen ([Drawing.Color]::White), 4.8
$g.DrawArc($pen, 22, 20, 20, 20, 200, 140); $g.DrawArc($pen, 14, 10, 36, 36, 205, 130); $g.Dispose()
$ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $png = $ms.ToArray()
$ico = Join-Path $Out 'app.ico'
$w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1); $w.Write([byte]64); $w.Write([byte]64); $w.Write([byte]0); $w.Write([byte]0)
$w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png.Length); $w.Write([uint32]22); $w.Write($png); $w.Close()
& $csc /nologo /target:winexe /optimize+ /warn:4 /platform:x64 "/out:$Out\Soundbar Alive.exe" "/win32icon:$ico" "/win32manifest:$src\app.manifest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "$src\*.cs"
if ($LASTEXITCODE) { throw 'Build failed' }
Remove-Item $ico
Copy-Item (Join-Path $PSScriptRoot 'Help.html') $Out -Force
"Built $Out\Soundbar Alive.exe"
