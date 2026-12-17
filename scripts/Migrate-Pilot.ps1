param([Parameter(Mandatory)][string]$ResourceId,[string]$Project,[Parameter(Mandatory)][string[]]$VerifyCommand,[string]$Target,[switch]$Commit,[switch]$Offline,[string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
function Invoke-EnvManager([string[]]$Arguments) {
    $output=& $Cli @Arguments
    $result=($output -join [Environment]::NewLine) | ConvertFrom-Json
    if(!$result.ok){throw $result.message}
    return $result.data
}
$arguments=@('migrate.plan','--id',$ResourceId,'--apply','--json')
if($Target){$arguments+=@('--target',$Target)}
$plan=Invoke-EnvManager $arguments
$plan | ConvertTo-Json -Depth 6
$applyArgs=@('migrate.apply','--id',$plan.id,'--apply','--json')
if($Offline){$applyArgs+=@('--','--offline')}
Invoke-EnvManager $applyArgs | Out-Null
$arguments=@('migrate.verify','--id',$plan.id,'--apply','--json')
if($Project){$arguments+=@('--project',$Project)}
$arguments+=@('--')+$VerifyCommand
Invoke-EnvManager $arguments | Out-Null
if($Commit){Invoke-EnvManager @('migrate.commit','--id',$plan.id,'--apply','--json') | Out-Null}
[pscustomobject]@{Resource=$ResourceId;Migration=$plan.id;State= $(if($Commit){'committed'}else{'verified'});Target=$plan.target} | ConvertTo-Json
