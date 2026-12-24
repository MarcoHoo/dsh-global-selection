# 本地构建与 GitHub 发布

## 生成一份可试用的完整包

在独立的 Windows x64 开发目录执行。工作流使用 Node.js 24、PowerShell 和 .NET Framework 4.8。

```powershell
npm ci --no-audit --no-fund
npm run verify
```

本地命令不会创建 Git 标签、发布 GitHub Release 或上传 npm。`dist` 下生成 `dsh-screenkit-v<版本>.zip` 与同名 `.zip.sha256`。ZIP 内只有一个 `dsh-screenkit/` 顶层目录。用户解压后直接在 DSH 选择其中包含 `package.json` 与 `cordis.patch.yml` 的目录，无需安装开发依赖。

已单独构建原生程序时，可以指定独立的产物和输出目录。此时调用方负责提供当前源码编译出的助手。`-VerifyArchive` 用于对照相同的源码和原生文件复核已有包，需同时保留对应的校验文件。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File native/build.ps1 -OutputDirectory .\dist\native
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release.ps1 -NativeDirectory .\dist\native -OutputDirectory .\dist
$version = (Get-Content -LiteralPath package.json -Raw | ConvertFrom-Json).version
$zip = ".\dist\dsh-screenkit-v$version.zip"
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/release.ps1 -NativeDirectory .\dist\native -VerifyArchive $zip
Get-FileHash -LiteralPath $zip -Algorithm SHA256
```

从同一份源码重新编译 .NET Framework 助手可能得到不同字节。校验已发布文件时，使用与该 ZIP 一起分发的摘要。

## 版本与文件检查

1. 完成[回归清单](TESTING.md)并取得发布确认后，修改 `package.json` 的 `version`，整理 `CHANGELOG.md`。运行 `npm run build`。锁文件的两处项目版本、Windows 清单、程序集、助手握手版本和中英文下载链接由构建脚本同步。
2. 检查 `npm run check:generated` 和 `npm run verify`。版本与下载地址按预期仓库和归档文件名静态核对，尚未发布的链接不需要提前可访问。
3. [文件检查](../scripts/validate-release.mjs)读取 npm 文件清单和锁文件，加入运行依赖及许可证，禁止无关文件、符号链接、路径穿越、Windows 同名路径和开发依赖。辅助程序还要核对文件版本与运行配置。
4. [打包脚本](../scripts/release.ps1)逐项重读压缩包，比对路径、长度和摘要。再在新的临时目录里实际加载后台和设置页面。缺失、重复或被修改的条目都会导致验证失败。核对工作区差异，避免提交本机配置、测试输出和用户数据。

## 正式发布的确认条件

[Windows 工作流](https://github.com/MarcoHoo/dsh-screenkit/actions/workflows/windows.yml)随本次改动进入默认分支后可用。普通分支合并和拉取请求只构建验证产物。推送标签本身不会触发发布。工作流没有 npm 发布步骤。

1. 确认发布版本与提交，正常推送已审核的提交和对应的 `vX.Y.Z` 标签。若该版本已经发布过，请先为新版本选用未占用的版本号。
2. 明确批准发布后，用 [GitHub CLI 手动运行工作流](https://cli.github.com/manual/gh_workflow_run)，`--ref` 和 `confirm_tag` 都填写同一个现有版本标签。以下命令会请求正式发布。

```powershell
$tag = 'v' + (Get-Content -LiteralPath package.json -Raw | ConvertFrom-Json).version
gh workflow run windows.yml --ref $tag -f "confirm_tag=$tag"
```

3. 工作流校验当前引用、包版本和手填标签，重新构建并运行全部默认套件。只读构建任务上传 ZIP 与 SHA-256。仅确认通过的发布任务具有仓库写入权限。该任务核对远端标签仍指向本次提交、归档摘要匹配，再通过 [gh release create](https://cli.github.com/manual/gh_release_create) 的 `--verify-tag` 发布两份文件。
4. 在发布页实际下载 ZIP 与校验文件，核对版本、摘要、解压内容与 DSH 加载情况，再确认 README 两种语言的链接均可下载。发布命令不会覆盖已存在的 Release。失败后先检查标签、构建日志和现有资产，避免修改已分发的同名文件。

## 回退

停用插件并结束正在进行的录屏后，再切回此前验证过的完整包。保留本机数据目录，优先备份历史与应用规则。前后端和 Windows 助手一起替换，避免混用不同版本。
