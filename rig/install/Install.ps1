# Installs Rig Lights and its OpenRGB engine. Undo with Uninstall.ps1. Needs administrator.
[CmdletBinding()] param([string]$UserProfileDir = $env:USERPROFILE)
$ErrorActionPreference = 'Stop'
$target  = Join-Path $env:ProgramFiles 'Rig Lights'
$config  = Join-Path $UserProfileDir 'AppData\Roaming\OpenRGB'
$starter = Join-Path $env:ProgramFiles 'RGB Startup\Start-Lighting.ps1'
$programs = Join-Path $UserProfileDir 'AppData\Roaming\Microsoft\Windows\Start Menu\Programs'
$backup  = Join-Path $target 'backup'

if (-not (Test-Path $config)) { throw "OpenRGB settings not found in $config" }
if (-not (Test-Path $starter)) { throw "Startup script not found: $starter" }
# Rig Lights first: its guard would start OpenRGB again.
Get-Process RigLights -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process OpenRGB -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1

# Keep the first originals only, so running this twice never overwrites them.
if (-not (Test-Path $backup)) {
    New-Item -ItemType Directory $backup -Force | Out-Null
    Copy-Item (Join-Path $config 'OpenRGB.json') $backup
    Copy-Item (Join-Path $config 'profiles') $backup -Recurse
    Copy-Item $starter $backup
}
foreach ($part in 'engine', 'app') {
    $to = Join-Path $target $part
    if (Test-Path $to) { Remove-Item $to -Recurse -Force }
    Copy-Item (Join-Path $PSScriptRoot $part) $to -Recurse
}
Copy-Item (Join-Path $PSScriptRoot 'Uninstall.ps1') $target -Force

$utf8 = New-Object Text.UTF8Encoding $false
function Edit-Text($Path, [scriptblock]$Change) {
    $old = [IO.File]::ReadAllText($Path); $new = & $Change $old
    if ($new -ne $old) { [IO.File]::WriteAllText($Path, $new, $utf8) }
}
# The engine now swaps red and green for the reversed plug by itself...
Edit-Text (Join-Path $config 'OpenRGB.json') {
    param($t) if ($t -match '"SwapRedGreenZones"') { $t } else { ([regex]'\{').Replace($t, '{ "SwapRedGreenZones": { "zones": ["I/O Cover"] },', 1) }
}
# ...and gives the fans their speed back if the hub drops off USB.
Edit-Text (Join-Path $config 'OpenRGB.json') {
    param($t) if ($t -match '"LianLiUniHubFans"') { $t } else { ([regex]'\{').Replace($t, '{ "LianLiUniHubFans": { "rpm": 800 },', 1) }
}
# The old hand-made swap in each profile has to go: the light follows the rest of the board again.
& (Join-Path $target 'app\RigLights.exe') --fix-profiles (Join-Path $config 'profiles') | Out-Null
$engine = Join-Path $target 'engine'
# Start the engine through the guard, which starts it again after a crash or freeze.
Edit-Text $starter {
    param($t) $line = "Start-Process '$target\app\RigLights.exe' -ArgumentList '--guard `"$engine\OpenRGB.exe`"' -WorkingDirectory '$target\app'"
    [regex]::Replace($t, '(?m)^Start-Process [^\r\n]*', $line.Replace('$', '$$'))
}
if (-not (Select-String -Path $starter -SimpleMatch '--guard' -Quiet)) { throw "Could not update $starter" }

$shell = New-Object -ComObject WScript.Shell
foreach ($link in @{ Path = "$programs\Rig Lights.lnk"; Arguments = '' }, @{ Path = "$programs\Startup\Rig Lights.lnk"; Arguments = '--tray' }) {
    $s = $shell.CreateShortcut($link.Path)
    $s.TargetPath = Join-Path $target 'app\RigLights.exe'; $s.Arguments = $link.Arguments
    $s.WorkingDirectory = Join-Path $target 'app'; $s.Save()
}
Start-ScheduledTask -TaskName 'RGB Startup'
"Installed to $target"
