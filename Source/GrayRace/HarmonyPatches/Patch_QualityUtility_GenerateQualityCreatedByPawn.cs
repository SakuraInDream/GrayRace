using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using SD.GrayRace.Hediffs;
using UnityEngine;
using Verse;

namespace SD.GrayRace.HarmonyPatches;

/// <summary>
/// 让带 <see cref="HediffComp_ProductionQualityOffset"/> 的 Pawn 的产出物获得额外品质等级。
/// 只挂 QualityUtility.GenerateQualityCreatedByPawn(Pawn, SkillDef, bool)：原版三个品质产出入口
/// （GenRecipe.PostProcessProduct、Frame.CompleteConstruction、JobDriver_BuildCubeSculpture）都走它，
/// 且只有这里有 Pawn / Skill 上下文。数值汇总见 HediffComp_ProductionQualityOffset.TotalOffsetFor。
/// </summary>
[HarmonyPatch]
internal static class Patch_QualityUtility_GenerateQualityCreatedByPawn
{
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(
                   typeof(QualityUtility),
                   nameof(QualityUtility.GenerateQualityCreatedByPawn),
                   new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) })
               ?? throw new Exception(
                   "Patch_QualityUtility_GenerateQualityCreatedByPawn: 未找到 QualityUtility.GenerateQualityCreatedByPawn(Pawn, SkillDef, bool)（游戏版本不匹配？）");
    }

    private static void Postfix(Pawn pawn, SkillDef relevantSkill, ref QualityCategory __result)
    {
        int offset = HediffComp_ProductionQualityOffset.TotalOffsetFor(pawn, relevantSkill);
        if (offset == 0)
        {
            return;
        }

        // 与原版 QualityUtility.AddLevels 一致：统一封顶 Legendary(6)。
        __result = (QualityCategory)Mathf.Min((int)__result + offset, (int)QualityCategory.Legendary);
    }
}
