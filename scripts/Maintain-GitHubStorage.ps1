param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$repository = 'Fallax-Vision/dirvexa'

function Read-Pages([string]$Path, [string]$Field) {
  $pages = gh api --paginate --slurp $Path | ConvertFrom-Json
  if ($LASTEXITCODE -ne 0) { throw "GitHub inventory failed: $Path" }
  foreach ($page in $pages) {
    if ($Field) { $page.$Field } else { $page }
  }
}

function Remove-Remote([string]$Path) {
  if (-not $Path.StartsWith("repos/$repository/", [StringComparison]::Ordinal)) { throw 'Unexpected repository target.' }
  Write-Output "$(if ($Apply) { 'Removing' } else { 'Would remove' }): $Path"
  if ($Apply) {
    gh api --method DELETE $Path | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "GitHub cleanup failed: $Path" }
  }
}

$runs = @(Read-Pages "repos/$repository/actions/runs?per_page=100" 'workflow_runs')
foreach ($workflow in ($runs | Where-Object status -eq 'completed' | Group-Object workflow_id)) {
  foreach ($succeeded in @($true, $false)) {
    $keep = if ($succeeded) { 3 } else { 5 }
    $old = @($workflow.Group | Where-Object { ($_.conclusion -eq 'success') -eq $succeeded } |
      Sort-Object { [DateTimeOffset]$_.created_at } -Descending | Select-Object -Skip $keep)
    foreach ($run in $old) { Remove-Remote "repos/$repository/actions/runs/$($run.id)" }
  }
}

$cutoff = [DateTimeOffset]::UtcNow.AddDays(-3)
$artifacts = @(Read-Pages "repos/$repository/actions/artifacts?per_page=100" 'artifacts')
foreach ($artifact in $artifacts) {
  if ([DateTimeOffset]$artifact.created_at -lt $cutoff) {
    $owner = $runs | Where-Object id -eq $artifact.workflow_run.id | Select-Object -First 1
    if ($owner -and $owner.status -eq 'completed') { Remove-Remote "repos/$repository/actions/artifacts/$($artifact.id)" }
  }
}

# Preserve tags/source history. Only complete stable release generations qualify
# as rollback versions, so an incomplete upload cannot displace a valid release.
$releases = @(Read-Pages "repos/$repository/releases?per_page=100" '')
$complete = @($releases | Where-Object {
  if ($_.draft -or $_.prerelease -or $_.tag_name -notmatch '^v?(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') { return $false }
  $version = $_.tag_name.TrimStart('v')
  $assets = $_.assets
  foreach ($runtime in @('win-x64', 'win-arm64')) {
    foreach ($name in @("Dirvexa-$version-$runtime-portable.exe", "Dirvexa-Setup-$version-$runtime.exe")) {
      $binary = @($assets | Where-Object name -eq $name)
      $sidecar = @($assets | Where-Object name -eq "$name.sha256")
      if ($binary.Count -ne 1 -or $sidecar.Count -ne 1 -or $binary[0].size -le 0 -or $sidecar[0].size -gt 256) { return $false }
      if ($binary[0].digest -notmatch '^sha256:[a-f0-9]{64}$') { return $false }
      $checksum = gh api "repos/$repository/releases/assets/$($sidecar[0].id)" -H 'Accept: application/octet-stream'
      if ($LASTEXITCODE -ne 0) { throw 'Release checksum verification failed.' }
      $expectedHash = ($checksum.Trim() -split '\s+')[0]
      if ($binary[0].digest -ne "sha256:$expectedHash") { return $false }
    }
  }
  return $true
} | Sort-Object { [version]$_.tag_name.TrimStart('v') } -Descending)
if ($complete.Count -ge 2) {
  $keepIds = @($complete | Select-Object -First 2 | ForEach-Object id)
  $newest = $complete[0]
  foreach ($release in $releases) {
    if ($release.id -in $keepIds -or $release.draft) { continue }
    if ($release.tag_name -notmatch '^v?\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.+-]+)?$') { continue }
    if ([DateTimeOffset]$release.created_at -ge [DateTimeOffset]$newest.created_at) { continue }
    Remove-Remote "repos/$repository/releases/$($release.id)"
  }
}
