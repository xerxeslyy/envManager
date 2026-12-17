"""Generate local delivery evidence from the shared registry; never deletes files."""
import csv, ctypes, datetime, html, json, re, sqlite3
from pathlib import Path
ROOT=Path(r'F:\admin\env'); HOME=Path(__file__).resolve().parent.parent; OUT=HOME/'reports'
con=sqlite3.connect(HOME/'data/registry/environments.db')
def records(kind): return [json.loads(r[0]) for r in con.execute('select json from records where kind=?',(kind,))]
resources=records('resource'); migrations=records('migration'); projects=records('binding')
by_id={r['id']:r for r in resources}
def read(name, default):
    p=OUT/name
    return json.loads(p.read_text(encoding='utf-8-sig')) if p.exists() else default
node_checks={r['Migration']:r for r in read('node-recheck.json',[])}
pending_by_path={}
for name in ['node-migrations.json','python-migrations.json','new-python-migrations.json']:
    for entry in read(name,[]):
        if entry['State']=='pending' and not entry['Source'].lower().startswith(str(ROOT).lower()+'\\'):pending_by_path[entry['Source']]=entry.get('Reason','未通过验证')
        elif entry['State']=='committed':pending_by_path.pop(entry['Source'],None)
deferred=read('deferred-migrations.json',[])
for d in deferred:pending_by_path[d['Source']]=d['Reason']
deleted=[]; manual=[]; retain=[]; pending=[]
for name in ['cli-final','cli-next','cli-repair']:
    path=HOME/'artifacts'/name
    if path.exists():manual.append({'路径':str(path),'类型':'旧版 CLI 发布暂存','原因':'当前发布程序位于 app/cli；自动审批以 blocked by policy 拒绝删除旧暂存命令','操作':'仅删除此精确目录，不删除 app、src 或 data'})
bootstrap=ROOT/'cache/npm-bootstrap-20261001'
if bootstrap.exists():manual.append({'路径':str(bootstrap),'类型':'本次安装 Dev Container CLI 的临时 npm 缓存','原因':'工具已安装到 tools/devcontainers；此处未配置为活动缓存。自动审批以 blocked by policy 拒绝清理命令，故保留供手动删除。','操作':'关闭安装任务后仅删除此精确目录；不要删除其他 npm 或项目目录'})
for m in migrations:
    if m['state']=='committed':
        verification=m['validation']
        if m['id'] in node_checks and node_checks[m['id']]['ExitCode']==0:verification=str(OUT/('node-recheck-'+m['id']+'.log'))
        deleted.append({'原位置':m['source'],'现位置':m['target'],'迁移ID':m['id'],'逻辑字节':m['bytes'],'实测可用空间增量':m.get('freedBytes'),'验证':verification,'说明':'旧备份已删除；原位置保留兼容链接，请勿当作重复目录删除'})
    elif m['state'] in ['planned','failed','copying','checking','staged','switched','verified']:
        pending.append({'原位置':m['source'],'现位置':m['target'],'迁移ID':m['id'],'状态':m['state'],'原因':pending_by_path.get(m['source'],m['validation']),'下一步':'按迁移记录继续，未验证前不得删除源目录'})
for r in resources:
    if r.get('protected'):
        retain.append({'路径':r['path'],'类型':r['kind'],'原因':r.get('reason') or '系统组件或成品，保留完整性'})
    elif r['status']!='ready' or r['path'] in pending_by_path:
        candidate=next((x for x in resources if x['name']=='recovered-'+r['id']),None)
        reason=pending_by_path.get(r['path'],r.get('reason') or r['status'])
        if candidate:reason+='；恢复候选：'+candidate['path']+'（基础包导入已通过，完整项目验收待完成）'
        if not any(x['原位置']==r['path'] for x in pending):pending.append({'原位置':r['path'],'现位置':candidate['path'] if candidate else '', '迁移ID':'','状态':r['status'],'原因':reason,'下一步':'保留原件，先处理依赖 / 项目验证'})
for r in resources:
    if r['kind'] in ['venv','runtime','application','node_modules'] and not str(r['path']).lower().startswith(str(ROOT).lower()) and not r.get('protected') and not any(x['原位置']==r['path'] for x in pending) and r['id'] not in {m['resourceId'] for m in migrations if m['state']=='committed'}:
        retain.append({'路径':r['path'],'类型':r['kind'],'原因':'登记复用；没有足够验证证据或属于应用内部运行时，保留'})
before={'C':167.3,'D':451.7,'E':158.7,'F':309.1}; drives=[]
for drive,baseline in before.items():
    available=ctypes.c_ulonglong(); total=ctypes.c_ulonglong(); free=ctypes.c_ulonglong()
    ctypes.windll.kernel32.GetDiskFreeSpaceExW(drive+':\\',ctypes.byref(available),ctypes.byref(total),ctypes.byref(free))
    now=available.value/1024**3
    drives.append({'盘':drive+':','开始可用GiB约':baseline,'当前可用GiB':round(now,2),'变化GiB约':round(now-baseline,2)})
test_log='python-repair-core-tests.log' if (OUT/'python-repair-core-tests.log').exists() else 'relocation-tests.log' if (OUT/'relocation-tests.log').exists() else 'manager-tests.log'
test_count=re.findall(r'(\d+) tests passed', (OUT/test_log).read_text(encoding='utf-8-sig'))
checks=[
 ('管理核心',f'{test_count[-1] if test_count else "待核对"} 项集成检查通过',test_log),
 ('CADAI Show','迁移前后均运行 156 项，2 项跳过，其余通过','migration-cadai.log'),
 ('huabu','迁移后类型检查与生产构建通过','migration-huabu-recheck.log'),
 ('OCR WebOCR','.NET 构建通过；保留既有 nullable 警告','migration-nuget.log'),
 ('VS C++','真实 cl 编译和程序运行通过','pilot-vs.log'),
 ('Docker / Compose','本地离线镜像构建、Compose 启停通过；公网拉取曾失败','pilot-docker-offline.log'),
 ('Dev Container','官方 CLI 配置解析通过，未验收完整开发容器启动','pilot-devcontainer-config.log'),
 ('IOPaint 前端','迁移后生产构建通过；Python 后端另有原生依赖冲突','migration-iopaint-web-build.log'),
 ('Python 失效恢复','7 个 Windows 项目已接入恢复环境并清理旧副本；离线项目验收范围见修复报告','Python引用修复报告.html'),
 ('连续复用','4 个试点连续绑定 / 启动两次；资源数量未增加','relocation-reuse.json'),
 ('WorkBuddy 运行时','迁移后 Node/npm、Python、默认环境包导入与 PortableGit 启动通过；桌面 AI 会话未验收','workbuddy-runtime-verification.log'),
 ('Nix / direnv','配置生成及适配器就绪，专用 WSL 未启用，Linux 实际执行未验收',''),
 ('Node 迁移复验',f"{sum(c['ExitCode']==0 for c in node_checks.values())} 处直接与间接依赖解析通过；不等于全部应用测试通过",'node-recheck.json')]
report={'generated':datetime.datetime.now().astimezone().isoformat(),'source':r'E:\WorkAI10\envManager','resources':len(resources),'projects':len(projects),'committedMigrations':len(deleted),'disk':drives,'diskNote':'开始值为会话巡检记录的约数。变化包括同时发生的缓存下载、恢复候选和其他进程写入；不将其全部归因于本次删除。逻辑文件大小受硬链接影响，不能当作实际释放空间。','deleted':deleted,'manualDelete':manual,'mustKeep':retain,'pending':pending,'validation':checks,'deferred':deferred}
(OUT/'delivery-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
for filename,rows in [('01-已删除旧副本.csv',deleted),('02-可手动删除.csv',manual),('03-必须保留.csv',retain),('04-失败及待处理.csv',pending)]:
    with (OUT/filename).open('w',encoding='utf-8-sig',newline='') as f:
        if rows:
            w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
        else:f.write('说明\n没有可直接手动删除的源环境。待处理项目须先完成迁移和验证。\n')
esc=lambda value:html.escape(str(value) if value is not None else '未记录')
def table(rows):
    if not rows:return '<p class="note">没有可直接手动删除的源环境。待处理项需先完成迁移或验证。</p>'
    keys=list(rows[0]);return '<div class="scroll"><table><thead><tr>'+''.join('<th>'+esc(k)+'</th>' for k in keys)+'</tr></thead><tbody>'+''.join('<tr>'+''.join('<td>'+esc(r.get(k,''))+'</td>' for k in keys)+'</tr>' for r in rows)+'</tbody></table></div>'
evidence=''.join('<tr><td>'+esc(n)+'</td><td>'+esc(s)+'</td><td>'+('<a href="'+esc(log)+'">查看记录</a>' if log and (OUT/log).exists() else '见 registry / 源码测试')+'</td></tr>' for n,s,log in checks)
document='''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>EnvManager 交付与迁移报告</title><style>
body{font:15px/1.7 "Segoe UI","Microsoft YaHei",sans-serif;color:#182f3c;background:#edf3f6;margin:0}main{max-width:1450px;margin:auto;padding:36px}header{background:#173743;color:white;padding:32px;border-radius:16px}h1{font-size:32px;margin:0}h2{margin-top:36px}a{color:#087972}header a{color:#c5fff1}.cards{display:flex;gap:18px;margin-top:24px}.card{background:white;border-radius:12px;padding:20px;flex:1}.big{font-size:32px;font-weight:bold}.note{background:#fff5dc;padding:16px;border-left:4px solid #d7a443}.scroll{overflow:auto;background:white;border-radius:10px}table{border-collapse:collapse;width:100%;font-size:13px}th,td{text-align:left;vertical-align:top;padding:12px;border-bottom:1px solid #e4ecef;word-break:break-word;min-width:100px}th{background:#dce9ed}code{background:#dce9ed;padding:3px 6px}input{padding:12px;width:450px;border:1px solid #a7bbc4;border-radius:8px}details{margin:22px 0}summary{cursor:pointer;font-size:20px;font-weight:600}footer{margin:36px 0;color:#546d78}</style><main>'''
document+=f'<header><h1>EnvManager · 交付与迁移报告</h1><p>{esc(report["generated"])} · 共享环境 F:\\admin\\env</p><p>窗口：E:\\WorkAI10\\envManager\\app\\desktop\\EnvManager.exe<br>CLI：E:\\WorkAI10\\envManager\\app\\cli\\envctl.exe<br>源码：E:\\WorkAI10\\envManager</p></header>'
document+='<div class="cards">'+''.join(f'<div class="card">{label}<div class="big">{value}</div></div>' for label,value in [('登记资源',len(resources)),('项目关系',len(projects)),('已完成迁移并清理',len(deleted)),('待处理记录',len(pending))])+'</div>'
document+='<p class="note">原位置的目录链接是兼容入口，不是第二份环境。VS 组件保持 D 盘，Docker 数据保持 F:\\admin\\Docker。未启动任何后台定时清理。当前运行中的 AI 应用和 Blender 服务没有被强制关闭。</p>'
document+='<h2>验证范围</h2><div class="scroll"><table><tr><th>项目 / 能力</th><th>结果与限制</th><th>证据</th></tr>'+evidence+'</table></div><h2>磁盘变化</h2>'+table(drives)+'<p>'+esc(report['diskNote'])+'</p>'
document+='<h2>后续处理与恢复</h2><p>双击桌面“EnvManager 共享环境”进入窗口，或在迁移页面选中对应记录。关闭占用应用后，在自己打开且拥有目录权限的 PowerShell 中运行 <code>E:\\WorkAI10\\envManager\\scripts\\Continue-DeferredMigrations.ps1</code> 查看具体计划；指定 <code>-MigrationId ID -Execute</code> 才会继续。验证前保留旧副本。只读查询无需关闭应用。</p><p>回滚尚未清理的迁移：<code>envctl migrate.rollback --id ID --apply</code>；已清理备份的迁移：<code>envctl migrate.restore --id ID --apply</code> 从 F 盘复制回原位置。用户环境变量和 pnpm 配置恢复脚本位于 scripts\\Restore-UserEnvironment.ps1。Nix 按需启用，未创建或改造 Docker 的发行版。</p><p>两端技能正文共用同一目录；新会话先查询 CLI。首次安装技能后请刷新技能列表或重开会话。WorkBuddy 应用内实际加载尚未由本会话操作验证；文件入口和配置已核对。</p><input id="filter" placeholder="按项目或路径筛选下面四类清单…">'
for title,rows in [('已删除的旧副本',deleted),('可直接手工删除',manual),('必须保留 / 登记复用',retain),('失败及待处理',pending)]:document+='<details open><summary>'+esc(title)+f'（{len(rows)}）</summary>'+table(rows)+'</details>'
document+='''<footer>Hugging Face 中原有的 Llama 外部模型链接已失效；本次保留原链接，并单独验证了可用 Kimodo 模型的离线查找与 safetensors 文件。普通清理不删除模型或 Docker 数据卷。各 CSV 与 JSON 清单保存在本报告同目录。</footer><script>document.querySelector('#filter').oninput=e=>{const q=e.target.value.toLowerCase();document.querySelectorAll('details tbody tr').forEach(r=>r.hidden=!r.textContent.toLowerCase().includes(q))}</script></main></html>'''
(OUT/'交付与迁移报告.html').write_text(document,encoding='utf-8')
print(json.dumps({k:report[k] for k in ['resources','projects','committedMigrations','disk']},ensure_ascii=False,indent=2))

