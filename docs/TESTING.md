# 测试与回归清单

在独立的 Windows x64 开发目录使用 Node.js 24、npm 和系统 .NET Framework 4.8。已安装的插件目录可能存在正在运行的助手和随包分发的运行依赖。请把依赖重装和重编译留在开发副本里。

## 一次完整检查

```powershell
npm ci --no-audit --no-fund
npm run verify
```

| 命令 | 检查内容 |
| --- | --- |
| `npm run check:generated` | 只读比较前端、词典、设置常量、原生版本、锁文件及中英文安装链接 |
| `npm run build:native` | 生成资源，使用系统 C# 编译器递归编译源码并嵌入语言资源 |
| `npm test` | 模型路由、配置、协议协商、重启、取消、迟到消息、快捷键和应用规则、发布文件约束 |
| `npm run test:stream` | 用同一段模型输出对比旧版快照与新版增量，各 400 个片段，每段 10 个字符。比较正文字符数，耗时仅供观察 |
| `npm run test:native` | 在独立目录编译并依次执行快捷键、取词、翻译、截图贴图、录屏五组 Windows 测试 |
| `npm run package:zip` | 对已构建的助手打包，重开 ZIP 核对每个条目的路径、长度和 SHA-256，再从独立解压目录加载后台和设置页 |

`npm run verify` 顺序执行以上步骤。修改生成源后先运行 `npm run build`，再复核差异。只核对发布文件列表可以运行 `npm run check:release`。如需用实际 DSH 判断兼容范围，将 `DSH_TEST_APP_BOOT` 指向相应宿主的 `@deepseek-ai/dsh-app-boot/lib/index.js` 后运行 `npm test`。

### 单独定位 Windows 问题

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File native/build.ps1 -TestHotkeys
powershell -NoProfile -ExecutionPolicy Bypass -File native/build.ps1 -TestSelection
powershell -NoProfile -ExecutionPolicy Bypass -File native/build.ps1 -TestTranslation
powershell -NoProfile -ExecutionPolicy Bypass -File native/build.ps1 -TestScreenshots
powershell -NoProfile -ExecutionPolicy Bypass -File native/build.ps1 -TestRecording
```

快捷键测试会临时注册测试组合键，需可用的 Windows 桌面。录屏测试使用合成帧和音频。默认套件不向真实应用发送复制命令，也不启动 WPS。需要实际显示器、音频设备、WPS 或可覆盖剪贴板的测试应在合适的测试桌面单独运行，详见[取词回归](SELECTION-REGRESSION.md)、[设置回归](SETTINGS-REGRESSION.md)和[原生助手说明](../native/README.md)。

## 六阶段合并验收

下面的手工场景补充自动化测试。每轮记录宿主版本、助手版本、Windows 缩放比例和实际应用版本。避免将选区正文、译文和用户文件放入问题报告。

| 场景 | 操作和预期 |
| --- | --- |
| 启动与配置 | 启动 DSH，只出现一个主助手。重载插件后配置保留，空闲时没有持续重启。确认旧规则、历史和已暂停应用没有被重置 |
| 快捷键 | 在设置中直接录入、清空、恢复默认并重试冲突。界面显示实际生效值。默认按 Alt+A，不选字可打开历史，翻译和复制置灰 |
| 自动划词 | 在浏览器和 Codex 连续拖选，确认不会显示前一次选区。只读接口不可用的应用用 Alt+A 验证手动路径。自动划词不模拟复制 |
| WPS | 用测试文档验证本地文字、表格单元格与区域、演示文本框。表格复制一次后跨取词连续粘贴两次。内嵌在线页不尝试取词，保留手动历史入口 |
| 兼容性与熔断 | 对同一应用分别测试自动、仅快捷键、禁止。用隔离的异常读取样例验证超时暂停和手动恢复。普通无选区不应被暂停。无需故意卡住真实工作文档 |
| 设置界面 | 匹配中英文、深浅外观和窄窗口。核对目标语言搜索、运行程序选择与手填、规则删除、快捷键反馈、恢复默认和热更新 |
| 翻译生命周期 | 流式输出时快速换两次目标语言、停止、重试、关闭。旧回复不得串入当前卡片。检查上下滚动、复制结果、原文显隐、历史切换与删除后重启 |
| 截图 | 在主屏、副屏和负坐标区域拖选，测试八个手柄、方向键、撤销重做、填充、箭头、Shift 约束、文字旋转缩放、马赛克与模糊。比较预览、导出和剪贴板 |
| 贴图 | 贴图后立即关闭再按 Alt+W，检查透明度和顺序。删除历史 PNG 后不能从缓存找回。切换目录时不弹出旧图片。另存的同名文件不会因过期被清掉 |
| 录屏 | 选区切到录屏再返回，标注和撤销栈应保留。录制 MP4 和 GIF，暂停继续，停止或取消后再次划词。磁盘写入失败和显示器变化不能导致永久暂停 |
| 升级与安装 | 从完整 ZIP 解压到新目录直接加载。旧协议有更新提示，未知协议不进入重启循环。验证升级、停用、重启和回退后本机数据路径不变 |

## 可量化的回归条件

- 400 次刷新时，快照正文合计 802,000 个字符，增量正文合计 4,000。最终帧另带完整 4,000 字符。此项只统计 `text` 字段，不代表端到端翻译延迟或网络费用。
- 1,200 个临时历史文件在同一缓存有效期内连续保存 12 次、找回 20 次，只做一次全目录扫描。缓存页面全部被删除后才按需补扫。写入失败后仍可继续保存。队列已满时，关闭贴图后仍能从文件找回并保留透明度。
- 选区合成测试覆盖 100%、125%、150%、175%、200%、250%、300% 缩放与负坐标。真实跨屏、系统 DPI 切换和第三方应用响应仍以实机结果为准。
- 本次预览与旧版实测结果见[验证记录](VERIFICATION.md)，历史数据只代表相应版本和当时的环境。
