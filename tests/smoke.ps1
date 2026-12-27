# Starts the finished app on every page and checks that it stays open. Saves a picture of each.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$shots = Join-Path $root 'publish\screens'
New-Item -ItemType Directory -Force $shots | Out-Null
Add-Type -AssemblyName System.Drawing, System.Windows.Forms

Write-Host 'Rhythm engine: reports its status and closes when told to'
$start = [Diagnostics.ProcessStartInfo]::new((Join-Path $root 'rhythm\dist\RhythmEngine.exe'))
$start.ArgumentList.Add('--data'); $start.ArgumentList.Add((Join-Path $env:TEMP 'b3r-engine-test'))
$start.UseShellExecute = $false; $start.RedirectStandardInput = $true; $start.RedirectStandardOutput = $true
$engine = [Diagnostics.Process]::Start($start)
$seen = $false
for ($i = 0; $i -lt 20 -and -not $seen; $i++) {
    $read = $engine.StandardOutput.ReadLineAsync()
    if (-not $read.Wait(60000)) { $engine.Kill($true); throw 'The rhythm engine said nothing for a minute' }
    if ($null -eq $read.Result) { throw 'The rhythm engine closed by itself' }
    $line = $read.Result | ConvertFrom-Json
    if ($line.type -eq 'error') { throw $line.text }
    if ($line.type -eq 'status') { $seen = $true; Write-Host "  $($line.title) / $($line.hint)" }
}
if (-not $seen) { throw 'No status from the rhythm engine' }
$engine.StandardInput.WriteLine('{"cmd": "quit"}'); $engine.StandardInput.Flush()
$rest = $engine.StandardOutput.ReadToEndAsync()
if (-not $engine.WaitForExit(20000)) { $engine.Kill($true); throw 'The rhythm engine did not close' }

$data = Join-Path $env:APPDATA 'B3RHub'
New-Item -ItemType Directory -Force $data | Out-Null
foreach ($page in 0..2) {
    $name = ('Piano', 'Rhythm', 'Blade')[$page]
    Set-Content (Join-Path $data 'settings.json') "{`"Page`": $page, `"CheckUpdates`": false}"
    $app = Start-Process (Join-Path $root 'publish\B3RHub.exe') -PassThru
    Start-Sleep 20
    if ($app.HasExited) {
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime' } -MaxEvents 1 -ErrorAction SilentlyContinue | Format-List Message
        throw "$name`: the app closed by itself with code $($app.ExitCode)"
    }
    $area = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $picture = [Drawing.Bitmap]::new($area.Width, $area.Height)
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $graphics.CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $picture.Save((Join-Path $shots "$name.png"))
    $graphics.Dispose(); $picture.Dispose()
    $app.Kill($true); $app.WaitForExit()
    Write-Host "$name page: open and running"
}
if (-not (Test-Path (Join-Path $env:LOCALAPPDATA 'B3RHub\engine\RhythmEngine.exe'))) { throw 'The app did not unpack its rhythm engine' }
