using System.IO;
using XLua;
#if !XLUA_GENERAL
using UnityEngine;
#endif

// The loader the unit tests load their Lua files with. xLua has no loader of its own, so the tests
// bring one, the way a game does. It looks in two places, in this order:
//   xLuaTest/CSharpCallLua/Resources   the files of the C# calls Lua tests (A, D, InFile, ...)
//   xLuaTest/Resources/UnitTest        the test runner and the Lua tests (main, ltest, testlua, ...)
// In Unity both are Resources folders, read with Resources.Load, which works the same on every
// platform. The .NET test programs copy them next to the executable and read the files.
public class TestLuaLoader : ILuaLoader
{
#if XLUA_GENERAL
    static readonly string[] roots =
    {
        LuaEnvSingleton.UnitTestPath + "/xLuaTest/CSharpCallLua/Resources/",
        LuaEnvSingleton.UnitTestPath + "/xLuaTest/Resources/UnitTest/",
    };
#else
    static readonly string[] roots = { "", "UnitTest/" };
#endif

    public bool TryLoad(string moduleName, out byte[] chunk, out string chunkName)
    {
        string path = moduleName.Replace('.', '/');
        foreach (var root in roots)
        {
#if XLUA_GENERAL
            string file = root + path + ".lua";
            if (File.Exists(file))
            {
                chunk = File.ReadAllBytes(file);
                chunkName = file;
                return true;
            }
#else
            var script = Resources.Load<TextAsset>(root + path);
            if (script != null)
            {
                chunk = script.bytes;
                chunkName = "Resources/" + root + path + ".lua";
                return true;
            }
#endif
        }
        chunk = null;
        chunkName = null;
        return false;
    }
}
