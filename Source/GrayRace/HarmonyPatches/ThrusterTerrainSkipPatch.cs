using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace SD.GrayRace.HarmonyPatches;

// 推进器 hediff 取消地形移速惩罚
[HarmonyPatch(typeof(Pawn_PathFollower), "CostToMoveIntoCell", typeof(Pawn), typeof(IntVec3))]
internal static class Patch_Pawn_PathFollower_CostToMoveIntoCell
{
    private static readonly Dictionary<string, float> EmptyTags = new Dictionary<string, float>();

    private static bool HasThruster(Pawn pawn) => pawn?.health?.hediffSet?.HasHediff(GrayRaceDefOf.GR_Hediff_Thruster) ?? false;

    [HarmonyInfix(typeof(PathGrid), "CalculatedCostAt", typeof(IntVec3), typeof(bool), typeof(IntVec3), typeof(int?))]
    [HarmonyPrefix]
    private static bool SkipTerrainCostPatch(PathGrid __instance, IntVec3 c, IntVec3 prevCell, [HarmonyOuter] Pawn pawn, ref int __result)
    {
        if (!HasThruster(pawn)) return true;

        __result = CalculatedCostAt_Obstacles(__instance, c, false, prevCell, 0);

        return false;
    }

    [HarmonyInfix(typeof(PawnKindDef), "moveSpeedFactorByTerrainTag", InnerTargetKind.FieldRead)]
    [HarmonyPrefix]
    private static bool SkipTerrainTagPatch(ref Dictionary<string, float> __result, [HarmonyOuter] Pawn pawn)
    {
        if (!HasThruster(pawn)) return true;

        __result = EmptyTags; // 0 GC

        return false;
    }

    [HarmonyReversePatch]
    [HarmonyPatch(typeof(PathGrid), "CalculatedCostAt", typeof(IntVec3), typeof(bool), typeof(IntVec3), typeof(int?))]
    private static int CalculatedCostAt_Obstacles(PathGrid grid, IntVec3 c, bool perceivedStatic, IntVec3 prevCell, int? baseCostOverride)
    {
        IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> list = instructions.ToList();
            FieldInfo snowGrid = SymbolExtensions.GetFieldInfo(() => default(Map).snowGrid);
            MethodInfo odysseyActive = SymbolExtensions.GetPropertyInfo(() => ModsConfig.OdysseyActive).GetMethod;
            MethodInfo movementTicksAddOn = SymbolExtensions.GetMethodInfo(() => WeatherBuildupUtility.MovementTicksAddOn(default(WeatherBuildupCategory)));

            // 134 | this.map.snowGrid.GetCategory(c) - ldarg.0
            int snowStart = list.FindIndex(i => i.opcode == OpCodes.Ldfld && i.operand as FieldInfo == snowGrid) - 2;

            // 146 | if (ModsConfig.OdysseyActive) - call ModsConfig.get_OdysseyActive()
            int odyssey = list.FindIndex(i => i.opcode == OpCodes.Call && i.operand as MethodInfo == odysseyActive);

            // 153 | WeatherBuildupUtility.MovementTicksAddOn(this.map.sandGrid.GetCategory(c));
            int sand = list.FindIndex(odyssey, i => i.opcode == OpCodes.Call && i.operand as MethodInfo == movementTicksAddOn);

            // 删 26 条 IL，即从 134 -> 159
            // 就是删掉 从 int num2 = WeatherBuildupUtility.MovementTicksAddOn(this.map.snowGrid.GetCategory(c));
            // 到 if (ModsConfig.OdysseyActive) { ... } 这一大块的代码
            list.RemoveRange(snowStart, sand + 7 - snowStart);
            return list.AsEnumerable();
        }

        // 就像官方文档里说的那样，让编译器开心开心
        _ = Transpiler(null);
        throw new NotImplementedException("A stub(PathGrid.CalculatedCostAt)");
    }
}
