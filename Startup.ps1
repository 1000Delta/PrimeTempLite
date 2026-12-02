param([ValidateSet('Enable','Disable','DisableApp','RestoreInfoHub')][string]$Action='Enable')
$ErrorActionPreference='Stop'
$taskDir=Split-Path -Parent $MyInvocation.MyCommand.Path
$exe=Join-Path $taskDir 'PrimeTempLite.exe'
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
$isAdmin=([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if(!$isAdmin){
 $scriptPath=$MyInvocation.MyCommand.Path
 $child=Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','RemoteSigned','-File',('"'+$scriptPath+'"'),'-Action',$Action) -Verb RunAs -WindowStyle Hidden -WorkingDirectory $taskDir -PassThru -Wait
 exit $child.ExitCode
}
$taskName='PrimeTempLite-'+$identity.User.Value
$backup=Join-Path $taskDir 'InfoHub-startup-backup.json'
$report=Join-Path $taskDir 'startup-status.json'
$runKeys=@('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run','HKCU:\Software\Microsoft\Windows\CurrentVersion\Run')
function Get-InfoHubStartup {
 foreach($key in $runKeys){
  if(Test-Path -LiteralPath $key){
   $values=Get-ItemProperty -LiteralPath $key
   foreach($p in $values.PSObject.Properties){
    if($p.Name -notlike 'PS*' -and ($p.Name -match '(?i)ASUS[_ ]?InfoHub' -or [string]$p.Value -match '(?i)ASUS_InfoHub\.exe')){
     [pscustomobject]@{RegistryPath=$key;Name=$p.Name;Value=[string]$p.Value}
    }
   }
  }
 }
}
function Register-AppTask {
   $taskAction=New-ScheduledTaskAction -Execute $exe -Argument '--run' -WorkingDirectory $taskDir
   $trigger=New-ScheduledTaskTrigger -AtLogOn -User $identity.Name
   $principal=New-ScheduledTaskPrincipal -UserId $identity.Name -LogonType Interactive -RunLevel Highest
   $taskSettings=New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
   Register-ScheduledTask -TaskName $taskName -Action $taskAction -Trigger $trigger -Principal $principal -Settings $taskSettings -Description 'PrimeTempLite: CPU/GPU temperatures and 5-minute graphs for ASUS Prime LC II LCD.' -Force | Out-Null
}
function Remove-AppTask {
 if(Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue){Unregister-ScheduledTask -TaskName $taskName -Confirm:$false}
}
try {
 switch($Action){
  'Enable' {
   if(!(Test-Path -LiteralPath $exe)){throw 'PrimeTempLite.exe missing'}
   $current=@(Get-InfoHubStartup)
   $saved=@()
   if(Test-Path -LiteralPath $backup){$b=Get-Content -LiteralPath $backup -Raw | ConvertFrom-Json;if($b.Entries){$saved=@($b.Entries)}elseif($b.RegistryPath){$saved=@($b)}}
   foreach($entry in $current){if(!($saved | Where-Object {$_.RegistryPath -eq $entry.RegistryPath -and $_.Name -eq $entry.Name})){$saved+=$entry}}
   if($saved.Count -gt 0){@{Entries=$saved} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $backup -Encoding UTF8}
   Register-AppTask
   foreach($entry in $current){Remove-ItemProperty -LiteralPath $entry.RegistryPath -Name $entry.Name}
  }
  'DisableApp' {
   Remove-AppTask
  }
  'Disable' {
   Remove-AppTask
   & $exe --stop
  }
  'RestoreInfoHub' {
   Remove-AppTask
   & $exe --stop
   if(Test-Path -LiteralPath $backup){
    $b=Get-Content -LiteralPath $backup -Raw | ConvertFrom-Json;$entries=if($b.Entries){@($b.Entries)}else{@($b)}
    foreach($entry in $entries){
     if($entry.RegistryPath -notin $runKeys -or $entry.Name -notmatch '(?i)ASUS[_ ]?InfoHub'){throw 'Unexpected startup backup entry'}
     New-ItemProperty -LiteralPath $entry.RegistryPath -Name $entry.Name -Value $entry.Value -PropertyType String -Force | Out-Null
    }
   }
  }
 }
 $task=Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
 @{Success=$true;Action=$Action;TaskName=$taskName;TaskState=[string]$task.State;Executable=$exe;InfoHubStartupEntriesRemaining=@(Get-InfoHubStartup).Count;BackupFile=$backup} | ConvertTo-Json | Set-Content -LiteralPath $report -Encoding UTF8
}catch{
 @{Success=$false;Action=$Action;Error=$_.Exception.Message} | ConvertTo-Json | Set-Content -LiteralPath $report -Encoding UTF8
 throw
}
