# Spotlight for Windows: Plan

A lightweight, keyboard-first launcher and indexer for Windows, in the spirit of macOS Spotlight.
Format: **thing - what has to be done**. Status: ✅ scaffolded · 🟡 partial · ⬜ not started.

## 1. Stack and baseline ✅
- Runtime - .NET 10 LTS, C# latest, nullable on, WinUI 3 (Windows App SDK), unpackaged and self-contained.
- Libraries - CommunityToolkit.Mvvm, Microsoft.Extensions.DependencyInjection (no Generic Host: keep it light), Microsoft.Data.Sqlite.
- Interop - `LibraryImport` source-generated P/Invoke; move to CsWin32 only if the Win32 surface grows.
- Distribution later - ReadyToRun and trimming; evaluate Native AOT only once WinUI support is proven.

## 2. Solution layout ✅
- `Spotlight.Core` - models, `IResultProvider`, query parser, ranking, search engine. No UI or Win32 dependencies.
- `Spotlight.Indexing` - SQLite store, crawler, change tracking, coordinator.
- `Spotlight.Providers` - apps, files, calculator, commands, web fallback.
- `Spotlight.Native` - all Win32 interop (hotkey, cursor, DPI, shell launch).
- `Spotlight.App` - WinUI shell, view model, composition root.
- `tests/Spotlight.Tests` - xunit; everything outside App and Native is unit-testable on any OS.

## 3. Engineering practices ✅
- Build config - `Directory.Build.props`, central package management, `.editorconfig`, analyzers on, warnings as errors (App excepted for XAML-generated code).
- Style - file-scoped namespaces, records for DTOs, primary constructors, `sealed` by default.
- Async - async end to end, `CancellationToken` everywhere, `IAsyncEnumerable` and `Channel<T>` for streaming, never block the UI thread.
- Interop - no raw `nint` handles above `Spotlight.Native`; `SafeHandle` for any handle that must be owned.
- DI - constructor injection only, one composition root (`ServiceConfiguration`).
- Dependencies point inward: App → Providers/Indexing/Native → Core.

## 4. Window shell 🟡
- Launcher window - borderless, always on top, hidden from the taskbar/Alt-Tab, acrylic; created once, then shown/hidden. ✅
- Placement - centered on the monitor under the cursor, per-monitor DPI v2. ✅
- Dismiss - Esc, focus loss, or after launching. ✅
- Polish - rounded corners via DWM, show/hide animation off by default, high-contrast support. ⬜

## 5. Global hotkey 🟡
- Registration - `RegisterHotKey` on a dedicated message thread, default Alt+Space. ✅
- Conflicts - registration failure is detected and reported. ✅
- Settings - user-configurable hotkey and a visible warning when it can't be registered. ⬜

## 6. Tray and lifecycle 🟡
- Single instance - second launch activates the first. ✅
- Quit - built-in "Quit Spotlight" command until the tray exists. ✅
- Tray icon - settings, pause indexing, rebuild index, quit (H.NotifyIcon.WinUI). ⬜
- Autostart - Run registry key, toggle in settings. ⬜

## 7. Search UI 🟡
- Input and list - search box, result list with title and subtitle, keyboard navigation. ✅
- Actions - Enter open, Ctrl+Enter reveal in Explorer, Ctrl+Shift+Enter run as admin. ✅
- Grouping - sections (Top Hit, Applications, Documents, Folders, Settings) with headers. ⬜
- Icons and thumbnails - `IShellItemImageFactory`, loaded async, LRU cache. ⬜
- Match highlighting, preview pane, action menu (Ctrl+K). ⬜
- Accessibility - UIA names on every control; Narrator pass. ⬜

## 8. Query engine ✅
- Parser - free text plus `kind:`, `ext:`, `in:` filters; unknown prefixes stay text.
- Dispatch - all providers run in parallel; one failing provider never breaks search.
- Cancellation - every keystroke cancels the previous query.
- Streaming - ranked snapshots are emitted as results arrive.
- Ranking - exact > prefix > word-start > substring > fuzzy (incl. acronyms), plus frecency boost; best result is the Top Hit.

## 9. Index store ✅
- Database - SQLite in `%LOCALAPPDATA%\Spotlight`, WAL mode.
- Name search - FTS5 trigram for substring queries of 3+ characters; prefix `LIKE` for shorter ones.
- Writes - batched transactions, upsert that skips unchanged rows.
- Versioning - `PRAGMA user_version`; derived tables are rebuilt on change, usage data is kept.
- Next - benchmark against a 1M-row synthetic index; add an in-memory name cache only if needed.

## 10. Crawler 🟡
- Walk - low-level `FileSystemEnumerable`, batches of 5,000, skips hidden/system/reparse points. ✅
- Exclusions - dependency/VCS/cache folders and the Windows directory. ✅
- Roots - user profile by default. ✅ Additional drives and user-defined roots/patterns. ⬜
- Priority - background thread priority and low I/O priority. ⬜
- Resumability - checkpoint progress so a killed scan continues. ⬜
- Progress - expose state and item count to the UI. ⬜

## 11. Change tracking 🟡
- Watcher - one `FileSystemWatcher` per root behind `IChangeTracker`; create/change/delete/rename applied live. ✅
- Overflow - a watcher error triggers a rescan of that root. ✅
- Stale entries - remove entries for files deleted while the app was not running (reconciliation pass). ⬜
- NTFS USN journal - replace the watcher with a persisted-USN implementation behind the same interface. ⬜

## 12. Fast MFT path (optional) ⬜
- Elevated helper - separate process enumerating the MFT for near-instant first index.
- IPC - named pipe, strict input validation, explicit user opt-in.
- Fallback - the normal crawler always works without it.

## 13. Content search ⬜
- Approach - query the Windows Search index (`SystemIndex`) instead of building a content indexer.
- Degradation - if Windows Search is off, disable the provider and say so in settings.

## 14. Providers 🟡
- Contract - `IResultProvider.SearchAsync` returning `IAsyncEnumerable<SearchResult>`; registered through DI, no dynamic plugin loading in v1. ✅
- Applications - Start Menu shortcuts. ✅ Packaged (MSIX) apps and App Paths registry. ⬜
- Files and folders - queries the SQLite index. ✅
- Calculator - `+ - * / ^`, parentheses, constants and common functions. ✅ Unit and currency conversion. ⬜
- Commands - Quit. ✅ Lock, sleep, restart, shut down, empty recycle bin (confirm destructive ones). ⬜
- Web fallback - "Search the web for …". ✅
- Settings catalog (`ms-settings:` URIs), recent files, browser bookmarks. ⬜

## 15. Actions 🟡
- Open, reveal, run as administrator via the shell. ✅
- Usage recording - every launch updates frecency (count and decayed recency). ✅
- Copy path, open terminal here, drag a result out as a file. ⬜

## 16. Settings ⬜
- Storage - JSON in `%LOCALAPPDATA%`, bound with `IOptionsMonitor`, live reload.
- Options - hotkey, indexed folders, exclusions, enabled providers, theme, autostart, index stats, rebuild/clear.
- UI - small separate settings window, created on demand.

## 17. Performance budget ⬜
- Hotkey to visible - under 100 ms.
- Keystroke to first result - under 50 ms.
- Idle memory - under ~80 MB; no work while hidden.
- Startup - under 1 s to ready; indexing starts after the window is usable.
- Verification - BenchmarkDotNet suite and a 1M-row regression index.

## 18. Testing 🟡
- Unit and integration - parser, scorer, frecency, evaluator, providers, engine, crawler, coordinator, SQLite store. ✅
- UI - manual smoke checklist (hotkey, focus, multi-monitor, DPI, keyboard) since WinUI automation is brittle. ⬜
- Windows-only code - `Spotlight.Native` and `Spotlight.App` have not been built on Windows yet; the CI "Build app" step is the first check, then a manual run. ⬜

## 19. Security and privacy ⬜
- Locality - everything stays on-device; no telemetry.
- Access - respect ACLs, skip protected locations, never index excluded paths.
- Helper process - minimal surface, validated input, no persistent elevation.

## 20. CI and distribution 🟡
- CI - GitHub Actions on Windows: restore, build, test. ✅ Publish artifacts on tag. ⬜
- Installer - Velopack (or MSIX) with delta updates, plus a winget manifest. ⬜
- Signing - sign binaries and installer to avoid SmartScreen warnings. ⬜

## 21. Milestones
- M1 - shell, hotkey, apps provider, result list, launch. **Scaffolded; needs a first run on Windows.**
- M2 - SQLite index, crawler, file/folder search, ranking. **Scaffolded.**
- M3 - live change tracking, frecency, exclusions. **Scaffolded; reconciliation and USN remain.**
- M4 - tray, settings, grouping, icons, preview, more providers.
- M5 - content search, optional MFT helper, polish, packaging, benchmarks.
