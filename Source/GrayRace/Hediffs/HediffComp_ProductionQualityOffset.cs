using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SD.GrayRace.Hediffs;

/// <summary>
/// 被动品质加成：产物品质生成完毕后由
/// <see cref="HarmonyPatches.Patch_QualityUtility_GenerateQualityCreatedByPawn"/> 汇总并追加。
/// 与原版创造灵感（+2）、生产专家（+1）叠加时统一封顶 Legendary。
/// </summary>
public class HediffComp_ProductionQualityOffset : HediffComp
{
    public HediffCompProperties_ProductionQualityOffset Props =>
        (HediffCompProperties_ProductionQualityOffset)props;

    public override string CompTipStringExtra =>
        "GR_QualityOffsetTip".Translate(Props.offset.ToStringWithSign());

    public bool AppliesTo(SkillDef skill)
    {
        return Props.workSkills.NullOrEmpty() || Props.workSkills.Contains(skill);
    }

    /// <summary>汇总 Pawn 身上所有该 Comp 的 offset（允许多个插件叠加）。</summary>
    public static int TotalOffsetFor(Pawn pawn, SkillDef skill)
    {
        if (pawn?.health?.hediffSet?.hediffs == null)
        {
            return 0;
        }

        int total = 0;
        List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
        for (int i = 0; i < hediffs.Count; i++)
        {
            if (hediffs[i] is HediffWithComps hediff)
            {
                HediffComp_ProductionQualityOffset comp = hediff.GetComp<HediffComp_ProductionQualityOffset>();
                if (comp != null && comp.AppliesTo(skill))
                {
                    total += comp.Props.offset;
                }
            }
        }

        return total;
    }
}
