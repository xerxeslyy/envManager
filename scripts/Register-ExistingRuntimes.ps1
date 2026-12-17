param([string]$Root='F:\admin\env')
$ErrorActionPreference='Stop'
$env:MISE_DATA_DIR=Join-Path $Root 'mise'
$env:MISE_CACHE_DIR=Join-Path $Root 'cache\mise'
$catalog=Get-Content -LiteralPath (Join-Path $Root 'registry\catalog.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$runtimes=$catalog.resources | Where-Object {$_.kind -eq 'runtime' -and !$_.protected -and $_.status -eq 'ready' -and $_.name -in @('python','node','go') -and $_.version -match '^\d+\.\d+\.\d+$'}
foreach($group in @($runtimes | Group-Object name,version)){
    $r=$group.Group | Sort-Object @{Expression={$_.path.StartsWith($Root)};Descending=$true},path | Select-Object -First 1
    $entry=Join-Path (Join-Path (Join-Path $Root 'mise\installs') $r.name) $r.version
    if(Test-Path -LiteralPath $entry){continue}
    & (Join-Path $Root 'bin\mise.exe') link ($r.name+'@'+$r.version) $r.path
    if($LASTEXITCODE -ne 0){throw "已有版本登记失败：$($r.name)@$($r.version)"}
}
