param([string]$Root='F:\admin\env')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$prefix=Join-Path $Root 'tools\devcontainers'
$env:NPM_CONFIG_CACHE=Join-Path $Root 'cache\npm'
if(!(Test-Path -LiteralPath (Join-Path $prefix 'devcontainer.cmd'))){
    $version=(& npm.cmd view '@devcontainers/cli' version).Trim()
    if($LASTEXITCODE -ne 0 -or $version -notmatch '^\d+\.\d+\.\d+$'){throw '无法确定 Dev Container CLI 稳定版本'}
    & npm.cmd install --global --prefix $prefix "@devcontainers/cli@$version" --no-audit --no-fund
    if($LASTEXITCODE -ne 0){throw 'Dev Container CLI 安装失败'}
}
& (Join-Path $prefix 'devcontainer.cmd') --version
