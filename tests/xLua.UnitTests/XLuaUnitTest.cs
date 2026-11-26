using XLua;
using System.Collections.Generic;
using System;

public class XLuaUnitTest
{

    public static void Main()
    {
#if XLUA_GEN_CODE
        // Outside Unity nothing calls the generated registration, so it has to come first.
        XLua.XLuaGenRegister.Register();
#endif
        LuaEnv luaenv = LuaEnvSingleton.Instance;
        luaenv.DoString("require 'main'");
    }
}
