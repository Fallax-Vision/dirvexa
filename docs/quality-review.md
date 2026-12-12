# 0.4.0 quality review

## Overall UX score

8/10 after the changes (qualitative checklist assessment, not user research).

## Main UX problems

Supporting text was as small as 8–10 DIP, settings actions competed for space,
result search lost width to filters, and confirmation overlays allowed keyboard
access to the background. Synchronous SQLite calls delayed first paint and
navigation; result requests could finish out of order.

## Psychology-based fixes

- Gestalt and Miller: group Appearance, App updates, and Local scan data into
  aligned sections; give search and category/visibility filters separate rows.
- Fitts: use consistent 36 DIP action targets and wider confirmation actions.
- Jakob: focus the safe dialog action, cycle Tab inside it, support Escape, and
  restore previous focus. Preserve the Scan workspace across navigation.
- Hick: category and visibility choices apply immediately; busy actions prevent
  duplicate requests. Settings show update links only when relevant.
- Von Restorff: use the existing accent surface for the main action and keep
  destructive controls visually distinct. Preserve both existing themes.

## Priority changes implemented

SQLite operations and shell launches run off the UI thread. Startup paints the
window before loading data. Superseded result queries are canceled/ignored,
selection clears when rows change, and failures remain visible. Close waits for
keep/discard persistence. Setup refuses to forcibly terminate active scans.

History retains five snapshots; interrupted scans recover as partial snapshots.
An exclusive per-user data lock prevents concurrent recovery across sessions.
Logs retain three files capped at 1 MiB each, omit exception paths, and legacy
daily logs are trimmed. Pending compaction runs after the active scan finishes.
Release generations and CI artifacts/logs have explicit retention policies.

## Implementation notes

Reuse the existing Avalonia theme resources and compact layout. Keep production
network activity limited to the explicit update check. New UI tests use Avalonia
Headless/Skia and xUnit v3, required by Avalonia 12's headless test adapter. They
render the real views against disposable data and simulated shell services.

## Final QA checklist

- Fewer competing choices and a clear main action: reviewed.
- Larger action targets and readable supporting labels: rendered and checked.
- Familiar layout, grouping and chunked settings: reviewed in Light/Dark/System.
- Minimum 960 × 640 and normal 1180 × 760 layouts: rendered.
- Dialog focus, Tab cycle and Escape: automated checks.
- Cancellation keep/discard and close completion: automated checks.
- Recovery, retention, log size/privacy, stale actions and search: automated checks.
- Native high-DPI, Explorer integration and ARM64 runtime behavior: not exercised
  on this x64 automated test host. ARM64 artifacts are cross-published and inspected.
- Local source review and NuGet advisory check performed. The standard security
  workbench timed out during launch. No deep scan was used.
- Headless tests cover history deletion from both pages, missing snapshots,
  and access to the full selected path when the label is truncated.
- On a synthetic in-memory SQLite dataset of 100,000 completed entries, the
  recovery aggregation took a median of 16.055 ms before and 0.041 ms after
  filtering by interrupted scan IDs (five runs each). This measures one query.
  Startup time on a user's machine will vary.

Mobile layout is not applicable to this Windows desktop release.
