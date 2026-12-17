param([string]$MigrationId,[switch]$Execute)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$cli='E:\WorkAI10\envManager\app\cli\envctl.exe'
$plans=Get-Content -LiteralPath 'E:\WorkAI10\envManager\reports\deferred-migrations.json' -Raw -Encoding UTF8 | ConvertFrom-Json
if(!$MigrationId){$plans | Format-Table Migration,Source,NextAction,Reason -AutoSize; Write-Output '正常退出占用应用后，使用 -MigrationId <ID> -Execute 继续单项。';return}
$plan=$plans | Where-Object {$_.Migration -eq $MigrationId} | Select-Object -First 1
if(!$plan){throw '该迁移ID不在本次待处理清单中'}
if(!$Execute){$plan | ConvertTo-Json -Depth 5;return}
& $cli $plan.NextAction --id $MigrationId --apply --json
if($LASTEXITCODE -ne 0){throw '迁移尚未完成；请根据日志处理占用或校验差异。原目录和暂存均保留。'}
Write-Output '已切换并保留旧副本。请先运行真实项目或重新启动对应 AI 应用；验证成功后再执行 migrate.verify 与 migrate.commit。'
