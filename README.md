# 洋创AI环境 · YueYangEnv

源码许可：AGPLv3（AGPL-3.0-only），见 [LICENSE](LICENSE) 与 [NOTICE.md](NOTICE.md)。本项目自有源码不受旧学习研究用途声明限制。

公开版：[GitHub 仓库](https://github.com/xerxeslyy/envManager) · [v0.1.0 下载](https://github.com/xerxeslyy/envManager/releases/tag/v0.1.0)。以下保留本机内部迭代历史。公开源码由白名单导出，当前 Git 工作区在 artifacts/v0.1.0/source；发布说明见 RELEASE-NOTES.md。

本机 Windows 共享开发环境管理器。WPF 窗口与 `envctl` CLI 共用管理核心，资源位于 `F:\admin\env`。依赖本机 .NET 10 桌面运行时；复用既有 VS 和 Docker。

程序固定在 `E:\WorkAI10\envManager`：窗口为 `app\desktop\YueYangEnv.exe`，CLI 为 `app\cli\envctl.exe`，登记库为 `data\registry`，报告为 `reports`，技能为 `skills\yueyang-env`。桌面快捷方式和根目录的 `EnvManager.lnk` 均打开中文 WPF 窗口。F 盘仅保存共享环境、第三方工具、依赖、缓存和模型。

迁址及新增清理结果见 `reports\E盘环境清理报告.html`，含已清理、剩余目录原因、兼容链接和手动删除清单。`artifacts\cli-*` 是旧测试发布暂存，自动删除被审批拦截；请使用 `app` 下的正式程序。Codex 技能已在会话中读取并通过查询、项目启动及连续复用验证。旧管理布局的校验恢复备份在 `data\previous-manager-layout.zip`，迁址前数据库快照为 `data\relocation-original.db`。

## 已验证的故障修复

[Unity 国际版免费许可证恢复（2026-11-09）](reports/unity-license-repair/README.md)：记录 `No active licenses`、中国区账号接口 403、通过现有代理启动 Hub 并重新激活 Personal 的完整步骤。日常使用桌面“Unity Hub 国际版”入口；许可证、服务配置和启动入口的本机快照保存在 `data\unity-license-backups\20261109-002854`，5 个文件均已核对 SHA-256。旧许可证备份不会延长有效期，再次失效时优先联网刷新或重新领取。

## 0.3.0：洋创AI环境 / YueYangEnv

软件、图标、窗口标题、快捷方式、Codex / WorkBuddy 的环境技能及本地工具包统一改名。标准技能入口为 `yueyang-env`，界面名称为“洋创AI环境 · YueYangEnv”；旧技能路径和 envctl 命令保留兼容，客户端刷新技能列表或重启后读取新名称。

两套主题共用一套控件规范：正文 13、说明 12、页面标题 24；常规按钮和输入框高 36，行内操作高 30，导航与按钮图标 16。列表文字统一垂直居中，版本、类型、状态及管理方式水平居中，名称与长路径左对齐并以省略号截断、悬停显示全文。普通窗口和较小窗口均执行实际渲染尺寸及对齐检查。

正式程序：`app\desktop\YueYangEnv.exe`；英文命令入口：`app\cli\YueYangEnv.Cli.exe`。品牌与样式验证结果位于 [界面与测试报告](reports/yueyangenv-0.3/界面与测试报告.html)。

## 0.2.0：本地 AI 环境与更新中心

左下角可选择“典雅”或“暗色”，窗口即时同步，选择保存在 `data/ui-settings.json`。“软件与更新中心”按 AI 客户端、开发、数据库、创作、安卓、游戏及插件分类；“AI 插件管理”优先显示三个 AI 客户端和共享技能。清单包含当前／最新版本、本地路径、来源链接、项目、管理方式和逐项更新入口，支持补充软件目录和项目目录。

先“检查更新”，再勾选有新版的项目并点击“批量更新勾选项”。确认框列出确切目标版本及影响范围；本地文件或远端目标变化会要求重新检查。更新结果保留在更新历史中。Git 发布标签、指定项目的 npm 包、专用 Python 工具环境、VS Code 扩展和 mise 运行时有自动执行适配器；商店插件、Unity 包和 UE 插件通过对应宿主／来源完成更新与项目验证。没有可靠来源或版本的技能显示未知，可通过“设置来源”补充；不会据名称猜测安装来源。VS Code 检查过滤预发布版和不匹配架构。

Python 按主次版本、Node 按主版本查询更新；运行时计划只清理明确列出的、无项目／虚拟环境引用且未被占用的 mise 旧版本。安装器维护、自带运行时和固定 NDK 版本保留。Python 工具更新建立新候选并验证依赖，原环境保留待宿主验收；项目 npm 更新使用原包管理器与锁文件，失败尝试还原并报告结果。

“集中管理所选”预览软件／独立技能的迁移大小、源与目标。安装版保留原址，便携程序进入 F 盘 tools，技能进入 skills，本地插件市场进入 plugins；配置备份和报告仍在 E 盘。迁移使用复制校验、兼容入口、验证、清理／回滚流程。软件启动验证不等于覆盖所有编辑或数据库连接功能。系统技能、Git 仓库内技能和管理器自身的技能保持原目录引用。

```powershell
$envctl = 'E:\WorkAI10\envManager\app\cli\envctl.exe'
& $envctl software.scan --json
& $envctl software.list --json
& $envctl software.register --project '项目目录' --apply
& $envctl software.migration --id '软件或技能ID'
& $envctl update.check --id '条目ID,条目ID' --json
& $envctl update.plan --id '条目ID,条目ID' --apply --json
& $envctl update.apply --id '上一步的计划ID' --apply --json
& $envctl runtime.retention --json
& $envctl update.history --json
```

来源覆盖使用 `software.source --id ID --file source.json --apply`；JSON 字段为 `kind`、`url`、`package`、`root`、`executable`。`kind` 支持 `native/git/npm/pypi/vscode/unity/marketplace/runtime/none`，各类需要实际仓库、项目或已登记工具环境。`software.forget` 仅移除无引用、无活动迁移的资源登记，不卸载软件。

本次交付、两主题截图和机器可读整理清单见 `reports/ai-manager-upgrade/交付报告.html`。管理器自身的 `.dev-env.ps1` 使用已绑定 .NET 直接构建，避免其他项目的长任务阻塞构建；新 CLI 的项目运行不占用环境修改锁，迁移和更新对具体资源加锁。

## 构建与启动

```powershell
dotnet build EnvManager.slnx -c Release
dotnet run --project tests/EnvManager.Tests -c Release
.\scripts\Install-Backends.ps1
.\scripts\Install-Devcontainers.ps1
.\scripts\Deploy.ps1
E:\WorkAI10\envManager\app\desktop\YueYangEnv.exe
```

后端安装脚本固定官方发布版本并校验官方 SHA256，不需要重装 Python/Node。管理数据库使用 Windows 自带 SQLite，不捆绑另一套数据库运行时。

## 使用

长任务可使用[项目记忆](skills/yueyang-project-management/references/persistent-memory.md)恢复当前任务，按索引查架构和决策。项目管理 3.2 的新会话加载项、压缩前后实测与回退见[启动上下文](reports/project-memory-20261212/启动上下文.md)。

新项目按[精简模板](skills/yueyang-env/references/standard-project.md)从根 README 开始。影响交付或接续的变更，在已有进度页合并记录目标、成果、验证和待办。版本完成时列出本地历史的清理候选，由用户选择。[洋创项目开发管理技能](skills/yueyang-project-management/SKILL.md) · [六个本机项目的盘点与公开依据](skills/yueyang-project-management/references/assessment.md)

**2026-12-02 · 项目管理技能 2.0.0**　已将默认模板从 14 个预建目录改为零，六个项目已接入工作记录。已在 Windows PowerShell 5.1、PowerShell 7 和本地 Git 仓库验证重复初始化、旧规则升级和历史目录的忽略范围。已按用户选择清理五个空目录归档包和两份测试字节码，共 56,415 B。路径和大小见[清理记录](skills/yueyang-project-management/references/assessment.md)。管理工程本机的 `历史记录/2026-12-02-项目管理技能修改前.zip` 保存了本轮替换前的 12 份文件，供技能回退。

Three.js 项目设计或改版 UI 时，可从 [ThreeUI Community 参考指南](skills/threejs-case-library/THREEUI.md) 查看交互示例和本地源码。Codex 和 WorkBuddy 的 `yueyang-env` 技能包含查阅入口。

Three.js / React Three Fiber 的材质、照明与画质优化使用 [threejs-visual-fidelity](skills/threejs-visual-fidelity/SKILL.md)。技能正文由 envManager 维护，Codex 的用户级入口 `%USERPROFILE%\.agents\skills\threejs-visual-fidelity` 链接到这份正文。envManager 的软件清单按“共享技能”读取该入口。

网页里的数据表或业务台账需要在线编辑、批量录入或公式计算时，可使用全局技能 `univer-integrate` 接入 Univer Sheets。 [技能正文](skills/univer-integrate/SKILL.md) · [官方技能仓库](https://github.com/dream-num/skills)

左下角“AI 插件管理”统一读取 Codex、WorkBuddy 和 Claude Code 的用户级插件、独立技能与 MCP。可按客户端和类型筛选，备份插件正文，启停已登记插件 / MCP，导入本地插件、同步兼容插件、导入 MCP JSON，以及恢复配置备份。修改先预览、再执行；配置写入前自动保留旧文件，无关模型设置、凭证与插件开关会保留。独立技能仅列出，不通过移动原目录实现启停。

插件库在 `data\ai-plugins`：`snapshots` 是插件与技能副本，`backups` 是客户端配置备份，`marketplaces\envmanager-local` 是三种格式的本地插件市场，`profiles\blender-unity.json` 是已验证的 Blender / Unity MCP 配置。快照不复制外部运行环境、node_modules、.venv 或目录内的链接目标；原始依赖继续复用 F 盘和已登记安装。含云端连接器、宿主工具或 Hooks 的跨客户端插件会提示适配要求。备份原件不等于把 Codex 云端连接授权搬到其他客户端。

```powershell
$envctl = 'E:\WorkAI10\envManager\app\cli\envctl.exe'
& $envctl plugin.list --json
& $envctl plugin.snapshot --provider codex --apply
& $envctl plugin.install --file '源插件目录' --provider workbuddy --apply
& $envctl mcp.import --file 'E:\WorkAI10\envManager\data\ai-plugins\profiles\blender-unity.json' --provider workbuddy --apply
```

已安装的 WorkBuddy 工具包为 `yueyang-env@envmanager-local` 1.2.0，复用 Blender 5.2.2、共享 blender-mcp 1.8.3 环境和 Unity CLI 1.0.0-beta.13。Unity MCP 当前指定 `E:\WorkAI10\Taikong10`（Unity 6000.3.26f1，已装 Pipeline 0.8.0-exp.1）。操作其他 Unity 工程前检查工程版本，再调整 MCP 的 `--project-path`。应用刷新 MCP 或重开会话后加载配置，场景操作需要对应编辑器与桥接服务运行。

Claude 用户级 MCP 没有通用的全局 `disabled` 开关；管理器停用时把完整定义保存在库中的 `disabled-mcp-claude.json`，从活动注册表移出，重新启用时恢复原参数。当前清单不覆盖项目局部配置、远程账号连接器和扩展商店里的普通 IDE 扩展。配置备份包含原凭证，应仅在本机保留。

首页按 Python、Node.js、.NET、Java、Go、Rust、C/C++、Docker/WSL 等分类列出环境，分别显示每个安装位置和版本。选中环境后，下方显示开发包名称、版本、位置及引用项目；基础 Python 解释器会展示关联虚拟环境的包和项目。Node 包包含全局安装与已绑定项目依赖，.NET 主程序显示绑定项目已有还原记录中的本地 NuGet 包，Conda 读取 conda-meta。引用关系以登记和实际兼容路径为依据，未登记不等于未使用。

“重新扫描环境”检查共享目录、工作目录和已知工具安装位置，更新新增、版本变化和缺失路径，分别发现 .NET SDK / 运行库、mise、nvm 和 Rust 工具链版本。扫描只读取本地环境，不安装语言或包；包管理器版本查询禁止联网下载。上方显示上次扫描时间，失败的路径保留读取提示。项目依赖目录和缓存可用复选框显示。“刷新列表”重新读取登记状态及所选环境包清单。

先运行 `envctl scan`，再使用 `list`、`resolve --project <目录>` 查询。修改默认预览，加 `--apply` 才执行。完整参数见 `envctl --help`。

项目绑定生成 `.dev-env.local.json`、`.dev-env.ps1`，并追加忽略规则和环境入口。GUI、CLI、Codex 和 WorkBuddy 使用相同资源ID和清单。执行期间对共享目录加锁，避免并发修改同一资源。

“代码水印”的调用标识为 `$code-watermark`。Codex、WorkBuddy 和 CodeBuddy 共用 [代码水印规则](skills/code-watermark/SKILL.md)。本环境新建或实质改写自有源码时会自动调用该技能。整套代码通常使用一处 LOGO 字符画注释，放在内部实现文件的低干扰位置，已有水印计入总数。新绑定在 `AGENTS.md` 中引用署名技能，旧规则继续兼容。保留项目自定义说明和许可。

通过 `.\.dev-env.ps1 pwsh -NoProfile -File scripts\Install-CodeWatermark.ps1` 可重新安装这些入口，重复执行不会重复追加规则；部署脚本也会调用它。修改前的规则文件保存在 `reports\code-watermark\install-*`，`files.json` 记录原路径与备份。Codex 的全局指令入口依据 [OpenAI 官方说明](https://learn.chatgpt.com/docs/agent-configuration/agents-md)，WorkBuddy 的兼容入口依据下文的官方项目配置说明；首次安装后重开会话加载全局规则，应用内执行效果需在新会话中确认。

迁移分为 plan → apply → verify → commit，原目录通过链接保持兼容，验证前保留备份。rollback 仅在旧副本仍存在时恢复。复制失败的暂存目录保留供检查，不自动删除。模型、系统组件、成品运行时和 Docker 卷不属于普通缓存清理。

失效 Python 环境：用 `env.recover` 选择已安装的同主次版本解释器重建候选，运行项目验收后用 `migrate.adopt --id 原环境ID --target F盘候选路径 --apply` 接入，再对返回的迁移ID执行 `migrate.verify` 和 `migrate.commit`。这会保留原资源ID并更新版本、绑定和兼容路径；验证前可回滚至原状态。Linux 虚拟环境显示“容器内待验证”，不按 Windows 启动路径误报失效。本次七个项目的修复与验证记录见 `reports\Python引用修复报告.html`。

## PPT 和视频配音

把指定的现有 PPT 转成汇报视频时，Codex 可调用 [ppt-report-video](skills/ppt-report-video/SKILL.md)。按页写汇报稿，使用本机 ComfyUI 合成刘悦杨或张火火配音，再按实际分段时间合成翻页和中文字幕，交付 MP4、SRT 与讲稿。

制作或改版 PPT 时，Codex 可调用 [ppt-design](skills/ppt-design/SKILL.md)，按受众、论点和证据设计页面，再用现有 Presentations 流程交付。[Deck.Gallery 指南](skills/ppt-design/references/deck-gallery.md)包含案例入口和 MCP 登录方法。2026-12-09 已通过技能格式校验与本机 Codex 技能发现检查；账号授权后的 MCP 检索待验证。

`envctl voiceover` 复用 `E:\Work11\comfyui` 的 IndexTTS 2.5 工作流和现有参考音色，全程在本机合成。已运行的 ComfyUI 会直接复用，需要时通过原启动脚本在后台启动。默认语气使用已确认的「阳光微调」，愉悦强度为 0.27，时长系数为 1.00。[本机配音配置](data/voiceover.json)

```powershell
& 'E:\WorkAI10\envManager\app\cli\envctl.exe' voiceover --file 'E:\项目\配音稿.txt' --target 'E:\项目\配音' --apply
```

配音稿使用 UTF-8，每个非空行对应一段。制作 PPT 配音时逐页用 `P01`、`P02` 等标记页码，标签会写入分段文件名和时间表。输出包括整轨 `voiceover.wav`、分段 `pages\*.wav`、时间表 `page_timing.csv`。交付带配音的 PPT 或视频时，用整轨或按时间表对齐的分段完成成品。WAV 为 48 kHz、24-bit PCM 单声道。

`--target` 指定新目录，省略 `--apply` 可预览路径和语气。单次配音可用 `--tone original` 选择原语气。指定 `--reference` 可使用另一份本机参考音频。`--language` 默认为 `ZH`，还支持 `EN`、`JA`、`ES` 和 `AR`。

本机音色为「刘悦杨配音」和「张火火配音」。默认参考为刘悦杨配音。选用张火火配音时传入 `--reference 'E:\Work11\comfyui\input\张火火配音.wav'`。

「张火火配音」默认使用自然语气，在合成后保留音高并加快约 6%。通过 `envctl voiceover` 指定这份参考音频即可套用。ComfyUI 的同名工作流使用 `[[IndexTTS25:tempo=1.06]]` 标记设置语速，配音稿放在标记后。显式传入 `--tone original` 可选原速。

## 可复现环境

Nix 首次使用才在 F 盘创建 `EnvManager-Ubuntu` 发行版，复用当前 WSL；生成配置不等于 Linux 实际运行验证。执行 `nix.lock` 后才有真实锁文件。`nix.allow` 仅允许选定项目自动加载。

兼容性判断对无法解析的动态依赖、URL/local editable 依赖及复杂跨平台锁文件采取保留原环境的方式，不自动放宽项目约束。更新版本后仅切换明确选择的项目。

本次迁移和项目验证记录保存在程序目录的 `reports` 中；未通过验证的环境不应手动删除。

## 交付与恢复

双击桌面“洋创AI环境”，或运行 `E:\WorkAI10\envManager\app\desktop\YueYangEnv.exe`。交付报告：`E:\WorkAI10\envManager\reports\交付与迁移报告.html`；同目录包含四类 CSV 清单和机器可读 JSON。

原环境目录中的兼容链接不占第二份环境空间，请勿将其当成重复副本删除。Windows 拒绝访问或仍有进程使用的资源记录在 `reports\deferred-migrations.json`；正常退出相关应用后，可在有目录权限的 PowerShell 运行 `scripts\Continue-DeferredMigrations.ps1` 查看计划，指定迁移 ID 后继续。该脚本不会强制结束应用，也不会自动清理尚未验证的旧副本。

`migrate.resume` 重新校验复制完成但尚未切换的目录；`migrate.restore` 能从共享目录恢复已提交迁移的原位置；`migrate.discard-stage` 只清理原件完整且未引用的失败 / 恢复暂存。恢复用户环境变量和 pnpm 配置使用 `Restore-UserEnvironment.ps1`。

首次安装技能后，请刷新技能列表或重开 AI 会话。Codex 与 WorkBuddy 的技能入口共用同一个目录；另提供 `.codebuddy` 兼容入口。WorkBuddy 对 AGENTS.md 和 `.codebuddy` 配置的支持依据[官方项目配置说明](https://www.codebuddy.cn/docs/workbuddy/From-Beginner-to-Expert-Guide/Function-Description/Project)。本次未通过 WorkBuddy 应用内会话测试技能加载，不把文件安装等同于应用内验证。

当前边界：Nix 仅完成配置与适配器测试，首次使用才建立专用发行版；Dev Container 完成配置解析，完整开发容器需随具体项目验收。普通环境的包 / 依赖解析检查不等同于完整应用测试，具体结果以交付报告为准。

底层项目与文档：[mise](https://mise.jdx.dev/)、[uv](https://docs.astral.sh/uv/)、[micromamba](https://mamba.readthedocs.io/en/stable/user_guide/micromamba.html)、[Dev Container CLI](https://github.com/devcontainers/cli)、[Nix](https://nix.dev/install-nix)。本项目实现 Windows 管理窗口和共享登记层。

## 项目记录

| 日期 / 版本 | 本次目标 | 新增或修改 | 已完成及验证 | 未完成 / 下一步 |
| --- | --- | --- | --- | --- |
| 2026-12-17 · [Astra 执行与验收](reports/astra-20261217/README.md) | 默认持续执行，按成果验收 | 调整本机 Codex、共享技能、[任务提示词](reports/astra-20261217/prompts.md)及项目生成规则 | 新会话采用 persistent，在线短测通过。Release 构建、131 项工程测试、24 项记忆测试及 6 项恢复检查通过 | 长任务质量和费用未做对照。其他项目只读，回滚材料保存在本机 |
| 2026-12-12 · [Astra 审计整改](reports/astra-implementation-20261212/README.md) | 修复隐私、旧路径与许可冲突，按任务查阅技能 | 收窄百度网盘触发，增加记忆恢复预览和回滚校验，发布 WorkBuddy 本机插件 1.2.1，保留 Blender 28 项和现有禁用设置 | 本机 40 个入口全文 82,031 → 37,687 T。离线网盘、Blender 5.3、Chrome 阻网及水印安装回归通过 | 真实网盘、在线 MCP 与 27 轮独立模型对照未测。保留备份和旧版，未清理历史记录 |
| 2026-12-12 · 全局 Skill 清理 | 减少启动目录，卸载专利和 Orca | Codex 停用指定 20 项，移除 10 个专利及 3 个 Orca 入口；按授权将 Orca 应用数据、3 个工作区条目及其专属会话移入回收站 | 新会话用户级入口 60→40，目录约 1,356→866 Token；其余 7 个所选 Skill 仍安装并已停用，项目记忆 Hook 正常。见[实际启动及清理记录](reports/project-memory-20261212/startup-skill-selection.json) | 已验证原路径移除，回收站可恢复 |
| 2026-12-12 · 项目管理 3.2 | 精简用户自定义启动文字与技能正文 | 缩写两份 AGENTS 与 L0，将工程细则放入按需参考 | 新会话所测本机文字约 2,041→1,856 Token，管理 Skill 890→247；60 个本机技能入口可见，24 项回归、6 项宿主断言通过 | 完整开发任务账单未测。本轮新增清理候选 0 项，既有重复审查缓存保留，见[实测与回退](reports/project-memory-20261212/启动上下文.md) |
| 2026-12-12 · 项目记忆 3.1 | 只保留四项核心记忆能力 | 移除多 Agent owner/转交/接管和 Interrupt，仅保留 SessionStart/PreCompact；缩短 Skill 正文，保留原工作记录 | 24 项回归、6 项真实宿主/本地协议断言通过；配置和 AGENTS 未变；旧版/新版正文近似 731/890 Token，当前恢复摘要 54 | 总任务 Token 节省尚无实测结论；本轮新增清理候选 0 项，原 102,035 字节重复审查缓存保留，见[核心版说明](reports/project-memory-20261212/核心版说明.md) |
| 2026-12-12 · 项目记忆 3.0 | 在保留自主开发的前提下增强长任务连续性 | 升级现有项目管理 Skill，加入 L0–L3、任务隔离、三个原生 Windows Hooks、测试证据校验与无损回退 | 24 项行为回归、6 项真实宿主/本地协议断言通过；MCP/AGENTS/其他配置核对保持；本项目已启用并归档实现任务 | Astra 在线试跑请求超时；三组模型质量对照仅完成设计。1 项 102,035 字节重复审查缓存候选保留，见[验收报告](reports/project-memory-20261212/验收报告.md) |
| 2026-12-11 · AGPLv3 | 将本项目自有源码改为 AGPL-3.0-only | 增加 LICENSE/NOTICE，更新文档、工程元数据和打包入口，移除源码与发布模板的用途限制 | 构建零警告零错误，129 项回归通过；提交 48a744a 已推送，GitHub 已识别 AGPL；7 个新附件摘要一致，原 v0.1.0 标签未变 | 已完成；历史 6 项清理候选仍保留，本轮无新增清理候选，见 reports/license-agpl3/artifact-inventory.json |
| 2026-12-11 · 公开版 0.1.0 | 优化 C# 并准备 GitHub 首发，统一洋创科技图标 | 主键查询、文件版本缓存、四路工具版本探测、可迁移的默认路径、品牌图标、依赖锁文件和白名单发布脚本 | Release 及解压源码构建零警告零错误；129 项回归、解压启动、两主题、正式界面检查通过；已更新本机 app | 已新建公开仓库 xerxeslyy/envManager 并发布 v0.1.0，提交 848dac6；5 个远端附件摘要及 ZIP 下载复核通过；6 项清理候选全部保留，详见 [交付检查](reports/release-0.1.0/交付检查.md) |
| 2026-12-10 · 默认品牌标志 | 统一自有软件、网站和公司标志 | 登记本机 Codex 默认品牌，增加 PNG 母版、多尺寸 ICO 和源码字符画水印 | 母版与指定的 1024 像素方图逐字节一致，ICO 内 7 种尺寸均可解码 | 已完成 |
| 2026-12-07 · 本机 CLI | 接入 PPT 和视频配音 | 发布 `envctl voiceover`，配置 ComfyUI 现有参考音色，在本机 Codex 登记为默认配音入口 | 真实合成中文逐页稿和指定参考音频的单段稿，逐页时间表与分段 WAV 逐采样吻合。后台启动与后续复用通过隔离验证，119 项回归测试通过。旧 CLI 保存在 `app/rollback-before-voiceover-20261207/cli` | 可清理的历史记录 0 项 |
| 2026-12-07 · 配音语气 | 采用用户确认的阳光微调 | `envctl voiceover` 默认使用确认的情绪和速度参数，增加 `--tone original` | 实际逐页合成复现了确认试听的开场时长与音高曲线。混合页码、旧配置和 119 项回归测试通过。上一版 CLI、配置和合成脚本保存在 `app/rollback-before-voiceover-sunny-20261207` | 可清理的历史记录 0 项 |
| 2026-12-09 · 本机配音音色 | 命名两份本机参考音色 | 原男声更名为刘悦杨配音，新增张火火配音及欢快工作流 | 默认音色和 CADAI 工作流引用已核对。实际合成约 10 秒张火火试听，语音内容及时间表通过本地核对 | 已完成 |
| 2026-12-10 · PPT 汇报视频技能 | 依据 CADAI 结题汇报和管道抢险评审样片固化流程 | 登记 `ppt-report-video`，新增只读页面导出和按实测时轴合成的脚本 | Codex 已发现技能。完整导出案例的 17 页，原文件校验值一致。用两种音色各制作一支带一行及两行字幕的双页视频，均通过解码。动画路线留有操作参考 | 可清理的历史记录 0 项 |
| 2026-12-08 · Codex 默认上下文 | 减少新对话开销 | 技能目录预算调为 2,400 token，缩短全局与本项目指令；共享环境的安装、容器和迁移手册改为按需读取 | 按 `o200k_base` 估算，桌面原始目录和指令约 7,200 token，相同 84 项技能的本地预览约 3,600 token。已逐项核对名称和路径，并验证模板重复运行 | 可清理的历史记录 0 项 |
