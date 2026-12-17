param([switch]$Apply)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$repo=Split-Path -Parent $PSScriptRoot
$oldRoot=[IO.Path]::GetFullPath('F:\admin\env')
$cli=Join-Path $repo 'app\cli\envctl.exe'
$catalog=(& $cli list --json | ConvertFrom-Json)
if(!$catalog.ok){throw 'E 盘 CLI 尚未通过查询'}
if(!(Test-Path -LiteralPath (Join-Path $repo 'data\registry\relocation-complete.json'))){throw '缺少登记库迁移验证记录'}
foreach($homeDir in @('C:\Users\ROG\.codex','C:\Users\ROG\.workbuddy','C:\Users\ROG\.codebuddy')){
    if((Get-Item -LiteralPath (Join-Path $homeDir 'skills\shared-dev-environment')).Target -notcontains (Join-Path $repo 'skills\shared-dev-environment')){throw '技能尚未迁至 E 盘'}
}
$targets=@('manager','registry','reports','logs','skills') | ForEach-Object {[IO.Path]::GetFullPath((Join-Path $oldRoot $_))} | Where-Object {Test-Path -LiteralPath $_}
foreach($target in $targets){
    if([IO.Path]::GetDirectoryName($target) -ne $oldRoot){throw "目标不在规定的旧管理目录：$target"}
    $queue=[Collections.Generic.Queue[string]]::new();$queue.Enqueue($target)
    while($queue.Count){
        $dir=$queue.Dequeue()
        if((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "不遍历目录链接：$dir"}
        foreach($entry in Get-ChildItem -LiteralPath $dir -Force){
            if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "旧管理目录中含有链接，保留：$($entry.FullName)"}
            if($entry.PSIsContainer){$queue.Enqueue($entry.FullName)}
        }
    }
}
if(!$Apply){$targets;return}
if(Get-CimInstance Win32_Process | Where-Object {$_.ExecutablePath -and $_.ExecutablePath.StartsWith($oldRoot+'\manager\',[StringComparison]::OrdinalIgnoreCase)}){throw '旧版管理器仍在运行'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=Join-Path $repo 'data\previous-manager-layout.zip'
if(Test-Path -LiteralPath $archive){throw '旧布局备份已存在；保留现场供核对'}
$zip=[IO.Compression.ZipFile]::Open($archive,[IO.Compression.ZipArchiveMode]::Create)
$files=[Collections.Generic.List[object]]::new()
try{
    foreach($target in $targets){
        foreach($file in Get-ChildItem -LiteralPath $target -File -Force -Recurse){
            $relative=$file.FullName.Substring($oldRoot.Length+1).Replace('\','/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$relative,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
            $files.Add(@{path=$file.FullName;entry=$relative;hash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash;bytes=$file.Length})
        }
    }
}finally{$zip.Dispose()}
$zip=[IO.Compression.ZipFile]::OpenRead($archive)
try{
    foreach($file in $files){
        $entry=$zip.GetEntry($file.entry);if(!$entry){throw '备份缺少文件'}
        $stream=$entry.Open();$hash=[Security.Cryptography.SHA256]::Create()
        try{$actual=([BitConverter]::ToString($hash.ComputeHash($stream))).Replace('-','')}finally{$stream.Dispose();$hash.Dispose()}
        if($actual -ne $file.hash){throw "备份校验失败：$($file.path)"}
        if((Get-FileHash -LiteralPath $file.path -Algorithm SHA256).Hash -ne $file.hash){throw "备份期间原文件发生变化：$($file.path)"}
    }
}finally{$zip.Dispose()}
foreach($target in $targets){Remove-Item -LiteralPath $target -Recurse -Force}
@{removed=$targets;archive=$archive;files=$files.Count;logicalBytes=($files | Measure-Object bytes -Sum).Sum;verified='SHA256 archive + source'} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $repo 'reports\former-layout-removed.json') -Encoding UTF8
Write-Output 'F 盘旧管理程序、登记库、报告和技能目录已清除；校验后的恢复备份位于 E 盘 data 目录。'
