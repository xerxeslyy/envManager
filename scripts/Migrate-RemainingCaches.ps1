param([string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$python='F:\admin\env\runtimes\python\3.12.12\python.exe'
$catalog=(& $Cli list --json | ConvertFrom-Json).data.resources
foreach($name in @('npm','gradle','maven','modelscope')){
    $r=$catalog | Where-Object {$_.name -eq $name -and $_.kind -in @('cache','model-cache') -and !$_.path.StartsWith('F:\admin\env')} | Select-Object -First 1
    if(!$r){continue}
    $verify= switch($name){
        'npm' {@('D:\Program Files\nodejs\npm.cmd','cache','verify','--cache','F:\admin\env\cache\npm')}
        'gradle' {@($python,(Join-Path $PSScriptRoot 'Probe-JavaCache.py'),'F:\admin\env\cache\gradle')}
        'maven' {@($python,(Join-Path $PSScriptRoot 'Probe-JavaCache.py'),'F:\admin\env\cache\maven')}
        'modelscope' {@($python,'-c','from pathlib import Path; p=Path(r"F:\admin\env\models\modelscope"); assert p.is_dir(); print("modelscope cache directory accessible")')}
    }
    try{& (Join-Path $PSScriptRoot 'Migrate-Pilot.ps1') -ResourceId $r.id -VerifyCommand $verify -Commit -Cli $Cli *> (Join-Path 'E:\WorkAI10\envManager\reports' ('migration-'+$name+'.log')); Write-Output "$name migrated"}
    catch{Write-Output "$name pending: $($_.Exception.Message)"}
}
