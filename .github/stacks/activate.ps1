<#
.SYNOPSIS
  Activates a stack profile for one component (Agent OS). Saves the agent from reading and rewriting every profile file.
.EXAMPLE
  pwsh .github/stacks/activate.ps1 -Profile net-services -Component orders-svc -Path services/orders-svc `
    -Values '{"service-name":"orders-svc","Service":"Orders","port":"5080","database":"orders","consumers":"web","access-rule":"..."}'
.EXAMPLE
  # Brownfield app at the repository root: scope to its own top-level paths (folders end with '/')
  pwsh .github/stacks/activate.ps1 -Profile web-react -Component web -RootPaths 'src/,e2e/,public/,index.html,*.config.ts,package.json' -Values '{...}'
#>
param(
  [Parameter(Mandatory)] [string] $Profile,
  [Parameter(Mandatory)] [string] $Component,
  [string] $Path,
  [string] $RootPaths,
  [string] $Values = '{}',
  [string] $Repo = (Resolve-Path "$PSScriptRoot/../..").Path
)
$ErrorActionPreference = 'Stop'
if (-not $Path -and -not $RootPaths) { throw 'Give -Path (component folder) or -RootPaths (brownfield app at the repository root).' }
$roots = if ($RootPaths) { $RootPaths -split ',' | ForEach-Object { $_.Trim().Trim("'") } | Where-Object { $_ } } else { @() }
$src = Join-Path $Repo ".github/stacks/$Profile"
if (-not (Test-Path $src)) { throw "Profile not found: $src (regenerate it from the catalog Key choices first)" }
$vals = @{}
(ConvertFrom-Json $Values).PSObject.Properties | ForEach-Object { $vals[$_.Name] = [string]$_.Value }
$profileMd = [IO.File]::ReadAllText((Join-Path $src 'profile.md'))
$declared = [regex]::Matches(($profileMd -split '## Files')[0], '\| `(<[^`]+>)` \|') | ForEach-Object { $_.Groups[1].Value }
$version = ([regex]::Match($profileMd, '\| Version \| ([0-9.]+)')).Groups[1].Value
$pathText = if ($Path) { $Path.TrimEnd('/') } else { 'the repository root' }

function Scope([string] $applyTo) {
  if ($applyTo -notmatch '^<component-path>/(.*)$') { return $applyTo }
  $suffix = $Matches[1]
  if ($Path) { return "$($Path.TrimEnd('/'))/$suffix" }
  if ($suffix -notmatch '^\*\*') { return $suffix }                       # a specific subfolder, e.g. e2e/** or src/test/**
  $globs = foreach ($rp in $roots) {
    if ($rp.EndsWith('/')) { ("$rp$suffix") -replace '/\*\*/\*\*$', '/**' }
    elseif ($suffix -eq '**') { $rp }                                      # root-level files only for whole-component scopes
  }
  return ($globs | Where-Object { $_ }) -join ', '
}

function Fill([string] $text) {
  if (-not $Path) { $text = $text.Replace('`<component-path>`', 'the repository root') }
  $text = $text.Replace('<component-path>', $pathText).Replace('<component>', $Component)
  foreach ($k in $vals.Keys) { $text = $text.Replace("<$k>", $vals[$k]) }
  return $text
}

$outDir = Join-Path $Repo '.github/instructions'
$written = @()
foreach ($f in Get-ChildItem (Join-Path $src 'instructions') -File) {
  $t = [IO.File]::ReadAllText($f.FullName).Replace("`r`n", "`n")
  $t = [regex]::Replace($t, '(?m)^applyTo: "([^"]+)"', { param($m) 'applyTo: "' + (Scope $m.Groups[1].Value) + '"' })
  $t = Fill $t
  if ($f.Name -eq 'overview.instructions.md' -and $t -notmatch '(?m)^## Common Issues' -and $profileMd -match '(?s)## Common issues\n(.*?)(\n## |\z)') {
    $t = $t.TrimEnd() + "`n`n## Common Issues`n" + (Fill $Matches[1]).TrimEnd() + "`n"
  }
  $dest = Join-Path $outDir "$Component.$($f.Name)"
  [IO.File]::WriteAllText($dest, $t, [Text.UTF8Encoding]::new($false))
  $written += $dest
}

foreach ($sk in Get-ChildItem (Join-Path $src 'skills') -Directory -ErrorAction SilentlyContinue) {
  $d = Join-Path $Repo ".github/skills/$($sk.Name)"
  if (-not (Test-Path $d)) { Copy-Item $sk.FullName $d -Recurse; $written += $d }
}
foreach ($tp in Get-ChildItem (Join-Path $src 'templates') -File -ErrorAction SilentlyContinue) {
  $d = Join-Path $Repo ".agent-os/product/$($tp.Name)"
  if (Test-Path $d) { Write-Output "SKIPPED (exists): $d"; continue }
  New-Item -ItemType Directory -Force (Split-Path $d) | Out-Null
  [IO.File]::WriteAllText($d, (Fill ([IO.File]::ReadAllText($tp.FullName).Replace("`r`n", "`n"))), [Text.UTF8Encoding]::new($false))
  $written += $d
}

Write-Output 'WRITTEN:'; $written | ForEach-Object { Write-Output "  $_" }
$left = foreach ($w in $written | Where-Object { Test-Path $_ -PathType Leaf }) {
  $t = [IO.File]::ReadAllText($w)
  foreach ($p in $declared) { if ($t.Contains($p)) { "$w : $p" } }
  [regex]::Matches($t, '<[a-z][a-z-]*>') | ForEach-Object { "$w : $($_.Value)" }
}
if ($left) { Write-Output 'UNFILLED PLACEHOLDERS (fix before continuing):'; $left | Sort-Object -Unique | ForEach-Object { Write-Output "  $_" } }
else { Write-Output 'No unfilled placeholders.' }
Write-Output 'NEXT: delete optional sections the developer declined (see profile.md), then add to .github/agent-os.yml:'
$v = ($vals.Keys | ForEach-Object { "$($_): `"$($vals[$_])`"" }) -join ', '
Write-Output "  - { name: $Component, path: $(if ($Path) { $Path } else { '.' }), profile: $Profile, profile_version: $version, values: { $v } }"
