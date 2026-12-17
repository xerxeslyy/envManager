param([string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$node=(Get-Command node.exe).Source
$probe=Join-Path $PSScriptRoot 'Probe-NodeProject.cjs'
$catalog=Get-Content -LiteralPath 'E:\WorkAI10\envManager\data\registry\catalog.json' -Raw -Encoding UTF8 | ConvertFrom-Json
$results=[System.Collections.Generic.List[object]]::new()
foreach($r in @($catalog.resources | Where-Object {$_.kind -eq 'node_modules' -and !$_.protected -and $_.id -ne '2b8bcd1c96c1acc4'})){
    $project=Split-Path -Parent $r.path
    if($r.path.StartsWith('F:\admin\env') -or ((Test-Path -LiteralPath $r.path) -and ((Get-Item -LiteralPath $r.path).Attributes -band [IO.FileAttributes]::ReparsePoint))){continue}
    if((Split-Path -Leaf $r.path) -ne 'node_modules' -or !(Test-Path -LiteralPath (Join-Path $project 'package.json'))){
        $results.Add(@{Id=$r.id;Source=$r.path;State='pending';Reason='历史备份或缺少独立项目清单，保留原目录'})
        continue
    }
    try{
        & $node $probe $project *> (Join-Path 'E:\WorkAI10\envManager\reports' ('node-baseline-'+$r.id+'.log'))
        if($LASTEXITCODE -ne 0){throw '迁移前依赖解析未通过，原环境保留'}
        & (Join-Path $PSScriptRoot 'Migrate-Pilot.ps1') -ResourceId $r.id -Project $project -VerifyCommand @($node,$probe,$project) -Commit -Cli $Cli *> (Join-Path 'E:\WorkAI10\envManager\reports' ('migration-node-'+$r.id+'.log'))
        $results.Add(@{Id=$r.id;Source=$r.path;State='committed';Verification='依赖解析检查；未运行完整应用测试'})
    }catch{$results.Add(@{Id=$r.id;Source=$r.path;State='pending';Reason=$_.Exception.Message})}
    $results | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath 'E:\WorkAI10\envManager\reports\node-migrations.json' -Encoding UTF8
    $results[-1] | ConvertTo-Json -Compress
}
$results | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath 'E:\WorkAI10\envManager\reports\node-migrations.json' -Encoding UTF8
