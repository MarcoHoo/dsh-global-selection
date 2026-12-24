# Translate, Screenshot & Record · dsh-screenkit

**English** · [简体中文](README.zh.md) · **v1.3.7** · [Changelog](CHANGELOG.md) · [Settings](#settings) · [Troubleshooting](#troubleshooting)

**Translate selected text, take screenshots and record your screen** with one DeepSeek Harness (DSH) plugin for Windows. Select text to translate it, copy the original or review your history. The interface and translation targets support 66 languages and regional variants. Press `Alt+Q` to capture, annotate and pin screenshots, or `Alt+R` to select an area for an MP4 video or animated GIF.

Translation uses the model configured in DSH. Screenshots, pinned images, recordings and history stay on your device.

| Task | Default action |
| --- | --- |
| [Translate, copy or view history](#translate-selected-text) | Select text or press `Alt+A` to open the toolbar. History works without a selection |
| [Capture and annotate a region](#capture-and-annotate) | Press `Alt+Q` and drag. Press `Enter` to copy or `Ctrl+S` to save a PNG |
| [Keep a screenshot on screen](#pin-images) | With a region selected, press `Alt+W` or `Ctrl+T`, click the pin button or middle-click |
| [Bring back a pin or screenshot](#restore-an-image) | Outside the screenshot editor, press `Alt+W` once per image |
| Pin the clipboard image immediately | Right-click the tray icon and choose **Pin image from clipboard** |
| [Record MP4 or GIF](#screen-recording) | Press `Alt+R`, select an area and click the triangle. Press `Alt+R` again to stop and save |

## Installation

1. Use Windows 10/11 x64 with .NET Framework 4.8 and a DSH version compatible with `^0.3.0-rc.2 || ^0.4.0-alpha.1`.
2. Download and extract the [complete v1.3.7 plugin ZIP](https://github.com/MarcoHoo/dsh-screenkit/releases/download/v1.3.7/dsh-screenkit-v1.3.7.zip). In DSH, open **Plugins → Add plugin** and select the extracted `dsh-screenkit` folder containing `package.json` and `cordis.patch.yml`.
3. Enable **Translate, Screenshot & Record**. The archive includes the Windows helper. DSH starts it automatically and a tray icon appears when it is ready.

The plugin ID, the folder inside the ZIP and the default data folder are all named `dsh-screenkit`. The Windows helper is `native\dsh-screenkit.exe`.

The package is also available on [npm](https://www.npmjs.com/package/dsh-screenkit). Use the complete ZIP for manual installation. Before upgrading, save your pins, stop recording and quit DSH. Update the settings page, host and Windows helper together. Your app rules and translation history carry over.

### Upgrading from v1.3.0 or earlier

1. Stop recording, save any pins you need and note your preferences, custom folders and screenshot retention period. Disable the old plugin and quit DSH.
2. In `%LOCALAPPDATA%`, find the folder named after the old plugin ID (the `name` field in its `package.json`). Back it up. If the new folder does not exist, rename the old one to `dsh-screenkit`. If both exist, back up both and check `history.json`, `pin-history` and `Recordings` before copying files. Avoid overwriting files with matching names.
3. Extract the new ZIP into a separate folder and add it as described above. DSH loads settings under the new ID. Review your custom folders, hotkeys and screenshot retention period. Keep only one version enabled to avoid hotkey conflicts.

## Translate selected text

Drag to select text, double-click a word or triple-click in a browser, document or chat window. If automatic capture is allowed and the app exposes selected text, the toolbar appears beside the pointer.

Press **`Alt+A`** to open the toolbar manually, even on the desktop or in File Explorer. **History** is available immediately. **Translate** and **Copy** stay dimmed until the helper reads a selection from the current app.

![Selection toolbar with Translate, Copy and History buttons](docs/screenshots/toolbar-en.png)

- **Translate** streams the result from your DSH model into a card. You can stop, retry or copy the translation.
- **Copy** puts the original text on the clipboard. **History** opens the most recent translation. Neither action makes a new model request.
- The toolbar hides after **10 seconds** by default. Each selection restarts the timer. Set the duration to `0` to disable automatic dismissal. This timer leaves the translation card open.

![Dark translation card showing the Spanish source, its English translation and the history sidebar](docs/screenshots/translation-card-en.png)

### App compatibility

Open **App compatibility** in plugin settings. New installations use **Compatibility** by default. Upgrades keep your saved choice. Turning off automatic selection globally suppresses automatic reads for every app.

| Default behavior | Mouse selection | Capture hotkey |
| --- | --- | --- |
| Safety first | Known apps including Chrome, Edge, Firefox, Notepad and local WPS editors | Try read-only capture in other apps with `Alt+A` |
| Balanced | Try read-only capture in more apps | Read-only capture |
| Compatibility (default) | Same as Balanced | When selection support is unavailable, the helper may send `Ctrl+C` once. Clipboard changes are temporary where restoration succeeds. Some formats may be lost. |

Mouse selection is always read-only. Choose **Balanced** or **Safety first** to keep hotkey capture read-only as well. WPS capture always uses read-only interfaces.

If the toolbar stays hidden after you select text, check **Auto-paused apps** first. Some versions of WeChat and 360 Extreme Browser X may leave selections in chat messages or web pages unavailable to Windows. Keep the text selected and press `Alt+A` to try manual capture. An **Automatic** rule still requires the app to expose its selection.

Foxit PDF Editor and Reader follow the same rules. Compatibility mode tries automatic capture. If you encounter slowdowns, set `FoxitPDFEditor.exe` or `FoxitPDFReader.exe` to **Hotkey only** or **No capture**.

To change behavior for one app, type its executable name (for example `example.exe`) or click the arrow in the field or press `↓` to search running programs. The list reads program names in the current Windows session only when opened or refreshed. Programs with visible windows appear first. Processes with the same name share one entry and one rule.

Choose **Automatic**, **Hotkey only** or **No capture** and click **Save** to apply the rule. Choose **Default** to remove it. When both group and program rules apply, No capture takes precedence over Hotkey only, which takes precedence over Automatic.

With automatic protection on, the first timeout or reader crash stops capture for that app and requests one tray notification. The pause survives restarts. Open **Auto-paused apps** to resume an app. This keeps any explicit rules in place. Restoring defaults clears custom rules and all pauses, selects Compatibility and turns automatic protection back on. The local file `%LOCALAPPDATA%\dsh-screenkit\selection-rules.json` stores settings, app names, group identifiers and pause state.

A separate reader limits how long the plugin waits. It cannot undo work already started inside a target app. If selection causes a slowdown, choose **No capture** for that app. Screenshots, pins and recording remain available.

### Selecting text in WPS Office

Local WPS editors support selection capture by default. Open **App compatibility → App rules** and choose **WPS Office** from the **Program name** menu, or enter `WPS Office` in the text field. Select a behavior and save it. The group covers `wps.exe`, `et.exe`, `wpp.exe`, `wpspdf.exe`, `wpsoffice.exe`, `kwps.exe`, `ket.exe` and `kwpp.exe`.

With **No capture**, mouse selection leaves the toolbar hidden. Press `Alt+A` to view History with Translate and Copy disabled. Choosing Default or removing the group preserves individual program rules and pause records.

**WPS embedded online documents do not support selection capture yet.** To prevent stalls, the helper skips selection queries and retries in these editors even with an Automatic rule. Press `Alt+A` to access History. Translate and Copy stay disabled. The active editor determines how a file is handled, regardless of where the file is stored.

| App | With automatic selection enabled | Manual shortcut (default `Alt+A`) |
| --- | --- | --- |
| WPS Writer | Drag, double-click or triple-click to select text | Read selected text, including multiple paragraphs and text inside a table cell |
| WPS Presentation | Select text inside a slide text box by dragging, double-clicking or triple-clicking | Read just the highlighted text, including paragraphs and soft line breaks |
| WPS Spreadsheets | Drag across a rectangular range. Single and double clicks remain available for navigation and editing | Read the selected cell, merged cell or contiguous range |

For **Presentation**, click inside a text box to edit it and select the words you want. A caret, a selected shape or a moved text box leaves the text actions disabled. This feature covers the local slide editor. Slide shows, notes and embedded online editors are outside its scope.

To **select part of a cell**, double-click the cell and drag over the text, or select it directly in the formula bar. Press `Alt+A` for the highlighted text. This requires a visible WPS formula bar that exposes a text selection. A caret or unavailable selection leaves Translate and Copy disabled and prevents reading the whole cell by mistake.

Tabs separate columns and newlines separate rows. Blank cells keep their positions. Dates, percentages and formulas use their displayed results. The helper reads one rectangle of up to 1,024 cells and 200,000 characters. It skips whole rows, whole columns, disconnected areas and oversize ranges. Translation still has an 8,000-character limit.

Automatic capture checks the mouse position. An empty, mismatched or unavailable selection leaves the toolbar hidden. The shortcut still opens History, even with automatic capture disabled.

### Choose a language

The interface and translation target each support 66 languages and regional variants. Search for a target in settings or on the translation card. Try “Japanese”, “日本語”, “日语” or `ja-JP`. Use the arrow keys to navigate, `Enter` to choose and `Esc` to close the menu.

| Option | Behaviour |
| --- | --- |
| Interface language → Detect automatically | Uses the system language, falling back to English. You can also choose a language manually. Settings, toolbar, card, editor, pins and tray menu update together |
| Translation target → Auto | New requests use the current interface language. For example, an English interface gives you English translations. The built-in prompt asks the model to preserve text already in the target language |
| Fixed target | Set a default target in settings. It stays selected when the interface language changes |
| Translate again | Choose another target in the card title bar to translate the current source again. The choice lasts for this session. If you change the default in settings, the next selection uses the new default |

Switching the interface language alone leaves existing translations and history intact. The language files are bundled and work offline. The DSH plugin list and Windows system dialogs use their own language settings.

<details>
<summary>Light theme, longer passages and window controls</summary>

![Translation card in the light theme](docs/screenshots/translation-card-light-en.png)

Drag the title bar to move the card or its bottom-right corner to resize it. Drag the lower edge of the source panel to change its height and double-click that edge to reset it. A fade indicates more text below and disappears when you reach the end.

![Expanded source panel with independently scrollable source text and translation](docs/screenshots/translation-card-source-expanded-en.png)

The card remembers its position, size and source height during the session. Double-click the title bar to reset the layout. Press `Esc`, click outside or use the close button to close the card and cancel any pending translation.

</details>

## Capture and annotate

Press `Alt+Q` or choose **Screenshot** from the tray. Once the desktop freezes, drag to select a region. Adjust its edges and corners with the **eight round handles**. The label above the upper-left corner shows the export dimensions in pixels.

![The editor shows a 905 × 1424 pixel selection, two red underlines, a line tool and its colour palette](docs/screenshots/screenshot-editor.png)

*The selection measures 905 × 1424 px. To reproduce the underlines, click the arrow tool, choose the straight line and red swatch, then hold `Shift` while dragging horizontally.*

### Adjust the region and annotations

- **Move or reselect.** Click the active tool again to stop drawing. Drag inside the selection to move it. Clicking outside restores the selection on release. Drag outside to select a new area. Annotations stay in place. Parts outside the selection appear dimmed and are excluded from the export.
- **Fine-tune by one pixel.** Use the arrow keys to move the selection, `Ctrl+Arrow` to expand it and `Shift+Arrow` to shrink it.
- **Edit a mark.** Drag the last non-text annotation to move it, use its handles to resize it or press `Delete` to remove it. Click previously committed text to edit it again. Use `Ctrl+Z` to undo, `Ctrl+Y` to redo and `Ctrl+Shift+Z` to clear all annotations.

| Tool | Controls |
| --- | --- |
| Shapes, arrows and lines | `R` selects the rectangle and `A` selects the arrow. `Tab` switches rectangle/ellipse or arrow/line. Choose a solid fill or outline. Hold `Shift` for squares, circles or lines snapped to 45° increments |
| Pencil and marker | Press `B` for the pencil or click the marker to highlight text. Choose a colour and use the wheel, `1` / `2` or `[` / `]` to adjust stroke width |
| Mosaic and Gaussian blur | Press `M` and drag out a rectangle. `Tab` switches the effect. Changing the type or strength affects only the region with visible handles |
| Text | Press `T` to type. Choose a font, size, colour or white outline. Use `Ctrl+B` for bold and `Ctrl+I` for italic. Drag the border to move, a corner to scale or the top handle to rotate. Hold `Shift` to snap to 15° increments |
| Eraser | Press `E` and drag through annotations to reveal the original pixels. You can undo erasing |

The text box grows as you type. Press `Enter` for a line break, `Ctrl+Enter` or click outside to commit, and `Esc` to cancel the current text edit.

### Finish a screenshot

| Action | Result |
| --- | --- |
| `Enter`, `Ctrl+C` or Copy | Copy the final selection and its annotations to the clipboard as a PNG |
| `Ctrl+S` or Save | Choose where to save a PNG. Saving also copies it by default. This can be turned off in settings |
| `Alt+W`, `Ctrl+T`, middle-click or the pin button | Pin the selection in place and leave the clipboard unchanged |
| `Esc`, right-click or Cancel | Cancel without creating a history file. While typing, exit the text editor first |

**Screenshot history** automatically saves an annotated PNG after a successful copy, save or pin. Even pressing `Enter` just to copy a region leaves a local file. See [Local history](#local-history) for the folder and retention options.

### Pin images

Capture a region and press `Alt+W` to pin it. Press `Alt+Q` again to capture a second region. Drag the two pins into place and scroll over each one to compare details at different sizes.

![Two annotated images pinned above the desktop, with 83% shown on the rear image and 91% on the front image](docs/screenshots/pinned-images.png)

*The back image is displayed at 83% of its original size and the front one at 91%. Each upper-left label updates independently as you zoom.*

| Control | Result |
| --- | --- |
| Left-drag | Move the pin. Up to 50 images can stay on top at once. A blue glow identifies the selected pin |
| Mouse wheel or `+` / `-` | Zoom from 10% to 400% with the top-left corner fixed. Full-quality scaling and the glow return when scrolling stops |
| `Ctrl+wheel` or hold `Ctrl` and press `+` / `-` | Adjust opacity from 10% to 100% |
| `1` / `2` and `3` / `4` | Rotate 90° clockwise or anticlockwise, or flip horizontally or vertically |
| Middle-click | Reset size and opacity to 100%, keeping the top-left corner fixed and preserving rotation and flips |
| Right-click | Copy, save as PNG, toggle click-through or close |
| Double-click, `Esc` or `Ctrl+W` | Close this pin |

**Copy and Save** preserve the original pixel resolution with rotations and flips applied. The display scale, opacity, border, glow and percentage label stay out of the output.

**Allow clicks through this image** lets you work in the window underneath. Right-clicks also pass through. Use **Restore clicks on all images** in the tray or set a click-through hotkey to regain control. The tray menu can also hide and show all pins at once.

#### Restore an image

Dragging or zooming leaves at least 60 × 60 pixels within one monitor's work area. If either dimension is smaller than 60 pixels, that dimension stays fully visible.

Outside the screenshot editor, `Alt+W` first brings back fully off-screen pins, one per press. Once all pins are on screen, it restores screenshots **newest capture first**, regardless of the order in which you closed the pins.

Each pin returns at **100% zoom**, centered on the pointer when you press the shortcut. Near an edge, the pin shifts inward to stay visible above the taskbar. If the original image is larger than the current monitor’s work area, it stays at 100% and shows as much as possible.

- Open pins are skipped until closed. The helper caches up to 32 closed pins with a 96 MiB pixel budget. Older images remain available on disk. Deleting a PNG removes it from recall. Changing the history folder limits recall to the new folder.
- After the helper restarts, recall begins with the newest screenshot on disk.
- Once history runs out, press `Alt+W` to pin the clipboard image near the pointer. To skip history entirely, choose **Pin image from clipboard** from the tray.

## Screen recording

Press `Alt+R` and drag to select an area. Release the mouse to open the **Video** toolbar. Recording waits until you click the triangle. You can also start with `Alt+Q` and switch to **Video** without changing the selection. The area can span adjacent monitors if every pixel is on a display.

![Screenshot, HD MP4 and HD GIF toolbars, from top to bottom. Both audio controls and device menus are disabled for GIF.](docs/screenshots/recording-toolbar-plan-en.png)

1. **Choose a format and audio sources.** The default is HD MP4 with system audio on and the microphone off. Click an audio icon to toggle it or use the arrow to choose a device. System audio includes notifications on the selected output. GIF is silent and disables both audio controls and device menus. Switching back restores your MP4 audio settings.
2. **Check the area and start.** Click the triangle on the right. Recording begins after a three-second countdown. Press `Esc` during the countdown to return to the selection. **Screenshot blur and mosaic do not hide live content.**

   ![Countdown with the Alt+Q shortcut, tray controls and Cancel countdown button](docs/screenshots/recording-countdown-en.png)

3. **Pause or finish.** Pause or resume from the control bar or tray menu. Choose **Stop & save** or press the recording or screenshot hotkey to finish. For full-screen recording, use the hotkey or tray menu while the control bar is hidden.

   ![Recording control bar with elapsed time, Pause and Stop & save](docs/screenshots/recording-controls-en.png)

### Choose recording quality

In [Settings](#settings), choose **Screen recording → Default recording quality**. The setting applies to the next selection. To change quality just for the current selection, use the toolbar menu. MP4 and GIF remember separate choices for that selection.

| Default recording quality | MP4 (target 30 fps) | GIF (loops automatically) |
| --- | --- | --- |
| SD | Up to 1280 × 720 | Up to 800 px on the long edge at 10 fps |
| **HD (default)** | **Up to 1920 × 1080** | **Up to 1280 px on the long edge at 15 fps** |
| Full | Original selection size | Uses HD |

For portrait selections, MP4 swaps the width and height limits. Large areas scale down proportionally and smaller areas retain their size. If MP4 needs even dimensions, the encoder repeats the last column or row of pixels.

### Save and recover recordings

Both formats use the recording folder and the `Recording_` filename prefix. Choose **Play** or **Open folder** in the notification at the bottom right after saving. Recordings stay separate from the `Alt+W` screenshot history.

![Recording saved notification with the MP4 filename, duration, Play, Open folder and Close](docs/screenshots/recording-saved-en.png)

After an interruption, the helper checks the configured folder at startup. Right-click the tray icon and open **Unfinished recordings** to recover or remove files. MP4 files missing a movie header may be unrecoverable. Complete GIF frames can be saved to a new animation. The original partial file stays in place until you confirm deletion.

## Settings

Open **Plugins → Installed → Translate, Screenshot & Record** in DSH. Below the interface language, you’ll find settings for translation, screenshots and screen recording. The switch at the top right controls the entire plugin. You can enable translation and screenshots independently. Recording uses the screenshot tool.

| Selection translation | Defaults and options |
| --- | --- |
| Enable selection actions, Show after selecting | Both on. Disable automatic display to use just the hotkey. You can pause and resume selection from the tray |
| Toolbar display time (seconds) | Whole seconds from 0 to 3600, default 10. Press `Enter` or leave the field to save |
| Capture hotkey, Skip DSH windows | Defaults to `Alt+A`. Saved shortcuts are preserved. DSH windows are skipped by default to avoid overlapping menus |
| Show source text in results, Popup appearance | Source visible, dark theme. Light and system themes are also available |
| Advanced settings | Override the model provider and model ID or set a custom prompt. `{target}` expands to the target language. If omitted, a target instruction is appended. Press `Ctrl+Enter` or leave the field to save |

| Screenshot | Defaults and options |
| --- | --- |
| Enable screenshots and pinning | On. Turning it off unregisters the relevant hotkeys and closes all pins. Files on disk keep their retention settings |
| Screenshot hotkey, Pin hotkey | `Alt+Q` and `Alt+W`. Clear either shortcut to use the tray instead |
| Click-through toggle hotkey | Unset. Toggles the pin under the pointer or restores clicks on all pins if none is underneath |
| Copy to clipboard on completion | On. Turn off to save PNGs without copying. Explicit copy commands still work |
| Initial stroke width | 1–24 px, default 6 px. Also sets the initial mosaic size, blur strength and eraser width |
| Initial font, Initial text font size | Microsoft YaHei UI, 30 px. Choose an installed font and a size from 6 to 300 px |
| Pin default save path, Pin history retention | Enter an absolute path or open the current folder. The default retention period is 7 days |

| Screen recording | Defaults and options |
| --- | --- |
| Recording hotkey | `Alt+R` opens area selection in Video mode. Clear the field to disable this shortcut. Press Enter or leave the field to save. |
| Default recording quality | Choose SD, HD (default) or Full. GIF uses HD when you select Full. See [dimensions and frame rates](#choose-recording-quality) |
| Recording save folder | Enter a full folder path such as `D:\Recordings` and press Enter or leave the field to save. Select **Open folder** to view the videos. The new path applies to future recordings. Existing files stay in place |

### Entering shortcuts and resolving conflicts

Click a shortcut field and press the combination. Press `Enter` or leave the field to save. Press `Esc` to cancel, or `Backspace` or `Delete` to clear the draft. The **×** button removes the binding immediately. If another application captures the keystroke, select **Aa** to type a combination such as `Ctrl+Alt+Q`. **Restore default shortcuts** resets all five bindings in one operation, including clearing the optional click-through shortcut. Other preferences stay unchanged.

- **Duplicate**. The editor identifies the other action and rejects the edit. Modifier order, case and aliases are normalized.
- **In use by Windows or another app**. The editor shows the requested shortcut and any previous shortcut that still works. Use **Undo** to restore the previous setting, or release the combination in the other app and select **Retry**.
- **Shortcut issues**. The tray groups startup failures into one notification. Select a shortcut in the settings summary to focus that field. **Recheck shortcuts** in settings or the tray retries only failed bindings. Screenshot and pin commands remain available in the tray.

**Active** means Windows accepted the registration. Application-specific shortcuts, keyboard remapping and key interception may still affect delivery. Pausing or disabling selection releases the selection shortcut. Turning off automatic capture keeps it registered. Disabling screenshots releases the screenshot, pin, click-through and recording shortcuts.

## Local history

| Data | Default location | Storage and cleanup |
| --- | --- | --- |
| Translation history | `%LOCALAPPDATA%\dsh-screenkit\history.json` | Up to 100 entries with source, translation, target, model and time. Retranslating the same text updates the entry and moves it to the top. Hover over a title and click the trash icon to delete it immediately |
| Screenshot history | `%LOCALAPPDATA%\dsh-screenkit\pin-history\` | Completed screenshots are saved as timestamped PNGs. Pins without an existing history file, such as clipboard images, are also saved when closed individually |
| Screen recordings | `%LOCALAPPDATA%\dsh-screenkit\Recordings\` | MP4 and GIF files are independent of screenshot history retention |
| Unresolved shortcut changes | `%LOCALAPPDATA%\dsh-screenkit\hotkey-fallbacks.json` | Stores the requested and active combinations only for failed replacements with a working fallback. On restart the requested key takes priority, with the previous key used if still available. Resolving, clearing or disabling the binding removes the entry |
| Logs | `helper.log` and `host.log` in `%LOCALAPPDATA%\dsh-screenkit\` | Used to diagnose hotkeys, selection capture and model calls. Selected text, translations and prompts are excluded |

Keep screenshots for 1, 3, 7 or 30 days, or forever. **Shortening retention asks for confirmation. Cleanup runs in the background and bypasses the Recycle Bin.** Only verified, unmodified automatic captures are eligible. Older formats, replacements and files without a stable identity remain available for manual cleanup. Save a separate copy of any image you want to keep. Changing the folder leaves old files in place.

The helper saves and reads history in the background and reports save failures. If the clipboard changes during PNG encoding, the helper preserves the newer clipboard contents.

### How data is handled

- Automatic selection uses read-only WPS interfaces or Windows UI Automation and leaves the clipboard untouched. The helper also skips simulated copying when Windows reports an empty selection. Only in Compatibility mode, when a read completes without selection support, the hotkey may trigger a clipboard backup, simulated `Ctrl+C` and attempted restoration.
- Opening the toolbar and reading text in WPS Office leave the clipboard untouched. Choosing **Copy** replaces its contents with the selected text. The helper skips simulated copying throughout WPS Office, in terminals, some IDEs and shell windows, and after switching apps while WPS owns the clipboard or it contains a recognized WPS spreadsheet format.
- Translation requests go to your chosen provider through DSH. The Windows helper does not read API keys. Translations run independently of DSH conversations and use none of the current chat context. Each request has an 8,000-character limit and a 90-second timeout. DSH's default model can be overridden in advanced settings.
- Enabling screenshots warms up the graphics device. The helper takes a snapshot when requested and begins continuous region capture after the recording countdown. GIF never opens audio devices. Screenshots, annotations, pins and recordings stay on the device.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| No toolbar or disabled Translate and Copy buttons | Check [App compatibility](#app-compatibility) for rules and paused apps. Check for paused selection, a shortcut conflict or skipped DSH windows. Press your shortcut (default `Alt+A`) to view history. Images, scanned documents and some custom controls have no accessible text selection. Elevated windows may restrict access |
| Hotkey does nothing | Check the feature switch and [shortcut status](#entering-shortcuts-and-resolving-conflicts). Free the shortcut and select **Recheck shortcuts** or choose a different combination |
| A pin ignores clicks | Choose **Restore clicks on all images** in the tray |
| Translation or copy failed | Check the model and connection, then retry. If another app is using the clipboard, try copying again shortly |
| Helper is unresponsive | Check the logs. Save any pins you need, then disable and re-enable the entire plugin component or restart DSH |

## Architecture and development

The full ZIP includes the runtime dependencies, compiled settings page and Windows helper. Users can load the extracted plugin folder in DSH. The steps below are for developers.

- `client/` holds the settings source. Feature sections use shared components, hooks, services and CSS. DSH loads one generated `client.js` and supplies React.
- `config/settings.js` defines types, defaults, bounds and the fields permitted in helper messages. `config/hotkeys.js` defines key names and aliases. `config/capture-policy.js` defines policy options and limits. Application rules stay on the local device.
- `index.js` registers the DSH plugin. `host/native/` manages processes and the protocol, `host/translation/` handles model requests, cancellation and streaming, and `host/routes/` serves local settings requests. The Windows helper supports Per-Monitor V2 DPI and communicates over UTF-8 NDJSON.
- `languages.js` defines locale matching. `i18n/` contains 66 interface dictionaries. `locale/` holds English and Chinese plugin metadata.

Use a separate development checkout on Windows with Node.js 24 and .NET Framework 4.8. Set the plugin version in `package.json`. After changing settings, languages, the version or the client, run `npm run build` and check generated files with `npm run check:generated`.

```powershell
npm ci
npm run verify
```

Verification compiles the helper, tests the host and streaming protocol, runs five Windows suites and writes the offline ZIP and SHA-256 file under `dist/`. Keep the active plugin directory separate from dependency installs and native builds. Use `-OutputDirectory` with `native/build.ps1` to stage a standalone helper.

[Architecture](docs/ARCHITECTURE.md) · [Protocol](docs/PROTOCOL.md) · [Regression tests](docs/TESTING.md) · [Release process](docs/RELEASE.md) · [Settings checks](docs/SETTINGS-REGRESSION.md) · [Windows helper](native/README.md) · [Verification history](docs/VERIFICATION.md)

## Support this project

If this plugin has been helpful, you are welcome to scan either code below to buy the author a coffee. Tips are purely optional and do not affect any feature.

| WeChat Pay | Alipay |
| :---: | :---: |
| [![WeChat Pay QR code](docs/support/wechat-pay-thumb.png)](docs/support/wechat-pay.png) | [![Alipay QR code](docs/support/alipay-thumb.png)](docs/support/alipay.jpg) |

## License

This project is licensed under the [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE) (SPDX: `LicenseRef-MITNC-1.0`). Based on MIT terms, it excludes Anthropic, PBC and its affiliates. It is a source-available license, not an OSI-approved open-source license. The license text comes from [the-shop/mitnc](https://github.com/the-shop/mitnc). Third-party dependencies remain under their respective licenses.
