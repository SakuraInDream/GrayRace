using System;
using System.Collections.Generic;
using RimWorld;
using SD.GrayRace.DefModExtensions;
using UnityEngine;
using Verse;

namespace SD.GrayRace.ThingClasses
{
    /// <summary>
    /// 纳米变形器：
    /// - 机器内部存储灰潮源质，由玩家在 UI 中从殖民地储存区装填。
    /// - 玩家选择产物和数量后加入任务队列，加入时立即扣除灰潮源质。
    /// - 任务按队列顺序执行，完整完成后才一次性输出产物。
    /// - 仅在自动合成队列运行时提升功耗至 10000W，手工制作 Bill 保持待机功耗。
    /// - 取消任务（包括正在执行的任务）会全额返还已扣除的灰潮源质。
    ///
    /// 成本：每个产物 = Mass / 0.1kg，再乘市场价值倍率。
    /// 时间：总耗材 × WorkTicksPerNanite，再乘 stuffProps.statFactors.MaxHitPoints 时间倍率。
    /// </summary>
    public class Building_NaniteTransmuter : Building_WorkTable
    {
        public const int MinTaskCount = 100;
        public const float MaxStoredNanites = 5000000f;

        /// <summary>每 1 点灰潮源质耗材对应的工作 tick。</summary>
        public const float WorkTicksPerNanite = 1f;

        public const float IdlePowerConsumption = 1000f;
        public const float WorkingPowerConsumption = 10000f;

        private const int WorkCheckIntervalTicks = 30;
        private const float NaniteCountCacheIntervalSeconds = 0.25f;

        private readonly struct CachedProductStats
        {
            public readonly float CostPerItem;
            public readonly float TimeMultiplier;

            public CachedProductStats(float costPerItem, float timeMultiplier)
            {
                CostPerItem = costPerItem;
                TimeMultiplier = timeMultiplier;
            }
        }

        private static readonly Dictionary<ThingDef, CachedProductStats> ProductStatsCache =
            new Dictionary<ThingDef, CachedProductStats>();

        private static readonly Dictionary<ThingDef, HashSet<ThingDef>> BlacklistByBuildingDef =
            new Dictionary<ThingDef, HashSet<ThingDef>>();

        private static readonly List<Thing> TmpRemovalBuffer = new List<Thing>();

        private float storedNanites;
        private List<NaniteTransmuterTask> tasks = new List<NaniteTransmuterTask>();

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
        private float cachedNanitesTime = -1f;

        [Unsaved]
        private Map cachedNanitesMap;

        [Unsaved]
        private int cachedNanitesInStorage;

        [Unsaved]
        private float pendingLoadOverflowNanites;

        public float StoredNanites => storedNanites;

        public List<NaniteTransmuterTask> Tasks => tasks;

        public NaniteTransmuterTask ActiveTask => tasks.Count > 0 ? tasks[0] : null;

        public CompPowerTrader PowerTraderComp => powerComp;

        public CompBreakdownable BreakdownComp => breakdownComp;

        public bool IsAutoWorking => tasks.Count > 0
            && powerComp != null
            && powerComp.PowerOn
            && (breakdownComp == null || !breakdownComp.BrokenDown);

        /// <summary>
        /// 产物输出位置：由 DefModExtension 配置固定偏移，不随建筑旋转。
        /// 这样可以直接按机器贴图上的传送带位置调整。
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

        /// <summary>殖民地储存区内可用（未禁用）的灰潮源质数量，带短时缓存。</summary>
        public int NanitesOnMap
        {
            get
            {
                if (Map == null)
                {
                    return 0;
                }

                float now = Time.realtimeSinceStartup;
                if (cachedNanitesMap != Map
                    || cachedNanitesTime < 0f
                    || now - cachedNanitesTime >= NaniteCountCacheIntervalSeconds)
                {
                    cachedNanitesInStorage = CountNanitesInStorageRaw();
                    cachedNanitesMap = Map;
                    cachedNanitesTime = now;
                }

                return cachedNanitesInStorage;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            powerComp = GetComp<CompPowerTrader>();
            breakdownComp = GetComp<CompBreakdownable>();
            cachedOutputCell = ComputeOutputCell(map);
            InvalidateNaniteCountCache();

            if (pendingLoadOverflowNanites > 0.001f)
            {
                float overflow = pendingLoadOverflowNanites;
                pendingLoadOverflowNanites = 0f;
                SpawnProducts(GrayRaceDefOf.GR_Nanites, Mathf.CeilToInt(overflow));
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
            InvalidateNaniteCountCache();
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

        public long GetLiveProgressTicks(NaniteTransmuterTask task)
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

        public float GetLiveProgressPercent(NaniteTransmuterTask task)
        {
            if (task == null || task.totalWork <= 0L)
            {
                return 0f;
            }

            return Mathf.Clamp01((float)((double)GetLiveProgressTicks(task) / task.totalWork));
        }

        public long GetLiveRemainingTicks(NaniteTransmuterTask task)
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

            Scribe_Values.Look(ref storedNanites, "GR_NaniteTransmuter_StoredNanites", 0f);
            Scribe_Collections.Look(ref tasks, "GR_NaniteTransmuter_Tasks", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                tasks ??= new List<NaniteTransmuterTask>();
                storedNanites = Mathf.Clamp(storedNanites, 0f, MaxStoredNanites);

                for (int i = tasks.Count - 1; i >= 0; i--)
                {
                    NaniteTransmuterTask task = tasks[i];
                    if (task != null && task.product != null && task.count >= MinTaskCount && task.totalWork > 0L)
                    {
                        continue;
                    }

                    if (task != null && task.cost > 0f)
                    {
                        float space = Mathf.Max(0f, MaxStoredNanites - storedNanites);
                        float toStore = Mathf.Min(task.cost, space);
                        storedNanites += toStore;
                        float overflow = task.cost - toStore;
                        if (overflow > 0.001f)
                        {
                            pendingLoadOverflowNanites += overflow;
                        }
                    }

                    tasks.RemoveAt(i);
                }
            }
        }

        /// <summary>每个产物消耗的灰潮源质（允许小数）。</summary>
        public float GetCostPerItem(ThingDef def)
        {
            return GetCachedProductStats(def).CostPerItem;
        }

        public float GetTaskCost(ThingDef def, int count)
        {
            return GetCostPerItem(def) * Mathf.Max(0, count);
        }

        /// <summary>整个任务需要的工作 tick。</summary>
        public long GetTaskWorkTicks(ThingDef def, int count)
        {
            CachedProductStats stats = GetCachedProductStats(def);
            double ticks = stats.CostPerItem * Mathf.Max(0, count) * (double)WorkTicksPerNanite * stats.TimeMultiplier;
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

        /// <summary>
        /// 读取 stuffProps.statFactors 中的 MaxHitPoints。
        /// > 10 时每超出 1 点（向上取整）增加 10% 时间。
        /// </summary>
        public float GetTimeMultiplier(ThingDef def)
        {
            return GetCachedProductStats(def).TimeMultiplier;
        }

        public static bool HasMetalOrStoneStuffCategory(ThingDef def)
        {
            if (def?.stuffProps?.categories == null)
            {
                return false;
            }

            List<StuffCategoryDef> categories = def.stuffProps.categories;
            for (int i = 0; i < categories.Count; i++)
            {
                StuffCategoryDef category = categories[i];
                if (category == StuffCategoryDefOf.Metallic || category == StuffCategoryDefOf.Stony)
                {
                    return true;
                }
            }

            return false;
        }

        public bool CanTransmute(ThingDef def)
        {
            if (!HasMetalOrStoneStuffCategory(def))
            {
                return false;
            }

            HashSet<ThingDef> blacklist = GetBlacklistForBuildingDef(this.def);
            return blacklist == null || !blacklist.Contains(def);
        }

        public bool TryEnqueueTask(ThingDef product, int count, out string failReasonKey)
        {
            failReasonKey = null;

            if (product == null)
            {
                failReasonKey = "GR_NaniteTransmuter_NoProduct";
                return false;
            }

            if (count < MinTaskCount)
            {
                failReasonKey = "GR_NaniteTransmuter_MinCount";
                return false;
            }

            float cost = GetTaskCost(product, count);
            if (storedNanites + 0.0001f < cost)
            {
                failReasonKey = "GR_NaniteTransmuter_NotEnoughNanites";
                return false;
            }

            long work = GetTaskWorkTicks(product, count);
            if (work <= 0L)
            {
                work = 1L;
            }

            bool wasEmpty = tasks.Count == 0;
            storedNanites = Mathf.Max(0f, storedNanites - cost);
            tasks.Add(new NaniteTransmuterTask
            {
                product = product,
                count = count,
                cost = cost,
                totalWork = work,
                progressTicks = 0L
            });

            if (wasEmpty)
            {
                workTickAccumulator = 0;
                SyncWorkProgressAndPower(forcePowerRefresh: true);
            }

            return true;
        }

        public bool TryLoadNanites(int amount, out string failReasonKey)
        {
            failReasonKey = null;

            if (amount <= 0)
            {
                failReasonKey = "GR_NaniteTransmuter_InvalidAmount";
                return false;
            }

            float space = MaxStoredNanites - storedNanites;
            if (space < 1f)
            {
                failReasonKey = "GR_NaniteTransmuter_StorageFull";
                return false;
            }

            int toLoad = Mathf.Min(amount, Mathf.FloorToInt(space));
            int loaded = RemoveNanitesFromStorage(toLoad);
            InvalidateNaniteCountCache();
            if (loaded <= 0)
            {
                failReasonKey = "GR_NaniteTransmuter_NoNanitesOnMap";
                return false;
            }

            storedNanites = Mathf.Min(MaxStoredNanites, storedNanites + loaded);
            return true;
        }

        public void CancelTask(NaniteTransmuterTask task)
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

            RefundNanites(task.cost);

            if (wasHead)
            {
                wasAutoWorking = false;
                workTickAccumulator = 0;
                lastWorkSyncTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
                SyncWorkProgressAndPower(forcePowerRefresh: true);
            }
        }

        /// <summary>开发者命令：填满内部灰潮源质存储。</summary>
        public void DebugFillNanites()
        {
            storedNanites = MaxStoredNanites;
        }

        /// <summary>开发者命令：清空内部灰潮源质存储。</summary>
        public void DebugClearNanites()
        {
            storedNanites = 0f;
        }

        /// <summary>开发者命令：立即完成队首配方。</summary>
        public bool DebugCompleteCurrentTask()
        {
            if (tasks.Count == 0)
            {
                return false;
            }

            NaniteTransmuterTask task = tasks[0];
            tasks.RemoveAt(0);
            if (task != null && task.product != null && task.count > 0)
            {
                SpawnProducts(task.product, task.count, true);
            }

            wasAutoWorking = false;
            workTickAccumulator = 0;
            lastWorkSyncTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
            SyncWorkProgressAndPower(forcePowerRefresh: true);
            return true;
        }

        /// <summary>开发者命令：立即完成队列中的全部配方。</summary>
        public int DebugCompleteAllTasks()
        {
            int completed = 0;
            while (tasks.Count > 0)
            {
                NaniteTransmuterTask task = tasks[0];
                tasks.RemoveAt(0);
                completed++;

                if (task != null && task.product != null && task.count > 0)
                {
                    SpawnProducts(task.product, task.count, true);
                }
            }

            if (completed > 0)
            {
                wasAutoWorking = false;
                workTickAccumulator = 0;
                lastWorkSyncTick = Find.TickManager != null ? Find.TickManager.TicksGame : -1;
                SyncWorkProgressAndPower(forcePowerRefresh: true);
            }

            return completed;
        }

        public void InvalidateNaniteCountCache()
        {
            cachedNanitesTime = -1f;
            cachedNanitesMap = null;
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

            while (tasks.Count > 0 && (tasks[0] == null || tasks[0].product == null))
            {
                NaniteTransmuterTask broken = tasks[0];
                tasks.RemoveAt(0);
                if (broken != null)
                {
                    RefundNanites(broken.cost);
                }
            }

            bool powerOn = powerComp != null && powerComp.PowerOn;
            bool brokenDown = breakdownComp != null && breakdownComp.BrokenDown;
            bool autoWorking = powerOn && !brokenDown && tasks.Count > 0;
            wasAutoWorking = autoWorking;

            if (autoWorking)
            {
                NaniteTransmuterTask active = tasks[0];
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
                NaniteTransmuterTask task = tasks[0];
                if (task == null || task.product == null)
                {
                    tasks.RemoveAt(0);
                    if (task != null)
                    {
                        RefundNanites(task.cost);
                    }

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
                    SpawnProducts(task.product, task.count, true);
                }
                else
                {
                    task.progressTicks += elapsed;
                    elapsed = 0L;
                }
            }
        }

        private static CachedProductStats GetCachedProductStats(ThingDef def)
        {
            if (def == null)
            {
                return new CachedProductStats(0f, 1f);
            }

            if (ProductStatsCache.TryGetValue(def, out CachedProductStats stats))
            {
                return stats;
            }

            float mass = Mathf.Max(0f, def.GetStatValueAbstract(StatDefOf.Mass));
            float costPerItem = mass / 0.1f;

            float marketValue = Mathf.Max(0f, def.GetStatValueAbstract(StatDefOf.MarketValue));
            float marketValueMultiplier = 1f;
            if (marketValue > 10f)
            {
                marketValueMultiplier += 0.1f * Mathf.CeilToInt(marketValue - 10f);
            }

            float finalCost = Mathf.Max(0.01f, costPerItem * marketValueMultiplier);

            float timeMultiplier = 1f;
            List<StatModifier> factors = def.stuffProps?.statFactors;
            if (factors != null)
            {
                for (int i = 0; i < factors.Count; i++)
                {
                    StatModifier modifier = factors[i];
                    if (modifier.stat == StatDefOf.MaxHitPoints && modifier.value > 10f)
                    {
                        timeMultiplier = 1f + 0.1f * Mathf.CeilToInt(modifier.value - 10f);
                        break;
                    }
                }
            }

            stats = new CachedProductStats(finalCost, timeMultiplier);
            ProductStatsCache[def] = stats;
            return stats;
        }

        private static HashSet<ThingDef> GetBlacklistForBuildingDef(ThingDef buildingDef)
        {
            if (buildingDef == null)
            {
                return null;
            }

            if (BlacklistByBuildingDef.TryGetValue(buildingDef, out HashSet<ThingDef> set))
            {
                return set;
            }

            DefModExtension_NaniteTransmuterBlacklist ext =
                buildingDef.GetModExtension<DefModExtension_NaniteTransmuterBlacklist>();
            if (ext?.blacklistedDefs != null && ext.blacklistedDefs.Count > 0)
            {
                set = new HashSet<ThingDef>(ext.blacklistedDefs);
            }
            else
            {
                set = null;
            }

            BlacklistByBuildingDef[buildingDef] = set;
            return set;
        }

        private IntVec3 ComputeOutputCell(Map map)
        {
            if (map == null)
            {
                return IntVec3.Invalid;
            }

            DefModExtension_NaniteTransmuterOutput output =
                def.GetModExtension<DefModExtension_NaniteTransmuterOutput>();
            IntVec3 offset = output != null ? output.outputOffset : IntVec3.Zero;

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

        private int CountNanitesInStorageRaw()
        {
            if (Map == null)
            {
                return 0;
            }

            ThingDef naniteDef = GrayRaceDefOf.GR_Nanites;
            if (naniteDef == null)
            {
                return 0;
            }

            List<Thing> things = Map.listerThings.ThingsOfDef(naniteDef);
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

        private int RemoveNanitesFromStorage(int amount)
        {
            if (amount <= 0 || Map == null)
            {
                return 0;
            }

            ThingDef naniteDef = GrayRaceDefOf.GR_Nanites;
            if (naniteDef == null)
            {
                return 0;
            }

            List<Thing> source = Map.listerThings.ThingsOfDef(naniteDef);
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

        private void RefundNanites(float amount)
        {
            if (amount <= 0f)
            {
                return;
            }

            float space = Mathf.Max(0f, MaxStoredNanites - storedNanites);
            float toStore = Mathf.Min(amount, space);
            storedNanites += toStore;

            float overflow = amount - toStore;
            if (overflow > 0.001f && Spawned)
            {
                SpawnProducts(GrayRaceDefOf.GR_Nanites, Mathf.CeilToInt(overflow));
            }
        }

        private void SpawnProducts(ThingDef def, int totalItems, bool playEffect = false)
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
                    Log.Warning($"GR_NaniteTransmuter: 无法在输出格 {outputCell} 放置产物 {def.defName}，已销毁 {stackCount} 个。");
                    thing.Destroy();
                }

                remaining -= stackCount;
            }

            if (def == GrayRaceDefOf.GR_Nanites)
            {
                InvalidateNaniteCountCache();
            }
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Spawned && Map != null && (mode == DestroyMode.Deconstruct || mode == DestroyMode.KillFinalize))
            {
                float refund = storedNanites;
                for (int i = 0; i < tasks.Count; i++)
                {
                    if (tasks[i] != null)
                    {
                        refund += tasks[i].cost;
                    }
                }

                storedNanites = 0f;
                tasks.Clear();
                wasAutoWorking = false;

                if (refund > 0.001f)
                {
                    SpawnProducts(GrayRaceDefOf.GR_Nanites, Mathf.CeilToInt(refund));
                }
            }

            base.Destroy(mode);
        }
    }
}
