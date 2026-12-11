# 第三方组件

本软件通过 NuGet 使用下列组件及其传递依赖，实际完整版本见 `packages.lock.json` 和发布包中的 `.deps.json`：

| 组件 | 版本 | 上游 |
| --- | --- | --- |
| Microsoft.Data.Sqlite.Core | 10.0.5 | https://github.com/dotnet/efcore |
| SQLitePCLRaw.provider.winsqlite3 | 2.1.11 | https://github.com/ericsink/SQLitePCL.raw |

SQLite 使用 Windows 系统提供的 winsqlite3。运行程序需要用户安装 .NET 10 Desktop Runtime。本软件不包含 Python、Node、Docker、模型和其他受管理软件的安装文件，不改变这些软件的许可条件。

各 NuGet 组件的许可证原文保存在程序包 `licenses/` 中。
