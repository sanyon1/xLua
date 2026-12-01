#!/bin/bash
# Runs the Unity verification suites against the package in this repository, with one editor.
#
#   [WORK=<dir>] [UNITY=<Unity.exe>] [FRESH=1] ./run.sh [hotfix] [unit] [consumer]
#
# Without arguments all three suites run. Each suite works on its own project in
# WORK/<editor version>/<suite>, so the repository's Unity project is never opened or modified.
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

# <target dir> [extra excludes]: the repository's Unity project without generated code
sync_project() {
    local target="$1"; shift
    mkdir -p "$target"
    mirror "$UNITY_PROJECT/Assets" "$target/Assets" \
        "$UNITY_PROJECT/Assets/xLua/Gen" "$UNITY_PROJECT/Assets/xLua/Gen.meta" "$@" &&
    mirror "$UNITY_PROJECT/Packages" "$target/Packages" &&
    mirror "$UNITY_PROJECT/ProjectSettings" "$target/ProjectSettings"
}

FAILED_SUITES=""
fail() { echo "FAIL: $*"; SUITE_OK=0; }
# <name> <command...>: runs a step and fails the suite when it exits with non-zero
step() { local name="$1"; shift; "$@"; local rc=$?; echo "$name exit=$rc"; [ $rc = 0 ] || fail "$name exited with $rc"; }
# <log> <line>: fails the suite unless the log has the line
expect() { grep -qF -- "$2" "$1" 2>/dev/null || fail "$(basename "$(dirname "$1")")/$(basename "$1") has no \"$2\""; }

errors() { grep -h "error CS" "$@" 2>/dev/null | sed 's/^.*Assets/Assets/' | sort -u | cut -c1-220 | head -12; }

hotfix() {
    local P="$ROOT/hotfix"
    drop_cache_if_moved "$P"
    echo "=== hotfix: injection, hotfix calls and generated code spread over two assemblies"
    # the unit tests only compile in the editor, so they are left out
    sync_project "$P" "$UNITY_PROJECT/Assets/Tests" "$UNITY_PROJECT/Assets/Tests.meta" \
        "$P/Assets/HotfixSmoke" "$P/Assets/HotfixSmoke.meta" "$P/Assets/HfAsm" "$P/Assets/HfAsm.meta" \
        "$P/Assets/Editor" "$P/Assets/Editor.meta" || return
    rm -rf "$P/Tools"     # the package injects by itself; no injector is installed in the project
    put "$HERE/hotfix/"*.cs "$P/Assets/HotfixSmoke"
    put "$HERE/hotfix/Editor/"*.cs "$P/Assets/Editor"
    mirror "$HERE/hotfix/HfAsm" "$P/Assets/HfAsm" "$P/Assets/HfAsm/XLuaGen" "$P/Assets/HfAsm/XLuaGen.meta" || return
    # generated code and results of the previous run
    rm -rf "$P/Assets/HfAsm/XLuaGen" "$P/Assets/HfAsm/XLuaGen.meta" "$P/Build/hf" "$P"/*.log

    step define batch "$P" HotfixRunner.SetDefine "$P/define.log"
    step gen batch "$P" HotfixRunner.Gen "$P/gen.log"
    step "editor run" timeout 600 "$UNITY" -batchmode -projectPath "$P" -executeMethod HotfixRunner.Run -logFile "$P/test.log"
    step "il2cpp build" batch "$P" HotfixBuild.Il2cpp "$P/build.log"
    (cd "$P/Build/hf" 2>/dev/null && timeout 60 ./hf.exe -batchmode -nographics -logFile player.log > /dev/null 2>&1)

    errors "$P/define.log" "$P/gen.log" "$P/test.log" "$P/build.log"
    echo "-- generated into:"; find "$P/Assets" -name XLuaGenAutoRegister.cs | sed "s#$P/##"
    echo "-- editor"; grep -h "TEST.*\(FAIL\|SUMMARY\|gen assemblies\)\|inject finish" "$P/test.log" | sed 's/^.*ScriptAssemblies.//' | sort -u | cut -c1-200
    echo "-- il2cpp player"; grep -h "BUILD_RESULT" "$P/build.log" | sort -u; grep -h "TEST.*\(FAIL\|SUMMARY\|gen assemblies\)" "$P/Build/hf/player.log" 2>/dev/null | sort -u | cut -c1-200
    for log in "$P/test.log" "$P/Build/hf/player.log"; do
        expect "$log" "HOTFIXTEST SUMMARY"; expect "$log" "MULTITEST SUMMARY"
        grep -h "TEST SUMMARY" "$log" 2>/dev/null | grep -qv " fail=0" && fail "$(basename "$log") reports failures"
    done
    # IntKey is not supported any more: the weaver says so when it injects HfIntKey in the default mode
    grep -qF "HfIntKey: HotfixFlag.IntKey is no longer supported" "$P"/*.log || fail "no warning about HotfixFlag.IntKey"
    # a [Hotfix] list only applies to its own assembly: the weaver warns about one in an Editor folder
    grep -qF "HotfixListInEditor.hotfix lists HfTarget of assembly Assembly-CSharp" "$P"/*.log || fail "no warning about the [Hotfix] list in an Editor folder"
}

unit() {
    local P="$ROOT/unit"
    drop_cache_if_moved "$P"
    local T="$UNITY_PROJECT/Assets/Tests/UnitTest"
    echo "=== unit: the xLua unit tests with generated code, in editor play mode"
    # the tests expect to sit directly under Assets
    sync_project "$P" "$T/xLuaTest" "$T/xLuaTest.meta" "$T/StreamingAssets" "$T/StreamingAssets.meta" \
        "$P/Assets/xLuaTest" "$P/Assets/xLuaTest.meta" "$P/Assets/StreamingAssets" "$P/Assets/StreamingAssets.meta" \
        "$P/Assets/Editor" "$P/Assets/Editor.meta" || return
    # this also deletes the result files of the previous run
    mirror "$T/xLuaTest" "$P/Assets/xLuaTest" || return
    mirror "$T/StreamingAssets" "$P/Assets/StreamingAssets" || return
    put "$T/xLuaTest.meta" "$T/StreamingAssets.meta" "$P/Assets"
    put "$HERE/unit/Editor/"*.cs "$P/Assets/Editor"
    rm -f "$P"/*.log

    step gen batch "$P" RunXLuaTests.Gen "$P/gen.log"
    step "editor run" timeout 600 "$UNITY" -batchmode -projectPath "$P" -executeMethod RunXLuaTests.Run -logFile "$P/test.log"

    errors "$P/gen.log" "$P/test.log"
    grep -h "XLUATEST gen_flag\|PASSED  \]\|FAILED  \]" "$P/test.log" | sort | uniq -c | cut -c1-120
    for f in ltest_case_list.txt ltest_case_failed.txt; do
        [ -f "$P/Assets/xLuaTest/$f" ] && echo "$f: $(wc -l < "$P/Assets/xLuaTest/$f") lines"
    done
    [ "$(grep -cF "[  PASSED  ] 273 tests." "$P/test.log" 2>/dev/null)" -ge 2 ] || fail "test.log does not report 273 passed tests twice"
    [ -f "$P/Assets/xLuaTest/ltest_case_failed.txt" ] && [ ! -s "$P/Assets/xLuaTest/ltest_case_failed.txt" ] || fail "ltest_case_failed.txt is missing or not empty"
}

consumer() {
    local P="$ROOT/consumer"
    drop_cache_if_moved "$P"
    echo "=== consumer: a project that installs the package, three assemblies, IL2CPP player"
    mkdir -p "$P/Packages" "$P/ProjectSettings"
    # generated code goes away with this, the scene the build makes is kept
    mirror "$HERE/consumer/Assets" "$P/Assets" "$P/Assets/Main.unity" "$P/Assets/Main.unity.meta" || return
    local manifest
    manifest=$(cat <<EOF
{
  "dependencies": {
    "com.sanyoni.xlua": "file:$(cygpath -m "$REPO" 2>/dev/null || echo "$REPO")/src/xLua.Unity/Assets/xLua",
    "com.unity.modules.jsonserialize": "1.0.0"
  }
}
EOF
)
    [ "$(cat "$P/Packages/manifest.json" 2>/dev/null)" = "$manifest" ] || echo "$manifest" > "$P/Packages/manifest.json"
    rm -rf "$P/Build/WinIl2cpp" "$P"/*.log

    step gen batch "$P" Build.Gen "$P/gen.log"
    step "il2cpp build" batch "$P" BuildIl2cpp.Win "$P/build.log" -buildTarget StandaloneWindows64
    (cd "$P/Build/WinIl2cpp" 2>/dev/null && timeout 120 ./smoke.exe -batchmode -nographics -logFile player.log > /dev/null 2>&1)

    errors "$P/gen.log" "$P/build.log"
    echo "-- generated into:"; find "$P/Assets" -name XLuaGenAutoRegister.cs | sed "s#$P/##"
    grep -h "BUILD_RESULT" "$P/build.log" | sort -u
    cat "$P/Build/WinIl2cpp/smoke.txt" 2>/dev/null || echo "no smoke.txt: the player did not finish"
    [ "$(tr -d "\r" < "$P/Build/WinIl2cpp/smoke.txt" 2>/dev/null | grep -v '^$' | tail -n 1)" = "result=OK" ] || fail "smoke.txt does not end with result=OK"
}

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
