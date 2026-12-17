$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$project=Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\docker-smoke'
New-Item -ItemType Directory -Force -Path (Join-Path $project 'rootfs\bin'),(Join-Path $project 'rootfs\lib') | Out-Null
$python=@'
import pathlib,subprocess,sys
root=pathlib.Path(sys.argv[1])
for item in ['bin/busybox','lib/ld-musl-x86_64.so.1']:
 with (root/'rootfs'/item).open('wb') as f:
  subprocess.run(['wsl.exe','-d','docker-desktop','--exec','cat','/'+item],stdout=f,check=True)
'@
$python | & 'C:\Users\ROG\AppData\Local\Programs\Python\Python312\python.exe' -I -S - $project
if($LASTEXITCODE -ne 0){throw '无法从现有 Docker WSL 只读提取测试程序'}
$dockerfile=@'
FROM scratch
COPY --chmod=755 rootfs/bin/busybox /bin/busybox
COPY --chmod=755 rootfs/lib/ld-musl-x86_64.so.1 /lib/ld-musl-x86_64.so.1
CMD ["/bin/busybox", "echo", "EnvManager-container-ok"]
'@
Set-Content -LiteralPath (Join-Path $project 'Dockerfile') -Value $dockerfile -Encoding UTF8
& docker compose -p envmanager-smoke -f (Join-Path $project 'compose.yaml') up --build --abort-on-container-exit --exit-code-from smoke
$result=$LASTEXITCODE
& docker compose -p envmanager-smoke -f (Join-Path $project 'compose.yaml') down
exit $result
