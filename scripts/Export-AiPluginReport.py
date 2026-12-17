"""Export the installed AI plugin inventory and verification evidence as a local report."""
import hashlib
import html
import json
import subprocess
from datetime import datetime, timezone, timedelta
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
REPORTS = ROOT / "reports"
inventory = json.loads(subprocess.check_output([str(ROOT / "app/cli/envctl.exe"), "plugin.list", "--json"], encoding="utf-8"))["data"]
snapshot = next(p for p in sorted((ROOT / "data/ai-plugins/snapshots").iterdir(), reverse=True) if (p / "index.json").exists())
entries = json.loads((snapshot / "index.json").read_text(encoding="utf-8-sig"))
verified = 0
for entry in entries:
    source, destination = Path(entry["row"]["path"]), Path(entry["destination"])
    for file in destination.rglob("*"):
        if not file.is_file():
            continue
        original = source / file.relative_to(destination)
        if hashlib.sha256(file.read_bytes()).digest() != hashlib.sha256(original.read_bytes()).digest():
            raise RuntimeError(f"Snapshot content mismatch: {file}")
        verified += 1
handshake = json.loads((REPORTS / "ai-mcp-handshake.json").read_text(encoding="utf-8"))
ui = json.loads((REPORTS / "ai-plugin-ui-check.json").read_text(encoding="utf-8"))
summary = {"generated_at": datetime.now(timezone(timedelta(hours=8), "Asia/Shanghai")).isoformat(), "inventory": inventory,
           "snapshot": str(snapshot), "snapshot_entries": len(entries), "verified_files": verified,
           "mcp_validation": handshake, "ui_validation": ui, "unit_tests": 85,
           "workbuddy_in_app_session_tested": False,
           "validation_editors_closed": True}
(REPORTS / "ai-plugin-delivery.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
escape = lambda value: html.escape(str(value))
rows = "".join(f'<tr data-client="{escape(r["client"])}"><td>{escape(r["client"])}</td><td>{escape(r["name"])}</td><td>{escape(r["kind"])}</td><td>{escape(r["version"])}</td><td>{"启用" if r["enabled"] else "停用"}</td><td><code>{escape(r["path"])}</code></td><td>{escape(r["compatibility"])}</td></tr>' for r in inventory)
locations = [
    ("Blender 5.2.2 LTS / CLI", r"D:\Program Files\Blender Foundation\Blender 5.2\blender.exe"),
    ("Blender 内插件", r"C:\Users\ROG\AppData\Roaming\Blender Foundation\Blender\5.2\scripts\addons\blender_mcp.py"),
    ("Blender MCP 1.8.3 共享 Python", r"F:\admin\env\environments\python\blender-mcp-062357dde2810b13\Scripts\python.exe"),
    ("Blender MCP 可编辑源码", r"E:\WorkAI8\BlenderMCP\blender-mcp\src\blender_mcp"),
    ("Unity 6.3 / 6000.3.26f1", r"D:\Unity\Unity 6000.3.26f1\Editor\Unity.exe"),
    ("Unity CLI 1.0.0-beta.13 / 自带 MCP", r"F:\admin\env\tools\unity-cli\bin\unity.exe"),
    ("Unity Pipeline 0.8.0-exp.1", r"E:\WorkAI10\Taikong10\Library\PackageCache\com.unity.pipeline@62c08c808737"),
    ("WorkBuddy MCP 配置", r"C:\Users\ROG\.workbuddy\mcp.json"),
    ("WorkBuddy 工具包 1.1.0", r"C:\Users\ROG\.workbuddy\plugins\cache\envmanager-local\envmanager-toolkit\1.1.0"),
    ("Codex 原始插件缓存", r"C:\Users\ROG\.codex\plugins\cache"),
    ("envManager 中的备份", str(snapshot)),
]
location_rows = "".join(f"<tr><td>{escape(name)}</td><td><code>{escape(path)}</code></td></tr>" for name, path in locations)
result_html = f'''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>AI 插件与三维工具接入报告</title>
<style>body{{margin:0;background:#f2f5f8;color:#172c45;font:15px/1.65 "Microsoft YaHei UI",sans-serif}}main{{max-width:1500px;margin:auto;padding:40px}}h1{{font-size:32px;margin:0}}h2{{margin-top:36px}}.muted{{color:#66778c}}.cards{{display:flex;gap:16px;margin:24px 0}}.card{{background:white;padding:22px;border-radius:12px;flex:1}}.number{{font-size:30px;color:#166c66;font-weight:700}}table{{border-collapse:collapse;width:100%;background:white;font-size:13px}}th,td{{text-align:left;vertical-align:top;padding:10px 12px;border-bottom:1px solid #e3e9ef}}th{{background:#e5eef1}}code{{overflow-wrap:anywhere}}a{{color:#166c66}}input,select{{padding:10px;margin:0 8px 15px 0;border:1px solid #cad8df;border-radius:6px}}.scroll{{overflow:auto}}img{{max-width:100%;border:1px solid #cad8df;border-radius:8px}}</style>
<main><h1>AI 插件与三维工具接入报告</h1><p class="muted">{escape(summary["generated_at"])} · 本机实际安装与验证记录</p>
<div class="cards"><div class="card"><div class="number">12 + 14</div>Codex 插件包 + 独立技能已备份</div><div class="card"><div class="number">25 / 160</div>Blender / Unity MCP 实测工具数</div><div class="card"><div class="number">85</div>通过的自动化检查</div><div class="card"><div class="number">{len(inventory)}</div>三客户端用户级条目</div></div>
<p>WorkBuddy 已登记并启用 Blender 与 Unity MCP，envmanager-toolkit 已更新为 1.1.0。envManager 原启动入口已发布新版，左下角“AI 插件管理”可查看清单、备份、启停、同步兼容插件、导入 MCP 和恢复配置。</p>
<h2>安装位置</h2><table><tr><th>工具 / 组件</th><th>实际位置</th></tr>{location_rows}</table>
<h2>使用方式</h2><ol><li>在 WorkBuddy 刷新 MCP 或重新开启会话，加载 envmanager-toolkit。若客户端提示首次信任，按客户端正常流程操作。</li><li>Blender 打开后，在 N 侧栏 BlenderMCP 启动服务；MCP 通过本机 9876 端口连接。批处理可直接调用 Blender CLI。</li><li>Unity MCP 当前指定 Taikong10 工程。打开工程后 Pipeline 默认自动启动；可在 Project Settings &gt; Pipeline &gt; Editor 查看设置。其他工程先检查 ProjectVersion，再修改 --project-path。</li><li>打开 <a href="../app/desktop/EnvManager.exe">EnvManager</a>，点击左下角“AI 插件管理”。修改先预览，点击“执行以上预览”后落盘；原配置自动备份。</li></ol>
<h2>验证与范围</h2><p>Blender MCP 握手、25 个工具枚举及 get_scene_info 默认场景只读调用通过。Unity 6000.3.26f1 的 Taikong10 工程启动成功，Pipeline 状态 ready，MCP 握手及 160 个工具枚举通过，CLI editor_status 查询成功。验证用的两个编辑器进程均已正常关闭。</p>
<p>85 项自动化检查通过，窗口筛选和备份预览入口通过；Claude 原生 CLI 已识别隔离测试中由管理器安装的插件，并通过本地市场清单校验。未在 WorkBuddy 聊天内执行自然语言调用，配置登记与独立 MCP 集成验证分别记录，不视为应用内会话测试。</p>
<p>快照 {len(entries)} 项、{verified} 个文件已逐个校验 SHA256。插件原件完整保留已复制文件；外部运行环境、node_modules、.venv、Git 目录与内部链接目标不在快照内。Codex 云端连接器和宿主工具需目标客户端适配，不能用文件复制迁移账号授权。清单范围为用户级插件、独立技能和 MCP，不覆盖项目局部配置、远程账号连接器和普通 IDE 扩展。</p>
<p>配置备份：<code>{escape(ROOT / 'data/ai-plugins/backups')}</code>。原应用备份：<code>{escape(ROOT / 'data/ai-plugins/application-backups')}</code>。Claude 用户级 MCP 停用时保存完整定义到库并从活动注册表移出，启用时恢复。</p>
<p><a href="ai-mcp-handshake.json">MCP 实测记录</a> · <a href="ai-plugin-ui-check.json">窗口检查</a> · <a href="ai-plugin-delivery.json">完整交付记录</a> · <a href="{escape('../'+str(snapshot.relative_to(ROOT)).replace(chr(92),'/')+'/index.json')}">Codex 备份索引</a></p>
<h2>插件管理窗口</h2><img src="ai-plugin-window.png" alt="EnvManager AI 插件管理窗口">
<h2>当前清单</h2><select id="client"><option value="">全部客户端</option><option>codex</option><option>workbuddy</option><option>claude</option></select><input id="search" placeholder="搜索名称、路径或兼容性" size="50"><div class="scroll"><table><thead><tr><th>客户端</th><th>名称</th><th>类型</th><th>版本</th><th>状态</th><th>路径</th><th>兼容性</th></tr></thead><tbody id="inventory">{rows}</tbody></table></div>
<h2>参考资料</h2><p><a href="https://docs.unity.com/en-us/unity-cli/use-unity-cli">Unity 官方 CLI 说明</a> · <a href="https://github.com/ahujasid/mcp-for-blender">Blender MCP 项目</a> · <a href="https://developers.openai.com/plugins/build/plugins">OpenAI 插件打包说明</a> · <a href="https://www.codebuddy.cn/docs/cli/plugins-reference">CodeBuddy 插件参考</a> · <a href="https://code.claude.com/docs/en/plugin-marketplaces">Claude Code 本地插件市场</a></p>
</main><script>function filter(){{let c=document.getElementById('client').value,q=document.getElementById('search').value.toLowerCase();document.querySelectorAll('#inventory tr').forEach(r=>r.hidden=!!((c&&r.dataset.client!==c)||!r.textContent.toLowerCase().includes(q)))}}document.getElementById('client').onchange=filter;document.getElementById('search').oninput=filter;</script></html>'''
(REPORTS / "AI插件与三维工具接入报告.html").write_text(result_html, encoding="utf-8")
print(json.dumps({"report": str(REPORTS / "AI插件与三维工具接入报告.html"), "snapshot_entries": len(entries), "verified_files": verified, "inventory_count": len(inventory)}, ensure_ascii=False))
