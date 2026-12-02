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

if (-not $SkipTests) {
    Write-Host '==> Executando testes unitarios (PokeSaveManager.Core.Tests)...'
    dotnet test $testProject -c $Configuration
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test falhou com codigo $LASTEXITCODE."
    }
}

Write-Host "==> Compilando APK ($Configuration | net11.0-android | android-arm64)..."
dotnet build $androidProject -c $Configuration -f net11.0-android -r android-arm64 -p:AndroidPackageFormat=apk
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build Android falhou com codigo $LASTEXITCODE."
}

$binDir = Join-Path $repoRoot "src\PokeSaveManager.Android\bin\$Configuration\net11.0-android\android-arm64"
$apk = Get-ChildItem -Path $binDir -Filter '*-Signed.apk' -File -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $apk) {
    $apk = Get-ChildItem -Path $binDir -Filter '*.apk' -File -ErrorAction SilentlyContinue | Select-Object -First 1
}
if (-not $apk) {
    throw "APK nao encontrado em '$binDir'."
}

Write-Host "==> APK gerado: $($apk.FullName)"

$adbArgs = @()
if (-not [string]::IsNullOrWhiteSpace($Serial)) {
    $adbArgs = @('-s', $Serial)
}

$deviceState = (& adb @adbArgs get-state 2>&1)
if ($LASTEXITCODE -ne 0 -or ($deviceState -join '') -notmatch 'device') {
    throw "Dispositivo ADB nao conectado ou indisponivel: $deviceState"
}

Write-Host '==> Instalando APK no RGDS via ADB...'
& adb @adbArgs install -r $apk.FullName
if ($LASTEXITCODE -ne 0) {
    throw "adb install falhou com codigo $LASTEXITCODE."
}

Write-Host '==> Concedendo MANAGE_EXTERNAL_STORAGE...'
& adb @adbArgs shell appops set $packageName MANAGE_EXTERNAL_STORAGE allow
if ($LASTEXITCODE -ne 0) {
    throw "appops set MANAGE_EXTERNAL_STORAGE falhou com codigo $LASTEXITCODE."
}

$displays = (& adb @adbArgs shell dumpsys display) -join "`n"
if ($displays -match 'mDisplayId=2') {
    Write-Host '==> Iniciando PokéSaveManager na tela superior (displayId=2)...'
    & adb @adbArgs shell am start --display 2 -n $mainActivity
}
else {
    Write-Host '==> Iniciando PokéSaveManager no display padrao...'
    & adb @adbArgs shell am start -n $mainActivity
}
if ($LASTEXITCODE -ne 0) {
    throw "adb shell am start falhou com codigo $LASTEXITCODE."
}

Start-Sleep -Seconds 2
$appPid = (& adb @adbArgs shell pidof $packageName) -join ''
Write-Host "==> Processo ativo ($packageName): PID=$appPid"
