#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
action=${1:-status}
if (($#)); then shift; fi
if (($#)) && [[ $# != 2 || $1 != --serial ]]; then
    echo "Expected --serial SERIAL" >&2
    exit 2
fi
case "$action" in
    install)
        ./scripts/test.sh
        ./scripts/build.sh
        apk=src/PokeSaveManager.Android/bin/Release/net11.0-android/android-arm64/com.rgds.pokesavemanager-Signed.apk
        exec python3 -B scripts/rgds.py install --apk "$apk" "$@"
        ;;
    status|grant) exec python3 -B scripts/rgds.py "$action" "$@" ;;
    *) echo "Usage: $0 [status|install|grant] [--serial SERIAL]" >&2; exit 2 ;;
esac
