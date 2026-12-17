$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$repo=Split-Path -Parent $PSScriptRoot
$cli=Join-Path $repo 'app\cli\envctl.exe'
$project=[IO.Path]::GetFullPath('E:\WorkZZEdu\CADAI\Show\admin-frontend')
$target=[IO.Path]::GetFullPath((Join-Path $project 'node_modules.pnpm-backup'))
if([IO.Path]::GetDirectoryName($target) -ne $project -or [IO.Path]::GetFileName($target) -ne 'node_modules.pnpm-backup'){throw '删除目标范围不符'}
if(!(Test-Path -LiteralPath $target)){Write-Output '旧备份已经不存在';return}
if((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '备份根目录是链接，停止'}
$active=Get-Item -LiteralPath (Join-Path $project 'node_modules') -Force
if($active.LinkType -ne 'Junction' -or $active.Target -notcontains 'F:\admin\env\environments\node\Node 依赖-9d8ce41cc13d724a\node_modules'){throw '活动依赖路径变化'}
$build=Get-Content -LiteralPath (Join-Path $repo 'reports\admin-frontend-build.log') -Encoding UTF8 -Raw
if($build -notmatch 'Build complete'){throw '缺少当前活动依赖的成功构建记录'}
$result=(& $cli bind --project $project --id '9d8ce41cc13d724a' --apply --json | ConvertFrom-Json)
if(!$result.ok){throw $result.message}
$catalog=Get-Content -LiteralPath (Join-Path $repo 'data\registry\catalog.json') -Encoding UTF8 -Raw | ConvertFrom-Json
if($catalog.projects | Where-Object {@($_.resources.PSObject.Properties.Value) -contains '0ce0ef598a26f217'}){throw '旧备份仍被其他项目绑定'}
if(Get-CimInstance Win32_Process | Where-Object {$_.ExecutablePath -and $_.ExecutablePath.StartsWith($target+'\',[StringComparison]::OrdinalIgnoreCase)}){throw '备份存在运行进程'}
$script:logicalBytes=0L;$script:fileCount=0
function Remove-BackupTree([string]$path){
    $full=[IO.Path]::GetFullPath($path)
    if($full -ne $target -and !$full.StartsWith($target+'\',[StringComparison]::OrdinalIgnoreCase)){throw '删除超出备份目录'}
    foreach($entry in Get-ChildItem -LiteralPath $full -Force){
        if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){
            if($entry.Attributes -band [IO.FileAttributes]::Directory){[IO.Directory]::Delete($entry.FullName)}else{[IO.File]::Delete($entry.FullName)}
        }elseif($entry.PSIsContainer){Remove-BackupTree $entry.FullName}
        else{$script:logicalBytes+=$entry.Length;$script:fileCount++;Remove-Item -LiteralPath $entry.FullName -Force}
    }
    [IO.Directory]::Delete($full)
}
$freeBefore=[IO.DriveInfo]::new('E:\').AvailableFreeSpace
Remove-BackupTree $target
@{path=$target;state='deleted';logicalBytes=$script:logicalBytes;files=$script:fileCount;freedBytes=([IO.DriveInfo]::new('E:\').AvailableFreeSpace-$freeBefore);active=$active.Target;verification='admin-frontend-build.log';resourceId='0ce0ef598a26f217'} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $repo 'reports\removed-node-backup.json') -Encoding UTF8
Write-Output '已删除通过当前项目构建验证的历史 pnpm 副本；活动 F 盘依赖与兼容链接保留。'
