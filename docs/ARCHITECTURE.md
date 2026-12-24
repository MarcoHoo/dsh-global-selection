# ScreenKit 架构

## 从入口找到实现

| 需要修改的行为 | 主要入口 | 边界 |
| --- | --- | --- |
| DSH 激活、热更新和停用 | [index.js](../index.js)、[host/plugin.js](../host/plugin.js) | 每次激活独立持有桥接对象。停用时注销路由，取消请求，结束助手 |
| 助手进程 | [HelperTransport](../host/native/HelperTransport.js)、[HelperSupervisor](../host/native/HelperSupervisor.js) | 子进程读写与重试预算分别管理。旧进程的输出不能进入新会话 |
| 设置与多语言 | [config/settings.js](../config/settings.js)、[client/entry.js](../client/entry.js)、[生成器](../scripts/build-client.mjs) | 共享默认值、取值限制和语言目录。设置页由 DSH 提供 React |
| 系统快捷键 | [HotkeyManager](../native/src/Hotkeys/HotkeyManager.cs)、[HotkeyRoute](../host/routes/HotkeyRoute.js) | Windows 负责注册，设置页显示实际生效值、冲突和回退值 |
| 取词与应用规则 | [SelectionCoordinator](../native/src/Selection/SelectionCoordinator.cs)、[CapturePolicy](../native/src/Selection/Policy/CapturePolicy.cs) | 一次手势对应一个请求。每次结果返回时检查请求代次、用户操作和应用状态 |
| 翻译 | [TranslationService](../host/translation/TranslationService.js)、[TranslationSession](../native/src/Translation/TranslationSession.cs) | 前者调用模型，后者管理当前卡片的请求编号、顺序和终态 |
| 截图、贴图、录屏 | [ScreenshotController](../native/src/Screenshot/ScreenshotController.cs)、[PinManager](../native/src/Pins/PinManager.cs)、[RecordingController](../native/src/Recording/RecordingController.cs) | 各控制器分别管理窗口和生命周期。共享屏幕像素坐标 |
| 通信与诊断 | [HostBridge](../native/src/IPC/HostBridge.cs)、[AppHost](../native/src/App/AppHost.cs)、[Diagnostics](../native/src/Diagnostics/AppHost.Dev.cs) | 标准输出专用于协议。开发命令要求显式 `--dev` |

## 进程和责任

```text
DSH 设置页 ── 本机 HTTP ── host/routes
                               │
DSH 插件 ── host/plugin ── host/native ── 受控的标准输入输出 ── Windows 助手
    │                                                           ├─ WPF 窗口与热键
    └─ host/translation ── DSH 模型服务                          ├─ 隔离的选区读取进程
                                                                └─ MP4 编码进程
```

- 后台读取易变配置。每次翻译开始时固定当前模型、目标语言和提示词，后续热更新影响下一次请求。
- 助手启动失败或意外退出时，后台按 400、800、1600、3200、5000、5000 毫秒间隔重试。稳定运行满一分钟后可以重置失败计数。主动停用、永久协议冲突会取消重启。
- [程序入口](../native/src/App/Program.cs) 在创建托盘前分流取词进程、MP4 编码进程和离线预览。主助手负责用户交互、应用规则以及结果验收。进程间字段见[通信协议](PROTOCOL.md)。

## 取词边界

`Selection/Input` 把鼠标和快捷键事件转为取词请求。`Selection/Policy` 合并全局策略、进程规则、WPS 组规则和本机暂停状态。组规则与进程规则冲突时按限制更严的一项执行。自动暂停独立于手动规则，恢复应用需要显式操作。

`Selection/Worker` 限制读取时间和消息长度，`Selection/Providers` 负责实际的只读读取。无法提供选区、超时和进程异常有不同结果。自动划词不发送模拟复制。兼容优先只允许符合条件的手动请求尝试一次复制，超时及被拦截的应用不会转入这条路径。WPS 内嵌在线文档继续跳过取词。

`Clipboard` 将读取、格式保护、快照、恢复和用户主动复制分开。恢复前再次检查剪贴板归属及序列号。后台图片编码完成后也要确认序列号仍匹配，避免覆盖其间新复制的内容。

## 翻译和历史

1. 入口提交 `id`、`text` 和可选的 `targetLanguage`，服务在校验后建立独立任务。模型解析、提示词和流式聚合分别维护。思考内容不进入译文缓存。
2. 切换语言、重试或停止会使旧请求失效。界面按帧合并刷新，连续文本追加到结果框。最终结果可以修正中途缺失的片段。迟到的错误、重复完成和关闭后的消息不会写入历史。
3. `Translation/Card` 拆分标题、原文、译文、布局、滚动和请求控制。历史侧栏独立维护展示逻辑。`HistoryStore` 仍使用原来的版本 1 JSON，最多保存 100 条记录。
4. `HistoryWriter` 同时最多保留一个正在写入的快照和一个待写快照。新的完整快照会覆盖待写快照，包含删除或清空操作。写入使用同目录临时文件和原子替换。损坏、无法读取或格式更新的历史文件保留原样，当前会话只在内存更新。

## 选区与图片生命周期

- `Screenshot/Selection` 使用相对于虚拟桌面截图的物理像素。转换到 WPF 布局时分别计算横纵比例。开始录屏时只叠加一次虚拟桌面原点，支持负坐标。
- 截图覆盖窗口按职责分成多个 `partial class`。选区几何、拖动状态、标注命中、变换、撤销栈和文字缩放旋转均可单独测试。一次笔画完成后才提交历史。移动和样式调整延续原有撤销范围。
- `ScreenshotSession` 获取一次取词暂停状态。截图结束即可释放。切换到录屏后由录屏完成回调释放。准备失败时编辑器仍持有选区，用户可以修改参数重试。录屏控制器只通过 `IRecordingEditor` 与截图窗口交互。
- 合成后的位图冻结后才交给后台。导出、剪贴板和自动历史可共用一份 PNG 缓冲区。贴图的磁盘操作按提交顺序执行，正在打开的图片先预留，避免快速重复找回。队列繁忙或保存失败会报告错误。关闭贴图时即使队列已满也会释放文件预留，必要时只保留路径和透明度，下次从磁盘重新加载。
- `PinHistoryCache` 最多缓存 256 条路径和 32 张已关闭贴图，缓存像素预算为 96 MiB。已删除的文件不能通过内存图片找回。切换目录后，旧任务可以在原目录完成保存，旧读取结果不能弹窗。
- 启用有限保留期时，启动、配置变化和间隔维护会检查过期图片。自动截图的文件名后缀绑定目录、时间名、Windows 文件身份、文件时间、长度和内容摘要。删除前在同一文件句柄上复核。旧版、被修改、手动替换或缺少稳定文件身份的图片保留，必要时由用户手动整理。选择永久保留会停用过期清理。

## 构建与扩展

`package.json` 提供插件版本，`config/protocol.js` 提供通信协议版本，`engines.dsh` 声明宿主范围。三者独立演进。新入口可以复用翻译服务，无需把选区读取逻辑带到后台。

修改源文件后按[测试清单](TESTING.md)验证。构建产物与正式发布步骤见[发布手册](RELEASE.md)。
