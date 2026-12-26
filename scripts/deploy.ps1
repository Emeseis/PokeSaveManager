param(
    [string]$Configuration = 'Release',
    [string]$Serial = '',
    [switch]$SkipTests,
    [ValidateSet('status', 'install', 'grant')]
    [string]$Action = 'status'
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$testProject = Join-Path $repoRoot 'tests\PokeSaveManager.Core.Tests\PokeSaveManager.Core.Tests.csproj'
$androidProject = Join-Path $repoRoot 'src\PokeSaveManager.Android\PokeSaveManager.Android.csproj'
$packageName = 'com.rgds.pokesavemanager'
$deviceArgs = @($Action)
if ($Serial) { $deviceArgs += @('--serial', $Serial) }
if ($Action -ne 'install') {
    & python -B (Join-Path $PSScriptRoot 'rgds.py') @deviceArgs
    exit $LASTEXITCODE
}

$previousDotnetUiLanguage = $env:DOTNET_CLI_UI_LANGUAGE
$env:DOTNET_CLI_UI_LANGUAGE = 'en-US'
try {
    if (-not $SkipTests) {
        Write-Host '==> Running unit tests (PokeSaveManager.Core.Tests)...'
        dotnet test $testProject -c $Configuration
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet test failed with exit code $LASTEXITCODE."
        }
    }

    Write-Host "==> Building APK ($Configuration | net11.0-android | android-arm64)..."
    dotnet build $androidProject -c $Configuration -f net11.0-android -r android-arm64 -t:SignAndroidPackage
    if ($LASTEXITCODE -ne 0) {
        throw "The Android build failed with exit code $LASTEXITCODE."
    }
}
finally {
    $env:DOTNET_CLI_UI_LANGUAGE = $previousDotnetUiLanguage
}

$binDir = Join-Path $repoRoot "src/PokeSaveManager.Android/bin/$Configuration/net11.0-android/android-arm64"
$apk = Join-Path $binDir "$packageName-Signed.apk"
& python -B (Join-Path $PSScriptRoot 'rgds.py') @deviceArgs --apk $apk
exit $LASTEXITCODE
