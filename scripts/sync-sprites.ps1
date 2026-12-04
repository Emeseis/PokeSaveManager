param(
    [Parameter(Mandatory = $true)]
    [string]$SourceRoot,
    [string]$TargetRoot = (Join-Path $PSScriptRoot '..\src\PokeSaveManager.Android\Assets\sprites')
)

$ErrorActionPreference = 'Stop'

$resolvedSource = (Resolve-Path $SourceRoot).Path
if (-not (Test-Path $resolvedSource)) {
    throw "Diretorio de origem de sprites nao encontrado: $SourceRoot"
}

if (Test-Path $TargetRoot) {
    Remove-Item -Path $TargetRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $TargetRoot -Force | Out-Null

$copiedFiles = 0
$copiedBytes = [long]0

function Copy-SpriteFile {
    param(
        [System.IO.FileInfo]$File,
        [string]$DestinationDir
    )
    if (-not (Test-Path $DestinationDir)) {
        New-Item -ItemType Directory -Path $DestinationDir -Force | Out-Null
    }
    Copy-Item -Path $File.FullName -Destination (Join-Path $DestinationDir $File.Name) -Force
    $script:copiedFiles++
    $script:copiedBytes += $File.Length
}

# 1. Sprites de Pokemon (Gen 1-5: especies 1..649 + formas + ovo/desconhecido)
$aSource = Join-Path $resolvedSource 'a'
$aTarget = Join-Path $TargetRoot 'a'
New-Item -ItemType Directory -Path $aTarget -Force | Out-Null

foreach ($file in Get-ChildItem -Path $aSource -Filter '*.png' -File) {
    if ($file.Name -in @('a_unknown.png', 'a_egg.png')) {
        Copy-SpriteFile -File $file -DestinationDir $aTarget
        continue
    }

    if ($file.Name -match '^a_(\d+)(?:f|-[\w-]+)?\.png$') {
        $speciesId = [int]$Matches[1]
        if ($speciesId -ge 1 -and $speciesId -le 649) {
            Copy-SpriteFile -File $file -DestinationDir $aTarget
        }
    }
}

# 2. Pastas planas essenciais (itens, pokeballs, status, overlays)
foreach ($folder in @('bi', 'b', 'status', 'overlay')) {
    $srcDir = Join-Path $resolvedSource $folder
    if (-not (Test-Path $srcDir)) {
        throw "Subpasta obrigatoria nao encontrada: $srcDir"
    }
    $dstDir = Join-Path $TargetRoot $folder
    foreach ($file in Get-ChildItem -Path $srcDir -Filter '*.png' -File) {
        Copy-SpriteFile -File $file -DestinationDir $dstDir
    }
}

# 3. Tipos (preservando subpastas g/, s/, w/)
$tSource = Join-Path $resolvedSource 't'
$tTarget = Join-Path $TargetRoot 't'
if (Test-Path $tSource) {
    foreach ($file in Get-ChildItem -Path $tSource -Filter '*.png' -File -Recurse) {
        $relDir = $file.DirectoryName.Substring($tSource.Length).TrimStart('\', '/')
        $dstDir = if ([string]::IsNullOrEmpty($relDir)) { $tTarget } else { Join-Path $tTarget $relDir }
        Copy-SpriteFile -File $file -DestinationDir $dstDir
    }
}

# 4. Badges (Gen 1-5: 1..42)
$badgesSource = Join-Path $resolvedSource 'badges'
$badgesTarget = Join-Path $TargetRoot 'badges'
if (Test-Path $badgesSource) {
    New-Item -ItemType Directory -Path $badgesTarget -Force | Out-Null
    foreach ($file in Get-ChildItem -Path $badgesSource -Filter '*.png' -File) {
        if ($file.Name -match '^(\d+)\.png$') {
            $badgeId = [int]$Matches[1]
            if ($badgeId -ge 1 -and $badgeId -le 42) {
                Copy-SpriteFile -File $file -DestinationDir $badgesTarget
            }
        }
    }
}

$totalMb = [Math]::Round($copiedBytes / 1MB, 2)
Write-Host "Sprites sincronizados para '$TargetRoot': $copiedFiles arquivos ($totalMb MB)."
