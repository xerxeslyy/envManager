param([string]$OutputDirectory)
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$version=([xml](Get-Content (Join-Path $repo 'Directory.Build.props') -Raw -Encoding UTF8)).Project.PropertyGroup.Version
$packageVersion=$version+'-agpl3'
if(!$OutputDirectory){$OutputDirectory=Join-Path $repo ('artifacts\github-v'+$version+'-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))}
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $OutputDirectory){throw '输出目录已存在，请指定新目录以保留已有发布物。'}
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
function Dotnet([string[]]$Arguments){
    if(Test-Path -LiteralPath (Join-Path $repo '.dev-env.local.json')){& (Join-Path $repo '.dev-env.ps1') -Command (@('dotnet')+$Arguments)}
    else{& dotnet @Arguments}
    if($LASTEXITCODE -ne 0){throw 'dotnet 命令失败'}
}
$binary=Join-Path $OutputDirectory 'YueYangEnv'
$source=Join-Path $OutputDirectory 'source'
New-Item -ItemType Directory -Path $binary,$source | Out-Null
foreach($part in @('Cli','Desktop')){
    Dotnet @('publish',(Join-Path $repo "src\EnvManager.$part\EnvManager.$part.csproj"),'-c','Release','--no-self-contained','--no-restore','-o',(Join-Path $binary ('app\'+$part.ToLowerInvariant())),'--nologo')
}
Copy-Item (Join-Path $binary 'app\cli\envctl.exe') (Join-Path $binary 'app\cli\YueYangEnv.Cli.exe')
Copy-Item (Join-Path $repo 'README.public.md') (Join-Path $source 'README.md')
Copy-Item (Join-Path $repo 'README.public.md') (Join-Path $source 'README.public.md')
Copy-Item (Join-Path $repo 'README.public.md') (Join-Path $binary 'README.md')
Copy-Item (Join-Path $repo 'src\EnvManager.Desktop\Assets\logo.png') (Join-Path $binary 'logo.png')
$binaryReadme=(Get-Content (Join-Path $binary 'README.md') -Raw -Encoding UTF8).Replace('src/EnvManager.Desktop/Assets/logo.png','logo.png')
[IO.File]::WriteAllText((Join-Path $binary 'README.md'),$binaryReadme,[Text.UTF8Encoding]::new($false))
foreach($name in @('Directory.Build.props','global.json','EnvManager.slnx','RELEASE-NOTES.md','THIRD-PARTY-NOTICES.md','LICENSE','NOTICE.md')){Copy-Item (Join-Path $repo $name) (Join-Path $source $name)}
foreach($name in @('RELEASE-NOTES.md','THIRD-PARTY-NOTICES.md','LICENSE','NOTICE.md')){Copy-Item (Join-Path $repo $name) (Join-Path $binary $name)}
foreach($folder in @('src','tests')){
    Get-ChildItem -LiteralPath (Join-Path $repo $folder) -Recurse -File | Where-Object {$_.FullName -notmatch '\\(bin|obj)\\' -and ($_.Extension -in @('.cs','.csproj','.xaml','.ico','.png') -or $_.Name -eq 'packages.lock.json')} | ForEach-Object {
        $relative=$_.FullName.Substring($repo.Length+1);$target=Join-Path $source $relative
        New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null
        Copy-Item -LiteralPath $_.FullName -Destination $target
    }
}
New-Item -ItemType Directory -Path (Join-Path $source 'scripts') | Out-Null
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $source 'scripts\Package-Release.ps1')
@('**/bin/','**/obj/','artifacts/','app/','data/','reports/','logs/','.vs/','.dev-env.local.json','.dev-env.ps1','*.lnk') | Set-Content (Join-Path $source '.gitignore') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $repo 'release-assets') -Destination (Join-Path $source 'release-assets') -Recurse
Copy-Item -LiteralPath (Join-Path $repo 'release-assets\licenses') -Destination (Join-Path $binary 'licenses') -Recurse
Copy-Item -LiteralPath (Join-Path $repo 'release-assets\skills') -Destination (Join-Path $binary 'skills') -Recurse
function Sha256([string]$Path){
    $stream=[IO.File]::OpenRead($Path);$hash=[Security.Cryptography.SHA256]::Create()
    try{return ([BitConverter]::ToString($hash.ComputeHash($stream))).Replace('-','').ToLowerInvariant()}finally{$hash.Dispose();$stream.Dispose()}
}
# The archive is an allowlist export; private workspace files never enter the source tree.
foreach($item in @(@{Path=$binary;Name="YueYangEnv-$packageVersion-windows-x64"},@{Path=$source;Name="YueYangEnv-$packageVersion-source"})){
    $zip=Join-Path $OutputDirectory ($item.Name+'.zip')
    Compress-Archive -Path (Join-Path $item.Path '*') -DestinationPath $zip -CompressionLevel Optimal
    Get-ChildItem $item.Path -Recurse -File -Force | ForEach-Object {[pscustomobject]@{path=$_.FullName.Substring($item.Path.Length+1);bytes=$_.Length;sha256=(Sha256 $_.FullName)}} | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $OutputDirectory ($item.Name+'-manifest.json')) -Encoding UTF8
}
Get-ChildItem $OutputDirectory -Filter '*.zip' | ForEach-Object {((Sha256 $_.FullName)+'  '+$_.Name)} | Set-Content (Join-Path $OutputDirectory 'SHA256SUMS-agpl3.txt') -Encoding ASCII
Write-Output $OutputDirectory
