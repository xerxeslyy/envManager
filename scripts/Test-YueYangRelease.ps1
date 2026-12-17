$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$repo=Split-Path -Parent $PSScriptRoot
$releaseVersion=([xml](Get-Content (Join-Path $repo 'Directory.Build.props') -Raw -Encoding UTF8)).Project.PropertyGroup.Version
$report=Join-Path $repo ('reports\yueyangenv-'+$releaseVersion)
$desktop=Join-Path $repo 'app\desktop\YueYangEnv.exe'
$cli=Join-Path $repo 'app\cli\YueYangEnv.Cli.exe'
$results=[Collections.Generic.List[object]]::new()
function Check([bool]$Condition,[string]$Name){if(!$Condition){throw ('FAIL: '+$Name)};$results.Add([pscustomobject]@{name=$Name;result='PASS'})}
$version=(Get-Item -LiteralPath $desktop).VersionInfo
Check ($version.ProductName -eq '洋创AI环境 · YueYangEnv' -and $version.ProductVersion -like ($releaseVersion+'*')) '正式程序名称与版本元数据'
$help=(& $cli --help) -join "`n"
Check ($help.Contains('洋创AI环境') -and $help.Contains('YueYangEnv')) 'YueYangEnv 英文命令入口'
$legacyHelp=(& (Join-Path $repo 'app\cli\envctl.exe') --help) -join "`n"
Check ($legacyHelp -eq $help) '原 envctl 命令兼容'
$plugins=(& $cli plugin.list --json | ConvertFrom-Json).data
foreach($client in @('codex','workbuddy')){
    $skill=@($plugins | Where-Object {$_.client -eq $client -and $_.kind -eq '技能' -and $_.name -eq 'yueyang-env'})
    Check ($skill.Count -eq 1 -and (Test-Path -LiteralPath (Join-Path $skill[0].path 'SKILL.md'))) ($client+' 环境技能新名称与去重')
}
Check (@($plugins | Where-Object {$_.name -in @('envmanager-toolkit','env-manager','shared-dev-environment')}).Count -eq 0) '活动清单不再展示旧插件技能名称'
$plugin=@($plugins | Where-Object {$_.client -eq 'workbuddy' -and $_.kind -eq '插件' -and $_.name -eq 'yueyang-env'})
Check ($plugin.Count -eq 1 -and $plugin[0].version -eq '1.2.0') 'WorkBuddy 插件改名与版本注册'
$manifest=Get-Content -LiteralPath (Join-Path $plugin[0].path '.codebuddy-plugin\plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Check ($manifest.interface.displayName -eq '洋创AI环境 · YueYangEnv') '插件显示名称'
Check (Test-Path -LiteralPath (Join-Path $plugin[0].path 'skills\yueyang-env\SKILL.md')) '插件内技能入口改名'
$common=Join-Path $repo 'skills\yueyang-env'
$uiMetadata=Get-Content -LiteralPath (Join-Path $common 'agents\openai.yaml') -Raw -Encoding UTF8
Check ($uiMetadata.Contains('洋创AI环境 · YueYangEnv') -and $uiMetadata.Contains('$yueyang-env')) 'Codex 技能界面元数据与调用名称'
$legacyBody=Get-Content -LiteralPath (Join-Path $repo 'skills\shared-dev-environment\SKILL.md') -Raw -Encoding UTF8
Check ($legacyBody -eq (Get-Content -LiteralPath (Join-Path $common 'SKILL.md') -Raw -Encoding UTF8)) '旧技能路径仍指向同一正文'
$shell=New-Object -ComObject WScript.Shell
$shortcut=$shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) '洋创AI环境.lnk'))
Check ($shortcut.TargetPath -eq $desktop -and $shortcut.IconLocation -like '*YueYangEnv.exe*') '桌面快捷方式名称、目标与图标'
foreach($case in @(
    @{file='main-light-check.json';args=@('--check-ui','--theme','典雅')},
    @{file='main-dark-compact-check.json';args=@('--check-ui','--theme','暗色','--compact')},
    @{file='plugins-dark-check.json';args=@('--check-plugins','--theme','暗色')},
    @{file='software-light-compact-check.json';args=@('--check-plugins','--theme','典雅','--compact','--software')}
)){
    $target=Join-Path $report $case.file
    $arguments=@($case.args[0],$target)+@($case.args | Select-Object -Skip 1)
    $process=Start-Process -FilePath $desktop -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if(!$process.WaitForExit(30000)){throw ('界面检查超时：'+$case.file)}
    $result=Get-Content -LiteralPath $target -Raw -Encoding UTF8 | ConvertFrom-Json
    Check ($process.ExitCode -eq 0 -and $result.result -eq 'PASS' -and $result.style.result -eq 'PASS') $case.file
}
foreach($case in @(
    @{file='main-light.png';args=@('--screenshot','--theme','典雅')},
    @{file='main-dark.png';args=@('--screenshot','--theme','暗色')},
    @{file='plugins-light.png';args=@('--screenshot-plugins','--theme','典雅')},
    @{file='plugins-dark.png';args=@('--screenshot-plugins','--theme','暗色')},
    @{file='software-compact.png';args=@('--screenshot-plugins','--theme','典雅','--software','--compact')}
)){
    $target=Join-Path $report $case.file
    $arguments=@($case.args[0],$target)+@($case.args | Select-Object -Skip 1)
    $process=Start-Process -FilePath $desktop -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if(!$process.WaitForExit(30000) -or $process.ExitCode -ne 0){throw ('截图失败：'+$case.file)}
    Check ((Get-Item -LiteralPath $target).Length -gt 10000) $case.file
}
$legacy=Start-Process -FilePath (Join-Path $repo 'app\desktop\EnvManager.exe') -ArgumentList '--smoke' -WindowStyle Hidden -PassThru
Check ($legacy.WaitForExit(30000) -and $legacy.ExitCode -eq 0) '旧程序入口兼容'
$results | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $report 'release-checks.json') -Encoding UTF8
$results | Format-Table -AutoSize
