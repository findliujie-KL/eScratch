# eScratch 3.3

A scratchpad one keyboard shortcut away. Capture a thought, draft a message, paste text from a screenshot, or work out a quick calculation.

**The latest Windows edition uses WPF and .NET Framework 4.8. It does not require .NET 10 Desktop Runtime.** Active development is on [`wpf-net48`](https://github.com/findliujie-KL/eScratch/tree/wpf-net48).

## Download

[**Download the Windows 3.3.0 installer**](https://github.com/findliujie-KL/eScratch/releases/download/v3.3.0-net48/eScratch-3.3.0-net48-win-x64-setup.exe) · [Release notes and checksums](https://github.com/findliujie-KL/eScratch/releases/tag/v3.3.0-net48)

For Windows 10/11 x64. The compact installer checks for .NET Framework 4.8+ and the Visual C++ x64 runtime used by OCR, and offers downloads when needed. Packages are unsigned. Existing notes and settings are preserved.

## A place to write

![Book paper with sample notes and automatic calculation results](docs/images/book-paper.png)

*Actual WPF interface rendered with demonstration text, not personal notes.*

- **Quick access:** Ctrl+J shows the window or brings it forward; press again while active to hide it. The shortcut is customizable. Closing hides the app to the tray; double-click the tray icon to use the same toggle behavior. Its menu offers New scratch, History, Always on top, appearance, Settings, Help and Quit. Opening History, Settings or Help from the tray preserves your draft.
- **Simple formatting:** switch between editable bold, italic, strikethrough and their Markdown source. Notes remain plain Markdown. Headings, lists and tables are not rendered.
- **Your paper:** Book paper is the default. Porcelain, Sage notebook and Drafting paper each have light/dark pairs and adjustable texture. Sage rules follow font size, wrapping and zoom.
- **Your typography:** preview installed fonts, choose a base size and an optional Chinese fallback font, and use Left, Center or Justify alignment. Justify is the default. Zoom ranges from 75% to 250%. The Chinese fallback is in All settings → Appearance and supplies characters missing from your scratch font; Automatic keeps the system fallback.
  English characters missing from the scratch font use your last confirmed Latin font, which is remembered across restarts and shown in All settings.
- **Choose how to resume:** start blank and archive the previous draft, or enable Reopen last scratch. Optionally open near the pointer, start with Windows, keep the window on top, or copy the draft when hiding. Copy-on-hide is off by default.

## Calculations alongside your notes

Type an expression on its own line, such as `23+56` or `1.5M * 60%`. A result appears at the right, outside the document: selecting or copying the note does not include it.

Click a result to copy it. Right-click for equivalent plain, grouped, percentage or K/M/B/T formats. For example, `3.84M` can be copied as `3,840,000` or `3840K`.

Ctrl+Enter explicitly inserts a result into the note. Repeating it reveals more useful decimal places without trailing zeros. Ctrl+Shift+Enter cycles display units. Select a number and right-click to add separators or convert it to English words.

## History you can find again

Ctrl+H opens a full-window sticky-note board. Switch between Recent, Pinned and Bin in the sidebar, or press Ctrl+1, Ctrl+2 or Ctrl+3. Search covers the complete text of Recent and Pinned notes together and highlights matches. Press Down to move from search to the notes, then Enter to open one. Opening a pinned note edits and autosaves that original; starting a new scratch saves it without making a duplicate. Right-click any card to open, copy, pin or delete it. On a pinned card, choose **Open as new scratch** to work on an independent copy. F12 still saves a separate pinned copy. Deleting an unpinned note offers Undo for a few seconds. Deleting a pinned note asks for confirmation and moves it to the Bin, where it can be restored for 30 days before automatic removal. **Clear unpinned notes** in the ⋯ menu keeps pinned notes and your current draft. The unpinned history limit defaults to 10 and is configurable.

A banner above the scratch shows when you are editing a pinned original. Choose **Version history** to preview and restore up to 30 earlier versions. Autosave continues while you type. The first edit after opening a pinned note preserves the original. Further edits preserve a version at most once every 10 minutes, skipping consecutive duplicates. Restoring also saves the text you replace.

Open **Backups & transfer** from History or All settings to preview local backups, import missing notes or export saved notes, versions and the draft as JSON. Exports omit settings and the Bin. Keep exports private and store a copy on a separate drive. Automatic backups stay beside your profile and include the previous save plus up to 14 snapshots taken at least an hour apart when data changes. They can contain deleted text.

If another window saves first, eScratch pauses saving and offers to keep your local edits as a pinned copy while loading the newer profile.

## Paste text, screenshots and Markdown

- Normal paste uses clipboard text when available, including copied spreadsheet cells. Image-only clips use offline OCR.
- English OCR is bundled. Download additional languages in All settings, select them and arrange their priority. Downloads require internet; recognition runs locally.
- OCR cleans redundant spaces between Chinese characters and can join likely wrapped lines.
- Paste as Markdown converts supported clipboard formatting. Word tracked deletions may be recovered on a best-effort basis when clipboard formats contain different versions of the text; complete revision recovery is not guaranteed.

## Settings and shortcuts

The gear opens **Quick settings** for the toggle shortcut, reopening the last scratch, opening near the pointer, word count and copy-on-hide. **All settings** groups appearance, startup, keyboard, OCR, history and editing options. Changes apply automatically; numeric fields apply on Enter or leaving the field.

**F1** opens Help & shortcuts with your current shortcut assignments.

| Action | Default shortcut |
| --- | --- |
| Show / hide window (system-wide) | Ctrl+J |
| New scratch | Ctrl+T |
| History | Ctrl+H |
| Save a copy of the current scratch as a pinned note | F12 |
| Paste / screenshot OCR | Ctrl+V |
| Paste as Markdown | Ctrl+Shift+V |
| Bold / italic / strikethrough | Ctrl+B / Ctrl+I / Ctrl+Shift+X |
| Insert calculation / more decimals | Ctrl+Enter |
| Cycle calculation units | Ctrl+Shift+Enter |
| Zoom / reset zoom | Ctrl+scroll / Ctrl+0 |
| Help | F1 |

Except for the window toggle, shortcuts operate inside eScratch. System-wide mouse-button triggers are no longer supported.

## Editions and source branches

| Edition | Branch | Status |
| --- | --- | --- |
| Windows 3.0 · .NET Framework 4.8 | [`wpf-net48`](https://github.com/findliujie-KL/eScratch/tree/wpf-net48) | Latest features and active development |
| Windows · .NET 10 WPF | [`wpf-rewrite`](https://github.com/findliujie-KL/eScratch/tree/wpf-rewrite) | Earlier edition; updates deferred |
| Electron · Windows, macOS, Linux | [`main`](https://github.com/findliujie-KL/eScratch/tree/main) | Earlier edition; does not yet contain all Windows 3.0 features |

[All releases](https://github.com/findliujie-KL/eScratch/releases) remain available. Features described above apply to Windows 3.0.

## Build and develop Windows 3.0

Use the `wpf-net48` branch. Install a .NET SDK supporting C# 12 (8+), .NET Framework 4.8+, and the Visual C++ x64 runtime. The SDK is a development tool, not a runtime requirement for users.

```powershell
git checkout wpf-net48
./windows/run.ps1

dotnet build windows/eScratch.Tests/eScratch.Tests.csproj
./windows/eScratch.Tests/bin/Debug/net48/eScratch.Tests.exe

./windows/build.ps1 -Publish
./windows/build-installer.ps1
```

Portable builds are complete folders distributed as ZIPs, not single executable files. Keep the EXE, configuration, DLLs, Assets and x64 folders together. Build output is under `windows/artifacts/net48`.

Notes, settings and OCR languages are stored in `%LOCALAPPDATA%\eScratch\Wpf`, including for portable builds. The .NET 10 WPF edition shares this profile and application identity; exit it before switching editions. Uninstall preserves application data.

[Windows development guide](https://github.com/findliujie-KL/eScratch/blob/wpf-net48/windows/README.md) · [Changelog](https://github.com/findliujie-KL/eScratch/blob/wpf-net48/CHANGELOG.md)

## License and acknowledgements

MIT-licensed, based on [lef237/one-time-editor](https://github.com/lef237/one-time-editor). Third-party components retain their own licenses; see [third-party notices](https://github.com/findliujie-KL/eScratch/blob/wpf-net48/windows/THIRD-PARTY-NOTICES.txt). The WPF editor includes AvalonEdit 6.3.1 with a documented local alignment patch.
