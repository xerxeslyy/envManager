param([string]$Cli='E:\WorkAI10\envManager\artifacts\cli-repair\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$ms=(& $Cli migrations --json | ConvertFrom-Json).data
$result=[System.Collections.Generic.List[object]]::new()
foreach($m in @($ms | Where-Object {$_.source -match '\\node_modules$' -and $_.state -in @('switched','verified','committed','restored')})){
    $project=Split-Path -Parent $m.source
    & 'D:\Program Files\nodejs\node.exe' (Join-Path $PSScriptRoot 'Probe-NodeProject.cjs') $project *> (Join-Path 'E:\WorkAI10\envManager\reports' ('node-recheck-'+$m.id+'.log'))
    $result.Add(@{Migration=$m.id;Source=$m.source;ExitCode=$LASTEXITCODE;Scope='direct and transitive dependency resolution'})
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath 'E:\WorkAI10\envManager\reports\node-recheck.json' -Encoding UTF8
$result | Group-Object ExitCode | Select-Object Name,Count
