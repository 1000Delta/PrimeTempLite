$ErrorActionPreference='Stop'
$taskRoot=Split-Path -Parent $MyInvocation.MyCommand.Path
$cache=Join-Path $taskRoot 'work\dependencies'
New-Item -ItemType Directory -Path $cache -Force | Out-Null
$archive=Join-Path $cache 'LibreHardwareMonitor-0.9.6.zip'
$url='https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip'
$expected='086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001'
if(!(Test-Path -LiteralPath $archive)){Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $archive}
if((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected){throw 'Dependency archive SHA-256 mismatch. The file was not extracted.'}
$expanded=Join-Path $cache 'expanded'
Expand-Archive -LiteralPath $archive -DestinationPath $expanded -Force
$names=@('LibreHardwareMonitorLib.dll','BlackSharp.Core.dll','DiskInfoToolkit.dll','HidSharp.dll','RAMSPDToolkit-NDD.dll','System.Memory.dll','System.Runtime.CompilerServices.Unsafe.dll','System.Buffers.dll','System.Numerics.Vectors.dll','System.Threading.AccessControl.dll','System.Security.AccessControl.dll','System.Security.Principal.Windows.dll')
foreach($name in $names){Copy-Item -LiteralPath (Join-Path $expanded $name) -Destination $taskRoot -Force}
Write-Output 'Dependencies ready. No driver was installed or changed.'
