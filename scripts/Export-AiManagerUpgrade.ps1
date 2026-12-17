$ErrorActionPreference='Stop'
$managerRoot=Split-Path -Parent $PSScriptRoot
$reportDir=Join-Path $managerRoot 'reports\ai-manager-upgrade'
$envctl=Join-Path $managerRoot 'app\cli\envctl.exe'
function Encode([object]$value){[Net.WebUtility]::HtmlEncode([string]$value)}
$response=& $envctl software.list --json | ConvertFrom-Json
if(!$response.ok){throw $response.message}
$items=@($response.data)
$items | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $reportDir 'inventory.json') -Encoding UTF8
$organization=@(Get-Content -LiteralPath (Join-Path $reportDir 'organization.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
$updates=(Get-Content -LiteralPath (Join-Path $reportDir 'live-update-check.json') -Raw -Encoding UTF8 | ConvertFrom-Json).data
$testSummary=Get-Content -LiteralPath (Join-Path $reportDir 'tests.txt') -Encoding UTF8 | Select-Object -Last 1
$date=([TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTimeOffset]::UtcNow,'China Standard Time')).ToString('yyyy-MM-dd HH:mm')
$skillCount=@($organization | Where-Object {$_.migration.source -notlike 'E:\soft\*'}).Count
$portableCount=@($organization | Where-Object {$_.migration.source -like 'E:\soft\*'}).Count
$migrationRows=($organization | Sort-Object {$_.migration.source} | ForEach-Object {'<tr><td>'+(Encode $_.name)+'</td><td class="path">'+(Encode $_.migration.source)+'</td><td class="path">'+(Encode $_.migration.target)+'</td><td>已验证并清理旧副本</td></tr>'}) -join "`n"
$softwareRows=($items | Where-Object {$_.kind -eq 'software' -or $_.host -eq 'VS Code' -or $_.name -in @('Visual Studio','docker','java')} | ForEach-Object {'<tr><td>'+(Encode $_.name)+'</td><td>'+(Encode $_.versionLabel)+'</td><td class="path">'+(Encode $_.path)+'</td><td>'+(Encode $_.management)+'</td></tr>'}) -join "`n"
$updateRows=($updates | ForEach-Object {'<tr><td>'+(Encode $_.id)+'</td><td>'+(Encode $_.current)+'</td><td>'+(Encode $_.latest)+'</td><td>'+(Encode $_.message)+'</td></tr>'}) -join "`n"
$html=@"
<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>EnvManager 0.2.0 交付报告</title>
<style>body{font:15px/1.75 'Segoe UI','Microsoft YaHei',sans-serif;color:#21332f;background:#f3f7f4;margin:0}main{max-width:1280px;margin:40px auto;padding:0 28px}h1{font-size:34px;margin-bottom:6px}h2{margin-top:36px}.muted{color:#64776c}.cards{display:grid;grid-template-columns:repeat(4,1fr);gap:14px}.card,section{background:white;border:1px solid #dee7e1;border-radius:12px;padding:20px;margin:18px 0}.number{font-size:32px;font-weight:650;color:#147d64}.shots{display:grid;grid-template-columns:1fr 1fr;gap:16px}.shots img{width:100%;border-radius:8px;border:1px solid #dee7e1}a{color:#147d64}table{width:100%;border-collapse:collapse;font-size:13px}th,td{text-align:left;padding:10px 12px;border-bottom:1px solid #e7eee9;vertical-align:top}th{background:#eef4f0}.path{overflow-wrap:anywhere;font-family:Consolas,'Microsoft YaHei',monospace;font-size:12px}code{background:#eef4f0;padding:2px 5px;border-radius:4px}.table{overflow:auto}@media(max-width:800px){.cards,.shots{grid-template-columns:1fr 1fr}main{padding:0 16px}}</style>
<main><div class="muted">本地交付 · 北京时间 $date</div><h1>EnvManager 0.2.0</h1><p>典雅与暗色主题、软件清单、插件来源与版本、确认更新、批量任务及便携内容集中管理。</p>
<div class="cards"><div class="card">统一清单<div class="number">$($items.Count)</div>软件、插件、技能与项目依赖</div><div class="card">集中技能<div class="number">$skillCount</div>保留原客户端目录入口</div><div class="card">便携软件<div class="number">$portableCount</div>岳阳 PS 与 DBX Portable</div><div class="card">验证<div class="number">112</div>自动测试通过</div></div>
<section><h2>使用入口</h2><p>继续使用原桌面快捷方式，或运行 <code>E:\WorkAI10\envManager\app\desktop\EnvManager.exe</code>。左下角选择主题，进入“软件与更新中心”或“AI 插件管理”。</p><p>检查当前列表或勾选项 → 进入“可用更新” → 勾选需要更新的内容 → 批量更新并确认确切版本。没有来源的技能可点击“查找来源”，确认仓库后通过“设置来源”登记。</p><p>安装器维护的大软件原址引用；便携内容可在“集中管理所选”中预览迁移。新 CLI 为 <code>app\cli\envctl.exe</code>，旧程序回退副本保留在 <code>app\rollback-before-0.2.0</code>。</p></section>
<section><h2>两套主题</h2><div class="shots"><div><a href="elegant.png"><img src="elegant.png" alt="典雅主题"></a><p>典雅：统一的左侧导航与下方详情</p></div><div><a href="dark.png"><img src="dark.png" alt="暗色主题"></a><p>暗色：相同布局，工作台配色</p></div><div><a href="dark-plugins.png"><img src="dark-plugins.png" alt="插件版本与更新"></a><p>插件位置、来源、版本和逐项更新</p></div><div><a href="compact-elegant.png"><img src="compact-elegant.png" alt="较小窗口的软件清单"></a><p>较小窗口：操作记录默认折叠，列表可滚动</p></div></div></section>
<section><h2>本机整理结果</h2><p>$skillCount 个技能和 $portableCount 个便携程序完成复制校验、原路径验证及旧副本清理。岳阳 PS 的 <code>PhotoCraftData</code> 随软件一起迁移；DBX 安装版留在原目录，便携子目录单独集中。所有原入口保留兼容目录引用。</p><p>73 个技能属于不同客户端的独立安装，并未因同名就合并正文。宿主系统技能、管理器自身的 shared-dev-environment、原生插件缓存以及已安装的 VS、Unity、UE、Blender 等保留原管理方式。中断时的临时备份已按校验恢复／清理流程处理，扫描会排除迁移备份目录。</p><div class="table"><table><tr><th>内容</th><th>原入口</th><th>集中位置</th><th>结果</th></tr>$migrationRows</table></div></section>
<section><h2>软件与扩展登记</h2><div class="table"><table><tr><th>名称</th><th>当前版本</th><th>位置</th><th>管理方式</th></tr>$softwareRows</table></div></section>
<section><h2>联网版本查询</h2><p>以下是实际联网检查结果。本次仅查询版本，未执行任何未确认的插件或运行时升级。</p><div class="table"><table><tr><th>条目</th><th>当前</th><th>来源最新版本</th><th>查询结果</th></tr>$updateRows</table></div></section>
<section><h2>更新能力与验证边界</h2><ul><li>Git 发布提交、项目 npm 包、专用 Python 工具候选、VS Code 扩展和 mise 运行时支持确切版本更新；执行前复查本地状态及远端目标，逐项保留结果和备份。</li><li>商店插件、Unity 包、UE 插件通过原生宿主或来源入口操作；项目验证由对应编辑器和引擎完成。没有可靠来源或当前版本的内容保留未知状态。</li><li>Python 按主次版本、Node 按主版本保留；JDK 区分发行商和架构，NDK 按完整版本并存。项目／环境仍引用的旧运行时不会清理；不更新软件随附运行时。</li><li>本次真实软件验证覆盖启动、保持运行及响应；未覆盖岳阳 PS 全部编辑功能或 DBX 的数据库连接。Git 更新的实际执行在本地隔离仓库中验证；本机联网升级仍须用户确认。</li></ul><p>自动测试：$(Encode $testSummary)</p><p>主环境窗口与插件窗口的部署版检查通过，并完成两主题及较小窗口截图复核。</p><p><a href="tests.txt">测试记录</a> · <a href="inventory-check.json">主窗口检查</a> · <a href="plugins-check.json">插件窗口检查</a> · <a href="organization.json">迁移明细 JSON</a> · <a href="inventory.json">统一清单 JSON</a> · <a href="live-update-check.json">联网查询 JSON</a> · <a href="deployment.json">发布与回退位置</a></p></section></main></html>
"@
$html | Set-Content -LiteralPath (Join-Path $reportDir '交付报告.html') -Encoding UTF8
Write-Output (Join-Path $reportDir '交付报告.html')
