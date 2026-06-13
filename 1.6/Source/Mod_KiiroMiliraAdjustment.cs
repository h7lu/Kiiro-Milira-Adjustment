using HarmonyLib;
using Verse;

namespace KiiroMiliraAdjustment
{
    public class Mod_KiiroMiliraAdjustment : Mod
    {
        public Mod_KiiroMiliraAdjustment(ModContentPack content) : base(content)
        {
            new Harmony("acutus.KiiroMiliraAdjustment").PatchAll();
        }
    }
}
