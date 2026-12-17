$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$managerRoot=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$backupRoot=Join-Path $managerRoot ('reports\yueyangenv-0.3\branding-backups-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null
function Assert-ProjectPath([string]$Path){if(![IO.Path]::GetFullPath($Path).StartsWith($managerRoot+'\',[StringComparison]::OrdinalIgnoreCase)){throw '改名目录超出项目范围'}}
function Rename-Source([string]$Before,[string]$After,[bool]$LegacyLink=$true){
    Assert-ProjectPath $Before;Assert-ProjectPath $After
    if(!(Test-Path -LiteralPath $After)){
        if(!(Test-Path -LiteralPath $Before) -or (Get-Item -LiteralPath $Before -Force).LinkType){throw ('原始目录异常：'+$Before)}
        Move-Item -LiteralPath $Before -Destination $After
    }
    if($LegacyLink -and !(Test-Path -LiteralPath $Before)){New-Item -ItemType Junction -Path $Before -Target $After | Out-Null}
}
$common=Join-Path $managerRoot 'skills\yueyang-env'
Rename-Source (Join-Path $managerRoot 'skills\shared-dev-environment') $common
$commonFile=Join-Path $common 'SKILL.md'
$text=Get-Content -LiteralPath $commonFile -Raw -Encoding UTF8
$text=$text.Replace('name: shared-dev-environment','name: yueyang-env').Replace('EnvManager','YueYangEnv').Replace('# 共享开发环境','# 洋创AI环境 · YueYangEnv')
if($text -notmatch '(?m)^metadata:'){$text=$text.Replace("name: yueyang-env`r`n","name: yueyang-env`r`nmetadata:`r`n  version: 0.3.0`r`n");if($text -notmatch '(?m)^metadata:'){$text=$text.Replace("name: yueyang-env`n","name: yueyang-env`nmetadata:`n  version: 0.3.0`n")}}
Set-Content -LiteralPath $commonFile -Value $text -Encoding UTF8 -NoNewline
@'
interface:
  display_name: "洋创AI环境 · YueYangEnv"
  short_description: "集中管理本机 AI 与开发环境，复用共享运行时并管理版本和项目绑定"
  default_prompt: "使用 $yueyang-env 查询本机环境并复用兼容资源。"
'@ | Set-Content -LiteralPath (Join-Path $common 'agents\openai.yaml') -Encoding UTF8

$plugin=Join-Path $managerRoot 'workbuddy\plugins\yueyang-env'
Rename-Source (Join-Path $managerRoot 'workbuddy\plugins\envmanager-toolkit') $plugin
Rename-Source (Join-Path $plugin 'skills\env-manager') (Join-Path $plugin 'skills\yueyang-env') $false
foreach($file in Get-ChildItem -LiteralPath (Join-Path $plugin 'skills') -Filter '*.md' -Recurse -File){
    $body=Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
    $body=$body.Replace('EnvManager','YueYangEnv').Replace('name: env-manager','name: yueyang-env').Replace('`env-manager`','`yueyang-env`').Replace('skills\shared-dev-environment','skills\yueyang-env')
    if($file.Directory.Name -eq 'yueyang-env'){$body=[regex]::Replace($body,'(?m)^agent_created: true\r?\n','');$body=$body.Replace('# 环境统一入口：YueYangEnv','# 洋创AI环境 · YueYangEnv')}
    Set-Content -LiteralPath $file.FullName -Value $body -Encoding UTF8 -NoNewline
}
foreach($descriptor in @('.codex-plugin','.codebuddy-plugin','.claude-plugin')){
    $file=Join-Path $plugin ($descriptor+'\plugin.json');if(!(Test-Path -LiteralPath $file)){continue}
    $manifest=Get-Content -LiteralPath $file -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
    $manifest.name='yueyang-env';$manifest.version='1.2.0';$manifest.displayName='洋创AI环境 · YueYangEnv';$manifest.description='洋创AI环境（YueYangEnv）：统一管理本机 AI 与开发环境，复用 envctl，并提供 Blender 与 Unity 工作流。'
    $manifest.interface=@{displayName='洋创AI环境 · YueYangEnv';shortDescription='本机 AI 环境、版本与项目绑定管理';brandColor='#147D64'}
    $manifest | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $file -Encoding UTF8
}
$userRoot=[Environment]::GetFolderPath('UserProfile')
foreach($client in @('.codex','.workbuddy','.codebuddy')){
    $entry=Join-Path $userRoot ($client+'\skills\yueyang-env')
    if(Test-Path -LiteralPath $entry){if([IO.DirectoryInfo]::new($entry).ResolveLinkTarget($true).FullName -ne $common){throw ('技能入口已被其他内容占用：'+$entry)}}else{New-Item -ItemType Junction -Path $entry -Target $common | Out-Null}
}
foreach($file in @((Join-Path $userRoot '.codex\AGENTS.md'),(Join-Path $userRoot '.workbuddy\MEMORY.md'),(Join-Path $userRoot '.codebuddy\CODEBUDDY.md'),(Join-Path $managerRoot 'AGENTS.md'))){
    if(!(Test-Path -LiteralPath $file)){continue}
    $tag=[IO.Path]::GetFileName([IO.Path]::GetDirectoryName($file))+'-'+[IO.Path]::GetFileName($file)
    Copy-Item -LiteralPath $file -Destination (Join-Path $backupRoot $tag)
    $body=Get-Content -LiteralPath $file -Raw -Encoding UTF8
    $body=$body.Replace('读取 shared-dev-environment 技能','读取 yueyang-env（洋创AI环境）技能').Replace('使用 EnvManager 管理项目绑定','使用洋创AI环境（YueYangEnv）管理项目绑定')
    Set-Content -LiteralPath $file -Value $body -Encoding UTF8
}
$cli=Join-Path $managerRoot 'src\EnvManager.Cli\bin\Release\net10.0-windows\envctl.exe'
$installed=(& $cli plugin.list --json | ConvertFrom-Json).data
foreach($old in $installed | Where-Object {$_.kind -eq '插件' -and $_.name -eq 'envmanager-toolkit'}){
    $preview=& $cli plugin.rename --id $old.id --file $plugin --json | ConvertFrom-Json;if(!$preview.ok){throw $preview.message}
    $result=& $cli plugin.rename --id $old.id --file $plugin --apply --json | ConvertFrom-Json;if(!$result.ok){throw $result.message}
}
[pscustomobject]@{product='洋创AI环境';english='YueYangEnv';skill='yueyang-env';common=$common;plugin=$plugin;backup=$backupRoot} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $managerRoot 'reports\yueyangenv-0.3\branding.json') -Encoding UTF8
Write-Output '洋创AI环境 / YueYangEnv：软件相关技能与本地插件已改名。'

