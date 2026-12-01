// Runs the checks of the Unity hotfix suite the way its scene does in Unity, one after the other,
// and exits with 1 when any failed.
public static class Program
{
    public static int Main()
    {
#if XLUA_GEN_CODE
        // Outside Unity nothing calls the generated registration, so it has to come first.
        XLua.XLuaGenRegister.Register();
#endif
        int failed = HotfixSmoke.Run().Fail;
        failed += MultiAsmSmoke.Run().Fail;
        failed += FeatureSmoke.Run().Fail;
        return failed == 0 ? 0 : 1;
    }
}
