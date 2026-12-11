---
name: yueyang-env
description: 查询和复用洋创AI环境登记的本机开发环境。
---

# 洋创AI环境

从项目 `.dev-env.local.json` 的 `cli`、`root` 和 `managerHome` 字段确认实际路径；没有绑定时，由用户提供已解压程序的位置。

先运行 `envctl list --json`，使用 `resolve --project <目录> --json` 查看兼容环境。优先复用，缺少兼容环境才创建。修改默认预览，明确目标后加 `--apply`。绑定后用项目 `.dev-env.ps1 -Command @('命令','参数')` 启动。

迁移遵循 plan、apply、verify、commit；验证前保留旧副本。不将未登记当作未使用。不复制其他机器的数据库、账号配置或绝对路径绑定。
