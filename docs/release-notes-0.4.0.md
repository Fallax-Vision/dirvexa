# Dirvexa 0.4.0

This minor release improves desktop responsiveness, usability, storage controls,
and the per-user Windows installer.

- Clearer settings groups, readable supporting text, larger controls, and safer
  keyboard behavior in confirmation dialogs.
- Background database and shell operations, immediate navigation feedback,
  reliable search/filter results, and cancellation that finishes saving before exit.
- Removing a snapshot clears its recent entry, results, and file selection.
  Startup recovery skips entries from completed scans.
- Five saved snapshots, interrupted-scan recovery, three diagnostic logs capped
  at 1 MiB each, and bounded issue details. Older snapshots are removed on launch.
- Modern x64/ARM64 setup and portable executables. Setup preserves user data,
  avoids forcing an active scan to stop, and cleans its temporary uninstall copy.
- Mutable-path hardening, private diagnostic messages, strict manual update
  checks, and bounded local/GitHub build retention.

Scanned files remain unchanged. The existing database format is compatible;
startup automatically adds an issue-query index. No manual database update is needed.

Choose the x64 installer for most PCs, or ARM64 for Windows on ARM. Portable
executables are available for both architectures. SHA-256 sidecars accompany
every executable. These builds are unsigned; no signing certificate was configured.

Validation covers the Release build, 75 automated tests including headless UI
renders, and a dependency advisory check. ARM64 is cross-published. Native ARM64,
high-DPI and full install/uninstall interaction still need manual verification.
