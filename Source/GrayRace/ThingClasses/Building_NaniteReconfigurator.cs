using System;
using System.Collections.Generic;
using RimWorld;
using SD.GrayRace.DefModExtensions;
using UnityEngine;
using Verse;

namespace SD.GrayRace.ThingClasses
{
    /// <summary>
    /// 纳米重塑台：
    /// - 玩家从殖民地储存区内的金属材料中选择输入，加入队列时立即扣除。
    /// - 任务完成后在输出格生成灰潮源质。
    /// - 产出只看质量：每 0.1kg 产出 1 灰潮源质，不考虑市场价值和耐久度倍率。
    /// - 速度固定：100 个材料耗时 600 tick。
    /// - 仅在自动分解队列运行时提升功耗至 10000W，手工制作 Bill 保持待机功耗。
    /// - 取消任务或拆除机器会退还尚未完成的输入材料。
    /// </summary>
    public class Building_NaniteReconfigurator : Building_WorkTable
    {
        public const int MinTaskCount = 100;

        /// <summary>每 100 个材料消耗的 tick。</summary>
        public const float TicksPerHundredItems = 600f;

        /// <summary>每 1kg 材料产出的灰潮源质。</summary>
        public const float NanitesPerKilogram = 10f;

        public const float IdlePowerConsumption = 1000f;
        public const float WorkingPowerConsumption = 10000f;

        private const int WorkCheckIntervalTicks = 30;
        private const float MaterialCountCacheIntervalSeconds = 0.25f;

        private static readonly Dictionary<ThingDef, float> CachedMassByDef = new Dictionary<ThingDef, float>();
        private static readonly List<Thing> TmpRemovalBuffer = new List<Thing>();

        private List<NaniteReconfiguratorTask> tasks = new List<NaniteReconfiguratorTask>();

        [Unsaved]
        private CompPowerTrader powerComp;

        [Unsaved]
        private CompBreakdownable breakdownComp;

        [Unsaved]
        private IntVec3 cachedOutputCell = IntVec3.Invalid;

        [Unsaved]
        private int lastWorkSyncTick = -1;

        [Unsaved]
        private bool wasAutoWorking;

        [Unsaved]
        private int nextCompletionTick = int.MaxValue;

        [Unsaved]
        private int workTickAccumulator;

        [Unsaved]
        private bool queuedOutputDirty = true;

        [Unsaved]
        private int cachedQueuedOutput;

        [Unsaved]
        private float cachedMaterialCountTime = -1f;

        [Unsaved]
        private Map cachedMaterialCountMap;

        [Unsaved]
        private readonly Dictionary<ThingDef, int> cachedMaterialCounts = new Dictionary<ThingDef, int>();

        [Unsaved]
        private List<ThingDefCountClass> pendingLoadRefunds;

        public List<NaniteReconfiguratorTask> Tasks => tasks;

        public NaniteReconfiguratorTask ActiveTask => tasks.Count > 0 ? tasks[0] : null;

        public CompPowerTrader PowerTraderComp => powerComp;

        public CompBreakdownable BreakdownComp => breakdownComp;

        public bool IsAutoWorking => tasks.Count > 0
            && powerComp != null
            && powerComp.PowerOn
            && (breakdownComp == null || !breakdownComp.BrokenDown);

        public int QueuedOutput
        {
            get
            {
                if (!queuedOutputDirty)
                {
                    return cachedQueuedOutput;
                }

                long total = 0L;
                for (int i = 0; i < tasks.Count; i++)
                {
                    NaniteReconfiguratorTask task = tasks[i];
                    if (task == null)
                    {
                        continue;
                    }

                    total += task.outputNanites;
                    if (total >= int.MaxValue)
                    {
                        cachedQueuedOutput = int.MaxValue;
                        queuedOutputDirty = false;
                        return cachedQueuedOutput;
                    }
                }

                cachedQueuedOutput = (int)total;
                queuedOutputDirty = false;
                return cachedQueuedOutput;
            }
        }

        /// <summary>
        /// 产物输出位置：由 DefModExtension 配置，随建筑旋转，便于贴合四向贴图的传送带。
        /// </summary>
        public IntVec3 OutputCell
        {
            get
            {
                if (!Spawned || Map == null)
                {
                    return IntVec3.Invalid;
                }

                if (!cachedOutputCell.IsValid)
                {
                    cachedOutputCell = ComputeOutputCell(Map);
                }

                return cachedOutputCell;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            breakdownComp = GetComp<CompBreakdownable>();
            cachedOutputCell = ComputeOutputCell(map);
            queuedOutputDirty = true;
            InvalidateMaterialCountCache();

            if (pendingLoadRefunds != null && pendingLoadRefunds.Count > 0)
            {
                for (int i = 0; i < pendingLoadRefunds.Count; i++)
                {
                    ThingDefCountClass refund = pendingLoadRefunds[i];
                    if (refund != null && refund.thingDef != null && refund.count > 0)
                    {
                        SpawnStacks(refund.thingDef, refund.count, false);
                    }
                }

                pendingLoadRefunds.Clear();
            }

            wasAutoWorking = false;
            workTickAccumulator = 0;
            lastWorkSyncTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
            SyncWorkProgressAndPower(forcePowerRefresh: true);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            SyncWorkProgressAndPower();
            wasAutoWorking = false;
            lastWorkSyncTick = -1;
            nextCompletionTick = int.MaxValue;
            workTickAccumulator = 0;
            cachedOutputCell = IntVec3.Invalid;
            InvalidateMaterialCountCache();
            base.DeSpawn(mode);
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);

            if (!Spawned)
            {
                return;
            }

            if (tasks.Count == 0)
            {
                if (wasAutoWorking)
                {
                    SyncWorkProgressAndPower();
                }
                else if (powerComp != null && !Mathf.Approximately(powerComp.PowerOutput, -IdlePowerConsumption))
                {
                    powerComp.PowerOutput = -IdlePowerConsumption;
                }

                return;
            }

            workTickAccumulator += delta;
            if (workTickAccumulator >= WorkCheckIntervalTicks
                || (wasAutoWorking && Find.TickManager.TicksGame >= nextCompletionTick))
            {
                workTickAccumulator = 0;
                SyncWorkProgressAndPower();
            }
        }

        protected override void ReceiveCompSignal(string signal)
        {
            base.ReceiveCompSignal(signal);

            if (signal == CompPowerTrader.PowerTurnedOnSignal
                || signal == CompPowerTrader.PowerTurnedOffSignal
                || signal == CompBreakdownable.BreakdownSignal
                || signal == CompFlickable.FlickedOnSignal
                || signal == CompFlickable.FlickedOffSignal)
            {
                workTickAccumulator = 0;
                SyncWorkProgressAndPower(forcePowerRefresh: true);
            }
        }

        public long GetLiveProgressTicks(NaniteReconfiguratorTask task)
        {
            if (task == null)
            {
                return 0L;
            }

            long progress = task.progressTicks;
            if (task == ActiveTask && wasAutoWorking && lastWorkSyncTick >= 0 && IsAutoWorking && Find.TickManager != null)
            {
                int elapsed = Find.TickManager.TicksGame - lastWorkSyncTick;
                if (elapsed > 0)
                {
                    progress += elapsed;
                }
            }

            if (task.totalWork > 0L && progress > task.totalWork)
            {
                progress = task.totalWork;
            }

            return progress;
        }

        public float GetLiveProgressPercent(NaniteReconfiguratorTask task)
        {
            if (task == null || task.totalWork <= 0L)
            {
                return 0f;
            }

            return Mathf.Clamp01((float)((double)GetLiveProgressTicks(task) / task.totalWork));
        }

        public long GetLiveRemainingTicks(NaniteReconfiguratorTask task)
        {
            if (task == null || task.totalWork <= 0L)
            {
                return 0L;
            }

            long progress = GetLiveProgressTicks(task);
            return task.totalWork > progress ? task.totalWork - progress : 0L;
        }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                SyncWorkProgressAndPower();
            }

            base.ExposeData();

            Scribe_Collections.Look(ref tasks, "GR_NaniteReconfigurator_Tasks", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                tasks ??= new List<NaniteReconfiguratorTask>();
                queuedOutputDirty = true;

                for (int i = tasks.Count - 1; i >= 0; i--)
                {
                    NaniteReconfiguratorTask task = tasks[i];
                    if (task == null || task.material == null || task.count < MinTaskCount)
                    {
                        if (task != null && task.material != null && task.count > 0)
                        {
                            pendingLoadRefunds ??= new List<ThingDefCountClass>();
                            pendingLoadRefunds.Add(new ThingDefCountClass(task.material, task.count));
                        }

                        tasks.RemoveAt(i);
                        continue;
                    }

                    if (task.outputNanites <= 0)
                    {
                        task.outputNanites = GetOutputNanites(task.material, task.count);
                    }

                    if (task.totalWork <= 0L)
                    {
                        task.totalWork = GetTaskWorkTicks(task.count);
                    }
                }
            }
        }

        public static bool HasMetallicStuffCategory(ThingDef def)
        {
            if (def?.stuffProps?.categories == null)
            {
                return false;
            }

            List<StuffCategoryDef> categories = def.stuffProps.categories;
            for (int i = 0; i < categories.Count; i++)
            {
                if (categories[i] == StuffCategoryDefOf.Metallic)
                {
                    return true;
                }
            }

            return false;
        }

        public static float GetCachedMass(ThingDef def)
        {
            if (def == null)
            {
                return 0f;
            }

            if (!CachedMassByDef.TryGetValue(def, out float mass))
            {
                mass = Mathf.Max(0f, def.GetStatValueAbstract(StatDefOf.Mass));
                CachedMassByDef[def] = mass;
            }

            return mass;
        }

        public bool CanDecompose(ThingDef def)
        {
            return HasMetallicStuffCategory(def) && GetCachedMass(def) > 0f;
        }

        /// <summary>只看质量：总质量 / 0.1kg，四舍五入为整数个灰潮源质。</summary>
        public int GetOutputNanites(ThingDef def, int count)
        {
            if (def == null || count <= 0)
            {
                return 0;
            }

            float mass = GetCachedMass(def);
            double output = mass * count * (double)NanitesPerKilogram;
            if (output <= 0.0)
            {
                return 0;
            }

            if (output >= int.MaxValue)
            {
                return int.MaxValue;
            }

            return Mathf.Max(1, (int)Math.Round(output, MidpointRounding.AwayFromZero));
        }

        /// <summary>固定速度：100 个材料 / 600 tick。</summary>
        public long GetTaskWorkTicks(int count)
        {
            double ticks = Math.Max(0, count) * (double)TicksPerHundredItems / 100.0;
            if (ticks <= 0.0)
            {
                return 1L;
            }

            if (ticks >= long.MaxValue)
            {
                return long.MaxValue;
            }

            return (long)Math.Ceiling(ticks);
        }

        /// <summary>殖民地储存区内可用（未禁用）的材料数量，与扣除逻辑保持一致，带短时缓存。</summary>
        public int CountMaterialOnMap(ThingDef def)
        {
            if (Map == null || def == null)
            {
                return 0;
            }

            float now = Time.realtimeSinceStartup;
            if (cachedMaterialCountMap != Map
                || cachedMaterialCountTime < 0f
                || now - cachedMaterialCountTime >= MaterialCountCacheIntervalSeconds)
            {
                cachedMaterialCounts.Clear();
                cachedMaterialCountMap = Map;
                cachedMaterialCountTime = now;
            }

            if (!cachedMaterialCounts.TryGetValue(def, out int count))
            {
                count = CountMaterialInStorageRaw(def);
                cachedMaterialCounts[def] = count;
            }

            return count;
        }

        private int CountMaterialInStorageRaw(ThingDef def)
        {
            if (Map == null || def == null)
            {
                return 0;
            }

            List<Thing> things = Map.listerThings.ThingsOfDef(def);
            int thingCount = things.Count;
            if (thingCount == 0)
            {
                return 0;
            }

            Faction player = Faction.OfPlayer;
            int count = 0;
            for (int i = 0; i < thingCount; i++)
            {
                Thing thing = things[i];
                if (!IsAvailableInColonyStorage(thing, player))
                {
                    continue;
                }

                count += thing.stackCount;
            }

            return count;
        }

        public bool TryEnqueueTask(ThingDef material, int count, out string failReasonKey)
        {
            failReasonKey = null;

            if (material == null)
            {
                failReasonKey = "GR_NaniteReconfigurator_NoMaterial";
                return false;
            }

            if (!CanDecompose(material))
            {
                failReasonKey = "GR_NaniteReconfigurator_InvalidMaterial";
                return false;
            }

            if (count < MinTaskCount)
            {
                failReasonKey = "GR_NaniteReconfigurator_MinCount";
                return false;
            }

            if (CountMaterialInStorageRaw(material) < count)
            {
                InvalidateMaterialCountCache();
                failReasonKey = "GR_NaniteReconfigurator_NotEnoughMaterial";
                return false;
            }

            int removed = RemoveMaterialFromStorage(material, count);
            InvalidateMaterialCountCache();
            if (removed < count)
            {
                RefundMaterial(material, removed);
                failReasonKey = "GR_NaniteReconfigurator_NotEnoughMaterial";
                return false;
            }

            bool wasEmpty = tasks.Count == 0;
            tasks.Add(new NaniteReconfiguratorTask
            {
                material = material,
                count = count,
                outputNanites = GetOutputNanites(material, count),
                totalWork = GetTaskWorkTicks(count),
                progressTicks = 0L
            });
            queuedOutputDirty = true;

            if (wasEmpty)
            {
                workTickAccumulator = 0;
                SyncWorkProgressAndPower(forcePowerRefresh: true);
            }

            return true;
        }

        private int RemoveMaterialFromStorage(ThingDef def, int amount)
        {
            if (def == null || amount <= 0 || Map == null)
            {
                return 0;
            }

            List<Thing> source = Map.listerThings.ThingsOfDef(def);
            if (source.Count == 0)
            {
                return 0;
            }

            TmpRemovalBuffer.Clear();
            TmpRemovalBuffer.AddRange(source);

            Faction player = Faction.OfPlayer;
            int remaining = amount;

            try
            {
                for (int i = TmpRemovalBuffer.Count - 1; i >= 0 && remaining > 0; i--)
                {
                    Thing thing = TmpRemovalBuffer[i];
                    if (!IsAvailableInColonyStorage(thing, player))
                    {
                        continue;
                    }

                    int take = Mathf.Min(remaining, thing.stackCount);
                    if (take <= 0)
                    {
                        continue;
                    }

                    Thing split = thing.SplitOff(take);
                    if (split != null)
                    {
                        split.Destroy(DestroyMode.Vanish);
                    }

                    remaining -= take;
                }
            }
            finally
            {
                TmpRemovalBuffer.Clear();
            }

            return amount - remaining;
        }

        public void CancelTask(NaniteReconfiguratorTask task)
        {
            if (task == null)
            {
                return;
            }

            bool wasHead = tasks.Count > 0 && tasks[0] == task;
            if (!tasks.Remove(task))
            {
                return;
            }

            queuedOutputDirty = true;
            RefundMaterial(task.material, task.count);

            if (wasHead)
            {
                wasAutoWorking = false;
                workTickAccumulator = 0;
                lastWorkSyncTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
                SyncWorkProgressAndPower(forcePowerRefresh: true);
            }
        }

        /// <summary>开发者命令：立即完成队首配方。仅用于调试。</summary>
        public bool DebugCompleteCurrentTask()
        {
            if (tasks.Count == 0)
            {
                return false;
            }

            NaniteReconfiguratorTask task = tasks[0];
            tasks.RemoveAt(0);
            queuedOutputDirty = true;

            if (task != null && task.material != null)
            {
                if (task.outputNanites <= 0)
                {
                    task.outputNanites = GetOutputNanites(task.material, task.count);
                }

                SpawnNanites(task.outputNanites, true);
            }

            wasAutoWorking = false;
            workTickAccumulator = 0;
            lastWorkSyncTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
            SyncWorkProgressAndPower(forcePowerRefresh: true);
            return true;
        }

        /// <summary>开发者命令：立即完成队列中的全部配方。仅用于调试。</summary>
        public int DebugCompleteAllTasks()
        {
            int completed = 0;
            while (tasks.Count > 0)
            {
                NaniteReconfiguratorTask task = tasks[0];
                tasks.RemoveAt(0);
                completed++;

                if (task != null && task.material != null)
                {
                    if (task.outputNanites <= 0)
                    {
                        task.outputNanites = GetOutputNanites(task.material, task.count);
                    }

                    SpawnNanites(task.outputNanites, true);
                }
            }

            if (completed > 0)
            {
                queuedOutputDirty = true;
                wasAutoWorking = false;
                workTickAccumulator = 0;
                lastWorkSyncTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
                SyncWorkProgressAndPower(forcePowerRefresh: true);
            }

            return completed;
        }

        private void SyncWorkProgressAndPower(bool forcePowerRefresh = false)
        {
            if (!Spawned || Find.TickManager == null)
            {
                wasAutoWorking = false;
                lastWorkSyncTick = -1;
                nextCompletionTick = int.MaxValue;
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (wasAutoWorking && lastWorkSyncTick >= 0 && now > lastWorkSyncTick)
            {
                AdvanceActiveTasks(now - lastWorkSyncTick);
            }

            lastWorkSyncTick = now;

            while (tasks.Count > 0 && (tasks[0] == null || tasks[0].material == null))
            {
                tasks.RemoveAt(0);
                queuedOutputDirty = true;
            }

            bool powerOn = powerComp != null && powerComp.PowerOn;
            bool brokenDown = breakdownComp != null && breakdownComp.BrokenDown;
            bool autoWorking = powerOn && !brokenDown && tasks.Count > 0;
            wasAutoWorking = autoWorking;

            if (autoWorking)
            {
                NaniteReconfiguratorTask active = tasks[0];
                if (active.totalWork <= 0L)
                {
                    active.totalWork = 1L;
                }

                long remaining = active.RemainingTicks;
                nextCompletionTick = remaining >= int.MaxValue - now ? int.MaxValue : now + (int)remaining;
            }
            else
            {
                nextCompletionTick = int.MaxValue;
            }

            if (powerComp != null)
            {
                float targetPower = autoWorking ? -WorkingPowerConsumption : -IdlePowerConsumption;
                if (forcePowerRefresh || !Mathf.Approximately(powerComp.PowerOutput, targetPower))
                {
                    powerComp.PowerOutput = targetPower;
                }
            }
        }

        private void AdvanceActiveTasks(long elapsed)
        {
            while (elapsed > 0L && tasks.Count > 0)
            {
                NaniteReconfiguratorTask task = tasks[0];
                if (task == null || task.material == null)
                {
                    tasks.RemoveAt(0);
                    queuedOutputDirty = true;
                    continue;
                }

                if (task.totalWork <= 0L)
                {
                    task.totalWork = 1L;
                }

                long remaining = task.totalWork - task.progressTicks;
                if (remaining <= 0L || elapsed >= remaining)
                {
                    if (remaining > 0L)
                    {
                        elapsed -= remaining;
                    }

                    tasks.RemoveAt(0);
                    queuedOutputDirty = true;
                    SpawnNanites(task.outputNanites, true);
                }
                else
                {
                    task.progressTicks += elapsed;
                    elapsed = 0L;
                }
            }
        }

        private IntVec3 ComputeOutputCell(Map map)
        {
            if (map == null)
            {
                return IntVec3.Invalid;
            }

            DefModExtension_NaniteReconfiguratorOutput output =
                def.GetModExtension<DefModExtension_NaniteReconfiguratorOutput>();
            IntVec3 offset = output != null
                ? output.outputOffset.RotatedBy(Rotation)
                : IntVec3.Zero;

            IntVec3 cell = Position + offset;
            return cell.InBounds(map) ? cell : Position;
        }

        private static bool IsAvailableInColonyStorage(Thing thing, Faction player)
        {
            return thing != null
                && thing.Spawned
                && !thing.Destroyed
                && thing.IsInAnyStorage()
                && (player == null || !thing.IsForbidden(player));
        }

        private void RefundMaterial(ThingDef def, int count)
        {
            if (def != null && count > 0)
            {
                SpawnStacks(def, count, false);
            }

            InvalidateMaterialCountCache();
        }

        private void SpawnNanites(int amount, bool playEffect)
        {
            SpawnStacks(GrayRaceDefOf.GR_Nanites, amount, playEffect);
        }

        private void SpawnStacks(ThingDef def, int totalItems, bool playEffect)
        {
            if (def == null || totalItems <= 0 || !Spawned)
            {
                return;
            }

            IntVec3 outputCell = OutputCell;
            if (!outputCell.IsValid)
            {
                outputCell = Position;
            }

            if (playEffect)
            {
                FleckMaker.ThrowMicroSparks(outputCell.ToVector3Shifted(), Map);
                FleckMaker.ThrowDustPuff(outputCell, Map, 1.5f);
            }

            int stackLimit = Mathf.Max(1, def.stackLimit);
            int remaining = totalItems;
            while (remaining > 0)
            {
                int stackCount = Mathf.Min(remaining, stackLimit);
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = stackCount;

                if (!GenPlace.TryPlaceThing(thing, outputCell, Map, ThingPlaceMode.Near)
                    && !GenPlace.TryPlaceThing(thing, Position, Map, ThingPlaceMode.Near))
                {
                    Log.Warning($"GR_NaniteReconfigurator: 无法在输出格 {outputCell} 放置 {def.defName}，已销毁 {stackCount} 个。");
                    thing.Destroy();
                }

                remaining -= stackCount;
            }

            InvalidateMaterialCountCache();
        }

        public void InvalidateMaterialCountCache()
        {
            cachedMaterialCountTime = -1f;
            cachedMaterialCountMap = null;
            cachedMaterialCounts.Clear();
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Spawned && Map != null && (mode == DestroyMode.Deconstruct || mode == DestroyMode.KillFinalize))
            {
                for (int i = 0; i < tasks.Count; i++)
                {
                    NaniteReconfiguratorTask task = tasks[i];
                    if (task != null && task.material != null && task.count > 0)
                    {
                        SpawnStacks(task.material, task.count, false);
                    }
                }

                tasks.Clear();
                queuedOutputDirty = true;
                wasAutoWorking = false;
            }

            base.Destroy(mode);
        }
    }
}
