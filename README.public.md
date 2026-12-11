# 洋创AI环境 · YueYangEnv

![洋创科技](src/EnvManager.Desktop/Assets/logo.png)

面向 Windows 的本地开发环境管理器，由洋创科技标志标识。WPF 桌面和 `envctl` 命令行共用 C# 核心与 SQLite 登记库。

## v0.1.0

首次公开版提供环境扫描、版本与依赖查看、项目环境绑定、软件更新、AI 插件/MCP 管理，以及带预览、验证和回滚步骤的环境迁移。变更见 [发布说明](RELEASE-NOTES.md)。

## 启动

安装 .NET 10 Desktop Runtime（Windows x64），将程序 ZIP 解压到有写权限的目录，双击 `app/desktop/YueYangEnv.exe`。命令行入口为 `app/cli/envctl.exe`：

```powershell
.\app\cli\envctl.exe --help
.\app\cli\envctl.exe list --json
.\app\cli\envctl.exe scan --project 'D:\Projects\Example' --json
```

默认共享资源目录为 `%LOCALAPPDATA%\YueYangEnv\shared`；登记数据库为解压目录下的 `data/registry/environments.db`，日志/报告在对应本地目录。可以在启动前设置 `ENVMANAGER_ROOT` 和 `ENVMANAGER_HOME`。GUI 与 CLI 应使用相同配置。`--root` 指向另一个资源根时会创建隔离的管理实例。

迁移、更新等修改命令默认预览，加 `--apply` 才执行。不要手动删除待验证的迁移备份。

## 开发与打包

安装 `global.json` 指定的 .NET SDK。在 Windows 上运行：

```powershell
dotnet build EnvManager.slnx -c Release
dotnet run --project tests/EnvManager.Tests -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package-Release.ps1
```

源码结构：`src/EnvManager.Core` 共享核心、`src/EnvManager.Cli` 命令行、`src/EnvManager.Desktop` 桌面、`tests` 回归测试。依赖版本由工程文件和 NuGet 锁文件记录。

发布源码按白名单生成，不包含开发者本机数据库、账号凭证、客户端配置、日志、下载、模型、插件副本和历史归档。第三方工具不随包提供。与开发机路径相关的专用适配功能，应按自己的安装位置配置后使用。

## 许可

本项目自有源码采用 **GNU Affero General Public License v3.0 only（AGPL-3.0-only）**。完整条款见 [LICENSE](LICENSE)，版权与历史版本许可说明见 [NOTICE.md](NOTICE.md)。本软件不提供任何担保。依赖库遵循各自许可证，参见 [第三方说明](THIRD-PARTY-NOTICES.md)。
