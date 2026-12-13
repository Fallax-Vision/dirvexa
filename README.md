# Dirvexa

Dirvexa is a free and open-source, private-by-design filesystem analyzer for
Windows, released under the MIT License. It scans a local folder or drive,
keeps a searchable snapshot in SQLite, and lets you inspect
folder structure, file categories, hidden items, sizes, and stale results
without modifying the scanned content.

## Current feature set

- One-window Scan, History, and Settings navigation.
- Real one-pass scanning with live files, folders, logical bytes, elapsed time,
  current path, and recoverable issue counts.
- Cancellation with keep-partial, discard, or continue choices.
- Full saved snapshots with lazy folder navigation, search, category/hidden
  filters, server-side sorting, and paged rows.
- Read-only copy path, open, and reveal-in-Explorer actions.
- **Local drives** on Scan shows current capacity, used and free space on
  ready local drives. Choose a drive to fill the path. Hide and reopen to refresh.
  These are volume totals. Snapshots measure logical file sizes under one path.
- **Treemap** in Results sizes folders by their recorded descendants and files by
  logical bytes. Select a folder to explore, use breadcrumbs to go back, or select
  a file to inspect it. Filters are paused. Zero-byte items are omitted. Small
  tiles are enlarged for accessibility, so use the labels for exact shares.
  Beyond 13 items, the 12 largest have individual tiles. The remaining tile
  opens the full folder list, as does **Browse list**.
- **Save PDF report** creates a one-page A4 summary of the whole snapshot,
  including category shares, the five largest folders and five largest files.
  Filters do not affect the report. Long paths may be shortened.
- **Browse folders** shows clickable breadcrumbs. Select a folder and choose
  **Browse** to inspect its saved contents. **Open** still opens it in Windows.
- **Largest folders** ranks subfolders by the total logical size of all recorded
  descendant files. Parent totals include their children. Adding all folder
  totals would count nested files more than once. Search and visibility filter
  the folders shown. File-only filters are paused in this view.
- **File age** and **Extensions** show file counts, sizes, and shares of matching
  bytes. Age uses the last modified date relative to the scan's local completion
  date. Choose a row to inspect the underlying files, largest first.
- **Filters** narrows files across the snapshot by minimum and maximum size,
  inclusive local modification dates, exact extension and literal path text.
  Enter sizes in bytes or with KB, MB, GB, TB. A single dot finds files without
  an extension. **Clear** resets all filters and search.
- **Rescan** starts a fresh snapshot from a saved root in History or Results.
  The usual five-snapshot retention limit applies.
- **Largest files** ranks all matching files in the snapshot by logical size.
  Search, category, and visibility filters still apply. Return to the folder to
  resume normal sorting and browsing.
- **Export CSV** saves every page of the last applied results, in display order,
  to a new local file. Search text takes effect after you press Enter or Search.
  The CSV contains full paths, sizes in bytes and UTC modification timestamps.
  Grouped views export the matching files. Largest folders exports recursive totals.
- Newest-5 history retention with individual and clear-all deletion.
- **History → Compare scans** shows changes from one saved snapshot to another
  in total bytes, file and folder counts, and storage by category. For scans of
  the same root, **File changes** lists additions, removals and size changes by
  absolute byte difference. Matching uses stored paths. Renames appear as a
  removal and an addition. Partial scans can omit files.
- **Folder growth** ranks increases between two snapshots of the same root,
  including newly added folders. Parent and child increases can overlap.
- **Growth chart** shows all retained snapshots for the root selected under
  **To**, oldest first. Each change is relative to the preceding snapshot.
- Immediate System, Light, and Dark themes.
- Manual, anonymous GitHub release checks with no automatic download or execution.
- GPU-first Windows rendering with a safe software fallback.
- Local-only SQLite data and diagnostics under `%LOCALAPPDATA%\Dirvexa`.
- Self-contained portable and modern per-user setup targets for Windows x64 and ARM64.

Dirvexa never follows junctions or symbolic links, elevates itself, changes
scanned files, or sends telemetry. Network access occurs only when the user
explicitly checks for updates; no local scan information is transmitted.

## Requirements and support

- Development: .NET 10 SDK.
- Official runtime target: Windows 11 x64 and ARM64.
- Windows 10 22H2 x64: best-effort compatibility only because ordinary Windows
  10 is outside the current .NET 10 support matrix.
- Setup and portable builds require only the .NET 10 SDK; no external installer toolchain is needed.

## Build and test

```powershell
dotnet restore Dirvexa.slnx
dotnet build Dirvexa.slnx -c Release
dotnet test Dirvexa.slnx -c Release
```

Run the development build:

```powershell
dotnet run --project src/Dirvexa.App/Dirvexa.App.csproj
```

Build portable and setup artifacts:

```powershell
./scripts/Build-Windows.ps1 -Version 0.7.0
```

The checked-in app icon is generated from the symmetrical directory-focus mark
in `src/Dirvexa.App/Assets/DirvexaIcon.svg`. Regenerate the multi-resolution
Windows icon and PNG preview after changing its geometry:

```powershell
./scripts/Generate-AppIcon.ps1
```

User-facing outputs are written to three folders under `artifacts/windows/`:

- `Installers`: recommended setup executables. Most PCs use the newest
  `Dirvexa-Setup-<version>-win-x64.exe`; Windows on ARM devices use `win-arm64`.
- `Portable`: no-install executables that can run directly from any writable
  folder. Choose the architecture in the same way.
- `Checksums`: optional SHA-256 verification files for advanced users.

`artifacts/windows/README.txt` repeats this guidance beside every build. Publish
staging is temporary and is never presented as a downloadable application. The
setup uses a compact, themed one-screen flow, installs without elevation, and
offers **Open Dirvexa** when it finishes. The build version must match the
project version. After a successful versioned build, the output folders retain
only the current and immediately previous semantic versions.

Optional Authenticode signing is enabled only when
`DIRVEXA_SIGN_CERT_THUMBPRINT` is set and `signtool.exe` is available. No
certificate or signing secret belongs in this repository.

## Architecture

- `src/Dirvexa.Core`: platform-neutral models, contracts, path validation,
  classification, formatting, and iterative scanner.
- `src/Dirvexa.App`: Avalonia MVVM UI, SQLite persistence, LocalAppData settings,
  and Windows file actions.
- `src/Dirvexa.Setup`: modern setup, stable installed launcher, shortcut and
  uninstall lifecycle.
- `tests/Dirvexa.Tests`: unit and integration coverage.
- `plans`: approved implementation plans.

## Privacy and data

Scan snapshots are derived metadata and may contain local paths. They remain in
`%LOCALAPPDATA%\Dirvexa\data\dirvexa.db`. Settings live in
`%LOCALAPPDATA%\Dirvexa\settings.json`, and bounded diagnostic logs live in the
`logs` subfolder. See [PRIVACY.md](PRIVACY.md) for the complete boundary.

## License

Dirvexa is free and open-source software released under the MIT License. See
[LICENSE](LICENSE).

## Storage and release hygiene

Production distribution is GitHub Releases; there is no web server or production
database. Keep the current release and one previous release, including each
architecture's setup, portable, and checksums. Generated binaries, build staging,
logs, backups, and test captures stay out of Git. CI checkouts have depth 1 and
artifacts expire after 3 days. Keep 3 successful and 5 failed completed runs per
workflow. Preserve source commits and tags; do not rewrite shared history for
routine cleanup. Binaries belong only in Releases.

Interrupted scans recover as visible partial snapshots on the next launch.
The app retains 5 completed/partial snapshots and up to 1,000 issue details per
scan (total issue counts remain accurate). Retention compacts the database only
after deleting old snapshots and while no scan runs. One snapshot can still be
large when scanning a large drive; Clear history reclaims its storage.
Diagnostics rotate at 1 MiB with 3 files total and omit exception messages/paths.
No automatic backups are created; repairs may keep at most 2 relevant verified
copies. Tests use temporary roots, never the owner's actual database.

Version 0.4.0 adds an idempotent performance index, applied automatically at startup:

```sql
CREATE INDEX IF NOT EXISTS idx_issues_scan ON scan_issues(scan_id, id);
```

No columns or data format change; existing installations need no manual SQL.
