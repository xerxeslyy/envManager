param([string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
function Run-Env([string[]]$Arguments){$result=(& $Cli @Arguments | ConvertFrom-Json); if(!$result.ok){throw $result.message};return $result.data}
$before=Run-Env @('list')
$cases=@(
    @{Project='E:\WorkZZEdu\CADAI\Show';Ids='cfd623a65fbe5ba7,791a4683a04ede21'},
    @{Project='E:\WorkAI9\huabu\web';Ids='791a4683a04ede21'},
    @{Project='E:\WorkAI9\OCR\WebOCR';Ids='3920522c54019165,a9b91bea510b49c5'},
    @{Project='E:\WorkAI10\envManager';Ids='3920522c54019165,a957db64cc15df01'}
)
foreach($case in $cases){
    $a=Run-Env @('bind','--project',$case.Project,'--id',$case.Ids,'--apply')
    $b=Run-Env @('bind','--project',$case.Project,'--id',$case.Ids,'--apply')
    if(($a.resources | ConvertTo-Json -Compress) -ne ($b.resources | ConvertTo-Json -Compress)){throw '第二次绑定发生资源变化'}
    $command=if($case.Project -like '*huabu*'){@('node.exe','--version')}elseif($case.Project -like '*CADAI*'){@('python.exe','-B','-c','import sys; print(sys.executable)')}else{@('dotnet.exe','--version')}
    Run-Env (@('run','--project',$case.Project,'--')+$command) | Out-Null
    Run-Env (@('run','--project',$case.Project,'--')+$command) | Out-Null
}
$after=Run-Env @('list')
if($before.resources.Count -ne $after.resources.Count){throw '绑定 / 启动期间发生意外资源新增'}
[pscustomobject]@{Projects=$cases.Project;RunsPerProject=2;ResourceCount=$after.resources.Count;CreatedDuringTest=0;Result='PASS'} | ConvertTo-Json -Depth 4
