param([string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$plans=[System.Collections.Generic.List[object]]::new()
$cases=@(
    @{Id='d4d081f9c6575109';Target='F:\admin\env\runtimes\python\3.12.9-existing';Reason='Blender MCP 正在使用全局 Python；先正常退出该服务'},
    @{Id='669d7db07996d135';Target='F:\admin\env\environments\python\blender-lab-mcp';Reason='Blender MCP 正在运行；退出后重建并验证'},
    @{Id='1d321954b044a5da';Target='F:\admin\env\app-runtimes\codex-runtimes';Reason='本次 Codex 会话仍在运行；退出 Codex 后执行'},
    @{Id='3a973434eb5f9c86';Target='F:\admin\env\app-runtimes\workbuddy-binaries';Reason='退出 Codex / WorkBuddy 后执行，重新启动应用后验证'}
)
$existing=(& $Cli migrations --json | ConvertFrom-Json).data
$resources=(& $Cli list --json | ConvertFrom-Json).data.resources
foreach($case in $cases){
    if(@($resources | Where-Object {$_.id -eq $case.Id -and $_.path.StartsWith('F:\admin\env\')}).Count){continue}
    $m=$existing | Where-Object {$_.resourceId -eq $case.Id -and $_.state -eq 'planned'} | Select-Object -First 1
    if(!$m){$result=(& $Cli migrate.plan --id $case.Id --target $case.Target --apply --json | ConvertFrom-Json); if(!$result.ok){Write-Warning $result.message;continue};$m=$result.data}
    $plans.Add(@{Migration=$m.id;Source=$m.source;Target=$m.target;NextAction='migrate.apply';Reason=$case.Reason})
}
foreach($m in @($existing | Where-Object {$_.state -eq 'failed' -and $_.source -match 'ms-playwright$|npm-cache$|Program Files\\nodejs$'})){
    $plans.Add(@{Migration=$m.id;Source=$m.source;Target=$m.target;NextAction='migrate.resume';Reason='Windows 拒绝重命名（权限或占用）；退出相关应用后，在拥有目录权限的终端继续'})
}
$plans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath 'E:\WorkAI10\envManager\reports\deferred-migrations.json' -Encoding UTF8
