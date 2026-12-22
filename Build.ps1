# Builds ScLauncher.exe from src\ with the C# compiler that ships with Windows. Writes only into this folder.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Add-Type -AssemblyName System.Drawing

# Icon: a ring with a play mark, stored as a PNG inside an .ico
$b = New-Object System.Drawing.Bitmap 256,256
$g = [System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
$g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(18,24,33))), 6,6,244,244)
$g.DrawEllipse((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(74,163,223)), 18), 20,20,216,216)
$pts = [System.Drawing.Point[]]@((New-Object System.Drawing.Point 100,76),(New-Object System.Drawing.Point 100,180),(New-Object System.Drawing.Point 188,128))
$g.FillPolygon((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(226,233,242))), $pts); $g.Dispose()
$ms = New-Object System.IO.MemoryStream; $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $png = $ms.ToArray(); $b.Dispose()
$ico = Join-Path $here 'src\ScLauncher.ico'
$w = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($ico))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1); $w.Write([byte]0); $w.Write([byte]0); $w.Write([byte]0); $w.Write([byte]0)
$w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png.Length); $w.Write([uint32]22); $w.Write($png); $w.Close()

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /optimize+ /warn:3 "/out:$here\ScLauncher.exe" "/win32icon:$ico" /r:System.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "$here\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
Get-Item "$here\ScLauncher.exe" | ForEach-Object { "built $($_.FullName), $($_.Length) bytes" }
