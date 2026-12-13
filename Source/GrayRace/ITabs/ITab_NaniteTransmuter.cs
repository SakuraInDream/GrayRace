using System;
using System.Collections.Generic;
using RimWorld;
using SD.GrayRace.ThingClasses;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs
{
    /// <summary>
    /// 纳米变形器 UI（沿用船坞 GrayMechDrydock 重工业设计语言）：
    /// 顶部为灰潮源质存储与装填控制台，左侧为可合成产物目录，
    /// 中间为工程网格纳米聚合舱与双栏遥测规划区，右侧为合成队列。
    /// 原版 ITab_Bills 仍然保留，手动 Bill 不受影响。
    /// </summary>
    public class ITab_NaniteTransmuter : ITab
    {
        private const int AmbientSwarmCount = 48;
        private const float ProductRowHeight = 38f;
        private const float ProductRowStride = ProductRowHeight + 4f;
        private const float ActiveCardHeight = 104f;
        private const float ActiveCardStride = ActiveCardHeight + 8f;
        private const float QueuedCardHeight = 64f;
        private const float QueuedCardStride = QueuedCardHeight + 6f;

        private sealed class ProductEntry
        {
            public ThingDef Def;
            public string LabelCap;
            public string TruncatedLabel;
            public string SearchKey;
            public string Description;
            public string CostPer100Text;
            public string TooltipText;
        }

        private struct OverlayDot
        {
            public float X;
            public float Y;
            public float Size;
            public Color Color;
        }

        private struct TetherLine
        {
            public Vector2 Start;
            public Vector2 End;
        }

        private static List<ProductEntry> allProducts;
        private static LoadedLanguage cachedCatalogLanguage;
        private static float cachedCatalogLabelWidth = -1f;

        private static LoadedLanguage cachedTextLanguage;
        private static string textStorageTitle;
        private static float cachedStorageTitleWidth;
        private static string textLoadAmount;
        private static string textLoad;
        private static string textLoadMax;
        private static string textLoadMaxTip;
        private static string textMaxStoredText;
        private static string textProductList;
        private static string textCostPer100;
        private static string textSearchPlaceholder;
        private static string textPreviewHint;
        private static string textQuantity;
        private static string textStepHint;
        private static string textEstCostLabel;
        private static string textEstTimeLabel;
        private static string textMachineStockLabel;
        private static string textNotEnoughNanites;
        private static string textAddToQueue;
        private static string textQueue;
        private static string textNoTask;
        private static string textCurrentBadge;
        private static string textCancel;
        private static string textNone;
        private static string textInvalidAmount;
        private static string textStatusBroken;
        private static string textStatusNoPower;
        private static string textStatusActive;
        private static string textStatusStandby;
        private static string textDebugFill;
        private static string textDebugClear;
        private static string textDebugCompleteCurrent;
        private static string textDebugCompleteAll;
        private static string textDebugFillTip;
        private static string textDebugClearTip;
        private static string textDebugCompleteCurrentTip;
        private static string textDebugCompleteAllTip;
        private static string textPhaseSwarm;
        private static string textPhaseLattice;
        private static string textPhaseMaterialize;
        private static string textPhaseStabilized;
        private static string textPhaseDissolve;

        private static readonly Vector2[] EmitterScratch = new Vector2[4];
        private static readonly OverlayDot[] CarrierDotsScratch = new OverlayDot[NaniteConsoleUI.AssemblyCellCount];
        private static readonly OverlayDot[] OverlayDotsScratch = new OverlayDot[NaniteConsoleUI.AssemblyCellCount * 2];
        private static readonly TetherLine[] TetherScratch = new TetherLine[8];

        private Building_NaniteTransmuter lastBuilding;
        private ThingDef selectedProduct;
        private int selectedCount = Building_NaniteTransmuter.MinTaskCount;
        private string countBuffer = Building_NaniteTransmuter.MinTaskCount.ToString();
        private string searchQuery = string.Empty;
        private string loadAmountBuffer = "1000";

        private readonly List<ProductEntry> filteredProducts = new List<ProductEntry>();
        private ThingDef lastFilteredBuildingDef;
        private string lastFilteredQuery;
        private LoadedLanguage lastFilteredLanguage;
        private bool filterDirty = true;

        private ThingDef animatedPreviewDef;
        private float animatedPreviewStart;
        private Texture cachedPreviewIcon;
        private Color cachedPreviewBaseColor = Color.white;
        private string cachedPreviewTitleText;

        private Vector2 productScroll;
        private Vector2 queueScroll;

        // 动态文本缓存
        private int cachedMapNanites = -1;
        private string cachedMapNanitesText;
        private int cachedStoredCentis = -1;
        private string cachedStoredDecimalText;
        private string cachedGaugeOverlayText;
        private int cachedPowerWatts = -1;
        private string cachedPowerWattsText;
        private int cachedQueuedCount = -1;
        private string cachedQueuedCountText;

        private ThingDef cachedSelectedHeaderDef;
        private string cachedSelectedHeaderText;
        private ThingDef cachedPlanDef;
        private int cachedPlanCount = -1;
        private string cachedPlanCostText;
        private long cachedPlanTicks = -1L;
        private string cachedPlanTimeText;

        private NaniteTransmuterTask cachedActiveTask;
        private string cachedActiveTitleText;
        private float cachedActiveTitleWidth = -1f;
        private string cachedActiveCostText;
        private int cachedActivePercentInt = -1;
        private long cachedActiveRemainingBucket = -1L;
        private string cachedActiveProgressLine;
        private NaniteTransmuterTask cachedLivePillTask;
        private int cachedLivePillPercentInt = -1;
        private string cachedLiveSynthesisPillText;

        public ITab_NaniteTransmuter()
        {
            size = NaniteIndustrialUI.TabSize;
            labelKey = "GR_NaniteTransmuterTab";
        }

        private Building_NaniteTransmuter SelBuilding => SelThing as Building_NaniteTransmuter;

        public override bool IsVisible => base.IsVisible && SelBuilding != null;

        protected override void FillTab()
        {
            Building_NaniteTransmuter building = SelBuilding;
            if (building == null)
            {
                return;
            }

            NaniteConsoleUI.EnsureAssemblyTables();
            EnsureStaticLabels();

            if (building != lastBuilding)
            {
                lastBuilding = building;
                selectedProduct = null;
                selectedCount = Building_NaniteTransmuter.MinTaskCount;
                countBuffer = selectedCount.ToString();
                loadAmountBuffer = "1000";
                productScroll = Vector2.zero;
                queueScroll = Vector2.zero;
                animatedPreviewDef = null;
                animatedPreviewStart = 0f;
                filterDirty = true;
                ResetDynamicCaches();
                building.InvalidateNaniteCountCache();
            }

            Color oldColor = GUI.color;
            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            bool oldWrap = Text.WordWrap;

            try
            {
                Rect rect = NaniteIndustrialUI.DrawTabShell(size);
                DrawStorageBar(new Rect(rect.x, rect.y, rect.width, NaniteIndustrialUI.TopBarHeight), building);

                Rect content = new Rect(
                    rect.x,
                    rect.y + NaniteIndustrialUI.TopBarHeight + NaniteIndustrialUI.ColumnGap,
                    rect.width,
                    rect.height - NaniteIndustrialUI.TopBarHeight - NaniteIndustrialUI.ColumnGap);

                Rect leftRect = new Rect(content.x, content.y, NaniteIndustrialUI.SideColumnWidth, content.height);
                Rect rightRect = new Rect(content.xMax - NaniteIndustrialUI.SideColumnWidth, content.y, NaniteIndustrialUI.SideColumnWidth, content.height);
                Rect middleRect = new Rect(
                    leftRect.xMax + NaniteIndustrialUI.ColumnGap,
                    content.y,
                    rightRect.x - leftRect.xMax - NaniteIndustrialUI.ColumnGap * 2f,
                    content.height);

                DrawProductColumn(leftRect, building);
                DrawPlanningColumn(middleRect, building);
                DrawQueueColumn(rightRect, building);
            }
            finally
            {
                GUI.color = oldColor;
                Text.Anchor = oldAnchor;
                Text.Font = oldFont;
                Text.WordWrap = oldWrap;
            }
        }

        private void ResetDynamicCaches()
        {
            cachedMapNanites = -1;
            cachedStoredCentis = -1;
            cachedPowerWatts = -1;
            cachedQueuedCount = -1;
            cachedSelectedHeaderDef = null;
            cachedPlanDef = null;
            cachedPlanCount = -1;
            cachedActiveTask = null;
            cachedActivePercentInt = -1;
            cachedActiveRemainingBucket = -1L;
            cachedLivePillTask = null;
            cachedLivePillPercentInt = -1;
        }

        private static void EnsureStaticLabels()
        {
            LoadedLanguage activeLang = LanguageDatabase.activeLanguage;
            if (cachedTextLanguage == activeLang && textStorageTitle != null)
            {
                return;
            }

            cachedTextLanguage = activeLang;
            textStorageTitle = "GR_NaniteTransmuter_StorageTitle".Translate().ToString();
            GameFont oldFont = Text.Font;
            Text.Font = GameFont.Small;
            cachedStorageTitleWidth = Mathf.Clamp(Text.CalcSize(textStorageTitle).x + 16f, 96f, 188f);
            Text.Font = oldFont;

            textLoadAmount = "GR_NaniteTransmuter_LoadAmount".Translate().ToString();
            textLoad = "GR_NaniteTransmuter_Load".Translate().ToString();
            textLoadMax = "GR_NaniteTransmuter_LoadMax".Translate().ToString();
            textLoadMaxTip = "GR_NaniteTransmuter_LoadMaxTip".Translate().ToString();
            textMaxStoredText = Building_NaniteTransmuter.MaxStoredNanites.ToString("0");
            textProductList = "GR_NaniteTransmuter_ProductList".Translate().ToString();
            textCostPer100 = "GR_NaniteTransmuter_CostPer100".Translate().ToString();
            textSearchPlaceholder = "GR_NaniteTransmuter_SearchPlaceholder".Translate().ToString();
            textPreviewHint = "GR_NaniteTransmuter_PreviewHint".Translate().ToString();
            textQuantity = "GR_NaniteTransmuter_Quantity".Translate().ToString();
            textStepHint = "GR_NaniteTransmuter_StepHint".Translate().ToString();
            textEstCostLabel = "GR_NaniteTransmuter_EstimatedCost".Translate(string.Empty).ToString().TrimEnd('：', ':', ' ');
            textEstTimeLabel = "GR_NaniteTransmuter_EstimatedTime".Translate(string.Empty).ToString().TrimEnd('：', ':', ' ');
            textMachineStockLabel = "GR_NaniteTransmuter_MachineStock".Translate(string.Empty).ToString().TrimEnd('：', ':', ' ');
            textNotEnoughNanites = "GR_NaniteTransmuter_NotEnoughNanites".Translate().ToString();
            textAddToQueue = "GR_NaniteTransmuter_AddToQueue".Translate().ToString();
            textQueue = "GR_NaniteTransmuter_Queue".Translate().ToString();
            textNoTask = "GR_NaniteTransmuter_NoTask".Translate().ToString();
            textCurrentBadge = "GR_NaniteTransmuter_CurrentBadge".Translate().ToString();
            textCancel = "GR_NaniteTransmuter_Cancel".Translate().ToString();
            textNone = "GR_NaniteTransmuter_None".Translate().ToString();
            textInvalidAmount = "GR_NaniteTransmuter_InvalidAmount".Translate().ToString();
            textStatusBroken = "GR_NaniteTransmuter_StatusBroken".Translate().ToString();
            textStatusNoPower = "GR_NaniteTransmuter_StatusNoPower".Translate().ToString();
            textStatusActive = "GR_NaniteTransmuter_StatusActive".Translate().ToString();
            textStatusStandby = "GR_NaniteTransmuter_StatusStandby".Translate().ToString();
            textDebugFill = "GR_NaniteTransmuter_DebugFillButton".Translate().ToString();
            textDebugClear = "GR_NaniteTransmuter_DebugClearButton".Translate().ToString();
            textDebugCompleteCurrent = "GR_NaniteTransmuter_DebugCompleteCurrentButton".Translate().ToString();
            textDebugCompleteAll = "GR_NaniteTransmuter_DebugCompleteAllButton".Translate().ToString();
            textDebugFillTip = "GR_NaniteTransmuter_DebugFillTip".Translate().ToString();
            textDebugClearTip = "GR_NaniteTransmuter_DebugClearTip".Translate().ToString();
            textDebugCompleteCurrentTip = "GR_NaniteTransmuter_DebugCompleteCurrentTip".Translate().ToString();
            textDebugCompleteAllTip = "GR_NaniteTransmuter_DebugCompleteAllTip".Translate().ToString();
            textPhaseSwarm = "GR_NaniteTransmuter_PhaseSwarm".Translate().ToString();
            textPhaseLattice = "GR_NaniteTransmuter_PhaseLattice".Translate().ToString();
            textPhaseMaterialize = "GR_NaniteTransmuter_PhaseMaterialize".Translate().ToString();
            textPhaseStabilized = "GR_NaniteTransmuter_PhaseStabilized".Translate().ToString();
            textPhaseDissolve = "GR_NaniteTransmuter_PhaseDissolve".Translate().ToString();
        }

        private void EnsureStoredStrings(Building_NaniteTransmuter building, out float fillRatio)
        {
            float stored = building.StoredNanites;
            fillRatio = Mathf.Clamp01(stored / Building_NaniteTransmuter.MaxStoredNanites);
            int centis = Mathf.RoundToInt(stored * 100f);
            if (centis != cachedStoredCentis)
            {
                cachedStoredCentis = centis;
                cachedStoredDecimalText = stored.ToStringDecimalIfSmall();
                cachedGaugeOverlayText = "GR_NaniteTransmuter_StoredOfMax".Translate(
                    cachedStoredDecimalText,
                    textMaxStoredText).ToString()
                    + "  (" + fillRatio.ToStringPercent("0.0") + ")";
            }
        }

        private void DrawStorageBar(Rect rect, Building_NaniteTransmuter building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.HullOutline);
            bool isRepaint = Event.current.type == EventType.Repaint;
            bool isAutoWorking = building.IsAutoWorking;
            float leftBlockWidth = Mathf.Min(520f, inner.width * 0.55f);
            float dividerX = inner.x + leftBlockWidth + 12f;

            if (isRepaint)
            {
                // 左上：源质图标 + 标题 + 状态胶囊 + 储存区可用
                float titleX = inner.x;
                ThingDef naniteDef = GrayRaceDefOf.GR_Nanites;
                if (naniteDef?.uiIcon != null)
                {
                    Widgets.ThingIcon(new Rect(titleX, inner.y, 22f, 22f), naniteDef);
                    titleX += 26f;
                }

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = GrayMechDrydockTabStyle.AuxiliaryColor;
                Widgets.Label(new Rect(titleX, inner.y - 1f, cachedStorageTitleWidth, 24f), "<b>" + textStorageTitle + "</b>");

                NaniteIndustrialUI.GetMachineStatus(
                    building.PowerTraderComp,
                    building.BreakdownComp,
                    isAutoWorking,
                    textStatusBroken,
                    textStatusNoPower,
                    textStatusActive,
                    textStatusStandby,
                    out string statusText,
                    out Color statusColor);
                Rect statusRect = new Rect(titleX + cachedStorageTitleWidth, inner.y + 1f, 94f, 20f);
                NaniteIndustrialUI.DrawSingleLinePill(statusRect, statusText, statusColor);

                int mapNanites = building.NanitesOnMap;
                if (mapNanites != cachedMapNanites)
                {
                    cachedMapNanites = mapNanites;
                    cachedMapNanitesText = "GR_NaniteTransmuter_AvailableOnMap".Translate(mapNanites).ToString();
                }

                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(
                    new Rect(statusRect.xMax + 8f, inner.y + 1f, Mathf.Max(60f, inner.x + leftBlockWidth - (statusRect.xMax + 8f)), 20f),
                    cachedMapNanitesText);

                // 左下：船坞风分段储量槽
                EnsureStoredStrings(building, out float fillRatio);
                Rect gaugeRect = new Rect(inner.x, inner.y + 30f, leftBlockWidth, 26f);
                NaniteIndustrialUI.DrawIndustrialGauge(
                    gaugeRect,
                    fillRatio,
                    GrayMechDrydockTabStyle.EngineColor,
                    GrayMechDrydockTabStyle.HullOutline,
                    isAutoWorking,
                    cachedGaugeOverlayText);

                // 分隔线
                Widgets.DrawBoxSolid(
                    new Rect(dividerX, inner.y + 2f, 1f, inner.height - 4f),
                    GrayMechDrydockTabStyle.HeaderLineColor);
            }

            // 右上：God mode 调试按钮或功耗胶囊
            if (DebugSettings.godMode)
            {
                DrawDebugButtons(inner, building, building.Tasks.Count > 0);
            }
            else if (isRepaint)
            {
                CompPowerTrader powerComp = building.PowerTraderComp;
                if (powerComp != null)
                {
                    int watts = powerComp.PowerOn ? Mathf.RoundToInt(Mathf.Abs(powerComp.PowerOutput)) : 0;
                    if (watts != cachedPowerWatts)
                    {
                        cachedPowerWatts = watts;
                        cachedPowerWattsText = watts + " W";
                    }

                    NaniteIndustrialUI.DrawPowerPill(inner, powerComp, isAutoWorking, cachedPowerWattsText);
                }
            }

            // 右下：装填控制台
            float controlX = dividerX + 12f;
            float controlY = inner.y + 30f;

            if (isRepaint)
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = NaniteIndustrialUI.RowLabelText;
                Widgets.Label(new Rect(controlX, controlY, 68f, 26f), textLoadAmount);
            }

            float fieldX = controlX + 70f;
            float fieldWidth = Mathf.Max(78f, inner.xMax - fieldX - 130f);
            Rect fieldRect = new Rect(fieldX, controlY, fieldWidth, 26f);
            loadAmountBuffer = NaniteIndustrialUI.DrawIndustrialTextField(
                fieldRect,
                loadAmountBuffer,
                new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, 0.42f));

            Rect loadBtnRect = new Rect(fieldRect.xMax + 6f, controlY, 66f, 26f);
            if (NaniteIndustrialUI.DrawFlatButton(
                    loadBtnRect,
                    textLoad,
                    GrayMechDrydockTabStyle.AuxiliaryColor,
                    enabled: true,
                    primary: true,
                    playClickSound: false))
            {
                if (!int.TryParse(loadAmountBuffer, out int amount))
                {
                    Messages.Message(textInvalidAmount, MessageTypeDefOf.RejectInput, false);
                }
                else if (building.TryLoadNanites(amount, out string reason))
                {
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }
                else
                {
                    Messages.Message(reason.Translate().ToString(), MessageTypeDefOf.RejectInput, false);
                }
            }

            Rect maxBtnRect = new Rect(loadBtnRect.xMax + 6f, controlY, 52f, 26f);
            if (Mouse.IsOver(maxBtnRect))
            {
                TooltipHandler.TipRegion(maxBtnRect, textLoadMaxTip);
            }

            if (NaniteIndustrialUI.DrawFlatButton(
                    maxBtnRect,
                    textLoadMax,
                    GrayMechDrydockTabStyle.HullOutline,
                    enabled: true,
                    primary: false,
                    playClickSound: false))
            {
                building.InvalidateNaniteCountCache();
                int remainingSpace = Mathf.FloorToInt(
                    Mathf.Max(0f, Building_NaniteTransmuter.MaxStoredNanites - building.StoredNanites));
                int maxLoad = Mathf.Min(building.NanitesOnMap, remainingSpace);
                if (maxLoad > 0)
                {
                    loadAmountBuffer = maxLoad.ToString();
                }

                if (building.TryLoadNanites(Mathf.Max(1, maxLoad), out string reason))
                {
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }
                else
                {
                    Messages.Message(reason.Translate().ToString(), MessageTypeDefOf.RejectInput, false);
                }
            }

            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawDebugButtons(Rect innerRect, Building_NaniteTransmuter building, bool hasTasks)
        {
            const float buttonHeight = 24f;
            const float gap = 4f;
            const float fillWidth = 48f;
            const float clearWidth = 48f;
            const float completeWidth = 74f;
            const float totalWidth = fillWidth + clearWidth + completeWidth * 2f + gap * 3f;
            float x = innerRect.xMax - NaniteIndustrialUI.CloseButtonReserveRight - totalWidth;
            float y = innerRect.y;

            Rect fillRect = new Rect(x, y, fillWidth, buttonHeight);
            x = fillRect.xMax + gap;
            Rect clearRect = new Rect(x, y, clearWidth, buttonHeight);
            x = clearRect.xMax + gap;
            Rect completeCurrentRect = new Rect(x, y, completeWidth, buttonHeight);
            x = completeCurrentRect.xMax + gap;
            Rect completeAllRect = new Rect(x, y, completeWidth, buttonHeight);

            if (Mouse.IsOver(fillRect))
            {
                TooltipHandler.TipRegion(fillRect, textDebugFillTip);
            }

            if (Mouse.IsOver(clearRect))
            {
                TooltipHandler.TipRegion(clearRect, textDebugClearTip);
            }

            if (Mouse.IsOver(completeCurrentRect))
            {
                TooltipHandler.TipRegion(completeCurrentRect, hasTasks ? textDebugCompleteCurrentTip : textNoTask);
            }

            if (Mouse.IsOver(completeAllRect))
            {
                TooltipHandler.TipRegion(completeAllRect, hasTasks ? textDebugCompleteAllTip : textNoTask);
            }

            if (NaniteIndustrialUI.DrawFlatButton(fillRect, textDebugFill, GrayMechDrydockTabStyle.ReadyColor))
            {
                building.DebugFillNanites();
            }

            if (NaniteIndustrialUI.DrawFlatButton(clearRect, textDebugClear, GrayMechDrydockTabStyle.LockedColor))
            {
                building.DebugClearNanites();
            }

            if (NaniteIndustrialUI.DrawFlatButton(
                    completeCurrentRect,
                    textDebugCompleteCurrent,
                    GrayMechDrydockTabStyle.EngineColor,
                    enabled: hasTasks))
            {
                building.DebugCompleteCurrentTask();
            }

            if (NaniteIndustrialUI.DrawFlatButton(
                    completeAllRect,
                    textDebugCompleteAll,
                    GrayMechDrydockTabStyle.EngineColor,
                    enabled: hasTasks))
            {
                building.DebugCompleteAllTasks();
            }
        }

        private void DrawProductColumn(Rect rect, Building_NaniteTransmuter building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.HullOutline);

            float y = NaniteIndustrialUI.DrawSectionHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                textProductList,
                GrayMechDrydockTabStyle.AuxiliaryColor,
                rightSubtitle: textCostPer100);
            y += 6f;

            Rect searchRect = new Rect(inner.x, y, inner.width, 26f);
            string prevQuery = searchQuery;
            NaniteIndustrialUI.DrawSearchBox(searchRect, ref searchQuery, textSearchPlaceholder);
            if (!string.Equals(prevQuery, searchQuery, StringComparison.Ordinal))
            {
                filterDirty = true;
            }

            y = searchRect.yMax + 8f;

            Rect scrollOuter = new Rect(inner.x, y, inner.width, inner.yMax - y);
            float viewWidth = scrollOuter.width - 16f;
            EnsureFilteredProducts(building, viewWidth - 118f);

            float totalHeight = filteredProducts.Count * ProductRowStride + 6f;
            Rect viewRect = new Rect(0f, 0f, viewWidth, totalHeight);
            Widgets.BeginScrollView(scrollOuter, ref productScroll, viewRect);

            int totalCount = filteredProducts.Count;
            if (totalCount > 0)
            {
                int firstIndex = Mathf.Max(0, Mathf.FloorToInt(productScroll.y / ProductRowStride));
                int lastIndex = Mathf.Min(totalCount - 1, Mathf.CeilToInt((productScroll.y + scrollOuter.height) / ProductRowStride));
                bool isRepaint = Event.current.type == EventType.Repaint;

                for (int i = firstIndex; i <= lastIndex; i++)
                {
                    DrawProductRow(i * ProductRowStride, viewWidth, filteredProducts[i], isRepaint);
                }
            }

            Widgets.EndScrollView();
        }

        private void EnsureFilteredProducts(Building_NaniteTransmuter building, float labelWidth)
        {
            List<ProductEntry> catalog = GetAllProducts(building, labelWidth);
            LoadedLanguage activeLang = LanguageDatabase.activeLanguage;
            string trimmed = searchQuery != null ? searchQuery.Trim() : string.Empty;

            if (!filterDirty
                && lastFilteredBuildingDef == building.def
                && lastFilteredLanguage == activeLang
                && string.Equals(lastFilteredQuery, trimmed, StringComparison.Ordinal))
            {
                return;
            }

            filterDirty = false;
            lastFilteredBuildingDef = building.def;
            lastFilteredLanguage = activeLang;
            lastFilteredQuery = trimmed;
            filteredProducts.Clear();

            bool hasQuery = !string.IsNullOrEmpty(trimmed);
            for (int i = 0; i < catalog.Count; i++)
            {
                ProductEntry entry = catalog[i];
                if (!building.CanTransmute(entry.Def))
                {
                    continue;
                }

                if (hasQuery && entry.SearchKey.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                filteredProducts.Add(entry);
            }
        }

        private void DrawProductRow(float y, float width, ProductEntry entry, bool isRepaint)
        {
            Rect row = new Rect(0f, y, width, ProductRowHeight);
            ThingDef thingDef = entry.Def;
            bool hovered = Mouse.IsOver(row);

            if (isRepaint)
            {
                bool selected = thingDef == selectedProduct;
                Color accent = GrayMechDrydockTabStyle.AuxiliaryColor;
                Color fill = selected
                    ? new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, 0.11f)
                    : new Color(accent.r, accent.g, accent.b, hovered ? 0.08f : 0.04f);
                Color outline = selected
                    ? GrayMechDrydockTabStyle.SelectedColor
                    : (hovered ? Color.white : new Color(accent.r, accent.g, accent.b, 0.55f));

                Widgets.DrawBoxSolidWithOutline(row, fill, outline, selected || hovered ? 2 : 1);

                Rect iconTile = new Rect(row.x + 4f, row.y + 4f, 30f, 30f);
                NaniteIndustrialUI.DrawThingIconTile(iconTile, thingDef, selected ? GrayMechDrydockTabStyle.SelectedColor : accent);

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.WordWrap = false;
                GUI.color = selected ? GrayMechDrydockTabStyle.SelectedColor : NaniteIndustrialUI.RowLabelText;
                Widgets.Label(new Rect(iconTile.xMax + 8f, row.y, width - 118f, ProductRowHeight), entry.TruncatedLabel);
                Text.WordWrap = true;

                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = selected ? GrayMechDrydockTabStyle.SelectedColor : GrayMechDrydockTabStyle.AuxiliaryColor;
                Widgets.Label(new Rect(width - 78f, row.y, 70f, ProductRowHeight), entry.CostPer100Text);

                GUI.color = Color.white;
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            if (hovered)
            {
                if (entry.TooltipText == null)
                {
                    string costTip = "GR_NaniteTransmuter_CostPer100Tip".Translate(entry.CostPer100Text).ToString();
                    entry.TooltipText = string.IsNullOrEmpty(entry.Description)
                        ? costTip
                        : entry.Description + "\n\n" + costTip;
                }

                TooltipHandler.TipRegion(row, entry.TooltipText);
            }

            if (Widgets.ButtonInvisible(row))
            {
                selectedProduct = thingDef;
                selectedCount = Building_NaniteTransmuter.MinTaskCount;
                countBuffer = selectedCount.ToString();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        private void DrawPlanningColumn(Rect rect, Building_NaniteTransmuter building)
        {
            bool isRepaint = Event.current.type == EventType.Repaint;

            // 上方：船坞工程舱风格纳米聚合预览区
            Rect previewOuter = new Rect(rect.x, rect.y, rect.width, NaniteIndustrialUI.PreviewHeight);
            if (isRepaint)
            {
                Widgets.DrawMenuSection(previewOuter);
                Widgets.DrawBoxSolid(previewOuter.ContractedBy(1f), GrayMechDrydockTabStyle.BgPanelAlt);
            }

            Rect previewBay = previewOuter.ContractedBy(8f);
            ThingDef previewDef = selectedProduct ?? building.ActiveTask?.product;
            DrawPreview(previewBay, previewDef, building);

            // 下方：规划控制台
            Rect planRect = new Rect(
                rect.x,
                previewOuter.yMax + NaniteIndustrialUI.ColumnGap,
                rect.width,
                rect.yMax - previewOuter.yMax - NaniteIndustrialUI.ColumnGap);
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(planRect, GrayMechDrydockTabStyle.HullOutline);

            if (selectedProduct == null)
            {
                if (isRepaint)
                {
                    Rect emptyCard = inner.ContractedBy(8f);
                    Widgets.DrawBoxSolidWithOutline(
                        emptyCard,
                        GrayMechDrydockTabStyle.CardFill,
                        new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.35f));
                    Text.Font = GameFont.Small;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    GUI.color = NaniteIndustrialUI.RowLabelText;
                    Widgets.Label(emptyCard, textPreviewHint);
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;
                }

                return;
            }

            // 头部目标产物卡条
            Rect iconTile = new Rect(inner.x, inner.y, 34f, 34f);
            if (isRepaint)
            {
                NaniteIndustrialUI.DrawThingIconTile(iconTile, selectedProduct, GrayMechDrydockTabStyle.SelectedColor);

                if (cachedSelectedHeaderDef != selectedProduct)
                {
                    cachedSelectedHeaderDef = selectedProduct;
                    cachedSelectedHeaderText = "<b>" + "GR_NaniteTransmuter_SelectedProduct".Translate(selectedProduct.LabelCap) + "</b>";
                }

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
                Widgets.Label(new Rect(iconTile.xMax + 8f, inner.y + 4f, inner.width - 42f, 26f), cachedSelectedHeaderText);
            }

            float y = iconTile.yMax + 6f;
            if (isRepaint)
            {
                Widgets.DrawBoxSolid(new Rect(inner.x, y, inner.width, 1f), GrayMechDrydockTabStyle.HeaderLineColor);
            }

            y += 6f;

            // 数量设置行
            if (isRepaint)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(new Rect(inner.x, y, inner.width, 18f), textQuantity);
            }

            y += 20f;

            if (NaniteIndustrialUI.DrawFlatButton(new Rect(inner.x, y, 34f, 26f), "-", GrayMechDrydockTabStyle.HullOutline))
            {
                selectedCount = NaniteConsoleUI.AdjustCount(selectedCount, -100 * GenUI.CurrentAdjustmentMultiplier(), Building_NaniteTransmuter.MinTaskCount);
                countBuffer = selectedCount.ToString();
            }

            countBuffer = NaniteIndustrialUI.DrawIndustrialTextField(
                new Rect(inner.x + 38f, y, 102f, 26f),
                countBuffer,
                new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, 0.42f));
            if (int.TryParse(countBuffer, out int parsed))
            {
                selectedCount = Mathf.Max(Building_NaniteTransmuter.MinTaskCount, parsed);
            }

            if (NaniteIndustrialUI.DrawFlatButton(new Rect(inner.x + 144f, y, 34f, 26f), "+", GrayMechDrydockTabStyle.HullOutline))
            {
                selectedCount = NaniteConsoleUI.AdjustCount(selectedCount, 100 * GenUI.CurrentAdjustmentMultiplier(), Building_NaniteTransmuter.MinTaskCount);
                countBuffer = selectedCount.ToString();
            }

            if (isRepaint)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(new Rect(inner.x + 186f, y, inner.width - 186f, 26f), textStepHint);
            }

            y += 32f;

            // 船坞分体式键值遥测行
            float cost = building.GetTaskCost(selectedProduct, selectedCount);
            bool enough = building.StoredNanites + 0.0001f >= cost;

            if (isRepaint)
            {
                if (cachedPlanDef != selectedProduct || cachedPlanCount != selectedCount)
                {
                    cachedPlanDef = selectedProduct;
                    cachedPlanCount = selectedCount;
                    cachedPlanCostText = cost.ToStringDecimalIfSmall();

                    long ticks = building.GetTaskWorkTicks(selectedProduct, selectedCount);
                    if (ticks != cachedPlanTicks)
                    {
                        cachedPlanTicks = ticks;
                        cachedPlanTimeText = NaniteConsoleUI.FormatTicks(ticks);
                    }
                }

                EnsureStoredStrings(building, out _);

                y = NaniteIndustrialUI.DrawSplitInfoRow(
                    inner,
                    y,
                    textEstCostLabel,
                    cachedPlanCostText,
                    enough ? GrayMechDrydockTabStyle.EngineColor : GrayMechDrydockTabStyle.LockedColor,
                    rowHeight: 24f);
                y = NaniteIndustrialUI.DrawSplitInfoRow(
                    inner,
                    y,
                    textEstTimeLabel,
                    cachedPlanTimeText,
                    GrayMechDrydockTabStyle.AuxiliaryColor,
                    rowHeight: 24f);
                NaniteIndustrialUI.DrawSplitInfoRow(
                    inner,
                    y,
                    textMachineStockLabel,
                    cachedStoredDecimalText,
                    GrayMechDrydockTabStyle.SelectedColor,
                    rowHeight: 24f);
            }

            // 底部按钮行
            float btnY = inner.yMax - 30f;
            if (!enough)
            {
                Rect warnRect = new Rect(inner.x, btnY + 3f, 154f, 24f);
                NaniteIndustrialUI.DrawSingleLinePill(warnRect, textNotEnoughNanites, GrayMechDrydockTabStyle.LockedColor);

                Rect enqueueRect = new Rect(warnRect.xMax + 8f, btnY, inner.width - 162f, 30f);
                NaniteIndustrialUI.DrawFlatButton(
                    enqueueRect,
                    textAddToQueue,
                    GrayMechDrydockTabStyle.ReadyColor,
                    enabled: false,
                    primary: false);
            }
            else
            {
                Rect enqueueRect = new Rect(inner.x, btnY, inner.width, 30f);
                if (NaniteIndustrialUI.DrawFlatButton(
                        enqueueRect,
                        textAddToQueue,
                        GrayMechDrydockTabStyle.ReadyColor,
                        enabled: true,
                        primary: true,
                        playClickSound: false))
                {
                    if (building.TryEnqueueTask(selectedProduct, selectedCount, out string reason))
                    {
                        SoundDefOf.Click.PlayOneShotOnCamera();
                    }
                    else
                    {
                        Messages.Message(reason.Translate().ToString(), MessageTypeDefOf.RejectInput, false);
                    }
                }
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawQueueColumn(Rect rect, Building_NaniteTransmuter building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.EngineColor);
            int taskCount = building.Tasks.Count;
            if (taskCount != cachedQueuedCount)
            {
                cachedQueuedCount = taskCount;
                cachedQueuedCountText = taskCount.ToString();
            }

            float y = NaniteIndustrialUI.DrawSectionHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                textQueue,
                GrayMechDrydockTabStyle.EngineColor,
                rightPillText: cachedQueuedCountText,
                rightPillColor: taskCount > 0 ? GrayMechDrydockTabStyle.EngineColor : GrayMechDrydockTabStyle.AuxiliaryColor);
            y += 8f;

            Rect scrollOuter = new Rect(inner.x, y, inner.width, inner.yMax - y);
            float viewWidth = scrollOuter.width - 16f;
            float totalHeight = taskCount == 0
                ? 88f
                : ActiveCardStride + (taskCount - 1) * QueuedCardStride + 8f;

            Rect viewRect = new Rect(0f, 0f, viewWidth, totalHeight);
            Widgets.BeginScrollView(scrollOuter, ref queueScroll, viewRect);

            bool isRepaint = Event.current.type == EventType.Repaint;
            NaniteTransmuterTask taskToCancel = null;

            if (taskCount == 0)
            {
                if (isRepaint)
                {
                    Rect emptyRect = new Rect(0f, 4f, viewWidth, 72f);
                    Widgets.DrawBoxSolidWithOutline(
                        emptyRect,
                        GrayMechDrydockTabStyle.CardFill,
                        new Color(GrayMechDrydockTabStyle.EngineColor.r, GrayMechDrydockTabStyle.EngineColor.g, GrayMechDrydockTabStyle.EngineColor.b, 0.30f));
                    Text.Font = GameFont.Small;
                    Text.Anchor = TextAnchor.MiddleCenter;
                    GUI.color = NaniteIndustrialUI.RowLabelText;
                    Widgets.Label(emptyRect, textNoTask);
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;
                }
            }
            else
            {
                float visibleTop = queueScroll.y;
                float visibleBottom = queueScroll.y + scrollOuter.height;

                if (visibleTop < ActiveCardStride)
                {
                    DrawActiveTaskRow(0f, viewWidth, building, building.Tasks[0], isRepaint, ref taskToCancel);
                }

                if (taskCount > 1 && visibleBottom > ActiveCardStride)
                {
                    int firstQueued = Mathf.Max(1, 1 + Mathf.FloorToInt((visibleTop - ActiveCardStride) / QueuedCardStride));
                    int lastQueued = Mathf.Min(taskCount - 1, 1 + Mathf.CeilToInt((visibleBottom - ActiveCardStride) / QueuedCardStride));
                    for (int i = firstQueued; i <= lastQueued; i++)
                    {
                        float rowY = ActiveCardStride + (i - 1) * QueuedCardStride;
                        DrawQueuedTaskRow(rowY, viewWidth, building.Tasks[i], i, isRepaint, ref taskToCancel);
                    }
                }
            }

            Widgets.EndScrollView();

            if (taskToCancel != null)
            {
                building.CancelTask(taskToCancel);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        private void DrawActiveTaskRow(
            float y,
            float width,
            Building_NaniteTransmuter building,
            NaniteTransmuterTask task,
            bool isRepaint,
            ref NaniteTransmuterTask taskToCancel)
        {
            Rect row = new Rect(0f, y, width, ActiveCardHeight);

            if (!isRepaint)
            {
                if (NaniteIndustrialUI.DrawFlatButton(
                        new Rect(row.xMax - 58f, row.y + 10f, 50f, 22f),
                        textCancel,
                        GrayMechDrydockTabStyle.LockedColor,
                        playClickSound: false))
                {
                    taskToCancel = task;
                }

                return;
            }

            Color badgeColor = GrayMechDrydockTabStyle.EngineColor;

            Widgets.DrawBoxSolidWithOutline(row, GrayMechDrydockTabStyle.CardFill, badgeColor, 2);
            Widgets.DrawBoxSolid(
                new Rect(row.x + 1f, row.y + 1f, row.width - 2f, 4f),
                new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.90f));

            Rect iconTile = new Rect(row.x + 8f, row.y + 12f, 38f, 38f);
            NaniteIndustrialUI.DrawThingIconTile(iconTile, task.product, badgeColor);

            float contentX = iconTile.xMax + 8f;
            NaniteIndustrialUI.DrawSingleLinePill(new Rect(contentX, row.y + 10f, 52f, 20f), textCurrentBadge, badgeColor);

            NaniteIndustrialUI.DrawFlatButton(
                new Rect(row.xMax - 58f, row.y + 10f, 50f, 22f),
                textCancel,
                GrayMechDrydockTabStyle.LockedColor,
                playClickSound: false);

            float titleWidth = row.xMax - 8f - contentX;
            if (cachedActiveTask != task || !Mathf.Approximately(cachedActiveTitleWidth, titleWidth))
            {
                cachedActiveTask = task;
                cachedActiveTitleWidth = titleWidth;
                string productLabel = task.product != null ? task.product.LabelCap.ToString() : textNone;
                Text.Font = GameFont.Small;
                cachedActiveTitleText = $"<b>{productLabel} × {task.count}</b>".Truncate(titleWidth);
                cachedActiveCostText = "GR_NaniteTransmuter_Cost".Translate(task.cost.ToStringDecimalIfSmall()).ToString();
                cachedActivePercentInt = -1;
                cachedActiveRemainingBucket = -1L;
            }

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.RowLabelText;
            Widgets.Label(new Rect(contentX, row.y + 32f, titleWidth, 20f), cachedActiveTitleText);

            Text.Font = GameFont.Tiny;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(new Rect(row.x + 8f, row.y + 54f, width - 16f, 16f), cachedActiveCostText);

            float liveProgress = building.GetLiveProgressPercent(task);
            long remainingTicks = building.GetLiveRemainingTicks(task);

            Rect barRect = new Rect(row.x + 8f, row.y + 72f, width - 16f, 14f);
            NaniteIndustrialUI.DrawIndustrialGauge(
                barRect,
                liveProgress,
                badgeColor,
                GrayMechDrydockTabStyle.HullAccentColor,
                building.IsAutoWorking,
                null);

            int percentInt = Mathf.RoundToInt(liveProgress * 100f);
            long remainingBucket = remainingTicks < 60L ? remainingTicks : remainingTicks / 15L;
            if (percentInt != cachedActivePercentInt || remainingBucket != cachedActiveRemainingBucket)
            {
                cachedActivePercentInt = percentInt;
                cachedActiveRemainingBucket = remainingBucket;
                cachedActiveProgressLine = liveProgress.ToStringPercent() + "  ·  " + NaniteConsoleUI.FormatTicks(remainingTicks);
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(new Rect(row.x + 8f, row.y + 87f, width - 16f, 16f), cachedActiveProgressLine);

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawQueuedTaskRow(
            float y,
            float width,
            NaniteTransmuterTask task,
            int index,
            bool isRepaint,
            ref NaniteTransmuterTask taskToCancel)
        {
            Rect row = new Rect(0f, y, width, QueuedCardHeight);

            if (!isRepaint)
            {
                if (NaniteIndustrialUI.DrawFlatButton(
                        new Rect(row.xMax - 58f, row.y + 9f, 50f, 22f),
                        textCancel,
                        GrayMechDrydockTabStyle.LockedColor,
                        playClickSound: false))
                {
                    taskToCancel = task;
                }

                return;
            }

            bool hovered = Mouse.IsOver(row);
            Color badgeColor = GrayMechDrydockTabStyle.UtilitySlotColor;

            Color fill = hovered
                ? new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.12f)
                : GrayMechDrydockTabStyle.CardFill;
            Color outline = hovered ? Color.white : badgeColor;

            Widgets.DrawBoxSolidWithOutline(row, fill, outline, hovered ? 2 : 1);
            Widgets.DrawBoxSolid(
                new Rect(row.x + 1f, row.y + 1f, row.width - 2f, 4f),
                new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.90f));

            Rect iconTile = new Rect(row.x + 8f, row.y + 14f, 34f, 34f);
            NaniteIndustrialUI.DrawThingIconTile(iconTile, task.product, badgeColor);

            float contentX = iconTile.xMax + 8f;
            NaniteIndustrialUI.DrawSingleLinePill(new Rect(contentX, row.y + 10f, 38f, 18f), "#" + index, badgeColor);

            NaniteIndustrialUI.DrawFlatButton(
                new Rect(row.xMax - 58f, row.y + 9f, 50f, 22f),
                textCancel,
                GrayMechDrydockTabStyle.LockedColor,
                playClickSound: false);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.RowLabelText;
            Widgets.Label(
                new Rect(contentX, row.y + 29f, row.xMax - 8f - contentX, 18f),
                $"<b>{(task.product?.LabelCap.ToString() ?? "?")} × {task.count}</b>"
                    .Truncate(row.xMax - 8f - contentX));

            Text.Font = GameFont.Tiny;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(
                new Rect(contentX, row.y + 46f, row.xMax - 8f - contentX, 16f),
                "GR_NaniteTransmuter_Cost".Translate(task.cost.ToStringDecimalIfSmall()).ToString());

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawPreview(Rect rect, ThingDef def, Building_NaniteTransmuter building)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            NaniteIndustrialUI.DrawBayBackdrop(rect);

            float now = Time.realtimeSinceStartup;
            if (def != animatedPreviewDef)
            {
                animatedPreviewDef = def;
                animatedPreviewStart = now;
                NaniteConsoleUI.ResolveProductTexture(def, out cachedPreviewIcon, out cachedPreviewBaseColor);
                cachedPreviewTitleText = def != null ? "<b>" + def.LabelCap + "</b>" : string.Empty;
            }

            Vector2 center = new Vector2(rect.center.x, rect.center.y + 8f);
            float ringRadius = Mathf.Min(rect.width, rect.height) * 0.39f;
            NaniteConsoleUI.DrawPolygonRing(
                center,
                ringRadius,
                24,
                now * 0.16f,
                new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, def != null ? 0.34f : 0.16f),
                1f,
                dashed: false);
            NaniteConsoleUI.DrawPolygonRing(
                center,
                ringRadius * 0.72f,
                20,
                -now * 0.30f,
                new Color(GrayMechDrydockTabStyle.AuxiliaryColor.r, GrayMechDrydockTabStyle.AuxiliaryColor.g, GrayMechDrydockTabStyle.AuxiliaryColor.b, def != null ? 0.36f : 0.16f),
                1f,
                dashed: true);

            if (def == null)
            {
                DrawStandbyNanites(center, Mathf.Min(rect.width, rect.height) * 0.32f, now);

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(rect, textPreviewHint);
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            float time = now - animatedPreviewStart;
            float t = (time % NaniteConsoleUI.PreviewCycleSeconds) / NaniteConsoleUI.PreviewCycleSeconds;

            float scan = Mathf.Clamp01((t - 0.42f) / 0.36f);
            float dissolve = Mathf.Clamp01((t - 0.92f) / 0.08f);
            float masterAlpha = 1f - dissolve;
            float activeFrontierNormalizedY = Mathf.Clamp01(t < 0.42f ? t / 0.42f : scan);

            float maxBox = Mathf.Min(rect.width, rect.height) * 0.50f;
            Rect iconRect = NaniteConsoleUI.ComputeFittedIconRect(center, maxBox, cachedPreviewIcon);

            EmitterScratch[0] = new Vector2(rect.x + 14f, rect.y + 34f);
            EmitterScratch[1] = new Vector2(rect.xMax - 14f, rect.y + 34f);
            EmitterScratch[2] = new Vector2(rect.x + 14f, rect.yMax - 20f);
            EmitterScratch[3] = new Vector2(rect.xMax - 14f, rect.yMax - 20f);

            DrawDrydockEmitters(EmitterScratch, time, t < 0.78f);

            float frontierY = Mathf.Lerp(iconRect.yMax, iconRect.y, activeFrontierNormalizedY);
            Vector2 swarmTarget = new Vector2(center.x, frontierY);
            DrawOuterSwarm(rect, center, swarmTarget, time, t, masterAlpha);

            if (cachedPreviewIcon != null)
            {
                DrawNaniteVoxelAssembly(
                    iconRect,
                    cachedPreviewIcon,
                    cachedPreviewBaseColor,
                    EmitterScratch,
                    t,
                    scan,
                    dissolve,
                    masterAlpha,
                    time);
            }

            if (scan > 0.01f && scan < 0.99f)
            {
                float lineY = Mathf.Lerp(iconRect.yMax, iconRect.y, scan);
                float beamWidth = iconRect.width + 26f;
                float beamX = center.x - beamWidth * 0.5f;

                Widgets.DrawBoxSolid(
                    new Rect(beamX, lineY - 4f, beamWidth, 8f),
                    new Color(GrayMechDrydockTabStyle.AuxiliaryColor.r, GrayMechDrydockTabStyle.AuxiliaryColor.g, GrayMechDrydockTabStyle.AuxiliaryColor.b, 0.22f));
                Widgets.DrawBoxSolid(
                    new Rect(beamX, lineY - 1f, beamWidth, 2f),
                    new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.92f));

                Color sparkColor = GrayMechDrydockTabStyle.HullAccentColor;
                float time14 = time * 1.4f;
                float time18 = time * 18f;
                for (int s = 0; s < 10; s++)
                {
                    float sx = beamX + Mathf.Repeat(s * 0.137f + time14, 1f) * beamWidth;
                    float sy = lineY + Mathf.Sin(time18 + s * 2.1f) * 3.5f;
                    Widgets.DrawBoxSolid(new Rect(sx, sy, 2f, 2f), sparkColor);
                }
            }

            Widgets.DrawBoxSolid(new Rect(rect.x + 2f, rect.yMax - 4f, rect.width - 4f, 2f), GrayMechDrydockTabStyle.BgDark);
            Widgets.DrawBoxSolid(
                new Rect(rect.x + 2f, rect.yMax - 4f, (rect.width - 4f) * t, 2f),
                GrayMechDrydockTabStyle.HullOutline);

            Rect phaseBadge = new Rect(rect.x + 8f, rect.y + 7f, 162f, 20f);
            NaniteIndustrialUI.DrawSingleLinePill(phaseBadge, GetPhaseLabel(t), GrayMechDrydockTabStyle.HullOutline);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(
                new Rect(phaseBadge.xMax + 6f, rect.y + 5f, rect.width - phaseBadge.width - 24f, 24f),
                cachedPreviewTitleText);

            NaniteTransmuterTask activeTask = building.ActiveTask;
            if (activeTask != null && activeTask.product == def)
            {
                float liveProgress = building.GetLiveProgressPercent(activeTask);
                int percentInt = Mathf.RoundToInt(liveProgress * 100f);
                if (cachedLivePillTask != activeTask || percentInt != cachedLivePillPercentInt || cachedLiveSynthesisPillText == null)
                {
                    cachedLivePillTask = activeTask;
                    cachedLivePillPercentInt = percentInt;
                    cachedLiveSynthesisPillText = "GR_NaniteTransmuter_LiveSynthesis".Translate(liveProgress.ToStringPercent()).ToString();
                }

                Rect liveRect = new Rect(rect.center.x - 74f, rect.yMax - 28f, 148f, 20f);
                NaniteIndustrialUI.DrawSingleLinePill(
                    liveRect,
                    cachedLiveSynthesisPillText,
                    building.IsAutoWorking ? GrayMechDrydockTabStyle.ReadyColor : GrayMechDrydockTabStyle.SelectedColor);
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawStandbyNanites(Vector2 center, float maxRadius, float now)
        {
            for (int i = 0; i < 18; i++)
            {
                float angle = i * (Mathf.PI * 2f / 18f) + now * ((i & 1) == 0 ? 0.25f : -0.18f);
                float radius = maxRadius * (0.45f + 0.45f * Mathf.Sin(i * 1.7f + now * 0.6f));
                float px = center.x + Mathf.Cos(angle) * radius;
                float py = center.y + Mathf.Sin(angle) * radius;
                float alpha = 0.22f + 0.24f * Mathf.Abs(Mathf.Sin(now * 2f + i));
                Color c = i % 3 == 0 ? GrayMechDrydockTabStyle.AuxiliaryColor : GrayMechDrydockTabStyle.HullOutline;
                c.a = alpha;
                Widgets.DrawBoxSolid(new Rect(px - 1f, py - 1f, 2.5f, 2.5f), c);
            }
        }

        private static void DrawDrydockEmitters(Vector2[] emitters, float time, bool activeGlow)
        {
            float activity = activeGlow ? 1f : 0.45f;
            float pulse = 0.65f + 0.35f * Mathf.Sin(time * 5.2f);
            Color fill = new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.25f * activity);
            Color outline = new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.85f * activity * pulse);
            Color core = new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, activity * pulse);

            for (int i = 0; i < emitters.Length; i++)
            {
                Vector2 p = emitters[i];
                Widgets.DrawBoxSolidWithOutline(new Rect(p.x - 4f, p.y - 4f, 8f, 8f), fill, outline, 1);
                Widgets.DrawBoxSolid(new Rect(p.x - 1.5f, p.y - 1.5f, 3f, 3f), core);
            }
        }

        private static void DrawOuterSwarm(
            Rect rect,
            Vector2 center,
            Vector2 swarmTarget,
            float time,
            float t,
            float masterAlpha)
        {
            float maxRadius = Mathf.Min(rect.width, rect.height) * 0.47f;
            float swarmIntensity = t < 0.62f ? 1f : Mathf.Lerp(1f, 0.35f, Mathf.Clamp01((t - 0.62f) / 0.22f));
            Color accent = GrayMechDrydockTabStyle.HullAccentColor;
            Color aux = GrayMechDrydockTabStyle.AuxiliaryColor;
            float time035 = time * 0.35f;
            float time25 = time * 2.5f;
            float time8 = time * 8f;

            for (int i = 0; i < AmbientSwarmCount; i++)
            {
                float phase = Mathf.Repeat(time * (0.28f + (i % 5) * 0.04f) + i / (float)AmbientSwarmCount, 1f);
                float ease = 1f - Mathf.Pow(1f - phase, 2.2f);
                float angle = i * 2.399963f + ease * 3.8f + time035;
                float radius = maxRadius * (1f - ease * 0.86f) * (0.82f + 0.18f * Mathf.Sin(i * 1.3f + time25));

                float anchorT = ease * 0.75f;
                float px = Mathf.Lerp(center.x, swarmTarget.x, anchorT) + Mathf.Cos(angle) * radius;
                float py = Mathf.Lerp(center.y, swarmTarget.y, anchorT) + Mathf.Sin(angle) * radius;

                float fade = Mathf.Sin(phase * Mathf.PI);
                float twinkle = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(time8 + i * 1.9f));
                float alpha = fade * twinkle * swarmIntensity * masterAlpha;
                float moteSize = Mathf.Lerp(4.2f, 1.4f, ease);

                Color color;
                if (i % 7 == 0)
                {
                    color = new Color(accent.r, accent.g, accent.b, alpha * 0.95f);
                }
                else if (i % 3 == 0)
                {
                    color = new Color(aux.r, aux.g, aux.b, alpha * 0.82f);
                }
                else
                {
                    color = new Color(0.55f, 0.64f, 0.65f, alpha * 0.78f);
                }

                Widgets.DrawBoxSolid(new Rect(px - moteSize * 0.5f, py - moteSize * 0.5f, moteSize, moteSize), color);
            }
        }

        private static void DrawNaniteVoxelAssembly(
            Rect iconRect,
            Texture icon,
            Color baseColor,
            Vector2[] emitters,
            float t,
            float scan,
            float dissolve,
            float masterAlpha,
            float time)
        {
            if (scan >= 0.99f && dissolve <= 0.001f)
            {
                Color old = GUI.color;
                GUI.color = new Color(baseColor.r, baseColor.g, baseColor.b, masterAlpha);
                GUI.DrawTexture(iconRect, icon, ScaleMode.ScaleToFit, true);
                GUI.color = old;
                DrawDrydockSentinelOrbit(iconRect, time, masterAlpha);
                return;
            }

            const int gridN = NaniteConsoleUI.AssemblyGridSize;
            float cellW = iconRect.width / gridN;
            float cellH = iconRect.height / gridN;
            float maxScatter = Mathf.Min(iconRect.width, iconRect.height) * 0.85f;
            Color latticeTeal = GrayMechDrydockTabStyle.HullOutline;
            Color auxColor = GrayMechDrydockTabStyle.AuxiliaryColor;
            Color accentColor = GrayMechDrydockTabStyle.HullAccentColor;
            Color selectedColor = GrayMechDrydockTabStyle.SelectedColor;
            Color ironMuted = new Color(0.55f, 0.64f, 0.65f);
            Color savedColor = GUI.color;

            int carrierCount = 0;
            int overlayCount = 0;
            int tetherCount = 0;
            float scanScaled = scan * 1.18f;
            bool isDissolving = dissolve > 0.001f;
            float dissolveDisperseBase = dissolve * dissolve * maxScatter * 0.65f;
            float dissolveShrink = Mathf.Lerp(1f, 0.5f, dissolve);
            float dissolveAngleOffset = dissolve * 1.8f;
            float time10 = time * 10f;

            // Pass 1：连续提交所有 icon 纹理分片，同时收集载体粒子、覆盖微粒与牵引线以保持合批
            for (int gy = 0; gy < gridN; gy++)
            {
                float cellNormY = 1f - (gy + 0.5f) / gridN;
                float targetY = iconRect.y + gy * cellH;
                float targetCenterY = targetY + cellH * 0.5f;
                float matFactor = Mathf.Clamp01((scanScaled - cellNormY) / 0.18f);
                Color rowCellColor = Color.Lerp(latticeTeal, baseColor, matFactor);
                float rowCellAlpha = Mathf.Lerp(0.72f, 1f, matFactor) * masterAlpha;

                for (int gx = 0; gx < gridN; gx++)
                {
                    int idx = gy * gridN + gx;
                    float cellStart = NaniteConsoleUI.CellAssembleStart[idx];
                    float assemble = Mathf.Clamp01((t - cellStart) / 0.16f);

                    float targetX = iconRect.x + gx * cellW;
                    float targetCenterX = targetX + cellW * 0.5f;

                    if (assemble <= 0.001f)
                    {
                        float approach = Mathf.Clamp01(t / Mathf.Max(0.05f, cellStart));
                        float angle = NaniteConsoleUI.CellScatterAngle[idx] + (1f - approach) * 2.8f;
                        float dist = maxScatter * NaniteConsoleUI.CellScatterDist[idx] * (1.15f - approach * 0.55f);
                        Color carrierColor = idx % 3 == 0 ? auxColor : ironMuted;
                        carrierColor.a = (0.25f + 0.45f * approach) * masterAlpha;
                        CarrierDotsScratch[carrierCount++] = new OverlayDot
                        {
                            X = targetCenterX + Mathf.Cos(angle) * dist,
                            Y = targetCenterY + Mathf.Sin(angle) * dist,
                            Size = 3f,
                            Color = carrierColor
                        };
                        continue;
                    }

                    Rect uvRect = NaniteConsoleUI.CellUvRects[idx];

                    if (assemble < 1f)
                    {
                        float inv = 1f - assemble;
                        float ease = 1f - inv * inv * inv;
                        float scatter = (1f - ease) * maxScatter * NaniteConsoleUI.CellScatterDist[idx];
                        float angle = NaniteConsoleUI.CellScatterAngle[idx] + (1f - ease) * 2.2f;
                        float curX = targetCenterX + Mathf.Cos(angle) * scatter;
                        float curY = targetCenterY + Mathf.Sin(angle) * scatter;

                        float scale = Mathf.Lerp(0.55f, 1.04f, ease);
                        float w = cellW * scale;
                        float h = cellH * scale;
                        float lockFlash = Mathf.Clamp01(1f - Mathf.Abs(assemble - 0.90f) * 9f);
                        Color flyColor = Color.Lerp(auxColor, accentColor, lockFlash);
                        flyColor.a = Mathf.Clamp01(assemble * 1.15f) * masterAlpha;

                        GUI.color = flyColor;
                        GUI.DrawTextureWithTexCoords(new Rect(curX - w * 0.5f, curY - h * 0.5f, w, h), icon, uvRect);

                        OverlayDotsScratch[overlayCount++] = new OverlayDot
                        {
                            X = curX,
                            Y = curY,
                            Size = Mathf.Lerp(3f, 2f, ease),
                            Color = new Color(accentColor.r, accentColor.g, accentColor.b, (0.70f + 0.30f * lockFlash) * masterAlpha)
                        };

                        if (lockFlash > 0.25f)
                        {
                            OverlayDotsScratch[overlayCount++] = new OverlayDot
                            {
                                X = targetCenterX,
                                Y = targetCenterY,
                                Size = 4f * lockFlash,
                                Color = new Color(selectedColor.r, selectedColor.g, selectedColor.b, lockFlash * 0.70f * masterAlpha)
                            };
                        }

                        if (tetherCount < TetherScratch.Length && assemble > 0.12f && assemble < 0.85f && idx % 3 == 0)
                        {
                            TetherScratch[tetherCount++] = new TetherLine
                            {
                                Start = emitters[NaniteConsoleUI.CellEmitterIndex[idx]],
                                End = new Vector2(curX, curY)
                            };
                        }

                        continue;
                    }

                    Color cellColor = rowCellColor;
                    Rect drawRect;
                    if (isDissolving)
                    {
                        float disperse = dissolveDisperseBase * NaniteConsoleUI.CellScatterDist[idx];
                        float angle = NaniteConsoleUI.CellScatterAngle[idx] + dissolveAngleOffset;
                        float dispersedX = targetCenterX + Mathf.Cos(angle) * disperse;
                        float dispersedY = targetCenterY + Mathf.Sin(angle) * disperse;
                        float dw = cellW * dissolveShrink;
                        float dh = cellH * dissolveShrink;
                        drawRect = new Rect(dispersedX - dw * 0.5f, dispersedY - dh * 0.5f, dw, dh);
                        cellColor = Color.Lerp(cellColor, auxColor, dissolve * 0.8f);
                    }
                    else
                    {
                        drawRect = new Rect(targetX, targetY, cellW + 0.4f, cellH + 0.4f);
                    }

                    cellColor.a = rowCellAlpha;
                    GUI.color = cellColor;
                    GUI.DrawTextureWithTexCoords(drawRect, icon, uvRect);

                    if (matFactor < 0.90f && ((gx + gy) & 1) == 0)
                    {
                        float nodeAlpha = (0.35f + 0.35f * Mathf.Sin(time10 + idx)) * (1f - matFactor) * masterAlpha;
                        OverlayDotsScratch[overlayCount++] = new OverlayDot
                        {
                            X = targetCenterX,
                            Y = targetCenterY,
                            Size = 2f,
                            Color = new Color(accentColor.r, accentColor.g, accentColor.b, nodeAlpha)
                        };
                    }
                }
            }

            GUI.color = savedColor;

            // Pass 2：统一绘制所有 WhiteTex 微粒（载体微粒 + 节点/锁定火星，可连续合批）
            for (int i = 0; i < carrierCount; i++)
            {
                OverlayDot d = CarrierDotsScratch[i];
                float half = d.Size * 0.5f;
                Widgets.DrawBoxSolid(new Rect(d.X - half, d.Y - half, d.Size, d.Size), d.Color);
            }

            for (int i = 0; i < overlayCount; i++)
            {
                OverlayDot d = OverlayDotsScratch[i];
                float half = d.Size * 0.5f;
                Widgets.DrawBoxSolid(new Rect(d.X - half, d.Y - half, d.Size, d.Size), d.Color);
            }

            // Pass 3：统一绘制牵引线（矩阵旋转仅在此集中发生）
            if (tetherCount > 0)
            {
                Color tetherColor = new Color(latticeTeal.r, latticeTeal.g, latticeTeal.b, 0.25f * masterAlpha);
                for (int i = 0; i < tetherCount; i++)
                {
                    Widgets.DrawLine(TetherScratch[i].Start, TetherScratch[i].End, tetherColor, 1f);
                }
            }
        }

        private static void DrawDrydockSentinelOrbit(Rect iconRect, float time, float masterAlpha)
        {
            Vector2 iconCenter = iconRect.center;
            float orbitRadius = Mathf.Max(iconRect.width, iconRect.height) * 0.56f;
            Color aux = GrayMechDrydockTabStyle.AuxiliaryColor;
            for (int s = 0; s < 8; s++)
            {
                float ang = s * (Mathf.PI * 2f / 8f) + time * 1.15f;
                float r = orbitRadius + Mathf.Sin(time * 3.5f + s * 1.4f) * 4f;
                float sx = iconCenter.x + Mathf.Cos(ang) * r;
                float sy = iconCenter.y + Mathf.Sin(ang) * r;
                float sa = (0.45f + 0.45f * Mathf.Abs(Mathf.Sin(time * 5f + s))) * masterAlpha;
                Widgets.DrawBoxSolid(
                    new Rect(sx - 1.5f, sy - 1.5f, 3f, 3f),
                    new Color(aux.r, aux.g, aux.b, sa));
            }
        }

        private static string GetPhaseLabel(float t)
        {
            if (t < 0.34f)
            {
                return textPhaseSwarm;
            }

            if (t < 0.52f)
            {
                return textPhaseLattice;
            }

            if (t < 0.78f)
            {
                return textPhaseMaterialize;
            }

            if (t < 0.92f)
            {
                return textPhaseStabilized;
            }

            return textPhaseDissolve;
        }

        private static List<ProductEntry> GetAllProducts(Building_NaniteTransmuter building, float labelWidth)
        {
            LoadedLanguage activeLang = LanguageDatabase.activeLanguage;
            if (allProducts == null || cachedCatalogLanguage != activeLang)
            {
                cachedCatalogLanguage = activeLang;
                cachedCatalogLabelWidth = -1f;
                allProducts = new List<ProductEntry>();

                foreach (ThingDef thingDef in DefDatabase<ThingDef>.AllDefs)
                {
                    if (!Building_NaniteTransmuter.HasMetalOrStoneStuffCategory(thingDef))
                    {
                        continue;
                    }

                    string labelCap = thingDef.LabelCap.ToString();
                    float costPer100 = building.GetCostPerItem(thingDef) * 100f;
                    allProducts.Add(new ProductEntry
                    {
                        Def = thingDef,
                        LabelCap = labelCap,
                        SearchKey = thingDef.label ?? thingDef.defName,
                        Description = thingDef.description,
                        CostPer100Text = costPer100.ToStringDecimalIfSmall()
                    });
                }

                allProducts.Sort((left, right) =>
                    string.Compare(left.Def.LabelCap.RawText, right.Def.LabelCap.RawText, StringComparison.OrdinalIgnoreCase));
            }

            if (!Mathf.Approximately(cachedCatalogLabelWidth, labelWidth))
            {
                cachedCatalogLabelWidth = labelWidth;
                GameFont oldFont = Text.Font;
                Text.Font = GameFont.Small;
                for (int i = 0; i < allProducts.Count; i++)
                {
                    ProductEntry entry = allProducts[i];
                    entry.TruncatedLabel = entry.LabelCap.Truncate(labelWidth);
                }

                Text.Font = oldFont;
            }

            return allProducts;
        }
    }
}
