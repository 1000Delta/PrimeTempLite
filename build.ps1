$ErrorActionPreference='Stop'
$taskRoot=Split-Path -Parent $MyInvocation.MyCommand.Path
$source=Join-Path $taskRoot 'PrimeTempLite.cs'
$dashboard=Join-Path $taskRoot 'Dashboard.cs'
$target=Join-Path $taskRoot 'PrimeTempLite.exe'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/win32manifest:$(Join-Path $taskRoot 'app.manifest')" "/out:$target" "/reference:$(Join-Path $taskRoot 'LibreHardwareMonitorLib.dll')" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.Core.dll $source $dashboard (Join-Path $taskRoot 'Startup.cs')
if($LASTEXITCODE -ne 0){throw 'Build failed'}
Write-Output $target
