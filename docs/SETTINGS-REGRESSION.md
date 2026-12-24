# 设置页与配置回归检查

对照基线为第三阶段开始前的工作区，包含第一、二阶段和之后的取词修复。插件 ID、配置字段名、应用规则文件格式和 DSH 单文件加载方式保持不变。

## 修改入口

| 需要修改的内容 | 入口 | 检查重点 |
| --- | --- | --- |
| 字段、默认值、枚举、整数范围 | `config/settings.js` | DSH 表单、编辑器、后台、助手使用相同定义。目录默认值由宿主按本机数据目录展开 |
| 快捷键和键名别名 | `config/settings.js`、`config/hotkeys.js` | 默认组合、显示顺序、功能开关、Windows 虚拟键映射 |
| 应用取词规则 | `config/capture-policy.js` | 策略选项、长度与数量限制。本机规则、自动暂停列表仍由助手单独管理 |
| 页面布局与状态 | `client/sections/`、`client/components/`、`client/hooks/`、`client/services/` | 复用控件，关闭或卸载时释放请求、定时器和监听 |
| 样式与文案 | `client/styles/`、`i18n/`、`native/assets/recording.json` | 保持样式加载顺序，检查全部语言和从右向左排版 |

新字段默认只留在宿主。只有显式标记 `native: true` 的字段才生成助手配置。模型、提供方、推理强度和翻译提示词都留在后台。旧版目标语言代码仍由 `languages.js` 迁移。编辑器保留输入中的空格，后台按字段定义规范化，已有录屏路径不会因输入框长度限制被截断。

## 可重复执行的检查

在独立的开发副本运行以下命令。日常安装可直接使用完整 ZIP。

```powershell
npm ci
npm run check:generated
npm test
powershell -NoProfile -ExecutionPolicy Bypass -File .\native\build.ps1 -TestHotkeys
powershell -NoProfile -ExecutionPolicy Bypass -File .\native\build.ps1 -TestSelection
powershell -NoProfile -ExecutionPolicy Bypass -File .\native\build.ps1 -TestScreenshots
powershell -NoProfile -ExecutionPolicy Bypass -File .\native\build.ps1 -TestRecording
```

- 修改源码后运行 `npm run build`，再执行只读检查。`client.js`、`native/target-languages.json` 和 `native/src/Generated/Settings.g.cs` 都由构建生成。更新助手时可给 `native/build.ps1` 传入独立的 `-OutputDirectory`。
- 设置 `DSH_TEST_APP_BOOT` 指向本机 DSH 对应的 `@deepseek-ai/dsh-app-boot/lib/index.js` 可额外验证兼容性判断。该版本需提供 `evaluatePluginCompatibility`。
- 快捷键测试会短暂注册不常用的组合键。取词回归默认模拟剪贴板事务。上述命令不需要打开 WPS 或替换用户剪贴板。

## 第三阶段对照结果

| 范围 | 检查与结果 |
| --- | --- |
| 配置 | 对照了 1,642 组输入的规范化结果和助手消息，覆盖默认值、旧版语言代码、空快捷键、超长路径、边界值和异常类型。新旧结果一致 |
| 语言与布局 | 66 种界面语言的设置文案和控件内容一致。每种界面语言打包 210 条设置文案，另含录屏专用词条。Windows 助手逐一加载了 66 份内嵌词典 |
| 视觉对照 | 隔离的 Chrome 使用 React 18、模拟 DSH 表单和接口、软件渲染。8 组设置页截图一致，覆盖中英文、日文、德文、阿拉伯文、繁体中文、冲突状态及不同宽度。助手的 30 张离线预览图也与基线一致 |
| 快捷键 | 按键录入、手填、清空、取消、重复拒绝、冲突重试、批量恢复均通过。Windows 实测了跨进程占用、旧组合保留及重新注册 |
| 应用规则 | 验证手填、搜索、刷新、无结果、接口失败时手填、WPS 组、移除、继续取词、两次确认恢复默认。选择程序只填入草稿，点击保存后才写规则 |
| 其他设置 | 验证超时、画笔和字号边界，保存失败回退，独立路径，贴图保留期全部 25 种切换，录屏质量，只读与不可用状态。目录打开使用模拟接口 |
| 原生回归 | 快捷键与配置、取词与剪贴板、截图及贴图、录屏四组均通过。取词提供方和 WPS 在线文档策略未改动 |

浏览器对照使用测试数据，未连接模型服务。已记录的截图与配置对照属于本轮额外验证。常规测试由上面的 Node 和 Windows 命令执行。

## 后续协议兼容检查

第四阶段增加了一条整包更新提示，当前每种界面语言有 211 条设置文案。新助手正常握手时不显示该提示。旧版快照协议、缺少能力或版本不一致时提示更新，程序枚举不可用时仍可手填。未知协议不会反复重启助手。设置构建还会同步 `native/src/Generated/Version.g.cs`、Windows 清单、项目锁文件与中英文下载链接。

## 安装包复核

1. 将完整 ZIP 解压到独立目录。确认 `dsh-screenkit/` 下包含 `package.json`、`index.js`、`client.js`、`config/`、生产依赖、助手及其配置文件。
2. 在不安装开发依赖的前提下，检查 Host 模块、配置表单和 DSH 客户端工厂均可加载。用助手的 `--render-previews` 模式验证内嵌资源，避免启动第二个全局快捷键实例。
3. 在另一份解压副本中安装开发依赖并执行 `npm run check:generated` 和 `npm test`，确认源码和产物均完整。
