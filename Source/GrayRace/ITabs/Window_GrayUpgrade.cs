using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using SD.GrayRace.Defs;
using SD.GrayRace.Hediffs;
using SD.GrayRace.Modules;
using SD.GrayRace.Needs;
using SD.GrayRace.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs
{
    /// <summary>
    /// 灰裔机体超频与纳米改造独立终端窗口（由 Pawn Gizmo 打开）：
    /// 左侧为焦点控制/选择栏（超频时显示能源续航 + 单部位调节 + 全身负载分布；改造时展示选中部位的可选变形与插件），
    /// 中央为大尺寸实机小人立绘与解剖部位节点，
    /// 右侧为自绘纯净化机体机能与状态面板（实时联动变化，不混入原版开发者模式按钮）。
    /// </summary>
    public class Window_GrayUpgrade : Window
    {
        private enum UpgradeWindowMode
        {
            Overclock,
            Upgrade
        }

        private enum UpgradeFilterMode
        {
            All,
            Transformation,
            Plugin
        }

        private sealed class NodePlacement
        {
            public BodyPartRecord part;
            public Rect cardRect;
            public Vector2 lineStart;
            public Vector2 lineEnd;
            public bool drawLeaderLine;
        }

        private const float WindowOuterPadding = 26f;
        private const float TopBarHeight = 40f;
        private const float ColumnGap = 12f;
        private const float LeftColumnWidth = 390f;
        private const float RightColumnWidth = 312f;
        private const float NodeWidth = 116f;
        private const float NodeHeight = 38f;

        private readonly Pawn pawn;
        private UpgradeWindowMode mode = UpgradeWindowMode.Overclock;
        private UpgradeFilterMode upgradeFilter = UpgradeFilterMode.All;
        private bool showApparel = true;

        private BodyPartRecord selectedOverclockPart;
        private BodyPartRecord selectedUpgradePart;

        private Vector2 overclockDistScroll = Vector2.zero;
        private float overclockDistViewHeight;
        private Vector2 upgradeScroll = Vector2.zero;
        private float upgradeViewHeight;
        private Vector2 healthCapScroll = Vector2.zero;
        private float healthCapViewHeight;
        private Vector2 hediffScroll = Vector2.zero;
        private float hediffViewHeight;

        private readonly List<BodyPartRecord> cachedOverclockParts = new List<BodyPartRecord>();
        private readonly List<BodyPartRecord> cachedUpgradeParts = new List<BodyPartRecord>();
        private readonly HashSet<BodyPartRecord> cachedUpgradePartSet = new HashSet<BodyPartRecord>();
        private readonly Dictionary<BodyPartRecord, (bool hasTransform, bool hasPlugin)> partActiveKinds =
            new Dictionary<BodyPartRecord, (bool, bool)>();
        private readonly List<GRUpgradeDef> partUpgradesBuffer = new List<GRUpgradeDef>();
        private readonly List<GRUpgradeDef> transformsBuffer = new List<GRUpgradeDef>();
        private readonly List<GRUpgradeDef> pluginsBuffer = new List<GRUpgradeDef>();
        private readonly List<NodePlacement> nodePlacementsBuffer = new List<NodePlacement>();
        private readonly List<PawnCapacityDef> cachedCapacities = new List<PawnCapacityDef>();
        private readonly HashSet<HediffDef> upgradeHediffSet = new HashSet<HediffDef>();

        private bool lastPendingInstall;
        private int lastHediffCount = -1;
        private bool refreshUpgradeRequested;

        public Window_GrayUpgrade(Pawn pawn)
        {
            this.pawn = pawn;
            doWindowBackground = false;
            drawShadow = false;
            doCloseX = true;
            doCloseButton = false;
            draggable = true;
            resizeable = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            preventCameraMotion = false;
        }

        protected override float Margin => 0f;

        public override Vector2 InitialSize => new Vector2(
            Mathf.Min(1380f, UI.screenWidth - 40f),
            Mathf.Min(780f, UI.screenHeight - 60f));

        private OverclockModule OverclockComp => pawn?.GetManager()?.overclockModule;
        private UpgradeModule UpgradeComp => pawn?.GetManager()?.upgradeModule;

        private BodyPartRecord ActiveSelectedPart
        {
            get => mode == UpgradeWindowMode.Overclock ? selectedOverclockPart : selectedUpgradePart;
            set
            {
                if (mode == UpgradeWindowMode.Overclock)
                {
                    selectedOverclockPart = value;
                }
                else if (selectedUpgradePart != value)
                {
                    selectedUpgradePart = value;
                    upgradeScroll = Vector2.zero;
                    upgradeViewHeight = 0f;
                    RefreshSelectedPartUpgrades();
                }
            }
        }

        internal static void OpenFor(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            IList<Window> openWindows = Find.WindowStack.Windows;
            for (int i = 0; i < openWindows.Count; i++)
            {
                if (openWindows[i] is Window_GrayUpgrade existing && existing.pawn == pawn)
                {
                    return;
                }
            }

            Find.WindowStack.Add(new Window_GrayUpgrade(pawn));
        }

        internal static void ToggleFor(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            IList<Window> openWindows = Find.WindowStack.Windows;
            for (int i = 0; i < openWindows.Count; i++)
            {
                if (openWindows[i] is Window_GrayUpgrade existing && existing.pawn == pawn)
                {
                    existing.Close(true);
                    return;
                }
            }

            OpenFor(pawn);
        }

        public override void PostOpen()
        {
            base.PostOpen();
            RebuildCaches();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || !pawn.IsPlayerControlled)
            {
                Close(false);
                return;
            }

            SyncLiveHealthChanges();

            Color oldColor = GUI.color;
            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            bool oldWrap = Text.WordWrap;

            try
            {
                float now = Time.realtimeSinceStartup;
                GrayUpgradeStyle.DrawErodedWindowBackdrop(inRect, now);

                Rect content = inRect.ContractedBy(WindowOuterPadding);
                Rect topBarRect = new Rect(content.x, content.y, content.width, TopBarHeight);
                Rect bodyRect = new Rect(
                    content.x,
                    topBarRect.yMax + ColumnGap,
                    content.width,
                    content.height - TopBarHeight - ColumnGap);

                float centerWidth = Mathf.Max(380f, bodyRect.width - LeftColumnWidth - RightColumnWidth - ColumnGap * 2f);
                Rect leftRect = new Rect(bodyRect.x, bodyRect.y, LeftColumnWidth, bodyRect.height);
                Rect centerRect = new Rect(leftRect.xMax + ColumnGap, bodyRect.y, centerWidth, bodyRect.height);
                Rect rightRect = new Rect(centerRect.xMax + ColumnGap, bodyRect.y, RightColumnWidth, bodyRect.height);

                DrawTopBar(topBarRect);
                DrawLeftFocusColumn(leftRect);
                DrawAnatomicalColumn(centerRect, now);
                DrawRightStatusColumn(rightRect);

                if (refreshUpgradeRequested)
                {
                    refreshUpgradeRequested = false;
                    RefreshPartActiveKinds();
                    RefreshSelectedPartUpgrades();
                    SyncLiveStateSnapshot();
                }
            }
            finally
            {
                GUI.color = oldColor;
                Text.Anchor = oldAnchor;
                Text.Font = oldFont;
                Text.WordWrap = oldWrap;
            }
        }

        private void DrawTopBar(Rect rect)
        {
            GrayUpgradeStyle.DrawZoneFrame(rect, GrayUpgradeStyle.BrightBlue);

            float x = rect.x + 8f;
            float y = rect.y + 6f;
            const float btnH = 28f;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayUpgradeStyle.TextMain;
            string pawnName = pawn.LabelShortCap;
            float nameWidth = Mathf.Clamp(Text.CalcSize(pawnName).x + 12f, 64f, 150f);
            Widgets.Label(new Rect(x, y, nameWidth, btnH), $"<b>{pawnName}</b>");
            x += nameWidth + 6f;

            if (GrayUpgradeStyle.DrawFlatButton(
                    new Rect(x, y, 108f, btnH),
                    "超频控制",
                    GrayUpgradeStyle.BrightBlue,
                    enabled: true,
                    primary: mode == UpgradeWindowMode.Overclock))
            {
                SwitchMode(UpgradeWindowMode.Overclock);
            }
            x += 114f;

            if (GrayUpgradeStyle.DrawFlatButton(
                    new Rect(x, y, 108f, btnH),
                    "机体改造",
                    GrayUpgradeStyle.BrightGreen,
                    enabled: true,
                    primary: mode == UpgradeWindowMode.Upgrade))
            {
                SwitchMode(UpgradeWindowMode.Upgrade);
            }

            float rightEdge = rect.xMax - 12f;
            if (mode == UpgradeWindowMode.Overclock)
            {
                float totalEnergy = CalculateTotalOverclockEnergy();
                bool anyActive = OverclockComp != null && cachedOverclockParts.Any(p => OverclockComp.GetOverclockLevel(p) > 0.001f);

                Rect resetBtn = new Rect(rightEdge - 88f, y, 88f, btnH);
                if (GrayUpgradeStyle.DrawFlatButton(resetBtn, "全部归零", GrayUpgradeStyle.AlertRed, enabled: anyActive))
                {
                    ResetAllOverclock();
                }

                Rect loadPill = new Rect(resetBtn.x - 154f, y + 3f, 146f, 22f);
                GrayUpgradeStyle.DrawPill(
                    loadPill,
                    $"超频能耗 +{totalEnergy:P0}",
                    totalEnergy > 0.001f ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.BrightBlue);
            }
            else if (UpgradeComp != null)
            {
                if (UpgradeComp.TryGetPendingPluginInstall(out GRUpgradeDef pendingDef, out BodyPartRecord pendingPart))
                {
                    Rect pendingPill = new Rect(rightEdge - 260f, y + 3f, 260f, 22f);
                    GrayUpgradeStyle.DrawPill(
                        pendingPill,
                        $"安装中: {pendingDef.LabelCap} → {pendingPart?.LabelCap}",
                        GrayUpgradeStyle.WarnAmber);
                }
                else
                {
                    int transCount = 0;
                    int plugCount = 0;
                    foreach ((bool hasTransform, bool hasPlugin) entry in partActiveKinds.Values)
                    {
                        if (entry.hasTransform) transCount++;
                        if (entry.hasPlugin) plugCount++;
                    }

                    Rect plugPill = new Rect(rightEdge - 108f, y + 3f, 108f, 22f);
                    Rect transPill = new Rect(plugPill.x - 114f, y + 3f, 108f, 22f);
                    GrayUpgradeStyle.DrawPill(transPill, $"已变形部位: {transCount}", GrayUpgradeStyle.BrightBlue);
                    GrayUpgradeStyle.DrawPill(plugPill, $"已装插件部位: {plugCount}", GrayUpgradeStyle.BrightGreen);
                }
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawLeftFocusColumn(Rect rect)
        {
            if (mode == UpgradeWindowMode.Overclock)
            {
                DrawLeftOverclockColumn(rect);
            }
            else
            {
                DrawLeftUpgradeColumn(rect);
            }
        }

        private void DrawLeftOverclockColumn(Rect rect)
        {
            GrayUpgradeStyle.DrawZoneFrame(rect, GrayUpgradeStyle.BrightBlue);
            Rect inner = rect.ContractedBy(8f);

            float y = GrayUpgradeStyle.DrawZoneHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                "能源续航与超频调度",
                GrayUpgradeStyle.BrightBlue);
            y += 6f;

            // 1. 顶部：机体能源与续航预估卡（来自 Need_GrayRaceEnergy）
            Rect energyCard = new Rect(inner.x, y, inner.width, 96f);
            DrawEnergyEnduranceCard(energyCard);
            y = energyCard.yMax + 8f;

            // 2. 中部：当前选中部位精细调节卡
            Rect partCard = new Rect(inner.x, y, inner.width, 226f);
            DrawSelectedOverclockCard(partCard);
            y = partCard.yMax + 8f;

            // 3. 底部：全身超频能耗分布清单
            y = GrayUpgradeStyle.DrawZoneHeader(
                new Rect(inner.x, y, inner.width, 22f),
                "全身超频负载分布",
                GrayUpgradeStyle.BrightGreen,
                $"{cachedOverclockParts.Count} 部位");
            y += 4f;

            Rect listOuter = new Rect(inner.x, y, inner.width, Mathf.Max(40f, inner.yMax - y));
            Widgets.DrawBoxSolidWithOutline(listOuter, GrayUpgradeStyle.InkGreenDeep, GrayUpgradeStyle.SoftInkLine, 1);

            Rect scrollOuter = listOuter.ContractedBy(4f);
            Rect viewRect = new Rect(0f, 0f, scrollOuter.width - 16f, Mathf.Max(scrollOuter.height, overclockDistViewHeight));
            Widgets.BeginScrollView(scrollOuter, ref overclockDistScroll, viewRect);

            float curY = 0f;
            float totalFactor = CalculateTotalOverclockEnergy();

            for (int i = 0; i < cachedOverclockParts.Count; i++)
            {
                BodyPartRecord part = cachedOverclockParts[i];
                float level = OverclockComp != null ? OverclockComp.GetOverclockLevel(part) : 0f;
                float maxLevel = OverclockComp != null ? OverclockComp.GetMaxOverclockLevel(part) : 1f;
                float energyCost = OverclockUtility.GetEnergyCost(part, level);
                bool selected = part == selectedOverclockPart;
                bool isCore = OverclockUtility.IsCorePart(part);

                Rect row = new Rect(0f, curY, viewRect.width, 30f);
                bool hovered = Mouse.IsOver(row);
                Color accent = selected
                    ? GrayUpgradeStyle.BrightGreen
                    : (isCore ? GrayUpgradeStyle.WarnAmber : (level > 0.001f ? GrayUpgradeStyle.BrightBlue : GrayUpgradeStyle.SoftInkLine));

                Widgets.DrawBoxSolidWithOutline(
                    row,
                    selected
                        ? new Color(GrayUpgradeStyle.BrightGreen.r, GrayUpgradeStyle.BrightGreen.g, GrayUpgradeStyle.BrightGreen.b, 0.16f)
                        : (hovered ? new Color(GrayUpgradeStyle.BrightBlue.r, GrayUpgradeStyle.BrightBlue.g, GrayUpgradeStyle.BrightBlue.b, 0.10f) : GrayUpgradeStyle.InkGreenSurface),
                    selected ? GrayUpgradeStyle.BrightGreen : new Color(accent.r, accent.g, accent.b, 0.45f),
                    1);

                // 迷你占比底条
                float ratio = maxLevel > 0.001f ? Mathf.Clamp01(level / maxLevel) : 0f;
                if (ratio > 0.001f)
                {
                    Widgets.DrawBoxSolid(
                        new Rect(row.x + 1f, row.yMax - 3f, (row.width - 2f) * ratio, 2f),
                        isCore ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.BrightBlue);
                }

                Text.Font = GameFont.Tiny;
                Text.WordWrap = false;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = isCore ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.TextMain;
                string partTitle = (isCore ? "⚡ " : string.Empty) + part.LabelCap;
                Widgets.Label(new Rect(row.x + 6f, row.y, 130f, row.height - 2f), partTitle.Truncate(130f));

                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = level > 0.001f ? GrayUpgradeStyle.TextBlue : GrayUpgradeStyle.TextMuted;
                string shareText = totalFactor > 0.001f && energyCost > 0.001f
                    ? $"{level:P0}  (+{energyCost:P0})"
                    : $"{level:P0}";
                Widgets.Label(new Rect(row.x + 136f, row.y, row.width - 172f, row.height - 2f), shareText);
                Text.WordWrap = true;

                Rect zeroBtn = new Rect(row.xMax - 26f, row.y + 4f, 22f, 22f);
                if (GrayUpgradeStyle.DrawFlatButton(
                        zeroBtn,
                        "×",
                        GrayUpgradeStyle.AlertRed,
                        enabled: level > 0.001f,
                        font: GameFont.Tiny))
                {
                    OverclockComp?.SetOverclockLevel(part, 0f);
                }

                if (Widgets.ButtonInvisible(new Rect(row.x, row.y, row.width - 28f, row.height)))
                {
                    selectedOverclockPart = part;
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                curY += 34f;
            }

            if (Event.current.type == EventType.Layout)
            {
                overclockDistViewHeight = curY + 4f;
            }

            Widgets.EndScrollView();
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawEnergyEnduranceCard(Rect rect)
        {
            Widgets.DrawBoxSolidWithOutline(rect, GrayUpgradeStyle.InkGreenDeep, GrayUpgradeStyle.SoftInkLine, 1);

            Need_GrayRaceEnergy energyNeed = pawn.needs?.TryGetNeed<Need_GrayRaceEnergy>();
            float totalFactor = CalculateTotalOverclockEnergy();
            float mult = 1f + totalFactor;

            float x = rect.x + 10f;
            float y = rect.y + 6f;
            float w = rect.width - 20f;

            if (energyNeed == null)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = GrayUpgradeStyle.TextBlue;
                Widgets.Label(rect, $"超频额外能耗倍率: ×{mult:0.##} (+{totalFactor:P0})");
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            float cur = energyNeed.CurLevel;
            float max = Mathf.Max(0.01f, energyNeed.MaxLevel);
            float basePerDay = energyNeed.def != null ? energyNeed.def.fallPerDay : 0f;
            float actualPerDay = basePerDay * mult;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayUpgradeStyle.TextMain;
            Widgets.Label(new Rect(x, y, w * 0.55f, 18f), $"灰潮能源储备: {cur:F1} / {max:F0}");

            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = totalFactor > 0.001f ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.TextGreen;
            Widgets.Label(new Rect(x + w * 0.5f, y, w * 0.5f, 18f), $"消耗倍率 ×{mult:0.##}");
            y += 20f;

            Color gaugeColor = energyNeed.CurLevelPercentage < 0.25f
                ? GrayUpgradeStyle.AlertRed
                : (totalFactor > 0.5f ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.BrightGreen);
            GrayUpgradeStyle.DrawInkGauge(
                new Rect(x, y, w, 20f),
                cur / max,
                gaugeColor,
                $"{(cur / max):P0}");
            y += 24f;

            string enduranceText;
            string baseEnduranceText;
            if (actualPerDay > 0.001f)
            {
                int remainTicks = Mathf.Clamp(Mathf.RoundToInt(cur / actualPerDay * 60000f), 0, int.MaxValue);
                int baseTicks = Mathf.Clamp(Mathf.RoundToInt(cur / Mathf.Max(0.001f, basePerDay) * 60000f), 0, int.MaxValue);
                enduranceText = $"预计续航: {remainTicks.ToStringTicksToPeriod()}";
                baseEnduranceText = totalFactor > 0.001f
                    ? $"基础 {baseTicks.ToStringTicksToPeriod()} · 日耗 {actualPerDay:F1}"
                    : $"日耗 {actualPerDay:F1} / 天";
            }
            else
            {
                enduranceText = "预计续航: 稳定";
                baseEnduranceText = "无常规消耗";
            }

            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = totalFactor > 0.001f ? GrayUpgradeStyle.TextBlue : GrayUpgradeStyle.TextGreen;
            Widgets.Label(new Rect(x, y, w, 18f), $"<b>{enduranceText}</b>");
            y += 18f;

            GUI.color = GrayUpgradeStyle.TextMuted;
            Widgets.Label(new Rect(x, y, w, 18f), baseEnduranceText);
        }

        private void DrawSelectedOverclockCard(Rect rect)
        {
            Widgets.DrawBoxSolidWithOutline(rect, GrayUpgradeStyle.InkGreenDeep, GrayUpgradeStyle.BrightBlue, 1);

            if (OverclockComp == null || selectedOverclockPart == null)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = GrayUpgradeStyle.TextMuted;
                Widgets.Label(rect, "请在中间人体图点击选择可超频部位。");
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            float x = rect.x + 10f;
            float y = rect.y + 8f;
            float w = rect.width - 20f;

            float maxLevel = OverclockComp.GetMaxOverclockLevel(selectedOverclockPart);
            float currentLevel = Mathf.Clamp(OverclockComp.GetOverclockLevel(selectedOverclockPart), 0f, maxLevel);
            bool isCore = OverclockUtility.IsCorePart(selectedOverclockPart);
            bool capBoosted = maxLevel > OverclockComp.BaseOverclockCap + 0.001f;
            string statName = OverclockUtility.GetAffectedStatLabel(selectedOverclockPart);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayUpgradeStyle.TextMain;
            Widgets.Label(new Rect(x, y, w - 110f, 22f), $"<b>{selectedOverclockPart.LabelCap}</b>");

            GrayUpgradeStyle.DrawPill(
                new Rect(rect.xMax - 110f, y + 1f, 100f, 20f),
                isCore ? "核心 · 2×能耗" : "标准 · 1×能耗",
                isCore ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.BrightBlue);
            y += 26f;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayUpgradeStyle.TextBlue;
            Widgets.Label(new Rect(x, y, w * 0.56f, 18f), $"当前出力: {currentLevel:P0} / {maxLevel:P0}");

            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = capBoosted ? GrayUpgradeStyle.TextGreen : GrayUpgradeStyle.TextMuted;
            Widgets.Label(
                new Rect(x + w * 0.5f, y, w * 0.5f, 18f),
                capBoosted ? $"上限已强化 ({maxLevel:P0})" : $"基础上限 ({OverclockComp.BaseOverclockCap:P0})");
            y += 20f;

            float ratio = maxLevel > 0.0001f ? currentLevel / maxLevel : 0f;
            GrayUpgradeStyle.DrawInkGauge(
                new Rect(x, y, w, 22f),
                ratio,
                isCore ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.BrightBlue,
                $"{currentLevel:P0}");
            y += 25f;

            GUI.color = GrayUpgradeStyle.BrightBlue;
            float sliderVal = Widgets.HorizontalSlider(new Rect(x, y, w, 22f), currentLevel, 0f, maxLevel, true);
            GUI.color = Color.white;
            float snappedVal = Mathf.Clamp(Mathf.Round(sliderVal * 20f) / 20f, 0f, maxLevel);
            if (Mathf.Abs(snappedVal - currentLevel) > 0.005f)
            {
                OverclockComp.SetOverclockLevel(selectedOverclockPart, snappedVal);
                currentLevel = snappedVal;
            }
            y += 26f;

            const float gap = 5f;
            float btnW = (w - gap * 4f) / 5f;
            for (int i = 0; i <= 4; i++)
            {
                float pct = maxLevel * (i * 0.25f);
                bool activePreset = Mathf.Abs(currentLevel - pct) < 0.015f;
                if (GrayUpgradeStyle.DrawFlatButton(
                        new Rect(x + i * (btnW + gap), y, btnW, 24f),
                        $"{pct:P0}",
                        activePreset ? GrayUpgradeStyle.BrightGreen : GrayUpgradeStyle.BrightBlue,
                        enabled: maxLevel > 0f || i == 0,
                        primary: activePreset,
                        font: GameFont.Tiny))
                {
                    OverclockComp.SetOverclockLevel(selectedOverclockPart, pct);
                    currentLevel = pct;
                }
            }
            y += 32f;

            float statBonus = OverclockUtility.GetStatBonus(selectedOverclockPart, currentLevel);
            float partEnergy = OverclockUtility.GetEnergyCost(selectedOverclockPart, currentLevel);

            Rect readoutBox = new Rect(x, y, w, 40f);
            Widgets.DrawBoxSolidWithOutline(readoutBox, GrayUpgradeStyle.InkGreenSurface, GrayUpgradeStyle.SoftInkLine, 1);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayUpgradeStyle.TextGreen;
            Widgets.Label(new Rect(readoutBox.x + 8f, readoutBox.y + 2f, readoutBox.width - 16f, 18f),
                $"部位属性增益: {statName} +{statBonus:P0}");
            GUI.color = GrayUpgradeStyle.WarnAmber;
            Widgets.Label(new Rect(readoutBox.x + 8f, readoutBox.y + 20f, readoutBox.width - 16f, 18f),
                $"本部位能耗负载: +{partEnergy:P0}");

            if (GrayUpgradeStyle.DrawFlatButton(
                    new Rect(x, rect.yMax - 28f, w, 22f),
                    "归零此部位",
                    GrayUpgradeStyle.AlertRed,
                    enabled: currentLevel > 0.001f,
                    font: GameFont.Tiny))
            {
                OverclockComp.SetOverclockLevel(selectedOverclockPart, 0f);
            }
        }

        private void DrawLeftUpgradeColumn(Rect rect)
        {
            GrayUpgradeStyle.DrawZoneFrame(rect, GrayUpgradeStyle.BrightGreen);
            Rect inner = rect.ContractedBy(8f);

            string subtitle = selectedUpgradePart != null ? selectedUpgradePart.LabelCap.ToString() : null;
            float y = GrayUpgradeStyle.DrawZoneHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                "部位改造方案",
                GrayUpgradeStyle.BrightGreen,
                subtitle);
            y += 8f;

            if (UpgradeComp == null)
            {
                DrawCenteredMessage(new Rect(inner.x, y, inner.width, inner.yMax - y), "升级模块不可用。");
                return;
            }

            if (selectedUpgradePart == null)
            {
                DrawCenteredMessage(new Rect(inner.x, y, inner.width, inner.yMax - y), "请在中间人体图点击选择要改造的部位。");
                return;
            }

            transformsBuffer.Clear();
            pluginsBuffer.Clear();
            for (int i = 0; i < partUpgradesBuffer.Count; i++)
            {
                GRUpgradeDef def = partUpgradesBuffer[i];
                if (def.IsTransformation) transformsBuffer.Add(def);
                else pluginsBuffer.Add(def);
            }

            if (UpgradeComp.TryGetPendingPluginInstall(out GRUpgradeDef pendingDef, out BodyPartRecord pendingPart))
            {
                Rect pendingBox = new Rect(inner.x, y, inner.width, 22f);
                GrayUpgradeStyle.DrawPill(
                    pendingBox,
                    $"队列安装中: {pendingDef.LabelCap} → {pendingPart?.LabelCap}",
                    GrayUpgradeStyle.WarnAmber);
                y += 28f;
            }

            const float gap = 6f;
            float fw = (inner.width - gap * 2f) / 3f;
            if (GrayUpgradeStyle.DrawFlatButton(
                    new Rect(inner.x, y, fw, 26f),
                    $"全部 ({partUpgradesBuffer.Count})",
                    GrayUpgradeStyle.BrightBlue,
                    primary: upgradeFilter == UpgradeFilterMode.All,
                    font: GameFont.Tiny))
            {
                upgradeFilter = UpgradeFilterMode.All;
                upgradeScroll = Vector2.zero;
            }

            if (GrayUpgradeStyle.DrawFlatButton(
                    new Rect(inner.x + fw + gap, y, fw, 26f),
                    $"纳米变形 ({transformsBuffer.Count})",
                    GrayUpgradeStyle.BrightBlue,
                    primary: upgradeFilter == UpgradeFilterMode.Transformation,
                    font: GameFont.Tiny))
            {
                upgradeFilter = UpgradeFilterMode.Transformation;
                upgradeScroll = Vector2.zero;
            }

            if (GrayUpgradeStyle.DrawFlatButton(
                    new Rect(inner.x + (fw + gap) * 2f, y, fw, 26f),
                    $"硬件插件 ({pluginsBuffer.Count})",
                    GrayUpgradeStyle.BrightGreen,
                    primary: upgradeFilter == UpgradeFilterMode.Plugin,
                    font: GameFont.Tiny))
            {
                upgradeFilter = UpgradeFilterMode.Plugin;
                upgradeScroll = Vector2.zero;
            }
            y += 32f;

            Rect scrollOuter = new Rect(inner.x, y, inner.width, Mathf.Max(40f, inner.yMax - y));
            Rect viewRect = new Rect(0f, 0f, scrollOuter.width - 16f, Mathf.Max(scrollOuter.height, upgradeViewHeight));
            Widgets.BeginScrollView(scrollOuter, ref upgradeScroll, viewRect);

            float curY = 0f;
            float contentW = viewRect.width;
            bool showTrans = upgradeFilter == UpgradeFilterMode.All || upgradeFilter == UpgradeFilterMode.Transformation;
            bool showPlug = upgradeFilter == UpgradeFilterMode.All || upgradeFilter == UpgradeFilterMode.Plugin;

            if (partUpgradesBuffer.Count == 0)
            {
                DrawCenteredMessage(new Rect(0f, 0f, contentW, 70f), "该部位暂无可用改造方案。");
                curY = 76f;
            }
            else
            {
                if (showTrans)
                {
                    if (transformsBuffer.Count > 0)
                    {
                        curY = DrawUpgradeGroupHeader(curY, contentW, "纳米变形 · 瞬时重构", GrayUpgradeStyle.BrightBlue);
                        for (int i = 0; i < transformsBuffer.Count; i++)
                        {
                            DrawUpgradeCard(ref curY, contentW, transformsBuffer[i]);
                        }
                        curY += 4f;
                    }
                    else if (upgradeFilter == UpgradeFilterMode.Transformation)
                    {
                        DrawCenteredMessage(new Rect(0f, curY, contentW, 64f), "该部位暂无可用纳米变形。");
                        curY += 70f;
                    }
                }

                if (showPlug)
                {
                    if (pluginsBuffer.Count > 0)
                    {
                        curY = DrawUpgradeGroupHeader(curY, contentW, "硬件插件 · 物理装配", GrayUpgradeStyle.BrightGreen);
                        for (int i = 0; i < pluginsBuffer.Count; i++)
                        {
                            DrawUpgradeCard(ref curY, contentW, pluginsBuffer[i]);
                        }
                    }
                    else if (upgradeFilter == UpgradeFilterMode.Plugin)
                    {
                        DrawCenteredMessage(new Rect(0f, curY, contentW, 64f), "该部位暂无可用硬件插件。");
                        curY += 70f;
                    }
                }
            }

            if (Event.current.type == EventType.Layout)
            {
                upgradeViewHeight = curY + 6f;
            }

            Widgets.EndScrollView();
        }

        private void DrawAnatomicalColumn(Rect rect, float now)
        {
            GrayUpgradeStyle.DrawZoneFrame(rect, GrayUpgradeStyle.BrightGreen);
            Rect canvas = rect.ContractedBy(8f);

            Vector2 center = new Vector2(canvas.center.x, canvas.center.y + 4f);
            // 放大中央实机小人立绘
            float portraitW = Mathf.Min(360f, canvas.width * 0.64f);
            float portraitH = Mathf.Min(440f, canvas.height * 0.74f);
            Rect portraitRect = new Rect(center.x - portraitW * 0.5f, center.y - portraitH * 0.5f, portraitW, portraitH);

            if (Event.current.type == EventType.Repaint)
            {
                float ringR = Mathf.Min(canvas.width, canvas.height) * 0.36f;
                NaniteConsoleUI.DrawPolygonRing(
                    center,
                    ringR,
                    28,
                    now * 0.14f,
                    new Color(GrayUpgradeStyle.BrightBlue.r, GrayUpgradeStyle.BrightBlue.g, GrayUpgradeStyle.BrightBlue.b, 0.22f),
                    1f,
                    dashed: false);
                NaniteConsoleUI.DrawPolygonRing(
                    center,
                    ringR * 0.72f,
                    22,
                    -now * 0.22f,
                    new Color(GrayUpgradeStyle.BrightGreen.r, GrayUpgradeStyle.BrightGreen.g, GrayUpgradeStyle.BrightGreen.b, 0.24f),
                    1f,
                    dashed: true);
            }

            RenderTexture portrait = PortraitsCache.Get(
                pawn,
                new Vector2(portraitW, portraitH),
                Rot4.South,
                Vector3.zero,
                0.96f,
                supersample: true,
                compensateForUIScale: true,
                renderHeadgear: showApparel,
                renderClothes: showApparel);
            if (portrait != null)
            {
                GUI.DrawTexture(portraitRect, portrait, ScaleMode.ScaleToFit, true);
            }

            // 左上角切换衣物显示
            Rect apparelBtnRect = new Rect(canvas.x + 4f, canvas.y + 4f, 108f, 26f);
            if (GrayUpgradeStyle.DrawFlatButton(
                    apparelBtnRect,
                    showApparel ? "衣物: 显示" : "衣物: 隐藏",
                    showApparel ? GrayUpgradeStyle.BrightBlue : GrayUpgradeStyle.BrightGreen,
                    enabled: true,
                    primary: !showApparel,
                    font: GameFont.Tiny))
            {
                showApparel = !showApparel;
            }

            BuildNodePlacements(canvas, center, portraitRect);

            if (Event.current.type == EventType.Repaint)
            {
                BodyPartRecord currentSel = ActiveSelectedPart;
                for (int i = 0; i < nodePlacementsBuffer.Count; i++)
                {
                    NodePlacement placement = nodePlacementsBuffer[i];
                    if (!placement.drawLeaderLine) continue;

                    bool selected = placement.part == currentSel;
                    Color lineColor = selected
                        ? GrayUpgradeStyle.BrightGreen
                        : new Color(GrayUpgradeStyle.BrightBlue.r, GrayUpgradeStyle.BrightBlue.g, GrayUpgradeStyle.BrightBlue.b, 0.65f);
                    Widgets.DrawLine(placement.lineStart, placement.lineEnd, lineColor, selected ? 2f : 1f);
                    Widgets.DrawBoxSolid(
                        new Rect(placement.lineEnd.x - 2.5f, placement.lineEnd.y - 2.5f, 5f, 5f),
                        selected ? GrayUpgradeStyle.BrightGreen : GrayUpgradeStyle.BrightBlue);
                }
            }

            for (int i = 0; i < nodePlacementsBuffer.Count; i++)
            {
                DrawPartNodeCard(nodePlacementsBuffer[i]);
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawPartNodeCard(NodePlacement placement)
        {
            BodyPartRecord part = placement.part;
            Rect rect = placement.cardRect;
            bool selected = part == ActiveSelectedPart;
            bool hovered = Mouse.IsOver(rect);

            if (mode == UpgradeWindowMode.Overclock)
            {
                float level = OverclockComp != null ? OverclockComp.GetOverclockLevel(part) : 0f;
                float maxLevel = OverclockComp != null ? OverclockComp.GetMaxOverclockLevel(part) : 1f;
                bool isCore = OverclockUtility.IsCorePart(part);

                Color accent = selected
                    ? GrayUpgradeStyle.BrightGreen
                    : (isCore ? GrayUpgradeStyle.WarnAmber : (level > 0.001f ? GrayUpgradeStyle.BrightBlue : GrayUpgradeStyle.SoftInkLine));
                Color fill = selected
                    ? new Color(GrayUpgradeStyle.BrightGreen.r, GrayUpgradeStyle.BrightGreen.g, GrayUpgradeStyle.BrightGreen.b, 0.22f)
                    : (hovered ? new Color(GrayUpgradeStyle.BrightBlue.r, GrayUpgradeStyle.BrightBlue.g, GrayUpgradeStyle.BrightBlue.b, 0.16f) : GrayUpgradeStyle.InkGreenDeep);

                Widgets.DrawBoxSolidWithOutline(rect, fill, hovered || selected ? GrayUpgradeStyle.TextMain : accent, selected ? 2 : 1);

                Text.Font = GameFont.Tiny;
                Text.WordWrap = false;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = isCore ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.TextMain;
                string title = (isCore ? "⚡ " : string.Empty) + part.LabelCap;
                Widgets.Label(new Rect(rect.x + 6f, rect.y + 2f, rect.width - 12f, 17f), title.Truncate(rect.width - 12f));

                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = level > 0.001f ? GrayUpgradeStyle.TextBlue : GrayUpgradeStyle.TextMuted;
                Widgets.Label(new Rect(rect.x + 6f, rect.y + 18f, rect.width - 12f, 16f), $"{level:P0}");

                float ratio = maxLevel > 0.001f ? Mathf.Clamp01(level / maxLevel) : 0f;
                if (ratio > 0.001f)
                {
                    Widgets.DrawBoxSolid(
                        new Rect(rect.x + 2f, rect.yMax - 3f, (rect.width - 4f) * ratio, 2f),
                        isCore ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.BrightBlue);
                }

                Text.WordWrap = true;
            }
            else
            {
                // 升级模式：缩小框仅显示部位名称与极简激活状态点，不展示升级明细
                partActiveKinds.TryGetValue(part, out (bool hasTransform, bool hasPlugin) kinds);
                bool hasAny = kinds.hasTransform || kinds.hasPlugin;
                bool pendingHere = UpgradeComp != null
                    && UpgradeComp.TryGetPendingPluginInstall(out _, out BodyPartRecord pendingPart)
                    && pendingPart == part;

                Color accent = selected
                    ? GrayUpgradeStyle.BrightGreen
                    : (pendingHere
                        ? GrayUpgradeStyle.WarnAmber
                        : (kinds.hasPlugin
                            ? GrayUpgradeStyle.BrightGreen
                            : (kinds.hasTransform ? GrayUpgradeStyle.BrightBlue : GrayUpgradeStyle.SoftInkLine)));
                Color fill = selected
                    ? new Color(GrayUpgradeStyle.BrightGreen.r, GrayUpgradeStyle.BrightGreen.g, GrayUpgradeStyle.BrightGreen.b, 0.22f)
                    : (hovered ? new Color(GrayUpgradeStyle.BrightBlue.r, GrayUpgradeStyle.BrightBlue.g, GrayUpgradeStyle.BrightBlue.b, 0.16f) : GrayUpgradeStyle.InkGreenDeep);

                Widgets.DrawBoxSolidWithOutline(rect, fill, hovered || selected ? GrayUpgradeStyle.TextMain : accent, selected ? 2 : 1);

                if (hasAny || pendingHere)
                {
                    Color dot = pendingHere
                        ? GrayUpgradeStyle.WarnAmber
                        : (kinds.hasPlugin ? GrayUpgradeStyle.BrightGreen : GrayUpgradeStyle.BrightBlue);
                    Widgets.DrawBoxSolid(new Rect(rect.x + 6f, rect.center.y - 3f, 5f, 5f), dot);
                }

                Text.Font = GameFont.Tiny;
                Text.WordWrap = false;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = hasAny ? GrayUpgradeStyle.TextGreen : GrayUpgradeStyle.TextMain;
                float leftPad = (hasAny || pendingHere) ? 14f : 6f;
                Widgets.Label(
                    new Rect(rect.x + leftPad, rect.y, rect.width - leftPad - 6f, rect.height),
                    part.LabelCap.ToString().Truncate(rect.width - leftPad - 6f));
                Text.WordWrap = true;
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            if (Widgets.ButtonInvisible(rect))
            {
                ActiveSelectedPart = part;
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        /// <summary>
        /// 右侧自绘状态面板：直接从 Pawn 读取机能效率与可见 Hediff，不调用原版 HealthCardUtility UI，避免出现开发者模式控件。
        /// </summary>
        private void DrawRightStatusColumn(Rect rect)
        {
            GrayUpgradeStyle.DrawZoneFrame(rect, GrayUpgradeStyle.BrightBlue);
            Rect inner = rect.ContractedBy(8f);

            float y = GrayUpgradeStyle.DrawZoneHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                "机体机能状态",
                GrayUpgradeStyle.BrightGreen,
                pawn.Downed ? "Downed".Translate().CapitalizeFirst().ToString() : null);
            y += 6f;

            // 上半区：疼痛与各项机能能力实时读数
            float capAreaHeight = Mathf.Min(230f, inner.height * 0.40f);
            Rect capOuter = new Rect(inner.x, y, inner.width, capAreaHeight);
            Widgets.DrawBoxSolidWithOutline(capOuter, GrayUpgradeStyle.InkGreenDeep, GrayUpgradeStyle.SoftInkLine, 1);

            Rect capScrollOuter = capOuter.ContractedBy(4f);
            Rect capView = new Rect(0f, 0f, capScrollOuter.width - 16f, Mathf.Max(capScrollOuter.height, healthCapViewHeight));
            Widgets.BeginScrollView(capScrollOuter, ref healthCapScroll, capView);

            float cy = 2f;
            Pair<string, Color> painPair = HealthCardUtility.GetPainLabel(pawn);
            DrawCapacityRow(
                new Rect(0f, cy, capView.width, 24f),
                "Pain".Translate().CapitalizeFirst(),
                painPair.First,
                painPair.Second,
                0f,
                showBar: false,
                () => HealthCardUtility.GetPainTip(pawn),
                1001);
            cy += 25f;

            for (int i = 0; i < cachedCapacities.Count; i++)
            {
                PawnCapacityDef cap = cachedCapacities[i];
                if (!cap.CanShowOnPawn(pawn))
                {
                    continue;
                }

                float level = pawn.health?.capacities != null ? pawn.health.capacities.GetLevel(cap) : 0f;
                Color valColor = level > 1.02f
                    ? GrayUpgradeStyle.BrightBlue
                    : (level >= 0.85f
                        ? GrayUpgradeStyle.BrightGreen
                        : (level >= 0.50f ? GrayUpgradeStyle.WarnAmber : GrayUpgradeStyle.AlertRed));

                DrawCapacityRow(
                    new Rect(0f, cy, capView.width, 24f),
                    cap.GetLabelFor(pawn).CapitalizeFirst(),
                    $"{level:P0}",
                    valColor,
                    level,
                    showBar: true,
                    () => HealthCardUtility.GetPawnCapacityTip(pawn, cap),
                    2000 + cap.shortHash);
                cy += 25f;
            }

            if (Event.current.type == EventType.Layout)
            {
                healthCapViewHeight = cy + 4f;
            }

            Widgets.EndScrollView();

            y = capOuter.yMax + 10f;

            // 下半区：纯自定义生效状态 / 改造 / 伤病列表（不含原版开发者选项）
            y = GrayUpgradeStyle.DrawZoneHeader(
                new Rect(inner.x, y, inner.width, 22f),
                "当前生效状态",
                GrayUpgradeStyle.BrightBlue);
            y += 4f;

            Rect hediffOuter = new Rect(inner.x, y, inner.width, Mathf.Max(40f, inner.yMax - y));
            Widgets.DrawBoxSolidWithOutline(hediffOuter, GrayUpgradeStyle.InkGreenDeep, GrayUpgradeStyle.SoftInkLine, 1);

            Rect hediffScrollOuter = hediffOuter.ContractedBy(4f);
            Rect hediffView = new Rect(0f, 0f, hediffScrollOuter.width - 16f, Mathf.Max(hediffScrollOuter.height, hediffViewHeight));
            Widgets.BeginScrollView(hediffScrollOuter, ref hediffScroll, hediffView);

            float hy = 2f;
            List<Hediff> hediffs = pawn.health?.hediffSet?.hediffs;
            int visibleCount = 0;

            if (hediffs != null)
            {
                for (int i = 0; i < hediffs.Count; i++)
                {
                    Hediff hediff = hediffs[i];
                    if (hediff == null || !hediff.Visible) continue;

                    visibleCount++;
                    DrawCleanHediffRow(ref hy, hediffView.width, hediff);
                }
            }

            if (visibleCount == 0)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = GrayUpgradeStyle.TextMuted;
                Widgets.Label(new Rect(0f, 8f, hediffView.width, 40f), "NoHealthConditions".Translate().CapitalizeFirst());
            }

            if (Event.current.type == EventType.Layout)
            {
                hediffViewHeight = hy + 6f;
            }

            Widgets.EndScrollView();
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawCapacityRow(
            Rect rect,
            string label,
            string valueText,
            Color valueColor,
            float level,
            bool showBar,
            Func<string> tipGetter,
            int tipId)
        {
            if (Mouse.IsOver(rect))
            {
                Widgets.DrawBoxSolid(rect, new Color(GrayUpgradeStyle.BrightBlue.r, GrayUpgradeStyle.BrightBlue.g, GrayUpgradeStyle.BrightBlue.b, 0.12f));
                TooltipHandler.TipRegion(rect, new TipSignal(tipGetter, tipId));
            }

            Text.Font = GameFont.Tiny;
            Text.WordWrap = false;

            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayUpgradeStyle.TextMain;
            Widgets.Label(new Rect(rect.x + 6f, rect.y, rect.width * 0.56f, rect.height - 3f), label.Truncate(rect.width * 0.56f));

            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = valueColor;
            Widgets.Label(new Rect(rect.x + rect.width * 0.52f, rect.y, rect.width * 0.48f - 6f, rect.height - 3f), $"<b>{valueText}</b>");

            if (showBar)
            {
                // 以 200% 为满刻度，并在 50% 位置（即 100% 基准线）标出基准刻度
                float norm = Mathf.Clamp01(level * 0.5f);
                Rect track = new Rect(rect.x + 6f, rect.yMax - 3f, rect.width - 12f, 2f);
                Widgets.DrawBoxSolid(track, new Color(0.02f, 0.06f, 0.05f, 0.90f));
                if (norm > 0.001f)
                {
                    Widgets.DrawBoxSolid(new Rect(track.x, track.y, track.width * norm, track.height), valueColor);
                }
                Widgets.DrawBoxSolid(new Rect(track.x + track.width * 0.5f, track.y - 1f, 1f, 4f), GrayUpgradeStyle.SoftInkLine);
            }

            Text.WordWrap = true;
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawCleanHediffRow(ref float y, float width, Hediff hediff)
        {
            const float rowH = 24f;
            Rect row = new Rect(0f, y, width, rowH);
            bool hovered = Mouse.IsOver(row);

            bool isOverclock = hediff is Hediff_Overclock;
            bool isUpgrade = hediff.def != null && upgradeHediffSet.Contains(hediff.def);

            Color accent = isOverclock
                ? GrayUpgradeStyle.BrightBlue
                : (isUpgrade ? GrayUpgradeStyle.BrightGreen : hediff.LabelColor);

            if (hovered)
            {
                Widgets.DrawBoxSolid(row, new Color(GrayUpgradeStyle.BrightBlue.r, GrayUpgradeStyle.BrightBlue.g, GrayUpgradeStyle.BrightBlue.b, 0.12f));
                TooltipHandler.TipRegion(row, new TipSignal(() => hediff.GetTooltip(pawn, showHediffsDebugInfo: false), hediff.loadID + 7000));
            }
            else
            {
                Widgets.DrawBoxSolid(row, new Color(0.04f, 0.12f, 0.09f, 0.45f));
            }

            Widgets.DrawBoxSolid(new Rect(row.x + 2f, row.y + 3f, 2f, row.height - 6f), accent);

            string partText = hediff.Part != null ? hediff.Part.LabelCap.ToString() : "WholeBody".Translate().ToString();
            string sevText = hediff.SeverityLabel;
            string rightText = !sevText.NullOrEmpty() ? $"{partText} · {sevText}" : partText;

            Text.Font = GameFont.Tiny;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = accent;
            float leftW = Mathf.Max(60f, width * 0.55f);
            Widgets.Label(new Rect(row.x + 8f, row.y, leftW, rowH), hediff.LabelCap.Truncate(leftW));

            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = GrayUpgradeStyle.TextMuted;
            float rightW = Mathf.Max(40f, width - leftW - 14f);
            Widgets.Label(new Rect(row.x + 8f + leftW, row.y, rightW, rowH), rightText.Truncate(rightW));

            Text.WordWrap = true;
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            y += rowH + 2f;
        }

        private static float DrawUpgradeGroupHeader(float y, float width, string title, Color accent)
        {
            Rect r = new Rect(0f, y, width, 22f);
            Widgets.DrawBoxSolid(r, new Color(accent.r, accent.g, accent.b, 0.12f));
            Widgets.DrawBoxSolid(new Rect(r.x, r.y, 3f, r.height), accent);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = accent;
            Widgets.Label(new Rect(r.x + 8f, r.y, r.width - 12f, r.height), $"<b>{title}</b>");
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return y + 26f;
        }

        private static void DrawCenteredMessage(Rect rect, string message)
        {
            Widgets.DrawBoxSolidWithOutline(rect, GrayUpgradeStyle.InkGreenDeep, GrayUpgradeStyle.SoftInkLine, 1);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = GrayUpgradeStyle.TextMuted;
            Widgets.Label(rect, message);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawUpgradeCard(ref float y, float width, GRUpgradeDef def)
        {
            bool isActive = UpgradeComp.IsUpgradeActive(def, selectedUpgradePart);
            string reason = string.Empty;
            bool canApply = isActive || UpgradeComp.CanApplyUpgrade(def, selectedUpgradePart, out reason);

            bool isTrans = def.IsTransformation;
            Color accent = isTrans ? GrayUpgradeStyle.BrightBlue : GrayUpgradeStyle.BrightGreen;
            string typeTag = isTrans ? "[变形]" : "[插件]";
            string replaceHint = !isActive ? UpgradeComp.GetReplacementHint(def, selectedUpgradePart) : string.Empty;
            string titleLine = $"{typeTag} {def.LabelCap}" + (replaceHint.NullOrEmpty() ? string.Empty : $" {replaceHint}");
            string descText = def.description ?? string.Empty;
            string effectText = BuildCompactEffectSummary(def);

            string reqText;
            if (def.IsPlugin)
            {
                string summary = UpgradeComp.BuildPluginRequirementSummary(def);
                string dur = NaniteConsoleUI.FormatTicks(UpgradeComp.GetInstallDurationTicks(def));
                reqText = $"{summary} · 耗时 {dur}";
            }
            else
            {
                reqText = "无材料消耗 · 瞬时形态切换";
            }

            bool prevWrap = Text.WordWrap;
            Text.WordWrap = true;
            const float iconSz = 38f;
            const float btnW = 64f;
            float textX = 8f + iconSz + 8f;
            float textW = Mathf.Max(100f, width - textX - btnW - 14f);

            Text.Font = GameFont.Small;
            float titleH = Mathf.Max(18f, Text.CalcHeight(titleLine, textW));
            Text.Font = GameFont.Tiny;
            float descH = descText.NullOrEmpty() ? 0f : Mathf.Max(15f, Text.CalcHeight(descText, textW));
            float effectH = effectText.NullOrEmpty() ? 0f : Mathf.Max(15f, Text.CalcHeight(effectText, textW));
            float reqH = Mathf.Max(15f, Text.CalcHeight(reqText, textW));
            float stateH = (!isActive && !canApply && !reason.NullOrEmpty())
                ? Mathf.Max(15f, Text.CalcHeight(reason, textW))
                : (isActive ? 15f : 0f);

            float cardH = Mathf.Max(72f, 12f + titleH + descH + effectH + reqH + stateH + 10f);
            Rect card = new Rect(0f, y, width, cardH);

            Widgets.DrawBoxSolidWithOutline(
                card,
                isActive ? new Color(accent.r, accent.g, accent.b, 0.14f) : GrayUpgradeStyle.InkGreenDeep,
                isActive ? GrayUpgradeStyle.TextMain : new Color(accent.r, accent.g, accent.b, 0.55f),
                1);
            Widgets.DrawBoxSolid(new Rect(card.x + 1f, card.y + 1f, 3f, card.height - 2f), accent);

            Rect iconRect = new Rect(card.x + 8f, card.y + 8f, iconSz, iconSz);
            Widgets.DrawBoxSolidWithOutline(iconRect, GrayUpgradeStyle.InkGreenSurface, accent, 1);
            Texture2D icon = def.uiIcon;
            if (icon == null || icon == BaseContent.BadTex) icon = BaseContent.PlaceholderImage;
            Widgets.DrawTextureFitted(iconRect.ContractedBy(2f), icon, 1f);

            float ty = card.y + 6f;
            float tx = card.x + textX;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = GrayUpgradeStyle.TextMain;
            string coloredTitle = $"{typeTag.Colorize(accent)} {def.LabelCap}"
                + (replaceHint.NullOrEmpty() ? string.Empty : $" {replaceHint.Colorize(GrayUpgradeStyle.WarnAmber)}");
            Widgets.Label(new Rect(tx, ty, textW, titleH), coloredTitle);
            ty += titleH + 2f;

            Text.Font = GameFont.Tiny;
            if (descH > 0f)
            {
                GUI.color = GrayUpgradeStyle.TextMuted;
                Widgets.Label(new Rect(tx, ty, textW, descH), descText);
                ty += descH + 2f;
            }

            if (effectH > 0f)
            {
                GUI.color = accent;
                Widgets.Label(new Rect(tx, ty, textW, effectH), effectText);
                ty += effectH + 2f;
            }

            GUI.color = isTrans ? GrayUpgradeStyle.TextBlue : GrayUpgradeStyle.TextMain;
            Widgets.Label(new Rect(tx, ty, textW, reqH), reqText);
            ty += reqH + 2f;

            if (isActive)
            {
                GUI.color = GrayUpgradeStyle.BrightGreen;
                Widgets.Label(new Rect(tx, ty, textW, stateH), isTrans ? "当前形态已激活" : "当前插件已装配");
            }
            else if (!canApply && !reason.NullOrEmpty())
            {
                GUI.color = GrayUpgradeStyle.AlertRed;
                Widgets.Label(new Rect(tx, ty, textW, stateH), reason);
            }

            Rect btnRect = new Rect(card.xMax - btnW - 8f, card.center.y - 14f, btnW, 28f);
            string btnLabel = isActive ? (isTrans ? "停用" : "卸载") : (isTrans ? "启用" : "安装");
            if (GrayUpgradeStyle.DrawFlatButton(
                    btnRect,
                    btnLabel,
                    isActive ? GrayUpgradeStyle.AlertRed : accent,
                    enabled: canApply,
                    primary: !isActive && canApply,
                    playClickSound: false,
                    allowClickWhenDisabled: true,
                    font: GameFont.Tiny))
            {
                TryToggleUpgrade(def);
            }

            TooltipHandler.TipRegion(card, BuildUpgradeTooltip(def));

            Text.WordWrap = prevWrap;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            y += cardH + 6f;
        }

        private void BuildNodePlacements(Rect canvas, Vector2 center, Rect portraitRect)
        {
            nodePlacementsBuffer.Clear();
            List<BodyPartRecord> parts = mode == UpgradeWindowMode.Overclock ? cachedOverclockParts : cachedUpgradeParts;

            int leftRow = 0;
            int rightRow = 0;
            const float leftEdgeX = 8f;
            float rightEdgeX = canvas.width - NodeWidth - 8f;

            for (int i = 0; i < parts.Count; i++)
            {
                BodyPartRecord part = parts[i];
                string defName = part.def.defName;

                if (defName == "Nano_Brain" || OverclockUtility.IsBrain(part))
                {
                    Rect r = new Rect(center.x - NodeWidth * 0.5f, canvas.y + 8f, NodeWidth, NodeHeight);
                    nodePlacementsBuffer.Add(new NodePlacement
                    {
                        part = part,
                        cardRect = r,
                        lineStart = new Vector2(r.center.x, r.yMax),
                        lineEnd = new Vector2(center.x, portraitRect.y + 72f),
                        drawLeaderLine = true
                    });
                    continue;
                }

                if (defName == "Nano_Heart" || OverclockUtility.IsHeart(part))
                {
                    // 心脏（灰潮核心）在正中心盖住小人胸口贴图
                    Rect r = new Rect(center.x - NodeWidth * 0.5f, center.y - NodeHeight * 0.5f - 8f, NodeWidth, NodeHeight);
                    nodePlacementsBuffer.Add(new NodePlacement
                    {
                        part = part,
                        cardRect = r,
                        drawLeaderLine = false
                    });
                    continue;
                }

                if (defName == "Nano_Torso")
                {
                    // 躯干在底部
                    Rect r = new Rect(center.x - NodeWidth * 0.5f, canvas.yMax - NodeHeight - 10f, NodeWidth, NodeHeight);
                    nodePlacementsBuffer.Add(new NodePlacement
                    {
                        part = part,
                        cardRect = r,
                        lineStart = new Vector2(r.center.x, r.y),
                        lineEnd = new Vector2(center.x, portraitRect.center.y + 42f),
                        drawLeaderLine = true
                    });
                    continue;
                }

                bool screenRight = IsScreenRightSidePart(part, leftRow, rightRow);
                float slotY = GetSideSlotY(part, canvas, portraitRect, screenRight ? rightRow++ : leftRow++, out float targetY, out float targetXOffset);
                float x = canvas.x + (screenRight ? rightEdgeX : leftEdgeX);
                Rect card = new Rect(x, slotY, NodeWidth, NodeHeight);

                Vector2 start = screenRight
                    ? new Vector2(card.x, card.center.y)
                    : new Vector2(card.xMax, card.center.y);
                Vector2 end = new Vector2(center.x + (screenRight ? targetXOffset : -targetXOffset), targetY);

                nodePlacementsBuffer.Add(new NodePlacement
                {
                    part = part,
                    cardRect = card,
                    lineStart = start,
                    lineEnd = end,
                    drawLeaderLine = true
                });
            }
        }

        private static bool IsScreenRightSidePart(BodyPartRecord part, int leftCount, int rightCount)
        {
            string raw = (part.customLabel ?? part.Label ?? string.Empty).ToLowerInvariant();
            if (raw.Contains("left") || raw.Contains("左")) return true;
            if (raw.Contains("right") || raw.Contains("右")) return false;
            return rightCount < leftCount;
        }

        private static float GetSideSlotY(
            BodyPartRecord part,
            Rect canvas,
            Rect portraitRect,
            int fallbackIndex,
            out float targetY,
            out float targetXOffset)
        {
            string defName = part.def.defName;
            float baseTop = canvas.y + 56f;
            float usableH = Mathf.Max(220f, canvas.height - 116f);

            if (defName == "SightSensor" || OverclockUtility.IsEye(part))
            {
                targetY = portraitRect.center.y - 64f;
                targetXOffset = 24f;
                return baseTop + usableH * 0.06f;
            }

            if (defName == "HearingSensor" || OverclockUtility.IsEar(part))
            {
                targetY = portraitRect.center.y - 52f;
                targetXOffset = 38f;
                return baseTop + usableH * 0.25f;
            }

            if (defName == "MechanicalArm" || defName == "MechanicalShoulder" || OverclockUtility.IsArm(part))
            {
                targetY = portraitRect.center.y + 4f;
                targetXOffset = 42f;
                return baseTop + usableH * 0.45f;
            }

            if (defName == "MechanicalHand")
            {
                targetY = portraitRect.center.y + 38f;
                targetXOffset = 48f;
                return baseTop + usableH * 0.64f;
            }

            if (defName == "MechanicalLeg" || defName == "MechanicalFoot" || OverclockUtility.IsLeg(part))
            {
                targetY = portraitRect.center.y + 96f;
                targetXOffset = 24f;
                return baseTop + usableH * 0.82f;
            }

            targetY = portraitRect.center.y;
            targetXOffset = 28f;
            return baseTop + Mathf.Min(usableH - NodeHeight, fallbackIndex * (NodeHeight + 8f));
        }

        private void SwitchMode(UpgradeWindowMode next)
        {
            if (mode == next) return;
            mode = next;
            SoundDefOf.Click.PlayOneShotOnCamera();
        }

        private void ResetAllOverclock()
        {
            if (OverclockComp == null) return;
            for (int i = 0; i < cachedOverclockParts.Count; i++)
            {
                OverclockComp.SetOverclockLevel(cachedOverclockParts[i], 0f);
            }
        }

        private float CalculateTotalOverclockEnergy()
        {
            if (OverclockComp == null) return 0f;
            float total = 0f;
            for (int i = 0; i < cachedOverclockParts.Count; i++)
            {
                BodyPartRecord part = cachedOverclockParts[i];
                total += OverclockUtility.GetEnergyCost(part, OverclockComp.GetOverclockLevel(part));
            }
            return total;
        }

        private void TryToggleUpgrade(GRUpgradeDef def)
        {
            if (selectedUpgradePart == null || pawn == null || def == null || UpgradeComp == null) return;

            bool success = UpgradeComp.TryToggleUpgrade(def, selectedUpgradePart, out string feedback, out MessageTypeDef msgType);
            if (!feedback.NullOrEmpty())
            {
                Messages.Message(feedback, pawn, msgType);
            }

            if (success)
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                refreshUpgradeRequested = true;
            }
            else
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
            }
        }

        private void SyncLiveHealthChanges()
        {
            bool pendingNow = UpgradeComp != null && UpgradeComp.HasPendingPluginInstall;
            int hediffCountNow = pawn?.health?.hediffSet?.hediffs?.Count ?? -1;
            if (pendingNow != lastPendingInstall || hediffCountNow != lastHediffCount)
            {
                lastPendingInstall = pendingNow;
                lastHediffCount = hediffCountNow;
                RefreshPartActiveKinds();
                RefreshSelectedPartUpgrades();
            }
        }

        private void SyncLiveStateSnapshot()
        {
            lastPendingInstall = UpgradeComp != null && UpgradeComp.HasPendingPluginInstall;
            lastHediffCount = pawn?.health?.hediffSet?.hediffs?.Count ?? -1;
        }

        private void RebuildCaches()
        {
            cachedOverclockParts.Clear();
            cachedUpgradeParts.Clear();
            cachedUpgradePartSet.Clear();
            cachedCapacities.Clear();
            upgradeHediffSet.Clear();

            cachedCapacities.AddRange(DefDatabase<PawnCapacityDef>.AllDefsListForReading.OrderBy(c => c.listOrder));

            List<BodyPartRecord> allParts = pawn?.RaceProps?.body?.AllParts;
            if (allParts == null) return;

            for (int i = 0; i < allParts.Count; i++)
            {
                BodyPartRecord part = allParts[i];
                if (part != null && OverclockUtility.IsOverclockable(part))
                {
                    cachedOverclockParts.Add(part);
                }
            }

            List<GRUpgradeDef> allDefs = DefDatabase<GRUpgradeDef>.AllDefsListForReading;
            for (int i = 0; i < allDefs.Count; i++)
            {
                GRUpgradeDef def = allDefs[i];
                if (def == null || def.hediffToApply == null) continue;
                upgradeHediffSet.Add(def.hediffToApply);

                if (!UpgradeTargetMatcher.HasAnyTargetRule(def)) continue;

                for (int j = 0; j < allParts.Count; j++)
                {
                    BodyPartRecord part = allParts[j];
                    if (part != null && UpgradeTargetMatcher.Matches(def, part) && cachedUpgradePartSet.Add(part))
                    {
                        cachedUpgradeParts.Add(part);
                    }
                }
            }

            if (UpgradeComp != null)
            {
                for (int j = 0; j < allParts.Count; j++)
                {
                    BodyPartRecord part = allParts[j];
                    if (part != null && UpgradeComp.HasAnyActiveUpgrade(part) && cachedUpgradePartSet.Add(part))
                    {
                        cachedUpgradeParts.Add(part);
                    }
                }
            }

            selectedOverclockPart ??= cachedOverclockParts.FirstOrDefault();
            selectedUpgradePart ??= cachedUpgradeParts.FirstOrDefault();

            RefreshPartActiveKinds();
            RefreshSelectedPartUpgrades();
            SyncLiveStateSnapshot();
        }

        private void RefreshPartActiveKinds()
        {
            partActiveKinds.Clear();
            if (UpgradeComp == null) return;

            List<GRUpgradeDef> allDefs = DefDatabase<GRUpgradeDef>.AllDefsListForReading;
            for (int i = 0; i < cachedUpgradeParts.Count; i++)
            {
                BodyPartRecord part = cachedUpgradeParts[i];
                bool hasTrans = false;
                bool hasPlugin = false;

                for (int j = 0; j < allDefs.Count; j++)
                {
                    GRUpgradeDef def = allDefs[j];
                    if (def == null || def.hediffToApply == null || !UpgradeTargetMatcher.HasAnyTargetRule(def)) continue;
                    if (!UpgradeTargetMatcher.Matches(def, part)) continue;
                    if (!UpgradeComp.IsUpgradeActive(def, part)) continue;

                    if (def.IsTransformation) hasTrans = true;
                    else hasPlugin = true;
                    if (hasTrans && hasPlugin) break;
                }

                partActiveKinds[part] = (hasTrans, hasPlugin);
            }
        }

        private void RefreshSelectedPartUpgrades()
        {
            partUpgradesBuffer.Clear();
            if (selectedUpgradePart == null || UpgradeComp == null) return;
            partUpgradesBuffer.AddRange(UpgradeComp.GetAvailableUpgradesForPart(selectedUpgradePart));
        }

        private static string BuildCompactEffectSummary(GRUpgradeDef def)
        {
            List<string> lines = CollectEffectLines(def, includeStagePrefix: false);
            if (lines.Count == 0) return string.Empty;

            const int maxItems = 3;
            return lines.Count <= maxItems
                ? "增益: " + string.Join(" · ", lines)
                : $"增益: {string.Join(" · ", lines.Take(maxItems))} 等{lines.Count}项";
        }

        private static string BuildUpgradeTooltip(GRUpgradeDef def)
        {
            if (def == null) return string.Empty;
            List<string> lines = CollectEffectLines(def, includeStagePrefix: true);
            string effectText = lines.Count == 0 ? "效果: 无明确数值加成" : "效果:\n" + string.Join("\n", lines);
            return $"{def.LabelCap}\n{def.description}\n\n{effectText}";
        }

        private static List<string> CollectEffectLines(GRUpgradeDef def, bool includeStagePrefix)
        {
            List<string> lines = new List<string>();
            HediffDef hediffDef = def?.hediffToApply;
            if (hediffDef == null) return lines;

            if (hediffDef.addedPartProps != null)
            {
                float eff = hediffDef.addedPartProps.partEfficiency;
                if (Mathf.Abs(eff - 1f) > 0.0001f)
                {
                    lines.Add($"部位效率 {FormatPercentDelta(eff - 1f)}");
                }
            }

            if (hediffDef.stages != null)
            {
                bool multi = includeStagePrefix && hediffDef.stages.Count > 1;
                for (int i = 0; i < hediffDef.stages.Count; i++)
                {
                    HediffStage stage = hediffDef.stages[i];
                    if (stage == null) continue;
                    string prefix = multi ? $"阶段{i + 1} " : string.Empty;

                    if (stage.statOffsets != null)
                    {
                        foreach (StatModifier mod in stage.statOffsets)
                        {
                            if (mod?.stat == null || Mathf.Abs(mod.value) <= 0.0001f) continue;
                            string val = mod.value.ToStringByStyle(mod.stat.toStringStyle);
                            if (mod.value > 0f && !val.StartsWith("+", StringComparison.Ordinal)) val = "+" + val;
                            lines.Add($"{prefix}{mod.stat.LabelCap}: {val}");
                        }
                    }

                    if (stage.statFactors != null)
                    {
                        foreach (StatModifier mod in stage.statFactors)
                        {
                            if (mod?.stat == null || Mathf.Abs(mod.value - 1f) <= 0.0001f) continue;
                            lines.Add($"{prefix}{mod.stat.LabelCap}: x{mod.value:0.##} ({FormatPercentDelta(mod.value - 1f)})");
                        }
                    }
                }
            }

            if (hediffDef.comps != null)
            {
                for (int i = 0; i < hediffDef.comps.Count; i++)
                {
                    if (hediffDef.comps[i] is HediffCompProperties_ProductionQualityOffset qualityOffset)
                    {
                        lines.Add("GR_QualityOffsetTip".Translate(qualityOffset.offset.ToStringWithSign()));
                    }
                }
            }

            return lines;
        }

        private static string FormatPercentDelta(float delta)
        {
            float percent = delta * 100f;
            string sign = percent >= 0f ? "+" : string.Empty;
            return $"{sign}{percent:0.#}%";
        }
    }
}
