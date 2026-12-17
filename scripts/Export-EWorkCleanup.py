"""Summarize this correction/cleanup from the actual registry and scan evidence."""
import csv, datetime, html, json, re, sqlite3
from pathlib import Path

HOME=Path(__file__).resolve().parent.parent
OUT=HOME/'reports'
def read(name,default=None):
    path=OUT/name
    return json.loads(path.read_text(encoding='utf-8-sig')) if path.exists() else default
db=sqlite3.connect(HOME/'data/registry/environments.db')
old=sqlite3.connect(HOME/'data/relocation-original.db')
def records(connection,kind):return [json.loads(row[0]) for row in connection.execute('select json from records where kind=?',(kind,))]
resources=records(db,'resource'); bypath={r['path'].lower():r for r in resources}
old_ids={m['id'] for m in records(old,'migration')}
migrations=[m for m in records(db,'migration') if m['id'] not in old_ids]
inventory=read('e-work-inventory.json')
done=[m for m in migrations if m['state']=='committed']
reasons={}
for name in ['node-migrations.json','python-migrations.json','new-python-migrations.json']:
    for entry in read(name,[]) or []:
        if entry['State']=='pending':reasons[entry['Source'].lower()]=entry.get('Reason','验证未通过')
deleted=[{'原目录':m['source'],'现在位置':m['target'],'状态':'已迁移并删除旧副本；原目录是兼容链接','逻辑GiB':round(m['bytes']/1024**3,4),'清理时实测释放字节':m.get('freedBytes'),'验证记录':m['validation']} for m in done]
backup=read('removed-node-backup.json')
if backup:deleted.append({'原目录':backup['path'],'现在位置':'','状态':'已删除不再使用的 pnpm 历史副本','逻辑GiB':round(backup['logicalBytes']/1024**3,4),'清理时实测释放字节':backup['freedBytes'],'验证记录':str(OUT/backup['verification'])})
remaining=[]; links=[]
for item in inventory['items']:
    path=Path(item['path']); key=str(path).lower()
    if not path.exists():continue
    if path.is_junction() or path.is_symlink():
        links.append({'路径':str(path),'指向':str(path.resolve()),'说明':'目录链接，不存在第二份环境文件；保留供项目使用'});continue
    resource=bypath.get(key)
    protected=item.get('protected') or bool(resource and resource.get('protected')) or bool(re.search(r'(?i)[\\/](?:docker[\\/]volumes|打包[^\\/]*|tools[\\/](?:node|python)|runB[\\/]python)[\\/]',str(path)))
    if protected:reason=resource.get('reason') if resource and resource.get('status')=='container-unverified' else '容器数据、打包软件或引擎内部组件；保留完整性'
    elif item['kind'] in ('vendor-review','nuget-review'):
        reason='项目随附的第三方源码 / 编译库，需核对引用后处理；不能作为无用缓存直接删除'
        if '\\fapiao\\servercpp\\third_party' in key:reason='Docker 构建上下文中的 Paddle SDK / GPU 安装包；移出上下文会影响构建，暂保留'
    else:reason=reasons.get(key) or (resource or {}).get('reason') or '尚无足够项目验证证据，保留原件'
    remaining.append({'路径':str(path),'类型':item['kind'],'逻辑GiB':round(item['bytes']/1024**3,4),'处理':'必须保留' if protected or item['kind'].endswith('review') else '待处理，不能直接删除','原因':reason})
def write_csv(name,rows):
    with (OUT/name).open('w',encoding='utf-8-sig',newline='') as stream:
        if not rows:stream.write('说明\n本类没有项目\n');return
        writer=csv.DictWriter(stream,fieldnames=list(rows[0]));writer.writeheader();writer.writerows(rows)
manual=[{'路径':str(HOME/'artifacts'/name),'内容':'旧版 CLI 编译发布暂存，当前程序使用 app/cli','原因':'自动审批拒绝删除命令：blocked by policy','操作':'仅删除此精确目录；保留 app、src、data 和 reports'} for name in ['cli-final','cli-next','cli-repair'] if (HOME/'artifacts'/name).exists()]
write_csv('E盘-本轮已清理.csv',deleted);write_csv('E盘-剩余第三方目录.csv',remaining);write_csv('E盘-兼容链接勿删除.csv',links);write_csv('E盘-可手动删除.csv',manual)
report={'generated':datetime.datetime.now().astimezone().isoformat(),'workRoots':len(inventory['roots']),'directoriesScanned':inventory['directories'],'scanErrors':inventory['errors'],'committedMigrations':len(done),'deletedExtraBackups':1 if backup else 0,'logicalMovedGiB':round(sum(m['bytes'] for m in done)/1024**3,3),'measuredFreedGiB':round((sum((m.get('freedBytes') or 0) for m in done)+(backup['freedBytes'] if backup else 0))/1024**3,3),'remainingDirectories':len(remaining),'compatibilityLinks':len(links),'deleted':deleted,'remaining':remaining,'links':links}
(OUT/'e-work-cleanup-summary.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
esc=lambda s:html.escape(str(s))
def table(rows):
    if not rows:return '<p>无</p>'
    keys=list(rows[0]);return '<div class="scroll"><table><thead><tr>'+''.join('<th>'+esc(k)+'</th>' for k in keys)+'</tr></thead><tbody>'+''.join('<tr>'+''.join('<td>'+esc(row.get(k,''))+'</td>' for k in keys)+'</tr>' for row in rows)+'</tbody></table></div>'
doc='''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>E 盘环境清理与程序迁址</title><style>body{font:15px/1.65 "Segoe UI","Microsoft YaHei",sans-serif;background:#edf3f6;color:#173743;margin:0}main{max-width:1400px;margin:auto;padding:32px}header{background:#173743;color:white;padding:26px;border-radius:14px}table{border-collapse:collapse;width:100%;background:white;font-size:13px}td,th{padding:10px;text-align:left;vertical-align:top;border-bottom:1px solid #dce5e9;min-width:100px;overflow-wrap:anywhere}th{background:#dce9ed}.scroll{overflow:auto}input{padding:12px;width:460px;margin:18px 0}summary{font-size:20px;font-weight:bold;cursor:pointer;margin:24px 0}code{color:#126963}a{color:#087972}.note{background:#fff3d6;padding:15px}</style><main>'''
doc+=f'<header><h1>环境管理器迁址与 E 盘清理</h1><p>{esc(report["generated"])}</p><p>扫描 {report["workRoots"]} 个工作目录 · {report["directoriesScanned"]:,} 个文件夹 · 已迁移并清理 {len(done)} 项依赖 · 另清理 {report["deletedExtraBackups"]} 个历史副本</p></header>'
doc+='<p>桌面程序：<code>E:\\WorkAI10\\envManager\\app\\desktop\\EnvManager.exe</code><br>CLI：<code>E:\\WorkAI10\\envManager\\app\\cli\\envctl.exe</code><br>登记库 / 报告 / 技能：程序目录下的 <code>data\\registry</code>、<code>reports</code>、<code>skills</code><br>环境、第三方工具、依赖、缓存和模型：<code>F:\\admin\\env</code></p>'
doc+=f'<p>本轮迁移内容合计 {report["logicalMovedGiB"]} GiB；各次删除前后实测释放空间合计约 {report["measuredFreedGiB"]} GiB。硬链接可能使逻辑文件大小高于实际磁盘占用；实测值也可能受同时进行的其他写入影响。</p>'
doc+='<p class="note">“剩余”清单不是可以直接删除的清单。Docker 卷、便携成品和项目随附源码须保留；依赖损坏或正在使用的环境须先修复 / 退出应用。兼容链接不占第二份环境空间。本次只扫描 E:\\Work*，未扫描 E 盘下载、游戏、个人资料等目录。</p>'
doc+='<p>验证记录：<a href="relocation-tests.log">管理核心</a> · <a href="relocation-reuse.json">4 个项目连续复用</a> · <a href="codex-skill-validation.log">Codex 技能校验</a> · <a href="arcreel-frontend-build.log">ArcReel 前端构建</a> · <a href="arcreel-migration-tests.log">ArcReel Python 测试</a> · <a href="jellyfish-migration-tests.log">Jellyfish Python 测试</a> · <a href="admin-frontend-build.log">CADAI 管理前端构建</a></p>'
if (OUT/'Python引用修复报告.html').exists():doc+='<p><a href="Python引用修复报告.html">后续 Python 引用修复：7 个 Windows 环境已修复；Linux 容器环境单独标记为待验证。</a></p>'
doc+='<input id="filter" placeholder="输入项目或路径筛选…">'
for title,rows in [('本轮已清理',deleted),('可手动删除的旧版 CLI 暂存',manual),('剩余第三方目录及原因',remaining),('兼容链接：请保留',links)]:doc+='<details open><summary>'+esc(title)+f'（{len(rows)}）</summary>'+table(rows)+'</details>'
doc+='''<script>document.querySelector('#filter').oninput=e=>{const q=e.target.value.toLowerCase();document.querySelectorAll('tbody tr').forEach(r=>r.hidden=!r.textContent.toLowerCase().includes(q))}</script></main></html>'''
(OUT/'E盘环境清理报告.html').write_text(doc,encoding='utf-8')
print(json.dumps({k:v for k,v in report.items() if k not in ('deleted','remaining','links','scanErrors')},ensure_ascii=False,indent=2))
