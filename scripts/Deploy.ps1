param([string]$Root='F:\admin\env',[switch]$SkipIntegrations)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$repo=[IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$env:ENVMANAGER_ROOT=$Root;$env:ENVMANAGER_HOME=$repo
$version=([xml](Get-Content (Join-Path $repo 'Directory.Build.props') -Raw -Encoding UTF8)).Project.PropertyGroup.Version
$stageRoot=Join-Path $repo ('artifacts\release-'+$version)
foreach($part in @('Cli','Desktop')){
    & (Join-Path $repo '.dev-env.ps1') -Command @('dotnet','publish',(Join-Path $repo ('src\EnvManager.'+$part+'\EnvManager.'+$part+'.csproj')),'-c','Release','--no-self-contained','--no-restore','-o',(Join-Path $stageRoot $part.ToLowerInvariant()),'--nologo')
    if($LASTEXITCODE -ne 0){throw ($part+' 发布构建失败')}
}
Copy-Item -LiteralPath (Join-Path $stageRoot 'desktop\YueYangEnv.exe') -Destination (Join-Path $stageRoot 'desktop\EnvManager.exe') -Force
Copy-Item -LiteralPath (Join-Path $stageRoot 'cli\envctl.exe') -Destination (Join-Path $stageRoot 'cli\YueYangEnv.Cli.exe') -Force
$backup=Join-Path $repo ('app\rollback-before-'+$version+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
foreach($part in @('cli','desktop')){
    $current=Join-Path $repo ('app\'+$part);$stage=Join-Path $stageRoot $part;$prior=Join-Path $backup $part;$next=Join-Path $repo ('app\'+$part+'-next-'+$version)
    foreach($path in @($current,$stage,$prior,$next)){if(![IO.Path]::GetFullPath($path).StartsWith($repo+'\',[StringComparison]::OrdinalIgnoreCase)){throw '发布路径超出项目目录'}}
    if(Test-Path -LiteralPath $next){throw '发布暂存目录已存在，请检查上一次结果'}
    Copy-Item -LiteralPath $stage -Destination $next -Recurse
    if((Get-Item -LiteralPath (Join-Path $next 'EnvManager.Core.dll')).VersionInfo.ProductVersion -notlike ($version+'*')){throw '发布版本不符'}
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    Move-Item -LiteralPath $current -Destination $prior
    try{Move-Item -LiteralPath $next -Destination $current}catch{Move-Item -LiteralPath $prior -Destination $current;throw}
}
$shell=New-Object -ComObject WScript.Shell
foreach($location in @([Environment]::GetFolderPath('Desktop'),$repo)){
    $newFile=Join-Path $location $(if($location -eq $repo){'YueYangEnv.lnk'}else{'洋创AI环境.lnk'})
    $oldFile=Join-Path $location $(if($location -eq $repo){'EnvManager.lnk'}else{'EnvManager 共享环境.lnk'})
    if((Test-Path -LiteralPath $oldFile) -and !(Test-Path -LiteralPath $newFile)){
        $old=$shell.CreateShortcut($oldFile)
        if($old.TargetPath -eq (Join-Path $repo 'app\desktop\EnvManager.exe')){Move-Item -LiteralPath $oldFile -Destination $newFile}
    }
    $shortcut=$shell.CreateShortcut($newFile);$shortcut.TargetPath=Join-Path $repo 'app\desktop\YueYangEnv.exe';$shortcut.WorkingDirectory=$repo;$shortcut.Description='洋创AI环境 · YueYangEnv';$shortcut.IconLocation=(Join-Path $repo 'app\desktop\YueYangEnv.exe')+',0';$shortcut.Save()
}
$report=Join-Path $repo ('reports\yueyangenv-'+$version);New-Item -ItemType Directory -Path $report -Force | Out-Null
[pscustomobject]@{product='洋创AI环境';english='YueYangEnv';version=$version;desktop=Join-Path $repo 'app\desktop\YueYangEnv.exe';cli=Join-Path $repo 'app\cli\YueYangEnv.Cli.exe';legacyCli=Join-Path $repo 'app\cli\envctl.exe';rollback=$backup} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $report 'deployment.json') -Encoding UTF8
Write-Output ('洋创AI环境 '+$version+' 已发布；envctl 和旧程序入口继续兼容。')
if(!$SkipIntegrations){
    & (Join-Path $PSScriptRoot 'Install-YueYangBranding.ps1')
    & (Join-Path $PSScriptRoot 'Install-CodeWatermark.ps1')
}
