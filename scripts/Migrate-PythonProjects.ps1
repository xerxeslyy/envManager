param([string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe',[switch]$Online)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$env:UV_CACHE_DIR='F:\admin\env\cache\uv'
$env:UV_PYTHON_DOWNLOADS='never'
$resources=(& $Cli list --json | ConvertFrom-Json).data.resources
$results=[System.Collections.Generic.List[object]]::new()
foreach($r in @($resources | Where-Object {$_.kind -eq 'venv' -and !$_.protected -and $_.status -eq 'ready' -and !$_.path.StartsWith('F:\admin\env') -and $_.path -notmatch '\.workbuddy'})){
    $log=Join-Path 'E:\WorkAI10\envManager\reports' ('python-baseline-'+$r.id+'.log')
    try{
        if(Get-CimInstance Win32_Process | Where-Object {$_.ExecutablePath -and $_.ExecutablePath.StartsWith($r.path,[StringComparison]::OrdinalIgnoreCase)}){throw '正在使用：保留原环境，退出相关进程后处理'}
        & 'F:\admin\env\bin\uv.exe' pip check --python $r.executable *> $log
        if($LASTEXITCODE -ne 0){throw '原环境依赖一致性检查失败，保留并报告'}
        & $r.executable -B (Join-Path $PSScriptRoot 'Probe-PythonEnvironment.py') *>> $log
        if($LASTEXITCODE -ne 0){throw '原环境核心包导入失败，保留并报告'}
        & (Join-Path $PSScriptRoot 'Migrate-Pilot.ps1') -ResourceId $r.id -Project (Split-Path -Parent $r.path) -VerifyCommand @($r.executable,'-B',(Join-Path $PSScriptRoot 'Probe-PythonEnvironment.py')) -Commit -Offline:(!$Online) -Cli $Cli *> (Join-Path 'E:\WorkAI10\envManager\reports' ('migration-python-'+$r.id+'.log'))
        $results.Add(@{Id=$r.id;Source=$r.path;State='committed';Validation='精确包版本、pip check、核心包导入；未运行完整项目测试'})
    }catch{$results.Add(@{Id=$r.id;Source=$r.path;State='pending';Reason=$_.Exception.Message})}
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath 'E:\WorkAI10\envManager\reports\python-migrations.json' -Encoding UTF8
    $results[-1] | ConvertTo-Json -Compress
}
