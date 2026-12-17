param(
    [string]$ManagerRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$UserRoot = [Environment]::GetFolderPath('UserProfile')
)
$ErrorActionPreference = 'Stop'
$managerPath = [IO.Path]::GetFullPath($ManagerRoot)
$profilePath = [IO.Path]::GetFullPath($UserRoot)
$skillName = 'code-watermark'
$previousSkillName = 'yueyang-code-watermark'
$skillDirectory = Join-Path $managerPath ('skills\' + $skillName)
$previousDirectory = Join-Path $managerPath ('skills\' + $previousSkillName)
$skillFile = Join-Path $skillDirectory 'SKILL.md'
if (!(Test-Path -LiteralPath $skillFile)) { throw "技能正文不存在：$skillFile" }
$entries = @('.agents', '.codex', '.workbuddy', '.codebuddy') | ForEach-Object {
    Join-Path $profilePath ($_ + '\skills\' + $skillName)
}
foreach ($entry in $entries) {
    if (Test-Path -LiteralPath $entry) {
        $item = Get-Item -LiteralPath $entry -Force
        if (!$item.Target -or [IO.Path]::GetFullPath([string]@($item.Target)[0]) -ne $skillDirectory) {
            throw "技能入口已被其他内容占用，原目录保留：$entry"
        }
    }
}
$backupRoot = Join-Path $managerPath ('reports\code-watermark\install-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$changed = [Collections.Generic.List[string]]::new()
$backups = [Collections.Generic.List[object]]::new()

# QQ 3562706425。
function Write-ManagedBlock([string]$Path, [string]$Name, [string]$PreviousName, [string]$Body, [switch]$Remove) {
    [string]$original = if (Test-Path -LiteralPath $Path) { Get-Content -LiteralPath $Path -Raw -Encoding UTF8 } else { '' }
    if ($null -eq $original) { $original = '' }
    $block = "<!-- $Name -->`n" + $Body.Trim() + "`n<!-- /$Name -->"
    $next = $original
    $found = $false
    foreach ($candidate in @($Name, $PreviousName)) {
        $startMarker = "<!-- $candidate -->"
        $endMarker = "<!-- /$candidate -->"
        $start = $next.IndexOf($startMarker, [StringComparison]::Ordinal)
        if ($start -lt 0) { continue }
        $end = $next.IndexOf($endMarker, $start + $startMarker.Length, [StringComparison]::Ordinal)
        if ($end -lt 0) { throw "规则结束标记缺失，保留原文件：$Path" }
        $replacement = if ($Remove -or $found) { '' } else { $block }
        $next = $next.Substring(0, $start) + $replacement + $next.Substring($end + $endMarker.Length)
        $found = $true
    }
    if (!$found) {
        if ($Remove) { return }
        $next = $block + "`n`n" + $original
    }
    if ($next -ceq $original) { return }
    if (Test-Path -LiteralPath $Path) {
        New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null
        $backup = Join-Path $backupRoot ($backups.Count.ToString('D2') + '-' + [IO.Path]::GetFileName($Path))
        Copy-Item -LiteralPath $Path -Destination $backup
        $backups.Add([pscustomobject]@{ source = $Path; backup = $backup })
    }
    New-Item -ItemType Directory -Path (Split-Path -Parent $Path) -Force | Out-Null
    [IO.File]::WriteAllText($Path, $next, [Text.UTF8Encoding]::new($false))
    $changed.Add($Path)
}

$rule = '共享环境中新建或实质改写自有源码时，执行 `__SKILL_FILE__`。'
$rule = $rule.Replace('__SKILL_FILE__', $skillFile)
foreach ($entry in $entries) {
    if (!(Test-Path -LiteralPath $entry)) {
        New-Item -ItemType Directory -Path (Split-Path -Parent $entry) -Force | Out-Null
        New-Item -ItemType Junction -Path $entry -Target $skillDirectory | Out-Null
        $changed.Add($entry)
    }
}
$ruleFiles = @(
    (Join-Path $profilePath '.codex\AGENTS.md'),
    (Join-Path $profilePath '.workbuddy\MEMORY.md'),
    (Join-Path $profilePath '.codebuddy\CODEBUDDY.md')
)
$overrideFile = Join-Path $profilePath '.codex\AGENTS.override.md'
if (Test-Path -LiteralPath $overrideFile) { $ruleFiles += $overrideFile }
foreach ($file in $ruleFiles) {
    $body = if ((Split-Path -Leaf (Split-Path -Parent $file)) -eq '.codex') {
        '共享环境新建或实质改写自有源码，依项目许可按 `code-watermark` 署名，已有则复用。'
    } else { $rule }
    Write-ManagedBlock $file $skillName $previousSkillName $body
}

# Keep the project-specific license rule and immutable installed versions intact.
$environmentSkills = @(
    (Join-Path $managerPath 'skills\yueyang-env\SKILL.md'),
    (Join-Path $managerPath 'workbuddy\plugins\yueyang-env\skills\yueyang-env\SKILL.md')
)
foreach ($file in $environmentSkills) {
    if (Test-Path -LiteralPath $file) { Write-ManagedBlock $file ($skillName + '-routing') ($previousSkillName + '-routing') '' -Remove }
}
foreach ($entry in $entries) {
    $oldEntry = Join-Path (Split-Path -Parent $entry) $previousSkillName
    $item = Get-Item -LiteralPath $oldEntry -Force -ErrorAction SilentlyContinue
    if ($item.LinkType -eq 'Junction' -and [IO.Path]::GetFullPath([string]@($item.Target)[0]) -in @($previousDirectory, $skillDirectory)) {
        [IO.Directory]::Delete($oldEntry, $false)
        $changed.Add($oldEntry)
    }
}
if ($backups.Count -gt 0) {
    $backups | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $backupRoot 'files.json') -Encoding UTF8
}
[pscustomobject]@{ skill = $skillFile; entries = $entries; changed = $changed.ToArray(); backups = $backups.ToArray() } | ConvertTo-Json -Depth 5
