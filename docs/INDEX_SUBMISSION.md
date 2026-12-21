# 提交到开放插件市场（dshopen.org）

> **许可证说明（2026-12-21）**：项目现采用 MIT + NO CLAUDE License（MITNC-1.0，`LicenseRef-MITNC-1.0`），详见 [LICENSE](../LICENSE)。下文涉及 `MIT` 的字样仅记录当时的提交或审核信息，不代表当前许可证；后续投稿时应填写 MITNC-1.0。

> **v1.3.0** 延续固定 Git 提交的收录方式。使用已有的[更名与更新申请 #1205](https://github.com/polang233/dsh-plugin-index/issues/1205) 跟进名称、简介和版本，并在[原收录申请 #1153](https://github.com/polang233/dsh-plugin-index/issues/1153) 同步提交信息。[正式版本](https://github.com/MarcoHoo/dsh-screenkit/releases/tag/v1.3.0)与市场审核分别进行，收录状态以[索引源](https://github.com/polang233/dsh-plugin-index/blob/main/data/sources.json)为准。下文保留早期版本的提交记录。

## 先分清两种「标题」

| 出现位置 | 数据来源 | 本插件当前值 |
| --- | --- | --- |
| DSH「插件 → 已安装」、插件详情页 | 包内 `locale/zh.json`、`locale/en.json` 的 `meta.title` | 中文「划词翻译与截图录屏」，英文「Translate, Screenshot & Record」 |
| DSH「插件 → 发现」列表 | 公开索引中的 `plugins[].title` | 以索引维护者发布的标题为准 |

- 修改本地标题或简介后，重新加载插件即可。插件标识保持为 `dsh-global-selection`。
- 「发现」页里别人的插件有标题，是因为他们已经被对应的公开索引收录。`dshopen.org` 的构建在收录时读取发布包/固定提交归档中的 `locale/en.json` 与 `locale/zh.json` 来生成名称和介绍，维护者的编辑文案可以覆盖；所以要把标题写在这两个 locale 文件里（本插件已设好），并在申请里写明希望使用的中英文名称。
- 索引里的 `title` 最终是索引自己的字段；插件包里标题再完整，也不会自动出现在别人的索引里。只有当你自己托管一个索引时，才能在自己的索引 JSON 里直接设置 `title`、`plugins` 和版本来源，然后把该索引地址添加到「发现 → 添加索引源」。

## 当前公开索引状态（2026-12-17 核对）

- 已添加的索引：`https://dshopen.org/index.json`（开放插件市场），当前共 854 个插件；
- 提交前搜索 `dsh-global-selection` / `MarcoHoo` / `global-selection`：尚未收录；2026-12-17 已提交收录申请 [#1153](https://github.com/polang233/dsh-plugin-index/issues/1153)（状态以 Issue 页面为准，当前为 OPEN，等待维护者审核）；
- 本次提交对应的固定 GitHub 提交：`8d79d7a214141bd34c6ac30e4e85ea00f297b2bd`（版本 `1.0.0`）；
- 仓库 `https://github.com/MarcoHoo/dsh-screenkit` 已公开，许可证 MIT，默认分支 `main`；
- npm 上没有 `dsh-global-selection`（未发布 npm），因此走**固定 GitHub 提交**收录路径；不需要先发布 npm；
- 已满足/补齐的条件：
  - `package.json` 声明 `dsh.bundle.patch`（`./cordis.patch.yml`）、`engines.dsh`（`^0.3.0-rc.2`）、`license: MIT`；
  - `repository` / `homepage` / `bugs` 字段（本次补齐；投稿常见退回原因之一就是缺 `repository`）；
  - `native/GlobalSelection.exe` 与 `native/GlobalSelection.exe.config` 已随 Git 提交（构建产物在仓库里，安装目录可直接运行）；
  - `icon.svg` / `icon.ico`、README、截图在仓库内；
  - 依赖 `@deepseek-ai/schemastery@3.20.0` 为公开 npm 包。

## 提交步骤

> 本次（2026-12-17）已完成下面第 1–3 步：元数据提交已推送，收录申请已提交为 [#1153](https://github.com/polang233/dsh-plugin-index/issues/1153)。以下步骤保留作为后续更新、重新申请或其他索引投稿时参考。

1. 把本次元数据/文档改动提交并推送到 GitHub，然后取得**完整 40 位**提交 SHA：

   ```powershell
   git -C E:\MApp\dsh-global-selection add -A
   git -C E:\MApp\dsh-global-selection commit -m "docs: update metadata and marketplace notes"
   git -C E:\MApp\dsh-global-selection push
   git -C E:\MApp\dsh-global-selection rev-parse HEAD
   ```

2. 打开收录申请（GitHub 表单）：

   <https://github.com/polang233/dsh-plugin-index/issues/new?template=plugin-add.yml>

3. 按下表填写：

   | 字段 | 填写内容 |
   | --- | --- |
   | 插件地址 / Plugin link | `https://github.com/MarcoHoo/dsh-screenkit` |
   | 简短说明 / Summary | 见下方「可直接粘贴的申请文案」 |
   | 插件实际效果 / Screenshots | 可选。可附 `docs/screenshots/toolbar.png`、`translation-card.png`、`translation-card-light.png`（均为原生界面预览；如有真实桌面使用截图更好，注意遮住个人信息） |
   | 补充信息 / Additional details | 标题请求：中文「全局划词」，English「Global selection popup」；版本 `1.0.0`；固定 GitHub 提交：`<粘贴第 1 步的完整 40 位 SHA>`；许可证 MIT；测试环境 DSH `0.3.0-rc.2`、Windows 10 22H2（本机测试）；目标平台 Windows 10/11；无 npm 发布，使用固定提交收录；入口与补丁在仓库根，`native/GlobalSelection.exe` 及配置已随提交，可从仓库直接安装 |

### 可直接粘贴的申请文案

中文：

> Windows 全局划词翻译插件：在任意应用里选中文字，光标旁弹出「翻译 / 复制 / 历史」悬浮条。翻译调用 DSH 当前配置的模型并流式显示；复制把选中文字写入剪贴板；历史直接打开最近一次翻译。译文卡片支持目标语言下拉、拖动/缩放、翻译历史侧栏和本地历史保存。仅支持 Windows 10/11，默认快捷键 Alt+Shift+T。

English:

> Global text-selection translator for Windows: select text in any app to translate with DSH's configured model, copy the selection, or reopen the most recent translation. Includes a target-language dropdown, a draggable/resizable result card, a local translation-history sidebar and configurable hotkey. Windows 10/11 only; default hotkey Alt+Shift+T.

### 补充信息模板

```text
Desired title: 全局划词 / Global selection popup
Repository: https://github.com/MarcoHoo/dsh-screenkit
Version: 1.0.0
Pinned commit: <完整 40 位 SHA>
License: MIT
DSH: 0.3.0-rc.2
Platform: Windows 10 22H2 (tested); target Windows 10/11
Install source: pinned GitHub commit (no npm release)
```

4. 维护者会核对包归属、许可证、补丁、入口与构建产物，并做一次安全审查。有问题会在 Issue 中回复；按要求补充后，在原 Issue 回复新的版本或提交 SHA 即可。
5. 通过后会出现在 `dshopen.org` 索引里；在 DSH「发现」页刷新即可搜到「全局划词」。标题、简介、图标由维护者写入索引；以后要改名称/简介/仓库，再用同一个「插件收录申请」表单说明要更正的内容。

## 备注

- 收录后默认跟踪 npm `latest`；本插件走固定提交，所以以后每次升级都需要回到原 Issue 回复新版本号或新提交 SHA，由维护者重新核对。
- 如果以后发布 npm：去掉 `private: true`，按 `files` 清单打包并发布，维护者可将来源改为 npm；这并非现在收录的必要条件。
- 其他社区索引（如 awesome-dsh-plugin 等）各有自己的收录流程；被 dshopen.org 收录不会自动出现在其他索引。


## v1.1.0 更新与开放插件市场同步（2026-12-19）

### 当前状态（从 https://dshopen.org/index.json 读取）

- `plugins[]` 中本插件条目：`name: dsh-global-selection`，`title.zh: 全局划词`，`title.en: Global Selection`。
- 当前仅收录 **1.0.0**：`source.type: git`，commit `8d79d7a214141bd34c6ac30e4e85ea00f297b2bd`（固定 GitHub 提交，非 npm）。**读到的索引尚未包含 v1.1.0，也未改名。**
- 原收录申请 [#1153](https://github.com/polang233/dsh-plugin-index/issues/1153) 已关闭（2026-12-17），维护者回复：已按固定提交收录。
- 本机 npm 未登录；`https://registry.npmjs.org/dsh-global-selection` 返回 404；`package.json` 仍为 `private: true`。

### 市场规则（dshopen.org 维护仓库 `polang233/dsh-plugin-index`，2026-12-19 查阅）

- 收录后默认**跟踪 npm 的 latest**，索引每 **6 小时** 构建一次（GitHub Actions「Check and publish index」）。
- **固定了版本或 Git 提交**的条目，要等维护者重新核查后才会升级；升级时在**原 Issue 回复**新版本或新的 40 位 commit SHA（已关闭的 Issue 也可回复）。
- 要**改名称、简介或仓库地址**，另用[插件收录申请](https://github.com/polang233/dsh-plugin-index/issues/new?template=plugin-add.yml)写明包名与要改的内容。
- 当前索引的 Git 来源必须使用完整 40 位提交 SHA；**GitHub Release 的附件不能作为市场安装源**（我们的 v1.1.0 更新渠道仍是 GitHub 源码提交，Release 附件只是额外下载）。
- 生成后的索引在 https://dshopen.org/index.json；DSH 默认缓存约 10 分钟，市场状态可看线上 `status.json`。
- 如需让普通版本自动同步：把包发布到 npm（需要 `private` 去掉、npm 登录并 `npm publish`），请维护者把来源切换为 npm 并跟踪 `latest`；之后普通版本升级不再逐个等固定 SHA 复核，但仍受维护规则约束。当前 `private: true` 且无 npm 登录，**此次按既有固定 Git 提交路径发布**，不擅自切 npm。

### v1.1.0 发布与市场申请记录（2026-12-19 已执行）

- 用户确认 README 后发布：`main` 已 push 到 `e444086c418b57462031517a81e2eaed5a30e1c3`；tag `v1.1.0` 已推送并指向该提交。未发布到 npm，`private` 仍为 true。
- GitHub Release：https://github.com/MarcoHoo/dsh-screenkit/releases/tag/v1.1.0 （2026-12-19，非草稿/非预发布）；附件 `GlobalSelection.exe` 342,528 bytes，SHA-256 `F5BC4C791AEAAB0F7496B85D13DD8E14BC6B6EB344AC237E624582E285C56D40`，与仓库内 exe 相同（已下载复算）。
- 市场升级：在 #1153 回复 v1.1.0 + 新完整提交 SHA：https://github.com/polang233/dsh-plugin-index/issues/1153#issuecomment-7864842777
- 市场更名/简介申请：https://github.com/polang233/dsh-plugin-index/issues/1205 （OPEN，2026-12-19 创建；请求 `title.zh: 划词翻译与截图`、`title.en: Translate & Screenshot`、简介更新及升级到 v1.1.0）。
- 截至本记录时，dshopen.org/index.json 仍是旧标题与 v1.0.0（固定 Git 来源需维护者复核）；待维护者更新 `data/sources.json` 后由每 6 小时 CI 重新构建，DSH 刷新/等 10 分钟缓存可看到。
- 后续文档记录提交不改变发布提交与 tag；市场提交的固定 SHA 仍为 `e444086…`。
