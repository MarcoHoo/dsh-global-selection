# Native Windows helper

`GlobalSelection.exe` is the native half of **全局划词** (`dsh-global-selection`). It is a C# 5 / .NET Framework 4.8 WPF application with no installer and no external runtime dependencies beyond what Windows 10/11 ships. It is started and supervised by the DSH Host plugin (`../index.js`) and exits when DSH or the plugin stops.

For the real-desktop verification record, what remains unverified, and screenshots, see [`../docs/VERIFICATION.md`](../docs/VERIFICATION.md).

## Source map

| File | Responsibility |
| --- | --- |
| `src/Program.cs`, `AppHost.cs` | entry point, single-instance mutex, lifecycle, WPF application context, config wiring |
| `src/SelectionController.cs` | `WH_MOUSE_LL` state machine (drag/double-click/hotkey), capture coordination, toolbar/card actions, live config, local pause; pauses all selection gestures during a screenshot session |
| `src/ScreenshotController.cs` | M1 screenshot controller: independent `Alt+A` hotkey, tray start, session lifecycle, clipboard copy, PNG save dialog, quick save, dev hooks/state |
| `src/ScreenshotOverlayWindow.cs` | full-virtual-screen frozen-frame overlay: dim layer, bright selection cut-out, live size/coordinate chip, action toolbar, keyboard shortcuts |
| `src/ScreenCaptureService.cs` | GDI virtual-screen snapshot, pixel-exact crop, PNG encoding/save, clipboard image (Bitmap + PNG formats), quick-save dir/file naming |
| `src/Capture.cs` | UIA `TextPattern` capture (Document/descendant + focused routes), stale-selection guard, timeout handling |
| `src/Clipboard.cs` | clipboard snapshot/restore, Ctrl+C fallback, write helpers |
| `src/HotkeyManager.cs` | message-only window + `RegisterHotKey`; chord parser |
| `src/ToolbarWindow.cs`, `ToolbarView.cs` | non-activating floating toolbar (`翻译`, `复制`, feedback) |
| `src/CardWindow.cs`, `CardView.cs` | activatable result card: loading, streaming, done, stopped, error/retry, copy |
| `src/TrayService.cs` | `NotifyIcon` status/tooltip, native WinForms `ContextMenuStrip` (**截图…**, pause/resume, open DSH), double-click open |
| `src/TrayMenuWindow.cs` | earlier themed WPF menu, kept only for `--dev` snapshots; not the production right-click menu |
| `src/Core.cs`, `Ui.cs`, `Native.cs` | config types, palettes, shared control helpers, P/Invoke |
| `src/HostBridge.cs` | UTF-8 NDJSON protocol over stdin/stdout |
| `src/PreviewRenderer.cs` | optional `--render-previews` renderer for development |
| `assets/`, `app.manifest`, `app.config`, `build.ps1` | icon, PerMonitorV2 manifest, runtime config, reproducible csc build |

## Build

Requirements: Windows 10/11 x64 with .NET Framework 4.8 (the `csc.exe` and WPF/UIAutomation assemblies shipped with Windows are sufficient; no .NET SDK, NuGet or network access is needed).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\native\build.ps1 -Clean
```

Output: `native\GlobalSelection.exe` plus `GlobalSelection.exe.config`. Stop the running helper first (use the component switch on the plugin page or restart DSH) so Windows lets the old executable be replaced.

## Launch and lifecycle

```
GlobalSelection.exe [--icon "<bundle>\icon.ico"] [--dsh-exe "<DeepSeek Harness.exe>"]
```

- `--icon`: tray icon source; falls back to the executable's embedded icon / system icon.
- `--dsh-exe`: executable used by tray *打开 DeepSeek Harness* if no existing DSH main window can be focused.
- One instance per interactive session via a named mutex. A second instance exits quietly (`0`).
- On stdin EOF, a `shutdown` message, or host exit, the helper releases hooks, tray icon, windows, hotkeys and exits (normally well under a second).
- DPI: PerMonitorV2 manifest. Hook coordinates, monitor work areas, toolbar/card placement and DPI scaling use physical pixels; placement is clamped and flipped at screen edges.

## Stdio protocol (UTF-8 NDJSON, one object per line)

stdout carries protocol JSON only; diagnostics go to `%LOCALAPPDATA%\dsh-global-selection\helper.log`.

**Helper → Host**

| Message | Meaning |
| --- | --- |
| `{"type":"ready","version":"1.0.0","pid":…}` | initialization finished: mouse hook, tray and hotkey window are ready |
| `{"type":"translate","id":"…","text":"…"}` | user clicked 翻译 or retried |
| `{"type":"cancel","id":"…"}` | card closed, stopped, or superseded |
| `{"type":"log","level":"info|warn|error","message":"…"}` | optional diagnostics; never includes selection/translation text |
| `{"type":"suspended","suspended":true|false}` | local tray pause/resume changed |

**Host → Helper**

| Message | Meaning |
| --- | --- |
| `{"type":"init","config":{…}}` | initial config (host sends it immediately and again after `ready`) |
| `{"type":"config","config":{…}}` | live config update; only known, correctly typed keys are applied |
| `{"type":"translation-status","id":…,"phase":"thinking","target":"zh","targetLabel":"中文","route":"deepseek-flash"}` | resolved target and route; updates the card chip/footer |
| `{"type":"translation-delta","id":…,"text":"<accumulated>"}` | accumulated translation text; non-empty text switches Loading → Streaming |
| `{"type":"translation-done","id":…,"text":"<final>","route":…,"targetLabel":…}` | final translation |
| `{"type":"translation-error","id":…,"message":"<friendly>"}` | error state with 重试; message is shown, never logged |
| `{"type":"translation-target","targetLanguage":"auto"}` | display hint accepted after ready |
| `{"type":"shutdown"}` | prompt clean exit |

Config keys understood by the helper: `enabled` (selection feature switch; pending captures/toolbar/card/hotkey suppressed while false), `autoCapture` (mouse drag/double-click; hotkey still works), `hotkey` (default `Alt+Shift+T`, empty disables), `appearance` (`dark`/`light`/`system`), `showSource`, `skipDSH`, `targetLanguage` (display fallback only; the Host resolves the actual target). **Screenshot keys (M1)**: `screenshotEnabled` (default `true`; independent of `enabled`), `screenshotHotkey` (default `Alt+A`; empty disables), `screenshotAutoCopy` (default `true`), `screenshotQuickSaveDir` (empty = `Pictures\dsh-global-selection`). Unknown or mistyped values are ignored. `translation-*` messages for an id other than the active request are ignored. The card has its own 120 s watchdog if the Host stops responding.

The Host resolves the auto target and model route; the helper never holds API keys or calls model APIs.

## Selection capture

1. A low-level mouse hook detects left-button drags (distance beyond a small threshold, not in title bar/scrollbar/non-client region) and double/triple clicks. Simple clicks dismiss open popups. A click inside our toolbar/card/tray menu is not treated as a new selection. The tray menu uses a **native WinForms `ContextMenuStrip`** because the earlier WPF popup lost clicks when the Windows notification-overflow flyout collapsed; a WPF epoch/own-point fallback was not reliable enough in real use.
2. After mouse-up the helper waits briefly for the application to settle, then tries **UI Automation**:
   - searches the foreground window for a `Document` TextPattern (Chromium pages), then the focused element;
   - reads `TextPattern.GetSelection()`, preserves internal line breaks and trims surrounding whitespace;
   - runs with a bounded timeout so a hung provider cannot freeze the UI; stale results are discarded.
   - Selection must match the gesture: for drags, mouse-down Y must be inside the selected line band (±36 px; no X constraint, so starting in trailing whitespace then dragging left is accepted); double-click keeps a near X+Y check. This prevents stale/foreign selections from popping up.
3. If UIA yields nothing, a **clipboard fallback** is attempted only when safe: snapshot the existing clipboard (common and cloneable formats), simulate `Ctrl+C` with `SendInput`, wait for the clipboard sequence to change, read text, then restore the previous clipboard if it changed. It does not send `Ctrl+C` when the old clipboard cannot be snapshotted, when modifiers are held, or for excluded processes: terminals (`WindowsTerminal`, `conhost`, `cmd`, `powershell`, `pwsh`, `mintty`, `bash`, `wsl`, `Alacritty`, `WezTerm`, `Tabby`, …), terminal-hosting IDEs (`Code`, `Cursor`, `Windsurf`, `Kiro`, `Positron`), and Explorer/shell surfaces. Those apps still get UIA.
4. `skipDSH` (default on) skips selections in the DeepSeek Harness process so the plugin does not overlap DSH's own selection menu. Turn it off in settings to use this popup inside DSH.
5. Hotkey capture works on the current selection even when automatic capture is off; `RegisterHotKey` failures are logged and ignored.

Captured selections are capped at 200,000 characters before UI; the Host refuses translations longer than 8,000 characters with a friendly message.

## Screenshot (M1)

M1 is the local screenshot loop: **`Alt+A` (or tray 截图…) → frozen overlay → drag a region → copy / save PNG / cancel**. There is no annotation or pin window yet (those are M2/M3). Screenshots are local-only; no image bytes or clipboard text are logged or sent to the Host.

- **Entry & hotkey**: `ScreenshotController` owns its own `HotkeyManager` instance (the selection controller keeps its own), so the two global hotkeys register independently. `screenshotEnabled=false` unregisters the screenshot hotkey and cancels an active overlay without affecting the selection switch; `enabled=false` leaves `Alt+A` and the tray screenshot entry working. Tray click waits 150 ms for the native menu to close before capturing; `Alt+A` while an overlay is active toggles it off.
- **Capture**: `ScreenCaptureService.CaptureVirtualScreen()` takes one GDI `CopyFromScreen` snapshot of `GetSystemMetrics` virtual-screen bounds in physical pixels before the overlay is shown (current test environment: 7680×2160, two 3840×2160 @150% monitors; capture ~190–240 ms). The overlay is one topmost WPF window sized/located with `SetWindowPos` to the full virtual rect; at uniform DPI (current environment) the image maps 1:1 to physical pixels. Mixed-DPI per-monitor overlays remain an M4 item.
- **Overlay** (`ScreenshotOverlayWindow`): mouse capture during a drag is taken on the root Grid (`_root.CaptureMouse()`), not on the Window, so the root's MouseMove/MouseLeftButtonUp handlers receive the drag events; a LostMouseCapture guard resets a mid-drag capture loss back to the idle hint. `AllowsTransparency=True`, `WindowStyle=None`, `Topmost`, `ShowInTaskbar=False`. The frozen frame is shown dimmed (black 46%); inside the drag rectangle a second full-size Image is clipped to the selection so it stays at original brightness. A 1.5 DIP accent outline marks the selection; a mono info chip shows `X … Y …` (physical desktop coordinates) at rest and `W × H` while dragging. The initial top-center hint is `拖动鼠标框选截图区域 · 右键 / Esc 取消`. Releasing a valid selection shows the action toolbar: **复制并完成 / 保存 / 快速保存 / 取消**; dragging outside the toolbar starts a fresh selection. `Esc`/right-click cancels; `Enter`/Ctrl+C copies; Ctrl+S save dialog; Ctrl+Shift+S quick save. `ScreenshotController.BeginScreenshotSession`/`EndScreenshotSession` pause/restore the selection mouse hook; `SelectionController` ignores hook messages, selection hotkey and captures while `_screenshotActive`.
- **Output**: Copy crops the snapshot in its own pixel coordinates (`CroppedBitmap`) and writes clipboard formats `System.Drawing.Bitmap`, `Bitmap`, `BitmapSource` and `PNG` (verified: pasting `GetImage()` returns exactly the selection size). Quick-save writes PNG via `PngBitmapEncoder` to a temp file beside the target then moves it into place; name `DSH_Screenshot_yyyy-MM-dd_HH-mm-ss.png`, duplicate names get `_2`, `_3`…; default empty dir resolves to `%USERPROFILE%\Pictures\dsh-global-selection`; a configured dir is created on demand. Save dialog starts in that dir with a PNG filter. `screenshotAutoCopy=true` copies also after save; `false` leaves the clipboard untouched on save (explicit copy still copies). `Esc` cancels without changing clipboard or files.
- **State & test hooks (`--dev` only)**: `dev-state` now includes a `screenshot` object (`enabled`, `hotkey`, `hotkeyRegistered`, `autoCopy`, `quickSaveDir`, `active`, `overlayVisible`, `phase`, `selectionPx`, `toolbarVisible`, `hintText`, `infoText`, `statusText`, `lastAction`, `lastError`, `lastSavedPath/W/H/Bytes`, `lastAutoCopied`, `overlayRect`, `overlayDpi`, snapshot dims). Commands: `dev-screenshot-start`; `dev-screenshot-pointer {kind:down|move|up, x, y}` (physical screen coordinates, mapped into the snapshot); `dev-click` with `screenshot-copy`, `screenshot-quicksave`, `screenshot-cancel`, `screenshot-save`; `dev-snapshot target=screenshot` renders the live overlay via `PreviewRenderer.SnapshotWindow`. M1 harness: `docs/VERIFICATION.md`.
- **Not implemented in M1**: annotations, pinned images, window auto-detection, magnifier/color picker, mosaic/blur, history, `pinHotkey`/`Alt+S` registration. `screenshotSaveFormat`/`screenshotIncludeCursor` are deferred. Save As dialog was not automated (quick-save covers the same PNG encode/save path); real physical drag and toolbar click verification is noted in `docs/VERIFICATION.md`.
## UI behaviour

- **Toolbar**: non-activating (does not steal focus), topmost, frameless, rounded, with a soft shadow. Three actions: `翻译` (accent sparkle), `复制`, and `历史` (clock icon, tooltip 查看最近一次翻译), separated by dividers. Copy shows `已复制` and hides after ~0.95 s, or `复制失败` if the clipboard cannot be set. History hides the toolbar and calls `SelectionController.OnHistoryClicked` → `CardWindow.OpenHistory(anchor)`, which opens the card directly on `HistoryStore.All()[0]` (newest entry) without sending a translate request. If the store is empty, the card opens in `CardState.Empty` with the sidebar empty hint and a main-pane **暂无翻译历史** placeholder; changing the language dropdown in that state only updates the choice and sends no request. Placed near the mouse-up/cursor anchor, below or above depending on room, clamped to the monitor working area. Dark or light palettes match the DSH aesthetic; backgrounds are neutral grey and accents keep the accent colour.
- **Open paths**: `OpenForSelection` and `OpenHistory` share `OpenWindow` for geometry/restore/activate logic. A history button card has `_historyId` set to the latest entry, so copy/scroll/target-retranslation update that same entry; a selection-opened card starts with `_historyId=""` and no selection until its request completes. `DevClick` understands `toolbar-history` for test harnesses.
- **Result card**: activatable topmost window. Header with translate glyph, target-language dropdown, optional error/stopped chip, six-dot drag handle and close; optional source block showing character count with an invisible vertical-resize strip along its bottom edge; selectable read-only result area (fills spare height, scrolls, and fades out at the bottom when overflowing); footer with route and 复制译文, 停止 while streaming, 重试 after stop/error. `Esc` closes. Closing/cancelling aborts the Host request. Stale deltas/done/error are ignored.
- **Target dropdown**: the header pill shows `自动 · <resolved target>` while Auto is selected and `译为<target>` for an explicit language. It opens a styled WPF Popup (not a system ComboBox) listing 自动判断 plus zh/en/ja/ko/fr/de/es/ru/pt. Selecting a language updates the pill, closes the menu, cancels the current request id, resets the card to loading and sends a new `translate` with `targetLanguage` = the selected code; the Host validates the code and resolves explicit targets against the same `TARGETS` table. An explicit choice is remembered statically in the helper for the rest of the session and used as the initial selection for later cards; `auto` is remembered explicitly too. On helper restart, the helper falls back to the Host-provided `config.targetLanguage`. Clicking the dropdown does not start a header drag (header drag ignores ButtonBase descendants).
- **Card layout**: drag the header to move; drag the bottom-right diagonal grip to resize between `CardView.MinWindowWidth`/`MinWindowHeight` and the current monitor work area. Content uses a Grid with a star-height body, so a taller window grows the translation area while the footer stays at the bottom; the layout's bottom margin is 14 DIP (was 24), tightening the blank space below the 复制译文 button. The next card in the same helper session restores the user's last position, (if resized) size and source-box height; double-click the header clears all three and restores automatic anchor placement/default size/size-to-content height/default source height. Layout is clamped to the monitor work area; reset is deferred ~160 ms so the mouse-up of the reset double-click is processed before the window moves.
- **Source box height**: the 原文 text box defaults to automatic content height (capped at `CardView.MaxSourceHeight` = 78 DIP) and can be resized vertically between `MinSourceHeight` (40 DIP) and the available room by dragging near the bottom edge of the source frame. The source frame's bottom padding is only 6 DIP, so the text sits close to the lower edge. No handle indicator is drawn: the source block and a transparent `Thumb` live in a host Grid, with the Thumb as an invisible 16 DIP overlay aligned to the bottom edge (full frame width; it covers the bottom padding, border and bottom ~9 DIP of the text viewport, and reserves no layout height). Hovering it shows `Cursor.SizeNS` (tooltip 上下拖动调整原文高度 · 双击恢复默认); hover/click goes through the normal `Thumb` even though it is fully transparent. The drag uses the absolute cursor Y and DPI scale instead of Thumb-relative deltas, so cards that grow upward above a bottom anchor keep tracking the pointer. In auto-height (`SizeToContent=Height`) mode the card first grows/shrinks with the source box up to `Window.MaxHeight` (568 DIP outer / 520 DIP inner); once capped, or in a manually resized window, source and translation share the current height. `ComputeMaxSourceHeight`/`ClampSourceHeight` keep the translation body at `MinBodyHeight` (72 DIP) or its shorter natural content height (`NaturalBodyHeight`, using `TextBox.ExtentHeight` for the result) so a one-line translation can be smaller without being mistaken for a squeezed one. Re-clamping runs from `LayoutUpdated` on manual window resizes, loading→done transitions and restore/open, and after the bottom-right resize grip finishes. Double-clicking near the bottom edge restores the default height and forgets the remembered value. Source height is remembered statically in `CardWindow` for the helper session (like position/size) and restored in `OpenForSelection`/`OpenHistory`.
- **Overflow fade**: when `_sourceBox` or `_translationBox` overflows vertically (`ExtentHeight > ViewportHeight`), an opacity mask fades the bottom of its content to transparent. `FadeHeight` is 44 DIP (capped to 55% of the viewport and at least 10 DIP) with a deeper-than-linear ease-out: opaque to the start of the zone, then alpha 255→190→105→32→8→0 through the zone, so the clipped last line is already almost invisible before the viewport edge. The mask is applied to the inner `ScrollContentPresenter`, so the scrollbar stays fully visible and the fade reveals the real card/source background rather than a solid-colour cover. No mask is applied when the content fits, and **no mask is applied when the box is scrolled to the bottom** (`VerticalOffset >= ExtentHeight - ViewportHeight - 1.0`): the last line becomes fully readable at the end of the scroll, and the mask returns when the user scrolls up again. `UpdateFadeMasks()` runs from `LayoutUpdated` and from the `ScrollChanged` handlers of both inner `ScrollViewer`s (`_resultScroll`/`_sourceScroll`), updates `_sourceFadeActive`/`_translationFadeActive` (also exposed in dev-state together with extents/viewports/offsets), and offscreen previews render the same fades.
- **History sidebar**: the card is 692 DIP wide by default (448 DIP main pane + 196 DIP sidebar + shadow; minimum 600 DIP). `SidebarHost` measures the sidebar with infinite height so history length never stretches an auto-height card, then reports zero desired height. Previously WPF arranged the Border at its huge infinite-measure desired height, so the inner `ScrollViewer` never got a finite viewport and could not scroll when the list exceeded the card height. `SidebarHost.ArrangeOverride` now assigns `Child.Height = arrangeSize.Height` before `Child.Arrange`, constraining the sidebar to the card height on every layout pass; the `ScrollViewer` then reports a real viewport/scrollable height, shows its thin scrollbar and scrolls with the wheel or drag. Rows are a Grid (title star column + 16 DIP trash button column with a 2 DIP left margin; meta row spans both). Row margins are 5 DIP and the row template padding is 8/7/4/7 DIP, giving the title more width. Titles are rebuilt from `Source` with `HistoryStore.MakeTitle` on every sidebar rebuild; `HistoryStore.TitleChars` is 40 (was 18), so English titles are no longer cut short while space remains and are only visually trimmed with `TextTrimming.CharacterEllipsis` when the available column is actually exhausted. The header has no bulk **清空** control: each row's trash button is `Visibility.Hidden` until the row is hovered (its MouseEnter/Leave handlers toggle it), shows the trash outline icon to the right of the title, and turns the accent/danger colour with a subtle button background on hover. Clicking the trash button sets `RoutedEventArgs.Handled` so the row's own select click does not fire, calls `DeleteHistory(id)` → `HistoryStore.Delete(id)`, rebuilds the list (preserving `ScrollViewer.VerticalOffset` when the deleted row was not selected), and raises `HistoryEntryDeleted(id)`. `CardWindow.OnHistoryEntryDeleted` ignores non-selected ids; for the selected id it selects/opens the newest remaining entry, or switches to `ShowHistoryEmpty()` with the source hidden when none remain. Clicking a row still raises `HistoryEntrySelected` → `OpenHistoryEntry`; the selected row uses `AccentSoft`. Changing target language while viewing an entry re-translates and updates that same entry on completion.
- **History store**: `HistoryStore.cs` persists up to 100 entries as JSON beside `helper.log` (`%LOCALAPPDATA%\dsh-global-selection\history.json` by default, or the `--log` directory in developer runs). It stores id/title/source/translation/targetChoice/targetLabel/route/updatedAt, deduplicates by id and then by exact source, moves touched entries to the top, supports single-entry `Delete(id)`, and writes atomically via a `.tmp` + `File.Replace` (fallback copy). Malformed or unreadable history is ignored with a warning and never blocks translation. `HistoryStore.UsePreviewHistory()` seeds sample entries for `--render-previews` without touching the real file. No history content is logged.
- **Appearance**: `dark`/`light`/`system` (follows `AppsUseLightTheme` and system preference changes at runtime). Card/toolbar/menu background, borders, neutral text and scrollbars are achromatic greys (R=G=B for opaque colours); accent, badge, target dropdown, primary button, error/success highlights and selection keep colour. High-contrast themes are not separately styled.
- **Tray**: icon tooltip reflects running/paused/closed; native menu has status, 暂停划词/继续划词 and 打开 DeepSeek Harness; double-click opens DSH. Pause is local to this helper run and is logged to the Host.
- **Logging**: bounded `%LOCALAPPDATA%\dsh-global-selection\helper.log`; logs event names, counts, process names, route/timing and errors, never selected text, translations, prompts or clipboard contents.

## Known limitations

- Windows 10/11 only; x64 build.
- UIA support depends on the target app. Canvas/owner-drawn text, some Electron/WebView2 surfaces and many PDF viewers may not expose selections; if they also can't copy with Ctrl+C safely, no popup appears.
- Clipboard fallback cannot preserve exotic clipboard formats that cannot be deep-cloned; it skips those formats (logs format names only) and falls back to a reduced common-format restore. It is skipped entirely if snapshotting fails.
- Terminal apps and terminal-hosting IDEs are excluded from Ctrl+C fallback to avoid SIGINT/cancel side effects. UIA still applies there.
- A hung UIA provider may leave a worker thread behind after the timeout; its late result is ignored.
- Elevated windows may be unreadable by a non-elevated helper due to Windows UIPI.
- Tray menu requires a running Explorer taskbar. On the first open of the hidden-icons flyout a right-click occasionally only dismisses the flyout; a second right-click opens the menu.
- The result area's copy button is available while streaming as well; content copied mid-stream is partial. Use the disappearance of 停止 (or the final text) as the completion cue.
- At the absolute minimum window height (`MinWindowHeight` = 280 DIP) the source box clamps to `MinSourceHeight` (40 DIP) and the translation body can be shorter than its 72 DIP minimum, because the window itself is too short for both; enlarging the window or pulling the source grip back gives the translation area room again.
- There is no image/OCR translation, no macOS/Linux support, and no automatic ima uninstall.

## Development notes

- `--dev` enables deterministic test hooks (`dev-*` messages) and is inert without the flag. `--render-previews <dir>` renders offscreen WPF views for visual review.
- The automated state-machine and lifecycle harnesses used during development are not part of the delivered bundle. `docs/VERIFICATION.md` records their coverage and the real-input pass; rebuild a harness from the protocol and source map above before changing capture/state logic.
- To replace the running helper after a rebuild, stop it via the DSH plugin component switch (or quit DSH), rebuild, then re-enable.