# Dirvexa 0.7.0

This minor release adds five ways to inspect and report storage use. Existing snapshots work without a rescan or database migration.

- **Local drives** shows capacity, used space and free space on demand. Choose a drive to fill in the scan path.
- **Treemap** in Results shows which files and folders take up space. Select a folder to explore it or a file to inspect it. Small tiles are enlarged for easier selection. Browse list shows all items.
- **Growth chart** in History → Compare scans shows all retained snapshots of the folder selected under **To**. Each bar shows total size and the change since the preceding scan.
- **Folder growth** ranks the largest increases between two scans of the same root. Parent sizes include subfolders, so increases can overlap.
- **Save PDF report** creates a one-page A4 summary with category shares and the five largest folders and files. It covers the entire snapshot, regardless of filters. Keep reports private because they contain paths.

Partial scans and skipped items can understate usage. Scanning remains offline and read-only.

Choose the x64 installer for most Windows PCs or ARM64 for Windows on ARM. Both architectures also have portable builds and separate SHA-256 checksums. The executables are unsigned. ARM64 packages are cross-built and inspected on x64.
