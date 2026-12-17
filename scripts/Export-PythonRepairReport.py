"""Refresh the Python repair evidence and current unresolved interpreter references."""
import csv, datetime, html, json, re, subprocess
from pathlib import Path
HOME=Path(__file__).resolve().parent.parent;OUT=HOME/'reports'
rows=json.loads((OUT/'python-reference-repairs.json').read_text(encoding='utf-8-sig'))
proc=subprocess.run([str(HOME/'app/cli/envctl.exe'),'list','--json'],capture_output=True,encoding='utf-8',check=True)
resources=json.loads(proc.stdout)['data']['resources']
byid={r['id']:r for r in resources}
broken=[r for r in resources if r['kind']=='venv' and r['platform']=='windows' and r['status']=='broken']
linux=[r for r in resources if r['status']=='container-unverified']
evidence={
 'english':'43 项现有离线单元 / 集成测试通过',
 'seeeng':'项目真实 Word 输入转换为 6 个 Excel，核对 2531 条单词',
 'voice':'当前 TTS 请求构造、模拟响应解码与音频落盘通过；未调用付费 TTS 或数据库。旧 test_british_tts_generator 引用了已删除的 load_problem_words，与解释器无关',
 'snake':'游戏初始化、绘制及正常退出通过；修复 Windows 字体枚举异常时的回退',
 'canvas':'实际 HTTP 处理器返回应用页面，Pillow / OpenCV 图像读写通过；启动脚本已复用 EnvManager，不再安装依赖',
 'yanshou':'真实 SQL 解析 49 张表，生成并重新读取包含 51 个表格的临时设计文档',
 'dify':'13 项现有工具层测试通过；完整服务仍需项目自己的数据库、Redis 和容器等外部服务'
}
table=[]
for row in rows:
    r=byid.get(row['Id'],{})
    table.append({'项目':row.get('Project',row['Name']),'原Python':row.get('OldVersion',''),'当前Python':r.get('version',''),
      '状态':'已修复并清理旧副本' if row['State']=='committed' and r.get('status')=='ready' else row['State'],
      '环境路径':r.get('path',row.get('Target','')),'验证':evidence.get(row['Name'],''),'迁移ID':row.get('Migration','')})
with (OUT/'Python引用修复清单.csv').open('w',encoding='utf-8-sig',newline='') as stream:
    writer=csv.DictWriter(stream,fieldnames=list(table[0]));writer.writeheader();writer.writerows(table)
report={'generated':datetime.datetime.now().astimezone().isoformat(),'repaired':sum(x['State']=='committed' for x in rows),
        'windowsBrokenReferences':len(broken),'linuxEnvironmentsAwaitContainerValidation':len(linux),
        'freedGiB':round(sum(x.get('FreedBytes',0) or 0 for x in rows)/1024**3,3),'projects':table,
        'coreTests':re.findall(r'(\d+) tests passed',(OUT/'python-repair-core-tests.log').read_text(encoding='utf-8-sig'))[-1],
        'notes':['所有解释器均复用本机现有版本；未增加 Python 语言版本','包按原版本恢复；测试范围见每个项目，不等同于付费 API 或完整外部服务验收','Linux 环境不按 Windows Scripts/python.exe 或 /usr/bin 的存在性判断失效','两个项目源文件原件保存在 data/python-repair-source-backups']}
(OUT/'python-reference-repair-summary.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
esc=lambda value:html.escape(str(value))
doc='''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>Python 引用修复报告</title><style>body{font:15px/1.65 "Segoe UI","Microsoft YaHei",sans-serif;background:#edf3f6;color:#173743;margin:0}main{max-width:1440px;margin:auto;padding:32px}header{background:#173743;color:white;padding:26px;border-radius:14px}.scroll{overflow:auto}table{border-collapse:collapse;width:100%;background:white;font-size:13px}th,td{padding:12px;text-align:left;vertical-align:top;border-bottom:1px solid #dce5e9;overflow-wrap:anywhere;min-width:85px}th{background:#dce9ed}a{color:#087972}.note{background:#fff3d6;padding:16px}code{background:#dce9ed;padding:2px 4px}</style><main>'''
doc+=f'<header><h1>Python 引用修复完成</h1><p>{esc(report["generated"])}</p><p>已修复 {report["repaired"]} 个项目 · 当前 Windows 虚拟环境失效引用 {len(broken)} 个 · {len(linux)} 个 Linux 环境需在容器内验证</p></header>'
doc+='<p>此前的项目引用了旧 Administrator 账号下的 Microsoft Store Python、已删除的 D 盘 Python 或旧 WorkBuddy 版本。本次复用 F 盘现有恢复候选，按原包版本重建缺少的候选；原项目虚拟环境路径保留为指向 F 盘的兼容链接。4 个 Python 3.13 项目共用已有的 3.13.14 基础解释器，各项目依赖环境保持隔离。</p>'
doc+=f'<p>管理器 {report["coreTests"]} 项检查通过，包括候选接入、引用保护、版本限制、回滚和验证后清理。此轮删除旧副本时实测释放约 {report["freedGiB"]} GiB；同时发生的其他磁盘活动可能影响测量。</p>'
doc+='<div class="scroll"><table><thead><tr>'+''.join('<th>'+esc(k)+'</th>' for k in table[0])+'</tr></thead><tbody>'
for row in table:doc+='<tr>'+''.join('<td>'+esc(v)+'</td>' for v in row.values())+'</tr>'
doc+='</tbody></table></div><p class="note">语音项目的旧测试脚本引用了当前代码已删除的函数，未改动业务接口去迎合旧测试；当前语音流程已通过模拟 API 的离线检查。Dify 完整服务与实际 TTS / 数据库连接未在本次离线验收中运行。</p>'
doc+='<p>程序仍位于 <code>E:\\WorkAI10\\envManager</code>，环境位于 <code>F:\\admin\\env</code>。技能已增加恢复候选接入步骤。回退环境位置可使用 <code>envctl migrate.restore --id 迁移ID --apply</code>，程序源码改动前的两个文件保存在 <code>data\\python-repair-source-backups</code>。</p>'
doc+='<p><a href="Python引用修复清单.csv">下载 CSV 清单</a> · <a href="python-repair-core-tests.log">管理器测试记录</a> · <a href="python-reference-repairs.json">各项目迁移与验证记录</a> · <a href="E盘环境清理报告.html">更新后的清理报告</a></p></main></html>'
(OUT/'Python引用修复报告.html').write_text(doc,encoding='utf-8')
print(json.dumps({k:v for k,v in report.items() if k not in ('projects','notes')},ensure_ascii=False,indent=2))
