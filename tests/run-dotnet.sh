#!/bin/bash
# Builds the .NET side (XLua.Core and the tools), generates code for the test programs, builds
# them with it, injects hotfix and runs them. Windows x64 only: the tests load the x86_64 native
# library of the Unity package. Needs the .NET SDK.
#
#   tests/run-dotnet.sh            # Release
#   CONFIG=Debug tests/run-dotnet.sh
#
# XLua.Core leaves out run-time code emission, so without generated code CSharpCallLua
# delegates and interfaces do not work. That is why only the GenCode programs are checked.

set -eu
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$HERE/.."
CONFIG="${CONFIG:-Release}"
BIN="bin/$CONFIG/net472"
FAILED=0

build() { dotnet build "$1" -c "$CONFIG" -nologo -v q -clp:NoSummary; }
fail() { echo "FAILED: $*"; FAILED=1; }

echo "=== build: XLua.Core, tools, test programs without generated code"
build "$ROOT/xLua.sln"

GENERATE="$ROOT/src/xLua.Tools.Generate/$BIN/XLuaGenerate.exe"
INJECT="$ROOT/src/xLua.Tools.HotFixInject/$BIN/XLuaHotfixInject.exe"

echo "=== generate"
for t in Tests UnitTests; do
    src="$HERE/xLua.$t/$BIN"
    gen="$HERE/xLua.$t.GenCode/Gen"
    rm -rf "$gen"
    exe=$(ls "$src"/XLua*.exe)
    (cd "$src" && "$GENERATE" "$(basename "$exe")" "$gen/" "$src") | tail -1
done

echo "=== build: test programs with generated code"
build "$HERE/xLua.Gen.Tests/xLua.Gen.Tests.sln"

echo "=== hotfix inject: XLuaTestGenCode"
out="$HERE/xLua.Tests.GenCode/$BIN"
log=$(cd "$out" && "$INJECT" XLuaTestGenCode.exe XLua.Core.dll XLuaTestGenCode.exe "$out/hotfix_id_map.lua.txt" "$out" 2>&1)
echo "$log" | tail -3
# the injector reports errors on its output and still exits with 0
echo "$log" | grep -q "inject finish!" || fail "hotfix inject"

echo "=== run: XLuaTestGenCode"
log=$(cd "$out" && ./XLuaTestGenCode.exe 2>&1) || fail "XLuaTestGenCode exited with $?"
echo "$log"
echo "$log" | grep -q "by gen code: x=3,y=4" || fail "AccessByGenGode did not go through generated code"
[ "$(echo "$log" | grep -c "2 + 4 =6")" = 2 ] || fail "hotfix of Calc.Add and CalcByConfig.Add"
echo "$log" | grep -qi "exception" && fail "XLuaTestGenCode threw"

echo "=== run: XLuaUnitTestGenCode"
out="$HERE/xLua.UnitTests.GenCode/$BIN"
rm -f "$out/ltest_case_failed.txt"
log=$(cd "$out" && ./XLuaUnitTestGenCode.exe 2>&1) || fail "XLuaUnitTestGenCode exited with $?"
echo "$log" | grep -E "PASSED|FAILED|TESTS" | sort | uniq -c
echo "$log" | grep -q "\[  PASSED  \] 273 tests\." || fail "unit tests"

if [ "$FAILED" = 0 ]; then echo "=== all passed"; else echo "=== some checks failed"; exit 1; fi
