param([string]$Cli='E:\WorkAI10\envManager\app\cli\envctl.exe')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$cases=@(
 @{Id='d37758be53dbfbdc';Target='F:\admin\env\runtimes\python\3.12.12';Command=@('F:\admin\env\runtimes\python\3.12.12\python.exe','-B','-c','import sys,ssl,sqlite3,ctypes,zlib; print(sys.executable, sys.version)')},
 @{Id='3a98efc80668a996';Target='F:\admin\env\runtimes\python\3.11.15';Command=@('E:\WorkAI8\BlenderMCP\blender-mcp\.venv\Scripts\python.exe','-B','-c','from mcp.server.fastmcp import FastMCP; import ssl; print("blender-mcp interpreter dependency check passed")')}
)
foreach($case in $cases){
 try{
  & (Join-Path $PSScriptRoot 'Migrate-Pilot.ps1') -ResourceId $case.Id -Target $case.Target -VerifyCommand $case.Command -Commit -Cli $Cli *> (Join-Path 'E:\WorkAI10\envManager\reports' ('migration-python-'+(Split-Path -Leaf $case.Target)+'.log'))
  [pscustomobject]@{Id=$case.Id;State='committed';Target=$case.Target} | ConvertTo-Json -Compress
 }catch{[pscustomobject]@{Id=$case.Id;State='pending';Reason=$_.Exception.Message} | ConvertTo-Json -Compress}
}
