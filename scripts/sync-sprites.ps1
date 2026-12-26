param(
    [Parameter(Mandatory = $true)]
    [string]$SourceRoot,
    [string]$TargetRoot = (Join-Path $PSScriptRoot '..\src\PokeSaveManager.Android\Assets\sprites')
)

$ErrorActionPreference = 'Stop'

# Keep the same non-destructive filters and form suffixes as Linux.
& python -B (Join-Path $PSScriptRoot 'sync-sprites.py') $SourceRoot --target $TargetRoot --apply
exit $LASTEXITCODE
