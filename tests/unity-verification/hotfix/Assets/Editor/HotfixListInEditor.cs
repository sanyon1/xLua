using XLua;

// A [Hotfix] on the Editor assembly naming a runtime type: each assembly is woven on its own, so it
// does not apply to HfTarget (which has [Hotfix] itself) and the weaver warns about it.
[assembly: Hotfix(typeof(HfTarget))]
