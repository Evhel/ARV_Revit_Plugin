param([string]$RepositoryRoot=(Split-Path $PSScriptRoot -Parent))
# Historical entry point: always use the current owner-approved icon standard.
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'export-standard-icons.ps1') -RepositoryRoot $RepositoryRoot
