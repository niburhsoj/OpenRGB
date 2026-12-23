# Puts back the original OpenRGB setup. Needs administrator. Rig Lights settings in AppData are kept.
[CmdletBinding()] param([string]$UserProfileDir = $env:USERPROFILE)
$ErrorActionPreference = 'Stop'
$target  = Join-Path $env:ProgramFiles 'Rig Lights'
$config  = Join-Path $UserProfileDir 'AppData\Roaming\OpenRGB'
$programs = Join-Path $UserProfileDir 'AppData\Roaming\Microsoft\Windows\Start Menu\Programs'
$backup  = Join-Path $target 'backup'
if (-not (Test-Path $backup)) { throw "No backup in $backup" }
# Rig Lights first: its guard would start OpenRGB again.
Get-Process RigLights -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process OpenRGB -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
Copy-Item (Join-Path $backup 'OpenRGB.json') $config -Force
Copy-Item (Join-Path $backup 'profiles\*') (Join-Path $config 'profiles') -Force
Copy-Item (Join-Path $backup 'Start-Lighting.ps1') (Join-Path $env:ProgramFiles 'RGB Startup') -Force
Remove-Item "$programs\Rig Lights.lnk", "$programs\Startup\Rig Lights.lnk" -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $target 'engine'), (Join-Path $target 'app') -Recurse -Force
Start-ScheduledTask -TaskName 'RGB Startup'
'Original OpenRGB setup restored.'
