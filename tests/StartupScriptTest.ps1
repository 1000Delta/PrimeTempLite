$ErrorActionPreference='Stop'
$scriptPath=Join-Path (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)) 'Startup.ps1'
$tokens=$null;$parseErrors=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile($scriptPath,[ref]$tokens,[ref]$parseErrors)
if($parseErrors.Count -gt 0){throw 'Startup.ps1 syntax error'}
$functions=@($ast.FindAll({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -in @('Register-AppTask','Remove-AppTask','Test-InfoHubEntry')},$true))
$clause=@($ast.FindAll({param($n) $n -is [System.Management.Automation.Language.SwitchStatementAst]},$true) | ForEach-Object {$_.Clauses} | Where-Object {$_.Item1.Value -eq 'DisableApp'})
if($functions.Count -ne 3 -or $clause.Count -ne 1){throw 'Expected startup helper functions/action missing'}
$bodyText=$clause[0].Item2.Extent.Text
$disableBody=[scriptblock]::Create($bodyText.Substring(1,$bodyText.Length-2))
& {
 param($definitions,$disableBody)
 # These functions shadow every mutating command used by the extracted helpers.
 function New-ScheduledTaskAction {param($Execute,$Argument,$WorkingDirectory) [pscustomobject]@{Execute=$Execute;Argument=$Argument;WorkingDirectory=$WorkingDirectory}}
 function New-ScheduledTaskTrigger {param([switch]$AtLogOn,$User) [pscustomobject]@{AtLogOn=$AtLogOn.IsPresent;User=$User}}
 function New-ScheduledTaskPrincipal {param($UserId,$LogonType,$RunLevel) [pscustomobject]@{UserId=$UserId;LogonType=$LogonType;RunLevel=$RunLevel}}
 function New-ScheduledTaskSettingsSet {param($ExecutionTimeLimit,[switch]$AllowStartIfOnBatteries,[switch]$DontStopIfGoingOnBatteries,$MultipleInstances,$RestartCount,$RestartInterval) [pscustomobject]@{ExecutionTimeLimit=$ExecutionTimeLimit;MultipleInstances=$MultipleInstances}}
 function Register-ScheduledTask {param($TaskName,$Action,$Trigger,$Principal,$Settings,$Description,[switch]$Force) $script:registered=[pscustomobject]@{TaskName=$TaskName;Action=$Action;Trigger=$Trigger;Principal=$Principal;Settings=$Settings}}
 function Get-ScheduledTask {[CmdletBinding()]param($TaskName) if($script:registered){$script:registered}}
 function Unregister-ScheduledTask {param($TaskName,[switch]$Confirm) if($TaskName -ne $script:registered.TaskName){throw 'Wrong task removal'};$script:registered=$null;$script:removed++}
 function Start-Process {throw 'Startup setting must not launch or stop a process in this test'}
 function Remove-ItemProperty {throw 'No registry mutation allowed in helper test'}
 function New-ItemProperty {throw 'No registry mutation allowed in helper test'}
 $taskName='PrimeTempLite-test-user';$taskDir='C:\test';$exe='C:\test\PrimeTempLite.exe';$identity=[pscustomobject]@{Name='TEST\User'};$script:registered=$null;$script:removed=0
 foreach($definition in $definitions){Invoke-Expression $definition.Extent.Text}
 $valid=(Join-Path $env:ProgramFiles 'ASUS_InfoHub\ASUS_InfoHub.exe')+' min'
 if(!(Test-InfoHubEntry 'ASUS_InfoHub' $valid)){throw 'Official startup entry not detected'}
 if((Test-InfoHubEntry 'Other_ASUS_InfoHub' $valid) -or (Test-InfoHubEntry 'ASUS_InfoHub' ($valid+' extra')) -or (Test-InfoHubEntry 'ASUS_InfoHub' 'C:\Temp\ASUS_InfoHub.exe min')){throw 'Unrelated startup entry accepted'}
 Register-AppTask
 if($script:registered.Action.Execute -ne $exe -or $script:registered.Action.Argument -ne '--run' -or !$script:registered.Trigger.AtLogOn -or $script:registered.Principal.RunLevel -ne 'Highest' -or $script:registered.Principal.LogonType -ne 'Interactive' -or $script:registered.Settings.ExecutionTimeLimit -ne [TimeSpan]::Zero){throw 'Incorrect login task definition'}
 & $disableBody
 if($script:registered -or $script:removed -ne 1){throw 'DisableApp did not remove the login task'}
 & $disableBody
 if($script:removed -ne 1){throw 'Disabling a missing task was not idempotent'}
} $functions $disableBody
Write-Output 'PASS: PowerShell task helpers register the expected login action; DisableApp removes only the task and preserves current process. All task commands mocked; no OS changes.'
