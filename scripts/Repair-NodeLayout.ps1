param([string]$Cli='E:\WorkAI10\envManager\artifacts\cli-repair\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$ms=(& $Cli migrations --json | ConvertFrom-Json).data
foreach($m in @($ms | Where-Object {$_.source -match '\\node_modules$' -and $_.state -in @('switched','verified','committed')})){
    $action=if($m.source -match '\\(?:build|out|dist|release|releases|win-unpacked|StreamingAssets)\\|oneclick[^\\]*\\'){'migrate.restore'}else{'migrate.repair-node'}
    Write-Output "$action $($m.source)"
    & $Cli $action --id $m.id --apply --json *> (Join-Path 'E:\WorkAI10\envManager\reports' ('repair-node-'+$m.id+'.log'))
    if($LASTEXITCODE -ne 0){throw "修复未完成：$($m.id)"}
}
