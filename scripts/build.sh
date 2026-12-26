#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_UI_LANGUAGE=en-US
config=${1:-Release}
case "$config" in Release|Debug) ;; *) echo "Usage: $0 [Release|Debug]" >&2; exit 2;; esac
export ANDROID_HOME="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}}"
: "${JAVA_HOME:?Set JAVA_HOME to your JDK directory}"
[[ -x "$JAVA_HOME/bin/javac" && -d "$ANDROID_HOME/platforms" ]] || {
    echo "Check JAVA_HOME and ANDROID_HOME." >&2; exit 1;
}
project=src/PokeSaveManager.Android
dotnet build "$project/PokeSaveManager.Android.csproj" -c "$config" -t:SignAndroidPackage
apk="$project/bin/$config/net11.0-android/android-arm64/com.rgds.pokesavemanager-Signed.apk"
python3 -B scripts/rgds.py verify --apk "$apk"
echo "Verified $apk"
