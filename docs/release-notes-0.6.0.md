# Dirvexa 0.6.0

This minor release adds six tools for exploring disk usage. All six work with existing snapshots, without a database migration.

In Results, use the view selector to switch between browsing, file rankings and the new analysis views.

- **Largest folders** ranks subfolders by the size of every recorded file beneath them. Parent totals include their children.
- **File age** groups files by when they were last modified, relative to the snapshot date.
- **Extensions** shows how many files and how much space each extension accounts for. Select an age or extension group to see its files.
- **Filters** combines size limits, inclusive dates, extension, and path text with search, category and visibility. CSV exports use the applied filters.
- **Rescan** in History and Results starts a fresh scan of the same location. The newest five snapshots are retained.
- **Breadcrumbs** let you jump to any parent within the scanned root. Select a folder and choose **Browse** to explore its saved contents.

Partial scans and skipped paths can reduce reported totals. Scanning stays offline and read-only.

Choose the x64 installer for most Windows PCs or ARM64 for Windows on ARM. Both architectures also have portable builds. Each executable includes a separate SHA-256 checksum. The builds are unsigned. ARM64 packages are cross-built and inspected on x64.
