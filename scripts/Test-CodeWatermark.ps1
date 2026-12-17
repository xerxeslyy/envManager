$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$fixture = Join-Path $repo ('artifacts\code-watermark\installer-' + [Guid]::NewGuid().ToString('N'))
$manager = Join-Path $fixture 'manager'
$testUserRoot = Join-Path $fixture 'profile'
New-Item -ItemType Directory -Path (Join-Path $manager 'skills') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'skills\code-watermark') -Destination (Join-Path $manager 'skills\code-watermark') -Recurse
New-Item -ItemType Directory -Path (Join-Path $manager 'skills\yueyang-env') -Force | Out-Null
$envSkill = Join-Path $manager 'skills\yueyang-env\SKILL.md'
$envOriginal = "---`nname: yueyang-env`ndescription: fixture`n---`n`nOriginal skill body.`n"
$previousName = 'yueyang-code-watermark'
$oldRouting = "<!-- $previousName-routing -->`nOld routing.`n<!-- /$previousName-routing -->`n"
[IO.File]::WriteAllText($envSkill, $envOriginal + $oldRouting, [Text.UTF8Encoding]::new($false))
New-Item -ItemType Directory -Path (Join-Path $testUserRoot '.codex') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $testUserRoot '.workbuddy') -Force | Out-Null
$agents = Join-Path $testUserRoot '.codex\AGENTS.md'
$original = "# Existing instructions`r`n保留已有偏好与其他技能。`r`n"
[IO.File]::WriteAllText($agents, $original, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText((Join-Path $testUserRoot '.workbuddy\MEMORY.md'), '', [Text.UTF8Encoding]::new($false))
$oldTarget = Join-Path $manager ('skills\' + $previousName)
$oldEntry = Join-Path $testUserRoot ('.codebuddy\skills\' + $previousName)
[IO.Directory]::CreateDirectory($oldTarget) | Out-Null
[IO.Directory]::CreateDirectory((Split-Path -Parent $oldEntry)) | Out-Null
New-Item -ItemType Junction -Path $oldEntry -Target $oldTarget | Out-Null
$codeBuddyRules = Join-Path $testUserRoot '.codebuddy\CODEBUDDY.md'
[IO.File]::WriteAllText($codeBuddyRules, "<!-- $previousName -->`nOld rule.`n<!-- /$previousName -->`n" + $original, [Text.UTF8Encoding]::new($false))
$projectFile = Join-Path $manager 'AGENTS.md'
$cachedFile = Join-Path $testUserRoot '.workbuddy\plugins\cache\envmanager-local\yueyang-env\1.2.0\skills\yueyang-env\SKILL.md'
[IO.Directory]::CreateDirectory((Split-Path -Parent $cachedFile)) | Out-Null
[IO.File]::WriteAllText($cachedFile, $envOriginal)
[IO.File]::WriteAllText($projectFile, $original)
$installer = Join-Path $PSScriptRoot 'Install-CodeWatermark.ps1'
$first = (& $installer -ManagerRoot $manager -UserRoot $testUserRoot) | ConvertFrom-Json
if ($first.entries.Count -ne 4) { throw '缺少客户端技能入口' }
$expectedHash = (Get-FileHash -LiteralPath (Join-Path $manager 'skills\code-watermark\SKILL.md')).Hash
foreach ($entry in $first.entries) {
    if ((Get-Item -LiteralPath $entry).LinkType -ne 'Junction' -or (Get-FileHash -LiteralPath (Join-Path $entry 'SKILL.md')).Hash -ne $expectedHash) { throw '客户端没有共享同一技能正文' }
}
if (!(Get-Content -LiteralPath $agents -Raw -Encoding UTF8).EndsWith($original)) { throw '已有用户指令未保留' }
if (!(Get-Content -LiteralPath $envSkill -Raw -Encoding UTF8).StartsWith($envOriginal)) { throw '环境技能正文或 frontmatter 被覆盖' }
$newRule = Get-Content -LiteralPath $codeBuddyRules -Raw -Encoding UTF8
if ((Test-Path -LiteralPath $oldEntry) -or !(Test-Path -LiteralPath $oldTarget) -or $newRule.Contains($previousName) -or !$newRule.Contains($first.skill) -or !$newRule.EndsWith($original)) { throw '旧入口或项目规则迁移错误' }
if ((Get-Content -LiteralPath $envSkill -Raw -Encoding UTF8).Contains($previousName)) { throw '环境技能仍引用旧入口' }
if ((Get-Content -LiteralPath $envSkill -Raw -Encoding UTF8).Contains('watermark-routing')) { throw '环境技能重复路由' }
if ([IO.File]::ReadAllText($cachedFile) -cne $envOriginal -or [IO.File]::ReadAllText($projectFile) -cne $original) { throw '安装器改动版本缓存或项目许可' }
$assets = Join-Path $manager 'skills\code-watermark\assets'
$clean = [IO.File]::ReadAllLines((Join-Path $assets 'logo-watermark-attribution.txt'))
$legacy = [IO.File]::ReadAllLines((Join-Path $assets 'logo-watermark.txt'))
if ($clean[-1] -cne 'QQ 3562706425。' -or ($clean[0..($clean.Length-2)] -join "`n") -cne ($legacy[0..($legacy.Length-2)] -join "`n")) { throw '纯署名模板与图案不符' }
$saved = @($first.backups | Where-Object source -EQ $agents)
if ($saved.Count -ne 1 -or (Get-Content -LiteralPath $saved[0].backup -Raw -Encoding UTF8) -cne $original) { throw '原规则备份不完整' }
$beforeHash = (Get-FileHash -LiteralPath $agents).Hash
$second = (& $installer -ManagerRoot $manager -UserRoot $testUserRoot) | ConvertFrom-Json
if ($second.changed.Count -ne 0 -or (Get-FileHash -LiteralPath $agents).Hash -ne $beforeHash) { throw '重复安装产生了重复规则或额外改动' }
Write-Output 'PASS: 四个共享技能入口、已有规则和技能正文保留、空文件安装、完整备份、重复安装无改动。'
Write-Output ('Isolated artifacts: ' + $fixture)
