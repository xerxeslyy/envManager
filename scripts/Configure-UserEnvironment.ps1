param([string]$Root='F:\admin\env')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$managerHome=Split-Path -Parent $PSScriptRoot
$registry=Join-Path $managerHome 'data\registry'
$variables=[ordered]@{
    ENVMANAGER_ROOT=$Root
    ENVMANAGER_HOME=$managerHome
    MISE_DATA_DIR=(Join-Path $Root 'mise')
    MISE_CACHE_DIR=(Join-Path $Root 'cache\mise')
    MISE_AUTO_INSTALL='false'
    UV_CACHE_DIR=(Join-Path $Root 'cache\uv')
    UV_TOOL_DIR=(Join-Path $Root 'tools\uv')
    UV_PYTHON_DOWNLOADS='never'
    UV_PYTHON_INSTALL_DIR=(Join-Path $Root 'runtimes\uv-python')
    PIP_CACHE_DIR=(Join-Path $Root 'cache\pip')
    NUGET_PACKAGES=(Join-Path $Root 'cache\nuget')
    CARGO_HOME=(Join-Path $Root 'cache\cargo')
    RUSTUP_HOME=(Join-Path $Root 'runtimes\rustup')
    MAMBA_ROOT_PREFIX=(Join-Path $Root 'environments\conda')
    GOPATH=(Join-Path $Root 'cache\go')
    GOCACHE=(Join-Path $Root 'cache\go-build')
    GOTOOLCHAIN='local'
}
$catalog=Get-Content -LiteralPath (Join-Path $registry 'catalog.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach($item in @(@('HF_HOME','huggingface'),@('TORCH_HOME','torch'),@('MODELSCOPE_CACHE','modelscope'),@('PLAYWRIGHT_BROWSERS_PATH','playwright'),@('NPM_CONFIG_CACHE','npm'),@('GRADLE_USER_HOME','gradle'))){
    $resource=$catalog.resources | Where-Object {$_.name -eq $item[1] -and $_.kind -in @('cache','model-cache')} | Select-Object -First 1
    if($resource -and $resource.path.StartsWith($Root+'\') -and (Test-Path -LiteralPath $resource.path)){$variables[$item[0]]=$resource.path}
}
$backup=Join-Path $registry 'user-environment-before.json'
if(!(Test-Path -LiteralPath $backup)){
    $old=[ordered]@{}
    foreach($name in $variables.Keys){$old[$name]=[Environment]::GetEnvironmentVariable($name,'User')}
    $old['PATH']=[Environment]::GetEnvironmentVariable('PATH','User')
    $old | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $backup -Encoding UTF8
}
foreach($item in $variables.GetEnumerator()){[Environment]::SetEnvironmentVariable($item.Key,$item.Value,'User')}
$userPath=[Environment]::GetEnvironmentVariable('PATH','User')
$bin=Join-Path $Root 'bin'
$cli=Join-Path $managerHome 'app\cli'
$oldCli=Join-Path $Root 'manager\cli'
$entries=@($bin,$cli)+@($userPath -split ';' | Where-Object {$_ -and $_ -ne $bin -and $_ -ne $cli -and $_ -ne $oldCli})
[Environment]::SetEnvironmentVariable('PATH',($entries -join ';'),'User')
$npmrc=Join-Path ([Environment]::GetFolderPath('UserProfile')) '.npmrc'
$npmBackup=Join-Path $registry 'npmrc-before.txt'
if((Test-Path -LiteralPath $npmrc) -and !(Test-Path -LiteralPath $npmBackup)){Copy-Item -LiteralPath $npmrc -Destination $npmBackup}
$npmText=if(Test-Path -LiteralPath $npmrc){Get-Content -LiteralPath $npmrc -Raw -Encoding UTF8}else{''}
if($null -eq $npmText){$npmText=''}
$npmText=[regex]::Replace($npmText,'(?m)^store-dir\s*=.*\r?\n?','')
Set-Content -LiteralPath $npmrc -Value ($npmText.TrimEnd()+"`nstore-dir="+(Join-Path $Root 'cache\pnpm').Replace('\','/')+"`n") -Encoding UTF8
$variables | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $registry 'user-environment-current.json') -Encoding UTF8
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class EnvManagerEnvironmentNotification {
 [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
 public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, UIntPtr wParam, string lParam, uint flags, uint timeout, out UIntPtr result);
}
'@
$notificationResult=[UIntPtr]::Zero
[void][EnvManagerEnvironmentNotification]::SendMessageTimeout([IntPtr]0xffff,0x1a,[UIntPtr]::Zero,'Environment',2,3000,[ref]$notificationResult)
Write-Output '共享目录已写入用户环境变量；新启动的终端和应用会继承。原配置已备份。'
