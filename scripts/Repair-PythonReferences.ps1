$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$repo=Split-Path -Parent $PSScriptRoot
$cli=Join-Path $repo 'app\cli\envctl.exe'
$probe=Join-Path $PSScriptRoot 'Python-Recovery-Probe.py'
$cases=@(
 @{Name='english';Id='2a81f5c15ef85819';Project='E:\WorkAI\English';Leaf='.venv'},
 @{Name='seeeng';Id='36381c477a803a11';Project='E:\WorkAI\SeeEng';Leaf='.venv'},
 @{Name='voice';Id='44172000af4c7dd5';Project='E:\WorkAI\EnglishDouBaoVoice';Leaf='.venv'},
 @{Name='snake';Id='c2a6243e1758a9b9';Project='E:\WorkAI\TestCur';Leaf='.venv'},
 @{Name='canvas';Id='cb64a353e3849502';Project='E:\WorkAI5\AI-CanvasPro';Leaf='venv'},
 @{Name='yanshou';Id='af4714469c5f683b';Project='E:\WorkZhanting\YanShou';Leaf='.venv'},
 @{Name='dify';Id='10bff0e8bed917dc';Project='E:\WorkDP\dify-1.1.3\api';Leaf='.venv'}
)
function Invoke-Manager([string[]]$arguments){$result=(& $cli @arguments | ConvertFrom-Json);if(!$result.ok){throw $result.message};return $result.data}
$results=[Collections.Generic.List[object]]::new()
foreach($case in $cases){
    $migration=$null
    try{
        $target='F:\admin\env\environments\python\recovered-'+$case.Id
        $candidate=Join-Path $target 'Scripts\python.exe'
        $arguments=if($case.Name -eq 'dify'){@('-X','utf8','-B','-m','pytest','tests/unit_tests/utils/yaml/test_yaml_utils.py','tests/unit_tests/utils/test_text_processing.py','tests/unit_tests/utils/position_helper/test_position_helper.py','-q')}else{@('-X','utf8','-B',$probe,$case.Name,$case.Project)}
        $current=Invoke-Manager @('list','--json')
        $resource=$current.resources | Where-Object {$_.id -eq $case.Id}
        if($resource.path -eq $target -and $resource.status -eq 'ready'){$results.Add(@{Name=$case.Name;Id=$case.Id;State='already-repaired';Target=$target});continue}
        Push-Location -LiteralPath $case.Project
        try{& $candidate @arguments *> (Join-Path $repo ('reports\repair-'+$case.Name+'-acceptance.log'));if($LASTEXITCODE -ne 0){throw '恢复候选未通过项目验证，原路径保留'}}finally{Pop-Location}
        $preview=Invoke-Manager @('migrate.adopt','--id',$case.Id,'--target',$target,'--json')
        $migration=Invoke-Manager @('migrate.adopt','--id',$case.Id,'--target',$target,'--apply','--json')
        $originalPython=Join-Path $case.Project ($case.Leaf+'\Scripts\python.exe')
        Invoke-Manager (@('migrate.verify','--id',$migration.id,'--project',$case.Project,'--apply','--json','--',$originalPython)+$arguments) | Out-Null
        $committed=Invoke-Manager @('migrate.commit','--id',$migration.id,'--apply','--json')
        $results.Add(@{Name=$case.Name;Id=$case.Id;Project=$case.Project;Source=$preview.source;Target=$target;Migration=$migration.id;State='committed';OldVersion=$preview.originalResource.version;Version=$preview.adoptedResource.version;FreedBytes=$committed.freedBytes;Validation=$committed.validation})
    }catch{
        $message=$_.Exception.Message
        if($migration){try{Invoke-Manager @('migrate.rollback','--id',$migration.id,'--apply','--json') | Out-Null;$message+='；已恢复切换前的原环境'}catch{$message+='；恢复状态需查看迁移记录：'+$_.Exception.Message}}
        $results.Add(@{Name=$case.Name;Id=$case.Id;Project=$case.Project;State='pending';Reason=$message})
    }
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $repo 'reports\python-reference-repairs.json') -Encoding UTF8
    $results[-1] | ConvertTo-Json -Compress
}
