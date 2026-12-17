param([string]$Root='F:\admin\env')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$registry=Join-Path (Split-Path -Parent $PSScriptRoot) 'data\registry'
$backup=Join-Path $registry 'user-environment-before.json'
$values=Get-Content -LiteralPath $backup -Raw -Encoding UTF8 | ConvertFrom-Json
foreach($property in $values.PSObject.Properties){[Environment]::SetEnvironmentVariable($property.Name,$property.Value,'User')}
if(!$values.PSObject.Properties['ENVMANAGER_HOME']){[Environment]::SetEnvironmentVariable('ENVMANAGER_HOME',$null,'User')}
$npmrc=Join-Path ([Environment]::GetFolderPath('UserProfile')) '.npmrc'
$npmBackup=Join-Path $registry 'npmrc-before.txt'
if(Test-Path -LiteralPath $npmBackup){Copy-Item -LiteralPath $npmBackup -Destination $npmrc -Force}
elseif(Test-Path -LiteralPath $npmrc){$text=Get-Content -LiteralPath $npmrc -Raw -Encoding UTF8; Set-Content -LiteralPath $npmrc -Value ([regex]::Replace($text,'(?m)^store-dir=F:/admin/env/cache/pnpm\r?\n?','')) -Encoding UTF8}
Write-Output '已恢复迁移前的用户环境变量。目录迁移请使用对应迁移ID的 rollback 操作。'
