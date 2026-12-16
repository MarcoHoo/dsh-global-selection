# Verification record

Date: 2026-12-16 (Asia/Shanghai). Runtime: DeepSeek Harness `0.3.0-rc.2`, desktop profile, Windows 10 Pro 22H2 (build 19045.6456), .NET Framework 4.8, dual-monitor desktop captured at 7680×2160 physical pixels.

This page records what was actually exercised, what was only covered by offline tests, and what remains unverified. It intentionally avoids copying test logs that could contain desktop content.

## Automated checks

| Check | Result |
| --- | --- |
| `node --test test/logic.test.mjs` | 8/8 pass (config normalization, target direction, prompt substitution, error mapping) |
| Native dev scenario (`dev-scenario.cjs`, mock host over real stdio) | 212/212 checks pass on the pre-tray-menu build: protocol, placement on both monitors, window styles, loading/streaming/done/error/stopped/copy states, live config/theme, stale message handling, synthetic mouse state machine, log redaction, shutdown |
| Native lifecycle suite | 39/39 pass on the pre-tray-menu build: single instance, stdin EOF, shutdown with active card, icon/CLI, no leftover process |
| DSH Host activation | Bundle listed as **全局划词**; row `include:global-selection` active; config schema served by `settings.describe()`; helper spawned and reached `ready` |
| Settings through the live DSH page | Toggle `showSource` false→true, appearance dark→light→dark, feature switch false→true all persisted to the profile patch and reached the helper live without a helper restart; hotkey was registered as `Alt+Shift+T` |

The tray-menu implementation was changed after the native suites above were last run (the production right-click menu is now a native WinForms `ContextMenuStrip`); those suites were not re-run on the final rebuild. Real-input checks below were run on the installed helper builds.

## Real desktop, real input, real DSH model

The desktop was unlocked and driven with real `SendInput` mouse/keyboard events. Test windows were isolated: own Notepad fixture and a separate Chrome instance with its own profile; the user's Chrome tabs were untouched.

| Flow | Evidence / result |
| --- | --- |
| Notepad: drag → toolbar | `capture start trigger=Drag proc=notepad` → UIA focused route → `toolbar shown ... trigger=Drag`; Notepad stayed foreground and selection highlight remained. First capture of a fresh helper: 596–641 ms including first window show; warm UIA read: 22 ms. |
| Full-sentence selection fidelity | Dragging left-to-right from the sentence start or right-to-left from trailing whitespace both captured the full 116-character sentence (`uia captured chars=116`, toolbar `chars=116`). A drag that started inside the word "The" correctly selected only the 114 characters after the mouse-down point; screenshot inspection confirmed "Th" was not highlighted. No truncation bug. |
| Whitespace-start drag | Old build aborted when mouse-down was in trailing whitespace past the sentence; fixed in `Capture.cs`: drags now accept mouse-down Y inside the selected line band, without an X constraint. After deploying the fix: `uia captured chars=116 ... toolbar shown totalMs=641`. |
| 复制 | `copy-selection ok=True chars=116`; reading the Windows clipboard returned exactly the 116-character highlighted sentence. Button showed ✓ 已复制 and hid automatically. |
| Hotkey | `Alt+Shift+T` on an existing selection: `capture start trigger=Hotkey` → toolbar shown in 109 ms. |
| 翻译 → real LLM (Chrome) | Real drag on an isolated Chrome page selected 116 characters: `uia captured chars=116 path=focused ms=2`, toolbar in 188 ms, no clipboard fallback. Clicking 翻译 produced `translate requested chars=116`; Host log: `target=zh route=deepseek-official/deepseek-flash` → `translate done 28 chars in 362 ms`; helper: `translation done state=Done`. Screenshots show loading → translated Chinese text + 复制译文. |
| 翻译 → real LLM (Notepad) | Earlier pass: 114-char selection, target `zh`, route `deepseek-official/deepseek-flash`, `done 31 chars in 371 ms`; loading and Done states displayed; 复制译文 reported `copy-result ok=True chars=31` and clipboard equal to the displayed translation. |
| Card dismissal | `Esc` closed the result card and returned foreground to the browser/editor. |
| Ctrl+C fallback | After the follow-up fix below, a drag whose UIA result was empty ran the clipboard fallback: `uia miss path=no-selection`, `clipboard fallback captured=True chars=2 attempts=1 changed=True sendFailed=False ... restored=True ms=138`, followed by `toolbar shown chars=2`. The previous clipboard was restored. |
| Failure paths | The card's error/retry, stopped/retry and copy-failure states are covered by the native state-machine scenario and rendered previews. A real provider error/stop/retry was not induced during the live pass. |

During the live pass ima was still installed and running; its own popup was visible in one screenshot. Quitting/uninstalling ima removes that overlap. The current README card images (`translation-card.png`, `translation-card-light.png`) are native offscreen previews rendered by `GlobalSelection.exe --render-previews` from the current `CardView` (dark/light done states, including the language dropdown); they are an interface preview, not a live provider translation.

## Final-build checks and limits

- The fixed drag guard and Chrome flow above were exercised on helper build SHA256 `4A9C32DE…` under the real DSH Host and LLM. The final helper adds only the tray menu replacement (and earlier staged Deactivated/own-point attempts superseded by it); host, selection capture, copy and translation code are unchanged.
- `skipDSH`: the helper log recorded `capture skipped: DSH process` when a selection gesture occurred inside DeepSeek Harness, confirming the default skip behavior.
- Tray icon: shown from the bundle's `icon.ico`. The initial themed WPF context menu opened but row clicks were lost to the Windows notification-overflow focus race, so the production right-click menu was replaced with a native WinForms `ContextMenuStrip`. Final build (`EF66E4B8…`) verified: **暂停划词** → helper `local pause=True`, Host `helper suspended=true`; reopening and **继续划词** → `local pause=False`, `helper suspended=false`; **打开 DeepSeek Harness** → helper `open-dsh: focused existing window pid=26836 ok=True`. (On first opening the hidden-icons flyout, a right-click sometimes only dismisses the flyout; the next right-click opens the menu normally.)
- Remaining unverified by real input: double-click selection, clipboard snapshot/restore of rich formats (the basic text fallback is verified above), real stop/retry/error flows, monitor-2 placement in the real desktop, outside-click dismissal, elevated-window capture, and non-Chromium/Notepad applications (WeChat, WPS, PDF readers, Electron/WebView2 apps). Their selection-capture feasibility was researched separately where practical, but no claim of universal compatibility is made.
- The final native rebuild was compiled successfully from clean sources with the same `build.ps1`; the native state-machine and lifecycle tests were not re-run after the tray-menu replacement. Real selection/copy/translation flows were exercised on the prior `4A9C…` build, whose capture/copy/translation code is unchanged in the final build; the final build was exercised for startup, tray pause/resume and open-DSH.

## Follow-up: browser popup stopped appearing (2026-12-16 13:55–14:08)

**Report.** After working earlier on X in Chrome (13:40, 279 chars, real translation), a later drag at 13:55 produced no popup, and the user reported the plugin no longer worked.

**Observed.** The helper log showed that the drag WAS seen:

```
13:55:57.621 capture start trigger=Drag proc=chrome clipboardFallback=True
13:55:58.644 clipboard fallback captured=False chars=0 changed=False restored=False ms=515
13:55:58.644 capture empty trigger=Drag proc=chrome
```

So Chrome UI Automation yielded no selection text, and the single Ctrl+C probe observed no clipboard change. The selection itself could not be recovered after the fact. Restarting the helper (toggling the DSH component off/on) restored normal X captures immediately: `uia captured chars=59 path=focused ms=9`, then a 100-char document capture at 14:02:07 and a 488-char focused capture at 14:03:27 by the user. The user confirmed the popup worked again.

**Changes made.**

1. Clipboard fallback now runs on its own STA worker (`clipboard-fallback`) and is awaited from the capture pipeline, so a slow clipboard snapshot or copy probe can never block the WPF thread that dispatches the low-level mouse hook. (A blocked hook thread can cause Windows to drop `WH_MOUSE_LL` silently.)
2. Fallback performs up to two `Ctrl+C` attempts (400 ms window each, 70 ms apart); the old clipboard is restored once if it changed.
3. Diagnostics now log UIA misses (`uia miss path=… ms=…`, including retry) and fallback details (`attempts`, `sendFailed`, sequence before/after, restore result), without logging any text. If a future drag fails, the log now distinguishes "no selection captured by UIA or Ctrl+C" from "geometry rejected" and "toolbar suppressed".

**Re-verified on the rebuilt helper (SHA `8E683F60…`, later rebuild identical source).**

- Normal X drag after restart: `capture start trigger=Drag proc=chrome` → `uia captured chars=1642 path=focused ms=308` → `toolbar shown chars=1642 ... totalMs=891`; a second capture reached `uia captured chars=1704 ... ms=11` and `toolbar shown totalMs=219`.
- Forced fallback path (drag with no UIA-readable selection): `uia miss no-selection` on both passes → `clipboard fallback captured=True chars=2 attempts=1 changed=True restored=True ms=138` → `toolbar shown chars=2`.

**Residual uncertainty.** The exact 13:55 selection was not recoverable after the fact, so we cannot prove whether it was a drag that never produced a DOM selection, a Chrome accessibility hiccup, or a one-off copy failure. The retry/off-UI-thread changes make the same failure far less likely, and the added log lines make any recurrence diagnosable. If it recurs, use the component switch on the plugin page to restart the helper and capture the latest `helper.log` lines named `capture start`, `uia miss` and `clipboard fallback`.

## Follow-up: draggable/resizable card and achromatic backgrounds (2026-12-16 14:16–14:24)

Requested UX changes: the translation card must be freely movable, resizable larger/smaller, and its background must have no hue (black/white/grey only); buttons and emphasis may keep colour.

**Implementation.**

- `CardView` now lays out header / source / body (`*` height) / footer in a Grid; the translation box no longer has a fixed 248 DIP max, so a taller card expands the translation area while the footer stays pinned to the bottom. Source and error/stopped blocks keep auto height and top alignment.
- Header is transparent and draggable (`DragMove`); a subtle six-dot grip sits beside Close. A bottom-right diagonal-mark resize grip (transparent custom-templated `Thumb`, `SizeNWSE`) adjusts Width/Height with minimum sizes 400×280 DIP and dynamic screen-work-area maximums. Dragging does not steal text selection; clicks still work.
- User geometry is remembered in memory across cards within the helper session: the next card opens with the last position and (when explicitly resized) the last size. Double-clicking the header clears both and restores automatic anchor placement/default size. Reset moves the window after a 160 ms deferral so the global hook processes the double-click while the window is still under the pointer; otherwise resetting could be misread as an outside click and close the card.
- Palette: card/toolbar/menu gradient or solid backgrounds, borders, neutral text, source block, skeleton, neutral buttons, scrollbars, chip-neutral and menu surfaces were changed to R=G=B values. Blue accent, badge, target chip, primary button, error/success states and selection keep colour. Light palette converted to neutral whites/greys with the same blue accents.

**Real-mouse verification** (standalone helper with `--dev` + mock host, real `SendInput` at physical pixels; DSH plugin temporarily stopped so no mock data reaches the real provider):

| Check | Result |
| --- | --- |
| Default card | `rect=1261,530,672,484` inner card (448 DIP wide); neutral dark background; badge/chip/primary copy button remain blue; diagonal grip renders without the default white Thumb square after custom template fix |
| Drag by header | synthetic real drag from header `(1700,575)` → `(2050,800)`; helper `card moved to 1575,719`; dev rect became `1611,755,672,484` (exact +350,+225 px at 150%) |
| Resize larger | real drag from bottom-right grip `(2262,1218)` → `(2500,1500)`; `card resized to 982x838`; inner rect `1611,755,910,766`; screenshot shows translation area expanded and footer pinned to bottom |
| Resize smaller | real drag on grip inward; `card resized to 600x458`; width clamped at the 400 DIP minimum; contents scroll/trim inside the available body row |
| Double-click reset | after moving+resizing, real double-click on the header produced `card layout reset to automatic`; card remained open and returned to `rect=1261,530,672,484` (the first reset attempt closed the card due to the synchronous-move race; fixed with `_resetting` + deferred reposition and re-tested) |
| Layout memory | a card resized/moved by the user closed; the next opened card restored the saved outer position/size (1425×1416 px) — verified before the reset fix and unchanged afterwards |
| Grayscale sampling | fresh dark card screenshot pixels: header `(29,29,29)`, body `(23,23,23)`, source block `(42,42,42)`, footer `(23,23,23)` — all neutral (R=G=B); badge `(107,131,251)` and accent chip remain blue |
| Light theme | live `config appearance=light` screenshot shows neutral white/grey card with the same blue accents; source/blank regions neutral |

The dev harness and screenshots used for this pass were removed after verification. Existing capture, translation, tray and settings code paths were not changed by this UX pass (only palette values, card layout/window geometry handlers). A fresh DSH-hosted helper was restarted after this build; the user was asked to try the final build in normal use.

## Follow-up: target-language dropdown in the result card (2026-12-16 14:26–14:38)

Requested: translations were coming out in Chinese (Auto for non-Chinese input); add a dropdown so a specific target language can be chosen.

**Implementation.**

- `CardView`: replaced the static target chip in normal states with a styled target-language button (`自动 · 中文 ▾` / `译为日文 ▾`). It opens a custom WPF `Popup` (not a system ComboBox) with 自动判断 + 中文/英文/日文/韩文/法文/德文/西班牙文/俄文/葡萄牙文, a check mark and accent row for the current selection. The old chip is now only shown for error/stopped states. Clicking the button is ignored by the header-drag handler because it is a ButtonBase. `TargetLanguageChanged` is raised only when the choice changes.
- `CardWindow`: tracks `_targetLanguage`; a selection cancels the in-flight request id, clears to loading and immediately re-translates the current source with the chosen target. The helper sends `targetLanguage` on every `translate` message (`HostBridge.SendTranslate`). The last dropdown choice is kept in a static helper field for the rest of the DSH session and used for later cards; `auto` is remembered as an explicit choice; a fresh helper falls back to `config.targetLanguage`. `DevState` exposes `targetLanguage` and `languageLabel`.
- Host `index.js`: `handleTranslate` accepts a validated `message.targetLanguage` override (falls back to `settings.targetLanguage`) and resolves through `resolveTarget`; the log line now includes `choice=`. Existing auto direction and settings behavior are unchanged when no override is sent.

**Verification** (dev harness with mock host + real SendInput at physical pixels; real DSH helper temporarily stopped during UI tests):

| Check | Result |
| --- | --- |
| Initial card | English source with target `auto`: mock received `"targetLanguage":"auto"`, status `target=zh,targetLabel=中文`, button showed `自动 · 中文`; Chinese translation rendered. Header layout with the dropdown fits at 448 DIP. |
| Open menu | real click on the dropdown button opened the 10-row menu; selected auto row highlighted with ✓; menu uses neutral surfaces + accent selection; all language names visible; popup stayed within screen. |
| Popup placement | after the initial test a placement safeguard was added that measures the menu and opens it above the button when there is not enough room below. Final rebuild (`B356269F…`): menu opened below in the default position; after dragging the card so its bottom was clamped to the work-area bottom, the same click opened the full 10-row menu **above** the header, fully on screen. Language selection (`日文`) was re-verified on this final build (`targetChoice=ja`, Japanese result). |
| Select 日文 | real click on the menu row: helper log `target language selected: ja` → `translate requested ... targetChoice=ja` → mock received `"targetLanguage":"ja"`; new request id; status `target=ja,targetLabel=日文`; result was Japanese; button showed `译为日文`; screenshot confirmed layout. |
| Re-select / explicit zh | choosing 中文 gave `targetChoice=zh`, mock received `"targetLanguage":"zh"`, result text changed to the zh sample and button showed `译为中文`. |
| Session memory | closed the card, started a new translation: new card opened at the remembered position and immediately requested `targetChoice=ja` (not auto); button `译为日文`. |
| Live user exercise | while the harness was running the user interacted with the card; helper log shows dropdown selections `de`, `zh`, `auto`, `zh` at 14:33:36–14:33:43, each followed by a new `translate requested ... targetChoice=<code>` and immediate mock completion. (These were mock-provider translations, not real LLM calls.) |
| Host logic | `node --test test/logic.test.mjs`: 8/8 pass, including auto direction, explicit `ja` resolution and prompt target naming. `node --check index.js` clean. |

**Scope caveat.** The Host override path was verified by code path + unit tests and by confirming the helper emits the target field for every request; a real provider translation initiated from the dropdown was not separately performed during this pass (UI tests intentionally used the mock host). The real DSH helper was restarted on the final build (`pid 19888`, SHA-256 `B356269F1BC978B01A68D155B4FA57354FB6DBF4B4178B03DB7B04AD63D693AE`) and is ready. Light-theme dropdown rendering was not separately screenshotted before the card was closed; the popup rebuilds from the active palette each time it opens.

## Follow-up: tighter popup shadow (2026-12-16 14:44–14:46)

Requested: the popup's drop shadow spreads too far; shrink the diffusion range.

**Changes.** The shared `Ui.Shadow` values in `Core.cs` were reduced (applies consistently to the translation card, selection toolbar, dropdown popup and tray menu):

| Palette | Old opacity / blur / depth | New opacity / blur / depth |
| --- | --- | --- |
| Dark | 0.62 / 32 / 8 | 0.50 / 16 / 4 |
| Light | 0.22 / 28 / 6 | 0.18 / 14 / 3 |

Blur radius is roughly halved and downward depth halved, so the halo is tighter and less heavy while still lifting the window off the background. The dropdown popup's shadow wrapper margin was increased 12 → 16 DIP and its placement offsets adjusted by the same amount (`HorizontalOffset -16`, below `-12`, above `+12`) so the new halo is not clipped and the menu border stays aligned/gapped as before. The tray menu shadow margin moved 14 → 16 DIP for the same reason; the toolbar (18 DIP) and card (24 DIP) margins already exceed the new 16 DIP blur.

**Verification.** Rebuilt cleanly; native offscreen previews (`--render-previews`) for `card-dark-done.png` and `card-light-done.png` show a noticeably smaller/softer halo and were used to refresh the README screenshots. Final build SHA-256 `BF1EBE9D0B0267C292474EAC3B737DFE4B5E0800B439990BA57C3B387ACC625C`; the real DSH helper was restarted and is ready (`pid 640`). The dropdown popup itself was not re-clicked after the constant-only margin/offset adjustment; its alignment and bottom/top placement logic are unchanged apart from the 4 DIP margin compensation.

## Follow-up: translation history sidebar (2026-12-16 14:50–14:55)

Requested: add a session-like history list to the left of the translation card; each title is taken from the beginning of the original text and clicking it shows that historical translation.

**Implementation.**

- New `native/src/HistoryStore.cs`: bounded local JSON store (100 entries) beside `helper.log` (`%LOCALAPPDATA%\dsh-global-selection\history.json`, or the `--log` directory in developer runs). Fields: id, title, source, translation, targetChoice, targetLabel, route, updatedAt. Deduplicates by id and then by exact source text; touched entries move to the top; atomic temp-file save with fallback copy; corrupt/unreadable history is ignored without blocking translation. `UsePreviewHistory()` seeds sample rows for offscreen previews.
- `CardView` now has a 196 DIP left sidebar (`翻译历史` + count + two-step **清空** + scrollable list + empty state) built from existing neutral palette surfaces. Titles are the first 18 characters with whitespace collapsed and English cut at a word boundary (`…` added); each row shows target language and local time. The selected row uses `AccentSoft`. A `SidebarHost` decorator reports zero measure height so a long history never stretches an auto-height card; the list scrolls within the pane. Default window width is now 692 DIP (448 main + 196 sidebar + 48 shadow), minimum 600 DIP.
- `CardWindow` records every completed translation (`history=saved`), remembers `_historyId`, clears selection when a new card opens, and handles sidebar clicks via `OpenHistoryEntry` (cancels an active request, loads the saved entry in Done state, keeps copy available). `CardView.ShowHistory` renders the saved source/translation/target/route; the target dropdown still works on a historical entry and a completed retranslation updates that entry. The sidebar header is draggable like the main header.
- README/README.en/native README updated with history behaviour, local-storage location, 100-entry cap, dedupe and clear semantics. README card previews now come from `--render-previews` with three sample history rows (preview-only data, not the user's real history).

**Verification** (dev harness with mock host, `--log _hist_test\helper.log` so its history file stayed isolated in `_hist_test\history.json`; real DSH helper stopped during the test):

| Check | Result |
| --- | --- |
| First translation | `translation done ... state=Done history=saved`; dev state `historyCount=1`, `historySelected=<new id>`; file `history.json` (381 bytes) contained `title="The morning light…"`, source, `translation="【中文】这是第一段历史译文。"`, `targetChoice=auto`, `targetLabel=中文`, route, `updatedAt`. Live screenshot showed the sidebar row selected with meta `中文 · 14:52`. |
| Second translation | distinct source completed: `historyCount=2`, newest selected, sidebar showed `A second passage…` above `The morning light…`. The card was resized by the user during the test to `1265x701`, and the sidebar filled the taller card correctly. |
| Clicking history rows | live harness log recorded `history opened id=ab4a5d2a chars=116 targetChoice=auto` and `history opened id=3c85b520 chars=73 targetChoice=auto` (plus further opens) while the mock received no new `translate` message for those clicks; the right pane switched source/result accordingly. |
| Persistence across helper restart | killed the dev helper and restarted the mock harness with the same log/history directory: opening a new card loaded **3** previously saved entries from disk (`historyCount=3` before the new request finished); completing a fourth distinct translation produced 4 entries in `history.json` (`Persistence check…`, `Third passage for…`, `A second passage…`, `The morning light…`). |
| Titles | File entries confirmed truncation: `The morning light…`, `A second passage…`, `Third passage for…`, `Persistence check…`. |
| Offscreen previews | Dark/light done previews (1038×615 px at 150%) show three sidebar rows, selected state, count and 清空; sidebar height did not inflate the auto-height cards. README images refreshed. |
| Build / restart | Clean build (19 source files, 222,720 bytes); final SHA-256 `1FCAFA14A9A0D6E8AC9E482D31953EFB758EB826CF8DC367E0EE28747C3AC7B7`; real DSH helper restarted and ready (`pid 41588`). Real `%LOCALAPPDATA%\dsh-global-selection` had no `history.json` from tests (isolated dev directory). No test harness files remain. |

**Not separately exercised by real mouse in this pass:** (1) the two-step **清空 → 确认清空** confirmation (handler and timer compiled; store clear path is simple), and (2) changing the target language while viewing a historical entry and confirming that the same entry is updated rather than duplicated. Both reuse the already-tested dropdown/retranslation and `HistoryStore.Record(id, …)` paths. The user was invited to try the real helper; these are the first areas to check if anything in the new sidebar misbehaves.

## Follow-up: third toolbar button “历史” opens the latest translation (2026-12-16 15:00–15:05)

Requested: the selection popup had 翻译 and 复制; add a third **历史** button that opens the translation window directly showing the most recent translation.

**Implementation.**

- `ToolbarView`: added a second divider and `_historyBtn` (`历史`, clock icon `Ui.IconHistory`, tooltip 查看最近一次翻译); new `HistoryClicked` event and `HistoryButton` accessor. The pill auto-sizes; live `toolbarRect` grew from 236×64 to **348×64** physical px at 150%. Preview toolbar images regenerated and added back to the README (`docs/screenshots/toolbar.png`, `toolbar-light.png`).
- `SelectionController`: wired `HistoryClicked` → `OnHistoryClicked`; extracted `PrepareCard()` from `OpenCard`; history click hides the toolbar and calls `CardWindow.OpenHistory(anchor)` without requiring a current selection. `DevClick` accepts `toolbar-history`.
- `CardWindow`: extracted shared `OpenWindow(anchor)` geometry/show/activate/restore logic; `OpenForSelection` calls it then starts the request, while new `OpenHistory(anchor)` loads `HistoryStore.All()[0]` (newest entry) into the right pane, selects it in the sidebar, and sends **no** translate request. If the store is empty it opens with `CardView.ShowHistoryEmpty()` instead of a spinner/error. New `CardState.Empty`; copy/action buttons are hidden. Changing the target dropdown while in an empty-history card updates the choice but does not send a request (`_sourceText` empty guard); `Retry()` is guarded for empty source.
- `CardView`: `ShowHistoryEmpty()` and a main-pane empty state (clock glyph, 暂无翻译历史, hint text) alongside the sidebar empty state; hidden in all regular state transitions. `DevState` now also exposes `historyEmptyVisible`.

**Verification** (fresh `--dev` harness, `--log _histbtn_test\helper.log`, isolated empty history, mock host; real DSH helper stopped during the test):

| Check | Result |
| --- | --- |
| Three-button toolbar | Live screenshot and preview showed `✨ 翻译 │ 复制 │ 历史` with clock icon, evenly laid out; dev state `toolbarRect=1318,524,348,64`. |
| History click, empty history | Real `SendInput` click on the 历史 button at physical `(1600,570)`: card opened (`rect=1261,530,966,365`, `state=Empty`, `historyCount=0`, `historyEmptyVisible=True`, `copyVisible=False`, `actionVisible=False`); helper log `opening history card anchor=1300,500 entries=0`; mock received **0** translate requests. Screenshot showed the empty sidebar + main hint, target dropdown `自动`, no footer buttons. |
| Two saved translations | Created `First saved translation…` and `Second saved translation…`; dev states confirmed count/selection `1 → 2` with the second selected. |
| History click, latest entry | After closing the card, simulated a selection to show the toolbar only, then real-clicked 历史 again: helper log `opening history card anchor=1300,500 entries=2 latest=89e18583 chars=48 targetChoice=auto`; dev state `state=Done`, `historyCount=2`, `historySelected=historyId=89e18583…`, result was the **Second** translation, `copyVisible=True`; mock translate count stayed `2` before and after the click. Screenshot showed the window right pane with the latest translation and its sidebar row selected. |
| Build / restart | Clean build (19 source files, 226,304 bytes); final SHA-256 `51F7E9FD318BEECFF554C8FAFA27AE36F14B96C274B34041CB4F8A1D4BFFB7B8`; real DSH helper restarted and ready (`pid 19996`); harness and temp preview directories removed. |

**Not separately exercised:** selecting a language in the empty-history dropdown, and the first real-model history entry after this build; both are guarded/simple, and the real helper is ready for use.

**Real DSH usage observed after restart (15:05).** The production history file `%LOCALAPPDATA%\dsh-global-selection\history.json` now contains three real translations made through the DSH-hosted helper before the History-button rebuild, and they survived the restart into the new build: `Built-in Smart TV…` at 14:57:46 (`targetChoice=es`, `targetLabel=西班牙文`, `route=deepseek-flash`, 488 → 503 chars), `Auto Focus, Auto…` at 14:58:11 (`zh`, 524 → 168), and `3D Stereo, Dolby…` at 15:01:17 (`zh`, 371 → 128). This confirms real-provider operation for an explicit target language (Spanish) and real persistence of the sidebar history across helper restarts; the 15:01:17 entry is the "most recent translation" that the new History button will show.
