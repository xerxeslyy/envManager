$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$root='C:\Users\ROG\.workbuddy\binaries'
$node=Join-Path $root 'node\versions\22.22.2-3\node.exe'
$python=Join-Path $root 'python\versions\3.13.12\python.exe'
$venv=Join-Path $root 'python\envs\default\Scripts\python.exe'
foreach($runtime in @($node,$python,$venv)){
    if(!(Test-Path -LiteralPath $runtime)){throw "运行时缺失：$runtime"}
    & $runtime --version
    if($LASTEXITCODE -ne 0){throw "运行时无法启动：$runtime"}
}
& $python -B (Join-Path $PSScriptRoot 'Probe-PythonEnvironment.py')
if($LASTEXITCODE -ne 0){throw 'WorkBuddy Python 包导入失败'}
& $venv -B (Join-Path $PSScriptRoot 'Probe-PythonEnvironment.py')
if($LASTEXITCODE -ne 0){throw 'WorkBuddy 默认环境包导入失败'}
& $node (Join-Path $PSScriptRoot 'Probe-NodeRuntime.cjs')
if($LASTEXITCODE -ne 0){throw 'WorkBuddy Node/npm 验证失败'}
$git=Get-ChildItem -LiteralPath (Join-Path $root 'PortableGit') -Filter 'git.exe' -File -Recurse | Select-Object -First 1 -ExpandProperty FullName
if(!$git){throw 'PortableGit 未找到'}
& $git --version
if($LASTEXITCODE -ne 0){throw 'WorkBuddy PortableGit 验证失败'}
Write-Output 'WorkBuddy runtime binaries and imports: PASS; desktop AI session not exercised.'
