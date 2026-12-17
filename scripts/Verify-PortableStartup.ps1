param([Parameter(Mandatory)][string]$Executable,[string]$WorkingDirectory)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
if(!(Test-Path -LiteralPath $Executable)){throw '启动文件不存在'}
if(!$WorkingDirectory){$WorkingDirectory=Split-Path -Parent $Executable}
$process=Start-Process -FilePath $Executable -WorkingDirectory $WorkingDirectory -WindowStyle Hidden -PassThru
try {
    Start-Sleep -Seconds 4
    $process.Refresh()
    if($process.HasExited){throw ('程序过早退出，无法验证桌面启动。退出码：'+$process.ExitCode)}
    if(!$process.Responding){throw '启动进程未响应'}
    [pscustomobject]@{result='PASS';executable=$Executable;pid=$process.Id;responding=$process.Responding;workingSet=$process.WorkingSet64;validation='启动后保持运行并响应；未验证全部编辑功能'} | ConvertTo-Json
} finally {
    $process.Refresh()
    if(!$process.HasExited){
        $closed=$process.CloseMainWindow()
        if(!$closed -or !$process.WaitForExit(5000)){Stop-Process -Id $process.Id -ErrorAction SilentlyContinue}
    }
}

