using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SD.GrayRace.Hediffs;

/// <summary>
/// 让带有该 Hediff 的 Pawn 在制造 / 建造带品质产物时获得额外的品质等级。
/// 数值汇总与消费见 <see cref="HediffComp_ProductionQualityOffset"/>，
/// 补丁目标为 QualityUtility.GenerateQualityCreatedByPawn(Pawn, SkillDef, bool)。
/// </summary>
public class HediffCompProperties_ProductionQualityOffset : HediffCompProperties
{
    /// <summary>品质等级增量（1 = 提升一级）。最终与原版一致封顶 Legendary。</summary>
    public int offset = 1;

    /// <summary>只对这些技能参与的工作生效；留空 = 所有技能。</summary>
    public List<SkillDef> workSkills;

    public HediffCompProperties_ProductionQualityOffset()
    {
        compClass = typeof(HediffComp_ProductionQualityOffset);
    }
}
