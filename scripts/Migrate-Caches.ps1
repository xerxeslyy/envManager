param([string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$catalog=Get-Content -LiteralPath 'E:\WorkAI10\envManager\data\registry\catalog.json' -Raw -Encoding UTF8 | ConvertFrom-Json
$results=[System.Collections.Generic.List[object]]::new()
$cases=@(
    @{Name='rustup';Command=@('C:\Users\ROG\.cargo\bin\rustc.exe','--version')},
    @{Name='cargo';Command=@('C:\Users\ROG\.cargo\bin\cargo.exe','--version')},
    @{Name='nuget';Command=@('C:\Program Files\dotnet\dotnet.exe','build','E:\WorkAI9\OCR\WebOCR\WebOCR.csproj','--no-restore','--nologo','--verbosity','quiet')},
    @{Name='pip';Command=@('C:\Users\ROG\AppData\Local\Programs\Python\Python312\python.exe','-B','-m','pip','cache','info')},
    @{Name='pnpm';Command=@('D:\Program Files\nodejs\pnpm.cmd','store','status','--store-dir','F:\admin\env\cache\pnpm')},
    @{Name='playwright';Command=@('C:\Users\ROG\AppData\Local\Programs\Python\Python312\python.exe','-B','-c','from pathlib import Path; p=Path(r"F:\admin\env\cache\playwright"); assert any(p.rglob("chrome.exe")); print("browser executable found")')},
    @{Name='huggingface';Command=@('C:\Users\ROG\AppData\Local\Programs\Python\Python312\python.exe','-B','-c','from huggingface_hub import scan_cache_dir; x=scan_cache_dir(r"F:\admin\env\models\huggingface\hub"); print(len(x.repos),x.size_on_disk); assert len(x.repos)>0')},
    @{Name='torch';Command=@('C:\Users\ROG\AppData\Local\Programs\Python\Python312\python.exe','-B','-c','import torch; from pathlib import Path; p=Path(torch.hub.get_dir()); print(p); assert str(p).lower().startswith("f:"); assert p.exists()')}
)
foreach($case in $cases){
    $r=$catalog.resources | Where-Object {$_.name -eq $case.Name -and $_.kind -in @('cache','model-cache') -and !$_.path.StartsWith('F:\admin\env')} | Select-Object -First 1
    if(!$r){continue}
    try{
        & (Join-Path $PSScriptRoot 'Migrate-Pilot.ps1') -ResourceId $r.id -VerifyCommand $case.Command -Commit -Cli $Cli *> (Join-Path 'E:\WorkAI10\envManager\reports' ('migration-'+$case.Name+'.log'))
        $results.Add(@{Name=$case.Name;State='committed';Source=$r.path})
    }catch{$results.Add(@{Name=$case.Name;State='pending';Source=$r.path;Reason=$_.Exception.Message})}
    $results | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath 'E:\WorkAI10\envManager\reports\cache-migrations.json' -Encoding UTF8
    $results[-1] | ConvertTo-Json -Compress
}
