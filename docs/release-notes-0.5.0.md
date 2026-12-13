# Dirvexa 0.5.0

This minor release adds three ways to investigate disk usage from saved scans.

- **Compare scans** in History to see how total size, file and folder counts,
  and category sizes changed. For two scans of the same folder, choose
  **File changes** to see the largest additions, removals, and size changes.
  Partial snapshots and skipped items can affect these differences.
- **Largest files** in Results ranks files across the entire snapshot. Narrow the
  list by search term, category, or visibility. Return to the folder to resume browsing.
- **Export CSV** saves every matching row in the current sort order, including
  rows beyond the current page. Choose a new local filename. Exports include full
  paths and remain on disk after clearing history, so keep them private.

All three features work offline with existing snapshots. No rescan or database
migration is required.

Choose the x64 installer for most Windows PCs or ARM64 for Windows on ARM.
Portable builds are also available. Each executable has a SHA-256 sidecar.
These builds are unsigned. ARM64 builds are cross-published and inspected on x64.
