# 洋创AI环境 v0.1.0

首次 GitHub 公开版本。早期本机开发记录中的 0.2.0、0.3.0 是内部迭代编号，与本次公开版本序列不同。

- Windows 桌面界面和 envctl 命令行共用环境登记、项目绑定、更新和迁移核心。
- 资源、迁移及操作记录按主键查询；项目路径查询保留 Unicode 大小写不敏感语义。
- 文件版本信息按长度、修改时间、创建时间缓存，最长 30 秒；文件改变或删除立即失效。
- 常用工具版本查询最多四路并发，单项超时 10 秒，支持取消；登记仍按确定顺序串行执行。
- 窗口、任务栏、可执行文件和页面品牌图统一使用洋创科技标志。
- 解压后的公开版使用自身目录保存登记数据，新机器不再要求指定的 E/F 盘路径。

## 使用要求与边界

Windows x64，安装 .NET 10 Desktop Runtime。本包采用依赖框架发布，不包含 .NET 运行时。

Python、Node、Docker、WSL、mise、uv 等第三方工具由用户另行安装或复用。扫描不会安装它们。AI 配音需要用户配置本机 ComfyUI 和参考音频；发布包不含模型、音色、个人配置或授权信息。Nix 与 Dev Container 的完整执行需在实际项目中验收。

## 发布验证

运行 `dotnet build EnvManager.slnx -c Release` 和 `dotnet run --project tests/EnvManager.Tests -c Release`。打包入口为 `scripts/Package-Release.ps1`，会生成程序包、白名单源码包、文件清单及 SHA-256。

本包未选择开源许可证；代码中的使用声明继续保留。公开可见不代表授予任意用途的开源许可。
