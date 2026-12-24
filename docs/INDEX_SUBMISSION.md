# 提交到开放插件市场（dshopen.org）

> **许可证说明（2026-12-21）**：项目现采用 MIT + NO CLAUDE License（MITNC-1.0，`LicenseRef-MITNC-1.0`），详见 [LICENSE](../LICENSE)。下文涉及 `MIT` 的字样仅记录当时的提交或审核信息，不代表当前许可证；后续投稿时应填写 MITNC-1.0。

> **v1.3.1** 使用新插件 ID `dsh-screenkit`。更新索引时需一并更换包名、仓库地址和固定提交，避免保留两个可同时启用的条目。延续固定 Git 提交的收录方式。使用已有的[更名与更新申请 #1205](https://github.com/polang233/dsh-plugin-index/issues/1205) 跟进名称、简介和版本，并在[原收录申请 #1153](https://github.com/polang233/dsh-plugin-index/issues/1153) 同步提交信息。[正式版本](https://github.com/MarcoHoo/dsh-screenkit/releases/tag/v1.3.1)与市场审核分别进行，收录状态以[索引源](https://github.com/polang233/dsh-plugin-index/blob/main/data/sources.json)为准。下文保留早期版本的提交记录。

## 先分清两种「标题」

| 出现位置 | 数据来源 | 本插件当前值 |
| --- | --- | --- |
| DSH「插件 → 已安装」、插件详情页 | 包内 `locale/zh.json`、`locale/en.json` 的 `meta.title` | 中文「划词翻译与截图录屏」，英文「Translate, Screenshot & Record」 |
| DSH「插件 → 发现」列表 | 公开索引中的 `plugins[].title` | 以索引维护者发布的标题为准 |

- 修改本地标题或简介后，重新加载插件即可。插件标识为 `dsh-screenkit`。
- 「发现」页里别人的插件有标题，是因为他们已经被对应的公开索引收录。`dshopen.org` 的构建在收录时读取发布包/固定提交归档中的 `locale/en.json` 与 `locale/zh.json` 来生成名称和介绍，维护者的编辑文案可以覆盖；所以要把标题写在这两个 locale 文件里（本插件已设好），并在申请里写明希望使用的中英文名称。
- 索引里的 `title` 最终是索引自己的字段；插件包里标题再完整，也不会自动出现在别人的索引里。只有当你自己托管一个索引时，才能在自己的索引 JSON 里直接设置 `title`、`plugins` 和版本来源，然后把该索引地址添加到「发现 → 添加索引源」。

## 早期公开索引状态（2026-12-17 核对）

- 已添加的索引：`https://dshopen.org/index.json`（开放插件市场），当前共 854 个插件；
- 提交前搜索原包名和作者 `MarcoHoo`：尚未收录；2026-12-17 已提交收录申请 [#1153](https://github.com/polang233/dsh-plugin-index/issues/1153)（状态以 Issue 页面为准，当前为 OPEN，等待维护者审核）；
- 本次提交对应的固定 GitHub 提交：`8d79d7a214141bd34c6ac30e4e85ea00f297b2bd`（版本 `1.0.0`）；
- 仓库 `https://github.com/MarcoHoo/dsh-screenkit` 已公开，许可证 MIT，默认分支 `main`；
- 当时未发布 npm 包，因此走**固定 GitHub 提交**收录路径；不需要先发布 npm；
- 已满足/补齐的条件：
  - `package.json` 声明 `dsh.bundle.patch`（`./cordis.patch.yml`）、`engines.dsh`（`^0.3.0-rc.2`）、`license: MIT`；
  - `repository` / `homepage` / `bugs` 字段（本次补齐；投稿常见退回原因之一就是缺 `repository`）；
  - `native/dsh-screenkit.exe` 与 `native/dsh-screenkit.exe.config` 已随 Git 提交（构建产物在仓库里，安装目录可直接运行）；
  - `icon.svg` / `icon.ico`、README、截图在仓库内；
  - 依赖 `@deepseek-ai/schemastery@3.20.0` 为公开 npm 包。

## 提交步骤

> 本次（2026-12-17）已完成下面第 1–3 步：元数据提交已推送，收录申请已提交为 [#1153](https://github.com/polang233/dsh-plugin-index/issues/1153)。以下步骤保留作为后续更新、重新申请或其他索引投稿时参考。

1. 把本次元数据/文档改动提交并推送到 GitHub，然后取得**完整 40 位**提交 SHA：

   ```powershell
   git -C E:\MApp\dsh-screenkit add -A
   git -C E:\MApp\dsh-screenkit commit -m "docs: update metadata and marketplace notes"
   git -C E:\MApp\dsh-screenkit push
   git -C E:\MApp\dsh-screenkit rev-parse HEAD
   ```

2. 打开收录申请（GitHub 表单）：

   <https://github.com/polang233/dsh-plugin-index/issues/new?template=plugin-add.yml>

3. 按下表填写：

   | 字段 | 填写内容 |
   | --- | --- |
   | 插件地址 / Plugin link | `https://github.com/MarcoHoo/dsh-screenkit` |
   | 简短说明 / Summary | 见下方「可直接粘贴的申请文案」 |
   | 插件实际效果 / Screenshots | 可选。可附 `docs/screenshots/toolbar.png`、`translation-card.png`、`translation-card-light.png`（均为原生界面预览；如有真实桌面使用截图更好，注意遮住个人信息） |
   | 补充信息 / Additional details | 插件 ID、显示名称、版本、固定提交和授权信息见下表。Windows 助手 `native/dsh-screenkit.exe` 及配置已随提交提供。 |

### 可直接粘贴的申请文案

> 既能划词翻译，又能截图，还能录屏的三合一插件！！！选中文字即可翻译、复制原文或回看历史，支持 66 种语言及地区版本。按 Alt+Q 截图，添加箭头、文字、马赛克或模糊。按 Alt+W 将选区贴到桌面或找回历史截图。支持多张置顶贴图、平滑缩放和鼠标穿透。截图与历史保存在本机。适用于 Windows 10/11 x64。

> Translate selected text, take screenshots and record your screen in one plugin. Select text to translate it, copy the original or review your history. Supports 66 languages and regional variants. Press Alt+Q to capture a region and add arrows, text, mosaic or blur. Press Alt+W to pin the selection to your desktop or bring back earlier screenshots. Keep multiple images on top, zoom smoothly and let clicks pass through. Screenshots and history stay on your device. For Windows 10/11 x64.

### 补充信息模板

| 字段 | 值 |
| --- | --- |
| 插件 ID | `dsh-screenkit` |
| 中文标题 | 划词翻译与截图录屏 |
| English title | Translate, Screenshot & Record |
| Repository | [MarcoHoo/dsh-screenkit](https://github.com/MarcoHoo/dsh-screenkit) |
| 版本 | 取自本次发布标签对应的 `package.json` 中的 `version` |
| 固定提交 | 使用 `git rev-parse 'v1.3.7^{}'` 获取完整 40 位提交 SHA，后续发布请替换为相应标签 |
| License | MIT + NO CLAUDE License (MITNC-1.0) |
| DSH | `^0.3.0-rc.2 \|\| ^0.4.0-alpha.1` |
| 平台 | Windows 10/11 x64，.NET Framework 4.8 |
| 安装方式 | GitHub 固定提交 |

4. 维护者会核对包归属、许可证、补丁、入口与构建产物，并做一次安全审查。有问题会在 Issue 中回复；按要求补充后，在原 Issue 回复新的版本或提交 SHA 即可。
5. 通过后会出现在 `dshopen.org` 索引里；可在 DSH「发现」页刷新后搜索新插件 ID。标题、简介、图标由维护者写入索引；以后要改名称/简介/仓库，再用同一个「插件收录申请」表单说明要更正的内容。

## 备注

- 收录后默认跟踪 npm `latest`；本插件走固定提交，所以以后每次升级都需要回到原 Issue 回复新版本号或新提交 SHA，由维护者重新核对。
- [npm 包](https://www.npmjs.com/package/dsh-screenkit)与 GitHub Release 分别发布。提交固定版本时，请以对应 Git 标签解析出的完整提交 SHA 为准。
- 其他社区索引（如 awesome-dsh-plugin 等）各有自己的收录流程；被 dshopen.org 收录不会自动出现在其他索引。


## v1.1.0 更新与开放插件市场同步（2026-12-19）

### 当时的索引状态（从 https://dshopen.org/index.json 读取）

- 当时的索引仍采用原插件 ID 和最初的中英文标题。
- 当前仅收录 **1.0.0**：`source.type: git`，commit `8d79d7a214141bd34c6ac30e4e85ea00f297b2bd`（固定 GitHub 提交，非 npm）。**读到的索引尚未包含 v1.1.0，也未改名。**
- 原收录申请 [#1153](https://github.com/polang233/dsh-plugin-index/issues/1153) 已关闭（2026-12-17），维护者回复：已按固定提交收录。
- 本机 npm 未登录；查询原包名的 npm 地址返回 404；`package.json` 仍为 `private: true`。

### 市场规则（dshopen.org 维护仓库 `polang233/dsh-plugin-index`，2026-12-19 查阅）

- 收录后默认**跟踪 npm 的 latest**，索引每 **6 小时** 构建一次（GitHub Actions「Check and publish index」）。
- **固定了版本或 Git 提交**的条目，要等维护者重新核查后才会升级；升级时在**原 Issue 回复**新版本或新的 40 位 commit SHA（已关闭的 Issue 也可回复）。
- 要**改名称、简介或仓库地址**，另用[插件收录申请](https://github.com/polang233/dsh-plugin-index/issues/new?template=plugin-add.yml)写明包名与要改的内容。
- 当前索引的 Git 来源必须使用完整 40 位提交 SHA；**GitHub Release 的附件不能作为市场安装源**（我们的 v1.1.0 更新渠道仍是 GitHub 源码提交，Release 附件只是额外下载）。
- 生成后的索引在 https://dshopen.org/index.json；DSH 默认缓存约 10 分钟，市场状态可看线上 `status.json`。
- 如需让普通版本自动同步：把包发布到 npm（需要 `private` 去掉、npm 登录并 `npm publish`），请维护者把来源切换为 npm 并跟踪 `latest`；之后普通版本升级不再逐个等固定 SHA 复核，但仍受维护规则约束。当前 `private: true` 且无 npm 登录，**此次按既有固定 Git 提交路径发布**，不擅自切 npm。

### v1.1.0 发布与市场申请记录（2026-12-19 已执行）

- 用户确认 README 后发布：`main` 已 push 到 `e444086c418b57462031517a81e2eaed5a30e1c3`；tag `v1.1.0` 已推送并指向该提交。未发布到 npm，`private` 仍为 true。
- GitHub Release：https://github.com/MarcoHoo/dsh-screenkit/releases/tag/v1.1.0 （2026-12-19，非草稿/非预发布）；当时的 Windows 助手附件 342,528 bytes，SHA-256 `F5BC4C791AEAAB0F7496B85D13DD8E14BC6B6EB344AC237E624582E285C56D40`，与仓库内 exe 相同（已下载复算）。
- 市场升级：在 #1153 回复 v1.1.0 + 新完整提交 SHA：https://github.com/polang233/dsh-plugin-index/issues/1153#issuecomment-7864842777
- 市场更名/简介申请：https://github.com/polang233/dsh-plugin-index/issues/1205 （OPEN，2026-12-19 创建；请求 `title.zh: 划词翻译与截图`、`title.en: Translate & Screenshot`、简介更新及升级到 v1.1.0）。
- 截至本记录时，dshopen.org/index.json 仍是旧标题与 v1.0.0（固定 Git 来源需维护者复核）；待维护者更新 `data/sources.json` 后由每 6 小时 CI 重新构建，DSH 刷新/等 10 分钟缓存可看到。
- 后续文档记录提交不改变发布提交与 tag；市场提交的固定 SHA 仍为 `e444086…`。
