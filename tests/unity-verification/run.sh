#!/bin/bash
# Runs the Unity verification suites against the package in this repository, with one editor.
#
#   [WORK=<dir>] [UNITY=<Unity.exe>] [PLATFORMS="editor winil2cpp ..."] [FRESH=1] ./run.sh [hotfix] [unit] [consumer]
#
# Without arguments all three suites run. Each suite works on its own project in
# WORK/<editor version>/<suite>, which installs the package of this repository by path the way a
# user does, so the repository's Unity project is never opened or modified. Each suite runs its
# checks on the platforms in PLATFORMS (default: all of editor winmono winil2cpp android webgl).
# WORK defaults to a folder next to the repository (<repository>.verification), the same for
# every session. The projects are kept between runs and only files that changed are copied into
# them, so their Library (imported assets, compiled scripts, the IL2CPP build cache) is reused. FRESH=1 deletes
# them first. run-matrix.sh runs this for several editors. See README.md.

set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
UNITY_PROJECT="$REPO/src/xLua.Unity"
# Next to the repository, outside it: the same place for every session, so the projects are reused.
WORK="${WORK:-$(dirname "$REPO")/$(basename "$REPO").verification}"
UNITY="${UNITY:-/c/Program Files/Unity/Hub/Editor/2022.3.0f1/Editor/Unity.exe}"
# .../Hub/Editor/<version>/Editor/Unity.exe
UNITY_VERSION="${UNITY_VERSION:-$(basename "$(dirname "$(dirname "$UNITY")")")}"
SUITES="${*:-hotfix unit consumer}"
PLATFORMS="${PLATFORMS:-editor winmono winil2cpp android webgl}"
ROOT="$WORK/$UNITY_VERSION"

[ -x "$UNITY" ] || { echo "FAIL: no editor at $UNITY"; echo "=== failed: $SUITES"; exit 1; }
mkdir -p "$WORK"

# One run per editor at a time: two runs on the same projects would break each other. A lock whose
# owner is gone (killed run) is taken over.
LOCK="$WORK/$UNITY_VERSION.lock"
if ! mkdir "$LOCK" 2>/dev/null; then
    owner=$(cat "$LOCK/pid" 2>/dev/null)
    if [ -n "$owner" ] && kill -0 "$owner" 2>/dev/null; then
        echo "FAIL: another run (pid $owner) is using $ROOT"; echo "=== failed: $SUITES"; exit 1
    fi
    echo "-- taking over the lock of a run that is gone (pid ${owner:-?})"
fi
echo $$ > "$LOCK/pid"
trap 'rm -rf "$LOCK"' EXIT

[ "${FRESH:-0}" = 1 ] && rm -rf "${ROOT:?}"
mkdir -p "$ROOT"
echo "=== Unity $UNITY_VERSION, projects in $ROOT"

batch() { # <project> <method> <log> [extra args]
    local project="$1" method="$2" log="$3"; shift 3
    "$UNITY" -batchmode -quit -nographics -projectPath "$project" -executeMethod "$method" -logFile "$log" "$@"
}

# <src dir> <dst dir> [exclude...]: makes dst a copy of src, copying only files that changed and
# keeping their modification times, so Unity does not import them again. An exclude is a full path
# of a directory or file, in src (not copied) or in dst (not deleted).
mirror() {
    local src="$1" dst="$2"; shift 2
    local xd=() xf=() p
    for p in "$@"; do
        case "$p" in
            *.meta|*.unity|*.asset|*.txt) xf+=("$(cygpath -w "$p")") ;;
            *) xd+=("$(cygpath -w "$p")") ;;
        esac
    done
    MSYS2_ARG_CONV_EXCL='*' robocopy "$(cygpath -w "$src")" "$(cygpath -w "$dst")" /MIR /NJH /NJS /NFL /NDL /NP /R:2 /W:1 \
        ${xd:+/XD "${xd[@]}"} ${xf:+/XF "${xf[@]}"} > /dev/null
    [ $? -lt 8 ] || { fail "copying $src"; return 1; }
}

# <files...> <dst dir>: copies loose files, keeping their modification times
put() { local dst="${*: -1}"; mkdir -p "$dst"; cp -p "${@:1:$#-1}" "$dst/"; }

# <project>: the IL2CPP build cache in Library/Bee holds absolute paths and breaks the build once
# the project is somewhere else, so it is dropped when the project moved since the last run.
drop_cache_if_moved() {
    local p="$1" mark="$1/Library/verification-path"
    if [ -f "$mark" ] && [ "$(cat "$mark")" != "$p" ]; then
        echo "-- the project moved from $(cat "$mark"), dropping Library/Bee"
        rm -rf "$p/Library/Bee"
    fi
    mkdir -p "$p/Library"
    echo "$p" > "$mark"
}

FAILED_SUITES=""
fail() { echo "FAIL: $*"; SUITE_OK=0; }
# <name> <command...>: runs a step and fails the suite when it exits with non-zero
step() { local name="$1"; shift; "$@"; local rc=$?; echo "$name exit=$rc"; [ $rc = 0 ] || fail "$name exited with $rc"; }
# <log> <line>: fails the suite unless the log has the line
expect() { grep -qF -- "$2" "$1" 2>/dev/null || fail "$(basename "$(dirname "$1")")/$(basename "$1") has no \"$2\""; }

# <logs...>: the compile errors in the logs. Files that "could not be found" (CS2001, CS0006) are
# left out: Unity first compiles with the build graph of the previous run, which still lists the
# generated code deleted since, then makes a new graph and compiles again.
errors() {
    grep -h "error CS" "$@" 2>/dev/null | grep -v "error CS\(2001\|0006\):.*could not be found" \
        | sed 's/^.*Assets/Assets/' | sort -u | cut -c1-220 | head -12
}

# <project>: makes project one that installs the package of this repository by path, the way a user
# does. A project of the earlier layout, a copy of the repository's Unity project with the package
# in Assets/xLua (not Assets/XLua/Gen, the generated code: the file system ignores case), is
# deleted first.
package_project() {
    local P="$1"
    if [ -f "$P/Assets/xLua/package.json" ]; then
        echo "-- $P is a copy of the repository's project, starting it over"
        rm -rf "${P:?}"
    fi
    mkdir -p "$P/Packages"
    local manifest
    manifest=$(printf '{\n  "dependencies": {\n    "com.sanyoni.xlua": "file:%s/src/xLua.Unity/Assets/xLua",\n    "com.unity.modules.jsonserialize": "1.0.0"\n  }\n}' \
        "$(cygpath -m "$REPO" 2>/dev/null || echo "$REPO")")
    [ "$(cat "$P/Packages/manifest.json" 2>/dev/null)" = "$manifest" ] || echo "$manifest" > "$P/Packages/manifest.json"
}

# <suite>: runs <suite>_<platform> for each platform in PLATFORMS the suite has checks for
platforms() {
    local suite="$1" pf
    for pf in $PLATFORMS; do
        if declare -F "${suite}_$pf" > /dev/null; then
            echo "--- $suite on $pf"
            "${suite}_$pf"
        else
            echo "--- $suite on $pf: no checks"
        fi
    done
}

# <project> <build method> <name> <exe> <seconds>: builds a Windows player into Build/<name> with
# the build method, then runs it for at most seconds; its log goes to Build/<name>/player.log.
win_player() {
    local P="$1" method="$2" name="$3" exe="$4" seconds="$5"
    step "$name build" batch "$P" "$method" "$P/build-$name.log" -buildTarget StandaloneWindows64
    errors "$P/build-$name.log"; grep -h "BUILD_RESULT" "$P/build-$name.log" | sort -u
    (cd "$P/Build/$name" 2>/dev/null && timeout "$seconds" "./$exe" -batchmode -nographics -logFile player.log > /dev/null 2>&1)
}

# The adb of the editor's Android module.
ADB="$(dirname "$UNITY")/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"

# <project> <build method> <apk> <application id> <seconds> <line...>: builds an Android player
# with the build method, installs it on the connected device and starts it, then waits at most
# seconds until its log has every line; the log goes to Build/Android/player.log. Without a device
# the player is only built, the check is skipped (it fails with REQUIRE_ANDROID=1), and it
# returns 1 so the caller does not look at the log.
android_player() {
    local P="$1" method="$2" apk="$3" id="$4" seconds="$5"; shift 5
    local log="$P/Build/Android/player.log"
    step "Android build" batch "$P" "$method" "$P/build-Android.log" -buildTarget Android
    errors "$P/build-Android.log"; grep -h "BUILD_RESULT" "$P/build-Android.log" | sort -u
    if [ "$("$ADB" devices 2>/dev/null | tr -d '\r' | awk 'NR > 1 && $2 == "device"' | wc -l)" = 0 ]; then
        if [ "${REQUIRE_ANDROID:-0}" = 1 ]; then fail "no Android device"; else echo "SKIP: no Android device, the player was only built"; fi
        return 1
    fi
    "$ADB" install -r "$P/Build/Android/$apk" > /dev/null 2>&1 \
        || { "$ADB" uninstall "$id" > /dev/null 2>&1; "$ADB" install "$P/Build/Android/$apk" > /dev/null; } \
        || { fail "could not install $apk"; return 1; }
    "$ADB" shell am force-stop "$id"
    "$ADB" logcat -G 16M > /dev/null 2>&1
    "$ADB" logcat -c
    "$ADB" shell monkey -p "$id" -c android.intent.category.LAUNCHER 1 > /dev/null 2>&1
    local waited=0 line missing
    while :; do
        "$ADB" logcat -d -s Unity > "$log" 2>/dev/null
        missing=0
        for line in "$@"; do grep -qF -- "$line" "$log" || missing=1; done
        [ $missing = 0 ] && break
        [ $waited -ge "$seconds" ] && { echo "-- gave up waiting for the player after ${seconds}s"; break; }
        sleep 3; waited=$((waited + 3))
    done
    "$ADB" shell am force-stop "$id"
    return 0
}

# <log>: the results of the hotfix suite (hotfix, several assemblies, the other features) in a log
# of the editor or a player
hotfix_results() {
    local log="$1"
    grep -h "TEST.*\(FAIL\|skip\|SUMMARY\|gen assemblies\|gc counter\)" "$log" 2>/dev/null | sed 's/^.*ScriptAssemblies.//' | sort -u | cut -c1-200
    expect "$log" "HOTFIXTEST SUMMARY"; expect "$log" "MULTITEST SUMMARY"; expect "$log" "FEATURETEST SUMMARY"
    grep -h "TEST SUMMARY" "$log" 2>/dev/null | grep -qv " fail=0" && fail "$(basename "$log") reports failures"
}

hotfix() {
    local P="$ROOT/hotfix"
    package_project "$P"
    drop_cache_if_moved "$P"
    echo "=== hotfix: hotfix, generated code spread over two assemblies and the other features (tests/FEATURES.md), HOTFIX_ENABLE defined"
    # code generated by the old generator goes away with this, the scene the build makes is kept
    mirror "$HERE/hotfix/Assets" "$P/Assets" "$P/Assets/HotfixMain.unity" "$P/Assets/HotfixMain.unity.meta" || return
    rm -rf "$P/Build" "$P"/*.log

    step define batch "$P" HotfixRunner.SetDefine "$P/define.log"
    errors "$P/define.log"
    platforms hotfix

    # IntKey is not supported any more: the weaver says so when it injects HfIntKey in the default mode
    grep -qF "HfIntKey: HotfixFlag.IntKey is no longer supported" "$P"/*.log || fail "no warning about HotfixFlag.IntKey"
    # [assembly: Hotfix] only applies to its own assembly: the weaver warns about the Editor assembly naming a runtime type
    grep -qF "[assembly: Hotfix] of Assembly-CSharp-Editor names HfTarget of assembly Assembly-CSharp" "$P"/*.log || fail "no warning about [assembly: Hotfix] of the Editor assembly"
}

# Nothing is injected by the suite: the package's IL post processor weaves while compiling.
hotfix_editor() {
    local P="$ROOT/hotfix"
    # the .lua importer, on files the check makes and deletes again
    step import batch "$P" ImportCheck.Run "$P/import.log"
    grep -h "IMPORTTEST" "$P/import.log" | sort -u
    expect "$P/import.log" "IMPORTTEST SUMMARY"
    grep -h "IMPORTTEST SUMMARY" "$P/import.log" | grep -qv " fail=0" && fail "import.log reports failures"
    step "editor run" timeout 600 "$UNITY" -batchmode -projectPath "$P" -executeMethod HotfixRunner.Run -logFile "$P/test.log"
    errors "$P/test.log"
    hotfix_results "$P/test.log"
}

hotfix_winmono() {
    win_player "$ROOT/hotfix" HotfixBuild.Mono WinMono hf.exe 60
    hotfix_results "$ROOT/hotfix/Build/WinMono/player.log"
}

hotfix_winil2cpp() {
    win_player "$ROOT/hotfix" HotfixBuild.Il2cpp WinIl2cpp hf.exe 60
    hotfix_results "$ROOT/hotfix/Build/WinIl2cpp/player.log"
}

hotfix_android() {
    android_player "$ROOT/hotfix" HotfixBuild.Android hf.apk com.sanyoni.xluaverify.hotfix 120 \
        "HOTFIXTEST SUMMARY" "MULTITEST SUMMARY" "FEATURETEST SUMMARY" || return
    hotfix_results "$ROOT/hotfix/Build/Android/player.log"
}

unit() {
    local P="$ROOT/unit"
    local T="$UNITY_PROJECT/Assets/Tests/UnitTest"
    package_project "$P"
    drop_cache_if_moved "$P"
    echo "=== unit: the xLua unit tests with generated code"
    # the tests expect to sit directly under Assets; code generated by the old generator goes away with this
    mirror "$HERE/unit/Assets" "$P/Assets" "$P/Assets/xLuaTest" "$P/Assets/xLuaTest.meta" \
        "$P/Assets/StreamingAssets" "$P/Assets/StreamingAssets.meta" || return
    # this also deletes the result files of the previous run
    mirror "$T/xLuaTest" "$P/Assets/xLuaTest" || return
    mirror "$T/StreamingAssets" "$P/Assets/StreamingAssets" || return
    put "$T/xLuaTest.meta" "$T/StreamingAssets.meta" "$P/Assets"
    rm -rf "$P/Build" "$P"/*.log

    platforms unit
}

unit_editor() {
    local P="$ROOT/unit"
    step "editor run" timeout 600 "$UNITY" -batchmode -projectPath "$P" -executeMethod RunXLuaTests.Run -logFile "$P/test.log"
    errors "$P/test.log"
    grep -h "XLUATEST gen_flag\|PASSED  \]\|FAILED  \]" "$P/test.log" | sort | uniq -c | cut -c1-120
    for f in ltest_case_list.txt ltest_case_failed.txt; do
        [ -f "$P/Assets/xLuaTest/$f" ] && echo "$f: $(wc -l < "$P/Assets/xLuaTest/$f") lines"
    done
    [ "$(grep -cF "[  PASSED  ] 273 tests." "$P/test.log" 2>/dev/null)" -ge 2 ] || fail "test.log does not report 273 passed tests twice"
    [ -f "$P/Assets/xLuaTest/ltest_case_failed.txt" ] && [ ! -s "$P/Assets/xLuaTest/ltest_case_failed.txt" ] || fail "ltest_case_failed.txt is missing or not empty"
}

# <log>: the unit test results in the log of a player, which runs the tests twice like the editor
unit_results() {
    local log="$1"
    grep -h "PASSED  \]\|FAILED  \]\|XLUATEST player done" "$log" 2>/dev/null | sed 's/^.*\(\[  \)/\1/' | sort | uniq -c | cut -c1-120
    [ "$(grep -cF "[  PASSED  ] 273 tests." "$log" 2>/dev/null)" -ge 2 ] || fail "$(basename "$(dirname "$log")")/player.log does not report 273 passed tests twice"
    grep -qF "FAILED  ]" "$log" 2>/dev/null && fail "$(basename "$(dirname "$log")")/player.log reports failed tests"
    expect "$log" "XLUATEST player done"
}

unit_winmono() {
    win_player "$ROOT/unit" UnitBuild.WinMono WinMono unit.exe 120
    unit_results "$ROOT/unit/Build/WinMono/player.log"
}

unit_winil2cpp() {
    win_player "$ROOT/unit" UnitBuild.WinIl2cpp WinIl2cpp unit.exe 120
    unit_results "$ROOT/unit/Build/WinIl2cpp/player.log"
}

unit_android() {
    android_player "$ROOT/unit" UnitBuild.Android unit.apk com.sanyoni.xluaverify.unit 300 \
        "XLUATEST player done" || return
    unit_results "$ROOT/unit/Build/Android/player.log"
}

consumer() {
    local P="$ROOT/consumer"
    package_project "$P"
    drop_cache_if_moved "$P"
    echo "=== consumer: three assemblies, registration before the first LuaEnv, high stripping"
    # code generated by the old generator goes away with this, the scene the build makes is kept
    mirror "$HERE/consumer/Assets" "$P/Assets" "$P/Assets/Main.unity" "$P/Assets/Main.unity.meta" || return
    rm -rf "$P/Build" "$P"/*.log

    # the code is generated while the assemblies compile: the editor sees one registered per assembly
    step compile batch "$P" Build.CheckEditor "$P/compile.log"
    errors "$P/compile.log"
    grep -h "GEN_FLAG_IN_EDITOR" "$P/compile.log" | sort -u
    expect "$P/compile.log" "GEN_FLAG_IN_EDITOR=True asm=3"
    platforms consumer
}

# <dir>: the smoke result the consumer player wrote into dir
consumer_results() {
    cat "$1/smoke.txt" 2>/dev/null || echo "no smoke.txt: the player did not finish"
    [ "$(tr -d "\r" < "$1/smoke.txt" 2>/dev/null | grep -v '^$' | tail -n 1)" = "result=OK" ] || fail "$(basename "$1")/smoke.txt does not end with result=OK"
}

consumer_winmono() {
    win_player "$ROOT/consumer" Build.Win WinMono smoke.exe 120
    consumer_results "$ROOT/consumer/Build/WinMono"
}

consumer_winil2cpp() {
    win_player "$ROOT/consumer" BuildIl2cpp.Win WinIl2cpp smoke.exe 120
    consumer_results "$ROOT/consumer/Build/WinIl2cpp"
}

# <log>: the smoke result in the log of a player that has no folder of its own to write to
consumer_log_results() {
    grep -h "^\(.*: \)\?[a-z_]*=" "$1" 2>/dev/null | sed 's/^.*Unity *: //' | grep -v "^$" | sort -u | cut -c1-160
    grep -q "result=OK" "$1" 2>/dev/null || fail "$(basename "$(dirname "$1")")/player.log has no result=OK"
}

consumer_android() {
    android_player "$ROOT/consumer" Build.Android smoke.apk com.sanyoni.xluasmoke 120 "result=" || return
    consumer_log_results "$ROOT/consumer/Build/Android/player.log"
}

for pf in $PLATFORMS; do
    case "$pf" in
        editor|winmono|winil2cpp|android|webgl) ;;
        *) echo "FAIL: unknown platform: $pf"; echo "=== failed: $SUITES"; exit 1 ;;
    esac
done
echo "=== platforms: $PLATFORMS"

for suite in $SUITES; do
    SUITE_OK=1
    start=$SECONDS
    case "$suite" in
        hotfix|unit|consumer) "$suite" ;;
        *) fail "unknown suite: $suite" ;;
    esac
    echo "-- $suite took $(( (SECONDS - start) / 60 ))m$(( (SECONDS - start) % 60 ))s"
    [ $SUITE_OK = 1 ] || FAILED_SUITES="$FAILED_SUITES $suite"
done

if [ -z "$FAILED_SUITES" ]; then echo "=== all passed: $SUITES"; exit 0; fi
echo "=== failed:$FAILED_SUITES"
exit 1
