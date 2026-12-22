# Makes the two help PDFs in pdf\ from help\*.html with Microsoft Edge. Writes only into this folder and a temporary Edge profile.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$edge = Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe'
New-Item -ItemType Directory "$here\pdf" -Force | Out-Null
$url = 'file:///' + $here.Replace('\', '/').Replace(' ', '%20') + '/help/help-'
$names = @{ en = 'Help (English).pdf'; tr = 'Yardim (Turkce).pdf' }
$running = foreach ($l in 'en', 'tr') {
    $prof = Join-Path $env:TEMP "sclauncher-help-$l"
    $p = Start-Process $edge -PassThru -ArgumentList "--headless=new --disable-gpu --no-first-run --user-data-dir=`"$prof`" --no-pdf-header-footer --print-to-pdf=`"$here\pdf\$($names[$l])`" $url$l.html"
    $null = $p.Handle; $p
}
foreach ($p in $running) { if (-not $p.WaitForExit(45000)) { throw "Edge took too long (process $($p.Id))" }; if ($p.ExitCode -ne 0) { throw "Edge failed ($($p.ExitCode))" } }
Get-ChildItem "$here\pdf" | ForEach-Object { "$($_.Name), $($_.Length) bytes, $($_.LastWriteTime)" }
