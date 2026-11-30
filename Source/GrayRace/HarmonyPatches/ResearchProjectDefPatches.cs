using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using SD.GrayRace.Defs;
using Verse;

namespace SD.GrayRace.HarmonyPatches;

[HarmonyPatch(typeof(ResearchProjectDef), nameof(ResearchProjectDef.UnlockedDefs), MethodType.Getter)]
public static class ResearchProjectDefPatches
{
    // 缓存
    private static Dictionary<ResearchProjectDef, List<Def>> extraByProject;

    [HarmonyInfix(typeof(ResearchProjectDef), "cachedUnlockedDefs", InnerTargetKind.FieldWrite)]
    [HarmonyPostfix]
    public static void InjectGrayRaceUpgrades(ResearchProjectDef __instance, List<Def> value)
    {
        EnsureCache();

        if (extraByProject.TryGetValue(__instance, out List<Def> extras))
        {
            value.AddRange(extras);
            value.SortBy(x => x.label);
        }
    }

    private static void EnsureCache()
    {
        if (extraByProject != null) return;

        extraByProject = new Dictionary<ResearchProjectDef, List<Def>>();
        foreach (GRUpgradeDef up in DefDatabase<GRUpgradeDef>.AllDefsListForReading)
        {
            AddExtraUnlocks(up, up.EnumerateResearchPrerequisites());
        }

        foreach (GRMechChassisDef chassis in DefDatabase<GRMechChassisDef>.AllDefsListForReading)
        {
            AddExtraUnlocks(chassis, chassis.EnumerateResearchPrerequisites());
        }

        foreach (GRMechSectionLayoutDef layout in DefDatabase<GRMechSectionLayoutDef>.AllDefsListForReading)
        {
            AddExtraUnlocks(layout, layout.EnumerateResearchPrerequisites());
        }

        foreach (GRMechModuleDef module in DefDatabase<GRMechModuleDef>.AllDefsListForReading)
        {
            if (!module.researchUnlockGroup.NullOrEmpty() && !module.isResearchUnlockRepresentative)
            {
                continue;
            }

            AddExtraUnlocks(module, module.EnumerateResearchPrerequisites());
        }
    }

    private static void AddExtraUnlocks(Def def, IEnumerable<ResearchProjectDef> projects)
    {
        if (def == null || projects == null) return;

        foreach (ResearchProjectDef project in projects)
        {
            if (project == null) continue;

            if (!extraByProject.TryGetValue(project, out List<Def> list))
            {
                list = new List<Def>();
                extraByProject.Add(project, list);
            }

            if (!list.Contains(def))
            {
                list.Add(def);
            }
        }
    }
}
