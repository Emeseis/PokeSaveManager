param(
    [string]$Configuration = 'Release',
    [string]$Serial = '',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$testProject = Join-Path $repoRoot 'tests\PokeSaveManager.Core.Tests\PokeSaveManager.Core.Tests.csproj'
$androidProject = Join-Path $repoRoot 'src\PokeSaveManager.Android\PokeSaveManager.Android.csproj'
$packageName = 'com.rgds.pokesavemanager'
$mainActivity = "$packageName/$packageName.MainActivity"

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
    dotnet build $androidProject -c $Configuration -f net11.0-android -r android-arm64 -p:AndroidPackageFormat=apk
    if ($LASTEXITCODE -ne 0) {
        throw "The Android build failed with exit code $LASTEXITCODE."
    }
}
finally {
    $env:DOTNET_CLI_UI_LANGUAGE = $previousDotnetUiLanguage
}

$binDir = Join-Path $repoRoot "src\PokeSaveManager.Android\bin\$Configuration\net11.0-android\android-arm64"
$apk = Get-ChildItem -Path $binDir -Filter '*-Signed.apk' -File -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $apk) {
    $apk = Get-ChildItem -Path $binDir -Filter '*.apk' -File -ErrorAction SilentlyContinue | Select-Object -First 1
}
if (-not $apk) {
    throw "No APK found in '$binDir'."
}

Write-Host "==> APK built: $($apk.FullName)"

$adbArgs = @()
if (-not [string]::IsNullOrWhiteSpace($Serial)) {
    $adbArgs = @('-s', $Serial)
}

$deviceState = (& adb @adbArgs get-state 2>&1)
if ($LASTEXITCODE -ne 0 -or ($deviceState -join '') -notmatch 'device') {
    throw "ADB device is disconnected or unavailable: $deviceState"
}

Write-Host '==> Installing the APK on the RGDS via ADB...'
& adb @adbArgs install -r $apk.FullName
if ($LASTEXITCODE -ne 0) {
    throw "adb install failed with exit code $LASTEXITCODE."
}

Write-Host '==> Granting MANAGE_EXTERNAL_STORAGE...'
& adb @adbArgs shell appops set $packageName MANAGE_EXTERNAL_STORAGE allow
if ($LASTEXITCODE -ne 0) {
    throw "appops set MANAGE_EXTERNAL_STORAGE failed with exit code $LASTEXITCODE."
}

$displays = (& adb @adbArgs shell dumpsys display) -join "`n"
if ($LASTEXITCODE -ne 0) {
    throw "Failed to query displays (adb exit code $LASTEXITCODE)."
}

$displayId = 0
if ($displays -match '\bmDisplayId=2\b') {
    $displayId = 2
}

Write-Host "==> Starting PokeSaveManager on display $displayId..."
$launch = @(& adb @adbArgs shell am start -W --display $displayId -n $mainActivity)
$launchExitCode = $LASTEXITCODE
$launch | ForEach-Object { Write-Host $_ }
if ($launchExitCode -ne 0 -or -not ($launch -match '^Status:\s+ok\s*$')) {
    throw "Android did not confirm the launch of $mainActivity (adb exit code $launchExitCode)."
}

$nanoServices = @(& adb @adbArgs shell 'getprop init.svc.gammaos-nano-overlay; getprop init.svc.gammaos-nano')
if ($LASTEXITCODE -ne 0) {
    throw "Failed to query the Nano Launcher state (adb exit code $LASTEXITCODE)."
}
$nanoOverlayRunning = $nanoServices[0] -eq 'running'
if (-not $nanoOverlayRunning -and $nanoServices[1] -eq 'running') {
    throw 'Nano is still running its boot launcher. Open PokeSaveManager from Game > Applications and select Run on Primary Screen in its Options.'
}

$nanoNeedsHandoff = $nanoOverlayRunning
$packagePattern = [regex]::Escape($packageName)
$timeout = [System.Diagnostics.Stopwatch]::StartNew()
do {
    $windowDisplays = (& adb @adbArgs shell dumpsys window displays) -join "`n"
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to query window focus (adb exit code $LASTEXITCODE)."
    }
    $display = $windowDisplays -split '(?m)^[ \t]*Display: mDisplayId=' |
        Where-Object { $_ -match "^$displayId\b" }

    if ($display -match "(?m)^[ \t]*mCurrentFocus=Window\{[^\r\n]*\s$packagePattern/") {
        if ($nanoNeedsHandoff) {
            # Register the app so Nano can restore its home when the activity exits.
            Write-Host '==> Dismissing the Nano Launcher overlay...'
            & adb @adbArgs shell "setprop sys.gammaos.nano.launch_app $packageName && setprop sys.gammaos.nano.app_launched 1 && setprop sys.gammaos.nano.show_overlay 0"
            if ($LASTEXITCODE -ne 0) {
                throw "Failed to hand off from Nano Launcher (adb exit code $LASTEXITCODE)."
            }
            $nanoNeedsHandoff = $false
        }

        $nanoReleased = -not $nanoOverlayRunning -or
            ((& adb @adbArgs shell 'getprop sys.gammaos.nano.show_overlay; getprop sys.gammaos.nano.drop_input') -join ' ') -eq '0 0'
        if ($nanoReleased) {
            $appPid = (& adb @adbArgs shell pidof $packageName) -join ''
            if ($LASTEXITCODE -eq 0 -and $appPid -match '^\d+(?:\s+\d+)*$') {
                Write-Host "==> PokeSaveManager is in the foreground on display $displayId (PID=$appPid)."
                return
            }
        }
    }
    Start-Sleep -Milliseconds 300
} while ($timeout.Elapsed.TotalSeconds -lt 10)

throw "PokeSaveManager was not confirmed in the foreground on display $displayId. Check adb logcat -d -s PokeSaveManager AndroidRuntime."
