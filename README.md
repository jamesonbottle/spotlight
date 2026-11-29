# Spotlight for Windows

A lightweight, keyboard-first launcher and file indexer for Windows. Press **Alt+Space**, type, press **Enter**.

Built with .NET 10 and WinUI 3. See [docs/PLAN.md](docs/PLAN.md) for the full plan and status.

## What works in this scaffold

- Global hotkey (Alt+Space) toggles a borderless acrylic launcher on the monitor under the cursor.
- Search across **applications** (Start Menu), **files and folders** (SQLite FTS5 index of your user profile), a **calculator** (`(2+3)*4`), and a **web fallback**.
- Query filters: `kind:app`, `ext:pdf`, `in:"C:\My Docs"`.
- Ranking by match quality plus how often and recently you launch a result.
- Live index updates through `FileSystemWatcher`.
- Enter opens, **Ctrl+Enter** reveals in Explorer, **Ctrl+Shift+Enter** runs as administrator, **Esc** hides.
- Type `quit` to exit (a tray icon is not built yet).

## Known gaps

- No tray icon, settings UI, grouping, icons, or preview pane yet (plan sections 6, 7, 16).
- Files deleted while the app is closed stay in the index until a reconciliation pass exists (section 11).
- **`Spotlight.App` (WinUI) has never been compiled or run**, and `Spotlight.Native` has only been compile-checked off-Windows. They were written without a Windows machine, so expect build fixes and first-run rough edges; the CI workflow is the first real check.
- The SQLite store tests need the real `Microsoft.Data.Sqlite` package and had not been run when this was committed.

## Build and run

Requirements: Windows 10 1809+ or Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). Use the `dotnet` CLI or a Visual Studio release with .NET 10 support.

```powershell
dotnet test tests/Spotlight.Tests
dotnet run --project src/Spotlight.App -c Release -r win-x64 -p:Platform=x64
```

The index lives in `%LOCALAPPDATA%\Spotlight\index.db`; delete it to force a rebuild.

## Layout

| Project | Responsibility |
| --- | --- |
| `Spotlight.Core` | Models, provider contract, query parser, ranking, search engine |
| `Spotlight.Indexing` | SQLite store, crawler, change tracking |
| `Spotlight.Providers` | Apps, files, calculator, commands, web |
| `Spotlight.Native` | Win32 interop: hotkey, cursor, DPI, shell launch |
| `Spotlight.App` | WinUI shell and composition root |
| `Spotlight.Tests` | xunit tests (run on any OS except the Windows-only projects) |

## Adding a provider

Implement `IResultProvider` in `Spotlight.Providers`, return `SearchResult`s from `SearchAsync` (honour the cancellation token), and register it in `ServiceConfiguration`.
