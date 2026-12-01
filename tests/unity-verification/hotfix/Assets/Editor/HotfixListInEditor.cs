using System;
using System.Collections.Generic;
using XLua;

// A [Hotfix] list in an Editor folder naming a runtime type: each assembly is woven on its own, so
// this list does not apply to HfTarget (it has [Hotfix] itself) and the weaver warns about it.
public static class HotfixListInEditor
{
    [Hotfix]
    public static List<Type> hotfix = new List<Type>()
    {
        typeof(HfTarget),
    };
}
