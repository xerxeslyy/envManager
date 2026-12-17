param([string]$Root='F:\admin\env')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$bin=Join-Path $Root 'bin'
$downloads=Join-Path $Root 'cache\downloads'
New-Item -ItemType Directory -Force -Path $bin,$downloads | Out-Null
$uv=Get-Command uv.exe -ErrorAction SilentlyContinue
if (!(Test-Path -LiteralPath (Join-Path $bin 'uv.exe')) -and $uv) { Copy-Item -LiteralPath $uv.Source -Destination (Join-Path $bin 'uv.exe') }
if (!(Test-Path -LiteralPath (Join-Path $bin 'mise.exe'))) {
    $version='v2026.9.18'
    $name="mise-$version-windows-x64.exe"
    $base="https://github.com/jdx/mise/releases/download/$version"
    $file=Join-Path $downloads $name
    if (!(Test-Path -LiteralPath $file)) { Invoke-WebRequest "$base/$name" -OutFile $file }
    $sumFile=Join-Path $downloads 'mise-SHASUMS256.txt'
    Invoke-WebRequest "$base/SHASUMS256.txt" -OutFile $sumFile
    $sums=Get-Content -LiteralPath $sumFile -Raw -Encoding UTF8
    $line=($sums -split '\r?\n' | Where-Object {$_ -match ([regex]::Escape($name)+'$')})
    if (!$line) {throw 'mise 官方清单缺少文件摘要'}
    $expected=($line.Trim() -split '\s+')[0]
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) {throw 'mise SHA256 校验失败'}
    Copy-Item -LiteralPath $file -Destination (Join-Path $bin 'mise.exe')
}
if (!(Test-Path -LiteralPath (Join-Path $bin 'micromamba.exe'))) {
    $base='https://github.com/mamba-org/micromamba-releases/releases/download/2.9.0-0'
    $file=Join-Path $downloads 'micromamba.exe'
    Invoke-WebRequest "$base/micromamba-win-64" -OutFile $file
    $sumFile=Join-Path $downloads 'micromamba.sha256'
    Invoke-WebRequest "$base/micromamba-win-64.sha256" -OutFile $sumFile
    $expected=((Get-Content -LiteralPath $sumFile -Raw -Encoding UTF8).Trim() -split '\s+')[0]
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) {throw 'micromamba SHA256 校验失败'}
    Copy-Item -LiteralPath $file -Destination (Join-Path $bin 'micromamba.exe')
}
$env:MISE_DATA_DIR=Join-Path $Root 'mise'
$env:MISE_CACHE_DIR=Join-Path $Root 'cache\mise'
$env:MISE_AUTO_INSTALL='false'
& (Join-Path $bin 'mise.exe') --version
& (Join-Path $bin 'uv.exe') --version
& (Join-Path $bin 'micromamba.exe') --version
if ($LASTEXITCODE -ne 0) {throw '后端验证失败'}


