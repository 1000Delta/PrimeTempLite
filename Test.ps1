$ErrorActionPreference='Stop'
$taskRoot=Split-Path -Parent $MyInvocation.MyCommand.Path
$stage=Join-Path $taskRoot 'work\tests'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Get-ChildItem -LiteralPath $taskRoot -Filter '*.dll' | Copy-Item -Destination $stage -Force
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testExe=Join-Path $stage 'UiSelectionTest.exe'
& $compiler /nologo /target:exe /main:UiSelectionTest /platform:x64 /optimize+ "/out:$testExe" "/reference:$(Join-Path $taskRoot 'LibreHardwareMonitorLib.dll')" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.Core.dll (Join-Path $taskRoot 'PrimeTempLite.cs') (Join-Path $taskRoot 'Dashboard.cs') (Join-Path $taskRoot 'tests\UiSelectionTest.cs')
if($LASTEXITCODE -ne 0){throw 'UI test build failed'}
& $testExe
if($LASTEXITCODE -ne 0){throw 'UI selection test failed'}
$output=Join-Path $stage 'self-test.json'
$p=Start-Process -FilePath (Join-Path $taskRoot 'PrimeTempLite.exe') -ArgumentList @('--self-test',('--output="'+$output+'"')) -Wait -PassThru -WindowStyle Hidden
if($p.ExitCode -ne 0){throw 'Application self-test failed'}
Get-Content -LiteralPath $output
