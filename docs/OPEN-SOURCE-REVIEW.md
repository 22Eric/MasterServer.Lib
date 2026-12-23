# MasterServer.Lib 开源准备记录

2026-12-23，P2 维护准备。适用范围为本仓库的九个库，发布基线为基础库 2.1.0 和 PLC 2.2.0。本次仅更新文档及协作模板，未修改运行时 API、发布权限或仓库可见性。

## OS-09 验收通过

| 检查项 | 实现与复核 |
| --- | --- |
| 维护范围 | [首页](../README.md#维护范围)列明九个包和历史 OPC 的边界，说明个人维护节奏与处理顺序 |
| 贡献流程 | [贡献指南](../CONTRIBUTING.md)和 [PR 模板](../.github/pull_request_template.md)覆盖回归测试、兼容性、第三方许可和脱敏要求 |
| 私下反馈 | [安全指南](../SECURITY.md)使用 NuGet Contact owners，未登录访问核心库入口进入登录页。未发送试验消息，未假定 GitHub 私密报告功能可用 |
| Issue 入口 | [缺陷报告](../.github/ISSUE_TEMPLATE/bug_report.yml)与[功能或文档建议](../.github/ISSUE_TEMPLATE/feature_request.yml)分别采集复现步骤与验收需求，均要求脱敏确认。[选择页配置](../.github/ISSUE_TEMPLATE/config.yml)提供安全问题分流 |
| 展示名和链接 | 按项目文件核对九个包名、README 标题与版本链接。九个 NuGet 稳定版页面均可访问并提供对应的联系入口 |

后续发版时同步检查首页、包指南、安全入口和[基线对照](NUGET-BASELINE.md)。本次只核对页面和模板，未创建测试 Issue。仓库继续保持私有，分支保护、信任迁移及历史分发材料的复核需单独跟进。

## 验证记录

2026-12-23 使用 PyYAML 解析两份表单和选择页配置，检查字段标识、必选确认和链接。按九个项目文件检查首页与包指南的名称和版本。运行 `python -B eng/verify_plc.py`，源码与隔离包各通过 88 项测试、一次模拟采样和四种协议配置。该验证包含随包 README 的逐字节比对。
