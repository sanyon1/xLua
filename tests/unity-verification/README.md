# Unity verification

Batch-mode checks that the package works in real Unity projects: code generation, hotfix
injection, generated code spread over several assemblies, and IL2CPP players.

Nothing here opens the repository's own Unity project. Each suite works on its own project in a
scratch directory and runs Unity on that.

## Running

From Git Bash:

```
./run.sh                        # all suites, one editor
./run.sh hotfix unit            # only some
./run-matrix.sh                 # all suites, the verified editors
./run-matrix.sh 6000.6.5f1      # other editors
SUITES=unit ./run-matrix.sh
```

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
the projects of that editor and starts over. The first run of an editor takes roughly half an
hour; later runs are faster.

Each suite is checked against the "Passes when" column below. `run.sh` prints `FAIL:` with the
reason for every check that does not hold and exits with 1 when a suite failed; `run-matrix.sh`
exits with 1 when any editor had a failed suite.

## Suites

| Suite | What it does | Passes when |
|---|---|---|
| `hotfix` | Takes the repository project, adds `hotfix/` and a second assembly `HfAsm`, defines `HOTFIX_ENABLE`, generates, injects, then runs in editor play mode and as an IL2CPP player. | `HOTFIXTEST SUMMARY` and `MULTITEST SUMMARY` both report `fail=0`, in the editor and in the player. |
| `unit` | Takes the repository project with the xLua unit tests where they expect to be (directly under `Assets`), generates and runs them in editor play mode. | `[  PASSED  ] 273 tests.` appears twice and `ltest_case_failed.txt` has 0 lines. |
| `consumer` | A separate project that installs the package by path, the way a user would, with types in three assemblies (`Game`, `Game2`, Assembly-CSharp), generates and builds an IL2CPP player. | `smoke.txt` ends with `result=OK`. |

## What the tests cover

- `hotfix/HotfixSmoke.cs`: replacing instance and static methods, struct arguments, properties,
  `out`/`ref`, generic classes, removing a patch, IntKey, and a delegate type that was not
  generated but shares a signature with one that was.
- `hotfix/MultiAsmSmoke.cs` with `hotfix/HfAsm`: generated code in two assemblies, a value type
  and an enum of one assembly used by wraps in the other, hotfix and IntKey in both assemblies
  without the ids colliding.
- `consumer/`: registration before the first `LuaEnv`, high managed stripping, and value types
  crossing three assemblies.

The xLua unit tests only compile in the editor, so `hotfix` leaves them out of its project.

## Hotfix injection

Nothing is injected by the suite. The package's IL post processor (`Editor/CodeGen`,
assembly `Unity.XLua.CodeGen`) weaves every assembly Unity compiles when `HOTFIX_ENABLE` is
defined, so `hotfix` checks that play mode and the player behave the same without any injection
step or injector installed in the project.

The same programs outside Unity are checked by `tests/run-dotnet.sh`.
