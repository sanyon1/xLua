using XLua;
using XLuaTest;

// The hotfix example types, named on the assembly they belong to: [assembly: Hotfix] only applies to
// the types of its own assembly.
[assembly: Hotfix(
    typeof(HotfixTest),
    typeof(HotfixCalc),
    typeof(GenericClass<>),
    typeof(InnerTypeTest),
    typeof(BaseTest),
    typeof(StructTest),
    typeof(GenericStruct<>),
    typeof(StatefullTest))]
