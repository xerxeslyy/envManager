param([switch]$Apply,[string]$Name)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$managerRoot=Split-Path -Parent $PSScriptRoot
$envctl=Join-Path $managerRoot 'src\EnvManager.Cli\bin\Release\net10.0-windows\envctl.exe'
function Invoke-Manager([string[]]$Arguments) {
    $response=& $envctl @Arguments | ConvertFrom-Json
    if(!$response.ok){throw $response.message}
    return $response.data
}
$catalog=Invoke-Manager @('software.list')
$candidates=@($catalog | Where-Object {($_.name -in @('岳阳 PS','DBX Portable') -and $_.kind -eq 'software' -and $_.path -notlike 'F:\admin\env\*') -or ($_.kind -eq '技能' -and $_.management -ne '集中管理' -and $_.source.kind -eq 'none' -and $_.path -notmatch '\\.system\\' -and $_.path -notlike ($managerRoot+'*'))})
$results=[Collections.Generic.List[object]]::new()
$report=Join-Path $managerRoot 'reports\ai-manager-upgrade\organization.json'
if($Apply -and (Test-Path -LiteralPath $report)){foreach($previous in @(Get-Content -LiteralPath $report -Raw -Encoding UTF8 | ConvertFrom-Json) | Where-Object {$_.state -eq 'committed'}){$results.Add($previous)}}
if($Name){$candidates=@($candidates | Where-Object {$_.name -eq $Name})}
foreach($item in $candidates){
    try {
        $preview=Invoke-Manager @('software.migration','--id',$item.id)
        if(!$Apply){$results.Add([pscustomobject]@{name=$item.name;state='preview';plan=$preview});continue}
        $migration=Invoke-Manager @('software.migration','--id',$item.id,'--apply')
        $migration=Invoke-Manager @('migrate.apply','--id',$migration.id,'--apply')
        if($item.kind -eq '技能'){
            $skillFile=Join-Path $item.path 'SKILL.md'
            $escapedFile="'"+$skillFile.Replace("'","''")+"'"
            $validate=@('powershell.exe','-NoProfile','-Command',('[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); $ErrorActionPreference=''Stop''; $text=Get-Content -LiteralPath '+$escapedFile+' -Raw -Encoding UTF8; if($text.Length -lt 10){throw ''技能正文不完整''}; $sha=[Security.Cryptography.SHA256]::Create(); [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text)))'))
        }else{
            $exeName=if($item.name -eq '岳阳 PS'){'岳阳PS.exe'}else{'DBX.exe'}
            $validate=@('powershell.exe','-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $PSScriptRoot 'Verify-PortableStartup.ps1'),'-Executable',(Join-Path $migration.source $exeName),'-WorkingDirectory',$migration.source)
        }
        try {
            $migration=Invoke-Manager (@('migrate.verify','--id',$migration.id,'--apply','--')+$validate)
            $migration=Invoke-Manager @('migrate.commit','--id',$migration.id,'--apply')
            $results.Add([pscustomobject]@{name=$item.name;state='committed';migration=$migration})
        }catch{
            $reason=$_.Exception.Message
            $rolledBack=Invoke-Manager @('migrate.rollback','--id',$migration.id,'--apply')
            $results.Add([pscustomobject]@{name=$item.name;state='rolled-back';reason=$reason;migration=$rolledBack})
        }
    }catch{$results.Add([pscustomobject]@{name=$item.name;state='retained';reason=$_.Exception.Message})}
}
$results | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $report -Encoding UTF8
$results | Select-Object name,state,reason | Format-Table -AutoSize
