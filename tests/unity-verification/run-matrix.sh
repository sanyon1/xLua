#!/bin/bash
# Runs run.sh with several Unity editors, one after the other, and prints a table of the results.
#
#   [WORK=<dir>] [SUITES="hotfix unit consumer"] [PLATFORMS="editor ..."] [FRESH=1] ./run-matrix.sh [version ...]
#
# Without versions, the verified editors run: the oldest supported one and Unity 6 (VERIFIED
# below). The editors are looked up in HUB_EDITORS (default: C:\Program Files\Unity\Hub\Editor).
# Each editor keeps its projects in WORK/<version>, and the output of each run goes to
# WORK/<version>/run.log.

set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
WORK="${WORK:-$(dirname "$REPO")/$(basename "$REPO").verification}"
HUB_EDITORS="${HUB_EDITORS:-/c/Program Files/Unity/Hub/Editor}"
SUITES="${SUITES:-hotfix unit consumer}"
VERIFIED="2022.3.0f1 6000.0.23f1"

VERSIONS="${*:-$VERIFIED}"
echo "=== editors: $VERSIONS"
echo "=== suites:  $SUITES"

declare -A RESULT
ANY_FAILED=0
for v in $VERSIONS; do
    mkdir -p "$WORK/$v"
    log="$WORK/$v/run.log"
    echo
    echo "##### Unity $v (log: $log)"
    # shellcheck disable=SC2086
    WORK="$WORK" UNITY="$HUB_EDITORS/$v/Editor/Unity.exe" UNITY_VERSION="$v" "$HERE/run.sh" $SUITES 2>&1 | tee "$log"
    failed=$(grep -h "^=== failed:" "$log" | tail -n 1 | sed 's/^=== failed://')
    grep -q "^=== \(all passed\|failed\)" "$log" || { failed="$SUITES"; echo "run.sh did not finish"; }
    for s in $SUITES; do
        case " $failed " in
            *" $s "*) RESULT[$v,$s]=FAIL; ANY_FAILED=1 ;;
            *) RESULT[$v,$s]=pass ;;
        esac
    done
done

echo
echo "##### results"
printf '%-14s' "editor"; for s in $SUITES; do printf '%-10s' "$s"; done; echo
for v in $VERSIONS; do
    printf '%-14s' "$v"; for s in $SUITES; do printf '%-10s' "${RESULT[$v,$s]}"; done; echo
done
exit $ANY_FAILED
