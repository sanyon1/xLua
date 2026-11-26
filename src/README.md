## xLua for .NET

`XLua.Core` (`src/xLua.Core`) is the xLua runtime without any Unity dependency. The Unity package uses the same assembly and only adds print redirection to the Console window and the Unity-specific script loaders. For the feature list, see [here](../Doc/features.md).

## How to Use

Reference `XLua.Core` (the project, or the `XLua.Core` NuGet package) and put the xLua native library for your platform in a path accessible via P/Invoke (e.g., the application execution directory). The native library is not part of the package.

## Code Generation

Without generated code, xLua reaches C# through reflection. `XLua.Core` does not emit code at run time, so it also works under AOT compilation, but this means a type marked `CSharpCallLua` (a delegate a Lua function is turned into, or an interface a Lua table is turned into) **needs generated code**.

1.  Configure the types to generate according to the [XLua Configuration Guide](../Doc/configure.md).
2.  Build the project, then run `XLuaGenerate` (`src/xLua.Tools.Generate`) on its output: `XLuaGenerate xxx.exe/xxx.dll [output_path] [search_path ...]`. The generated code goes into `./Gen/` unless `output_path` says otherwise. `search_path`s are where the assemblies it references are looked up.
3.  Add the generated code to the project and build it again.
4.  Call `XLua.XLuaGenRegister.Register()` before creating the first `LuaEnv`. Outside Unity nothing calls it for you.

## Hotfix

Run `XLuaHotfixInject` (`src/xLua.Tools.HotFixInject`) on assemblies built with generated code:

```
XLuaHotfixInject assembly_path xlua_assembly_path gencode_assembly_paths id_map_file_path [search_path ...]
```

`xlua_assembly_path` is `XLua.Core.dll`, `gencode_assembly_paths` lists the assemblies that hold generated code, separated by `;`, and `id_map_file_path` should be an absolute path. For detailed usage, see the [Hotfix Operation Guide](../Doc/hotfix.md).

## Memory Leak Checker

`src/xLua.MemoryLeakChecker` is optional source to add to your project: `LuaMemoryLeakChecker.cs` reports Lua tables that keep growing, and `LuaMemoryLeakCheckerTest.cs` shows its use in Unity. The LuaJIT builds of the native library do not support it.

## Building and Testing

`xLua.sln` holds `XLua.Core`, the tools and the test programs. `tests/run-dotnet.sh` builds all of it, generates code for the test programs, builds them with it (`tests/xLua.Gen.Tests/xLua.Gen.Tests.sln`), injects hotfix and runs them. It needs the .NET SDK and runs on Windows x64.

## Quick Start

~~~csharp
using XLua;

public class XLuaTest
{
    public static void Main()
    {
        LuaEnv luaenv = new LuaEnv();
        luaenv.DoString("CS.System.Console.WriteLine('hello world')");
        luaenv.Dispose();
    }
}
~~~
