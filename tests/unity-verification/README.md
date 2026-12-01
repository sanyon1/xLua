# Unity verification

Batch-mode checks that the package works in real Unity projects: code generation, hotfix
injection, generated code spread over several assemblies, and players.

Nothing here opens the repository's own Unity project. Each suite works on its own project in a
scratch directory, which installs the package of this repository by path in
`Packages/manifest.json` (`file:.../src/xLua.Unity/Assets/xLua`), the way a user does, and runs
Unity on that.

## Running

From Git Bash:

```
./run.sh                        # all suites, one editor
./run.sh hotfix unit            # only some
./run-matrix.sh                 # all suites, the verified editors
./run-matrix.sh 6000.6.5f1      # other editors
SUITES=unit ./run-matrix.sh
PLATFORMS="editor winil2cpp" ./run.sh   # only some platforms
```

Each suite runs its checks on the platforms in `PLATFORMS`: `editor` (play mode), `winmono`,
`winil2cpp` (Windows players), `android` (a device) and `webgl`. Without it, all of them run. A
suite prints `no checks` for a platform it has nothing for.

The package is verified with **2022.3.0f1**, the oldest supported editor, and **6000.0.23f1**.
`run.sh` uses the editor in `UNITY` (default: 2022.3.0f1) for every suite. `run-matrix.sh` runs
it for those two editors, or for the versions given, one after the other, and prints a table of
the results. The editors are looked up under the Unity Hub (`HUB_EDITORS`, default
`C:\Program Files\Unity\Hub\Editor`). Every editor needs the Windows IL2CPP module, and IL2CPP needs Visual
Studio with the "Desktop development with C++" workload and a Windows SDK.

The projects live in `WORK/<editor version>/<suite>` and are kept between runs. `WORK` defaults
to a folder next to the repository, outside it: `<repository>.verification` (for
`UnityProjects\xLua` that is `UnityProjects\xLua.verification`). It is the same for every
session, so a new session reuses what an earlier one built. Only one run per editor can use it at
a time; a second one stops with `FAIL: another run ... is using`. Each run copies
only the files that changed into them (with `robocopy`, keeping modification times), so Unity
does not import everything again and the IL2CPP build cache in `Library/Bee` is reused.
Generated code, logs and built players of the previous run are deleted first. `FRESH=1` deletes
the projects of that editor and starts over. A project of the earlier layout (a copy of the
repository's project, with the package in `Assets/xLua`) is deleted and made again. The first
run of an editor takes roughly half an hour; later runs are faster.

Each suite is checked against the "Passes when" column below. `run.sh` prints `FAIL:` with the
reason for every check that does not hold and exits with 1 when a suite failed; `run-matrix.sh`
exits with 1 when any editor had a failed suite.

## Suites

| Suite | What it does | Passes when |
|---|---|---|
| `hotfix` | `hotfix/Assets` with a second assembly `HfAsm`. Defines `HOTFIX_ENABLE`, generates, then runs on each platform. | `HOTFIXTEST SUMMARY`, `MULTITEST SUMMARY` and `FEATURETEST SUMMARY` all report `fail=0` on every platform, in the editor also `IMPORTTEST SUMMARY`, and the weaver printed the two expected warnings (below). |
| `unit` | `unit/Assets` with the xLua unit tests of the repository where they expect to be (directly under `Assets`). Generates, then runs them on each platform. | `[  PASSED  ] 273 tests.` appears twice and no test failed; in the editor also `ltest_case_failed.txt` has 0 lines. |
| `consumer` | `consumer/Assets`: types in three assemblies (`Game`, `Game2`, Assembly-CSharp). Generates, then builds and runs a player on each platform. | The player's result ends with `result=OK`. |

What each platform checks so far:

| Suite | `editor` | `winmono` | `winil2cpp` | `android` | `webgl` |
|---|---|---|---|---|---|
| `hotfix` | play mode, the `.lua` importer | player | player | player on a device | - |
| `unit` | play mode | player | player | player on a device | - |
| `consumer` | - | player | player | player on a device | - |

Players are built with the highest managed stripping level. The hotfix and unit suites keep their
own test code with a `link.xml`, since Lua reaches parts of it by reflection.

## What the tests cover

`tests/FEATURES.md` lists the features of the package and which check covers each.

- `hotfix/Assets/HotfixSmoke.cs`: replacing instance and static methods, struct arguments,
  properties, `out`/`ref`, generic classes, removing a patch, constructors, operators, events,
  methods returning `IEnumerator` (`util.cs_generator`), `async` methods, a type marked with the
  no-longer-supported `HotfixFlag.IntKey` (injected in the default mode), and a delegate type
  that was not generated but shares a signature with one that was.
- `hotfix/Assets/MultiAsmSmoke.cs` with `hotfix/Assets/HfAsm`: generated code in two assemblies,
  a value type and an enum of one assembly used by wraps in the other, and hotfix in both
  assemblies.
- `hotfix/Assets/FeatureSmoke.cs`: the Lua modules xLua ships (`xlua.util`, `xlua.perf.*`) found
  without a loader, `SignatureLoader` taking signed code and refusing changed code, `[GCOptimize]`
  structs passed between C# and Lua without managed allocations, luasocket over the loopback
  (not on WebGL), and a coroutine written in Lua run by a `MonoBehaviour`.
- `hotfix/Assets/Editor/ImportCheck.cs` (editor only): `.lua` files imported as text assets, a
  binary one refused.
- `hotfix/Assets/Editor/HotfixListInEditor.cs`: a `[Hotfix]` list in an Editor folder naming a
  runtime type. The weaver must warn that it does not apply. It must also warn that
  `HotfixFlag.IntKey` is no longer supported.
- `consumer/`: registration before the first `LuaEnv`, high managed stripping, and value types
  crossing three assemblies.

The sources of `hotfix/Assets` (but `Editor`) build for .NET as well, unchanged:
`tests/xLua.Tests.Features` compiles them with `HfAsm` as a library, and `tests/run-dotnet.sh`
runs them, so .NET is checked for the same things (but what needs Unity).

## Hotfix injection

Nothing is injected by the suite. The package's IL post processor (`Editor/CodeGen`,
assembly `Unity.XLua.CodeGen`) weaves every assembly Unity compiles when `HOTFIX_ENABLE` is
defined, so `hotfix` checks that play mode and the player behave the same without any injection
step or injector installed in the project.

The same checks outside Unity are run by `tests/run-dotnet.sh` (see above).
