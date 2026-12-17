$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$repo=Split-Path -Parent $PSScriptRoot
$cli=Join-Path $repo 'app\cli\envctl.exe'
$env:UV_CACHE_DIR='F:\admin\env\cache\uv'
$env:UV_PYTHON_DOWNLOADS='never'
$cases=@(
 @{Id='020a32648cfa6d33';Project='E:\WorkManJu\Jellyfish-main\backend';Tests=@('tests/test_task_manager.py');Name='jellyfish'},
 @{Id='846b663394990a4e';Project='E:\WorkManJu\ArcReel';Tests=@('tests/test_cost_calculator.py','tests/test_custom_provider_models.py');Name='arcreel'}
)
$results=[Collections.Generic.List[object]]::new()
foreach($case in $cases){
    try{
        $python=Join-Path $case.Project '.venv\Scripts\python.exe'
        $verify=@($python,'-B','-m','pytest')+$case.Tests+@('-q')
        Push-Location -LiteralPath $case.Project
        try{ & $python -B -m pytest @($case.Tests) -q *> (Join-Path $repo ('reports\'+$case.Name+'-baseline-tests.log')); if($LASTEXITCODE -ne 0){throw '原项目测试失败，保留原环境'} }finally{Pop-Location}
        $migrations=(& $cli migrations --json | ConvertFrom-Json).data
        foreach($m in $migrations | Where-Object {$_.resourceId -eq $case.Id -and $_.state -eq 'failed'}){
            $result=(& $cli migrate.discard-stage --id $m.id --apply --json | ConvertFrom-Json)
            if(!$result.ok){throw $result.message}
        }
        & (Join-Path $PSScriptRoot 'Migrate-Pilot.ps1') -ResourceId $case.Id -Project $case.Project -VerifyCommand $verify -Commit -Cli $cli *> (Join-Path $repo ('reports\'+$case.Name+'-migration-tests.log'))
        $results.Add(@{Id=$case.Id;Source=(Join-Path $case.Project '.venv');State='committed';Verification=($case.Tests -join ', ')})
    }catch{$results.Add(@{Id=$case.Id;Source=(Join-Path $case.Project '.venv');State='pending';Reason=$_.Exception.Message})}
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $repo 'reports\new-python-migrations.json') -Encoding UTF8
    $results[-1] | ConvertTo-Json -Compress
}
