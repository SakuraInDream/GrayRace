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
    /// 纳米重塑台 UI（沿用船坞 GrayMechDrydock 重工业设计语言）：
    /// 顶部为拆解速率与产出遥测栏，左侧为殖民地金属材料目录，
    /// 中间为工程网格纳米解构同化舱与双栏遥测规划区，右侧为分解任务队列。
    /// </summary>
    public class ITab_NaniteReconfigurator : ITab
    {
        private const int ConduitSwarmCount = 44;
        private const float MaterialRowHeight = 38f;
        private const float MaterialRowStride = MaterialRowHeight + 4f;
        private const float ActiveCardHeight = 104f;
        private const float ActiveCardStride = ActiveCardHeight + 8f;
        private const float QueuedCardHeight = 64f;
        private const float QueuedCardStride = QueuedCardHeight + 6f;

        private sealed class MaterialEntry
        {
            public ThingDef Def;
            public string LabelCap;
            public string TruncatedLabel;
            public string SearchKey;
            public string Description;
            public int CachedCount = int.MinValue;
            public string CachedCountText;
        }

        private static List<MaterialEntry> allMaterials;
        private static LoadedLanguage cachedCatalogLanguage;
        private static float cachedCatalogLabelWidth = -1f;

        private static LoadedLanguage cachedTextLanguage;
        private static string textTopTitle;
        private static float cachedTopTitleWidth;
        private static string textRateHint;
        private static string textMaterialList;
        private static string textMapCountHeader;
        private static string textSearchPlaceholder;
        private static string textPreviewHint;
        private static string textQuantity;
        private static string textMaxCount;
        private static string textMaxCountTip;
        private static string textStepHint;
        private static string textEstTimeLabel;
        private static string textEstYieldLabel;
        private static string textMapAvailableLabel;
        private static string textNotEnoughMaterial;
        private static string textAddToQueue;
        private static string textQueue;
        private static string textNoTask;
        private static string textCurrentBadge;
        private static string textCancel;
        private static string textNone;
        private static string textStatusBroken;
        private static string textStatusNoPower;
        private static string textStatusActive;
        private static string textStatusStandby;
        private static string textDebugCompleteCurrent;
        private static string textDebugCompleteAll;
        private static string textDebugCompleteCurrentTip;
        private static string textDebugCompleteAllTip;
        private static string textPhaseDeconstruct;
        private static string textPhaseStream;
        private static string textPhaseCondense;
        private static string textPhaseOutput;
        private static string textPhaseReset;

        private static readonly Vector2[] EmitterScratch = new Vector2[4];
        private static readonly Vector2[] PeelSparkPos = new Vector2[NaniteConsoleUI.AssemblyCellCount];
        private static readonly float[] PeelSparkAlpha = new float[NaniteConsoleUI.AssemblyCellCount];

        private Building_NaniteReconfigurator lastBuilding;
        private ThingDef selectedMaterial;
        private int selectedCount = Building_NaniteReconfigurator.MinTaskCount;
        private string countBuffer = Building_NaniteReconfigurator.MinTaskCount.ToString();
        private string searchQuery = string.Empty;

        private readonly List<MaterialEntry> filteredMaterials = new List<MaterialEntry>();
        private string lastFilteredQuery;
        private LoadedLanguage lastFilteredLanguage;
        private bool filterDirty = true;

        private Vector2 materialScroll;
        private Vector2 queueScroll;

        private ThingDef animatedPreviewMaterial;
        private float animatedPreviewStart;
        private Texture cachedPreviewMaterialIcon;
        private Color cachedPreviewMaterialColor = Color.white;
        private ThingDef cachedPreviewNaniteDef;
        private Texture cachedPreviewNaniteIcon;
        private Color cachedPreviewNaniteColor = Color.white;
        private string cachedPreviewHeaderText;
        private float cachedPreviewHeaderWidth = -1f;

        // 动态文本缓存，避免每帧重复 Translate / ToString 分配
        private int cachedQueuedTaskCount = -1;
        private string cachedQueuedTaskCountText;
        private string cachedQueuedTasksCardText;
        private int cachedQueuedOutput = -1;
        private string cachedQueuedOutputCardText;
        private int cachedPowerWatts = -1;
        private string cachedPowerWattsText;

        private ThingDef cachedSelectedHeaderDef;
        private string cachedSelectedHeaderText;
        private ThingDef cachedPlanDef;
        private int cachedPlanCount = -1;
        private long cachedPlanTicks = -1L;
        private string cachedPlanTimeText;
        private int cachedPlanOutput = -1;
        private string cachedPlanOutputText;
        private int cachedPlanAvailable = -1;
        private string cachedPlanAvailableText;

        private NaniteReconfiguratorTask cachedActiveTask;
        private string cachedActiveTitleText;
        private float cachedActiveTitleWidth = -1f;
        private int cachedActiveOutput = -1;
        private string cachedActiveOutputText;
        private int cachedActivePercentInt = -1;
        private long cachedActiveRemainingBucket = -1L;
        private string cachedActiveProgressLine;
        private NaniteReconfiguratorTask cachedLivePillTask;
        private int cachedLivePillPercentInt = -1;
        private string cachedLiveTaskPillText;

        public ITab_NaniteReconfigurator()
        {
            size = NaniteIndustrialUI.TabSize;
            labelKey = "GR_NaniteReconfiguratorTab";
        }

        private Building_NaniteReconfigurator SelBuilding => SelThing as Building_NaniteReconfigurator;

        public override bool IsVisible => base.IsVisible && SelBuilding != null;

        protected override void FillTab()
        {
            Building_NaniteReconfigurator building = SelBuilding;
            if (building == null)
            {
                return;
            }

            NaniteConsoleUI.EnsureAssemblyTables();
            EnsureStaticLabels();

            if (building != lastBuilding)
            {
                lastBuilding = building;
                selectedMaterial = null;
                selectedCount = Building_NaniteReconfigurator.MinTaskCount;
                countBuffer = selectedCount.ToString();
                searchQuery = string.Empty;
                materialScroll = Vector2.zero;
                queueScroll = Vector2.zero;
                animatedPreviewMaterial = null;
                animatedPreviewStart = 0f;
                filterDirty = true;
                ResetDynamicCaches();
                building.InvalidateMaterialCountCache();
            }

            Color oldColor = GUI.color;
            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            bool oldWrap = Text.WordWrap;

            try
            {
                Rect rect = NaniteIndustrialUI.DrawTabShell(size);
                DrawTopBar(new Rect(rect.x, rect.y, rect.width, NaniteIndustrialUI.TopBarHeight), building);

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

                DrawMaterialColumn(leftRect, building);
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
            cachedQueuedTaskCount = -1;
            cachedQueuedOutput = -1;
            cachedPowerWatts = -1;
            cachedSelectedHeaderDef = null;
            cachedPlanDef = null;
            cachedPlanCount = -1;
            cachedPlanAvailable = -1;
            cachedActiveTask = null;
            cachedActivePercentInt = -1;
            cachedActiveRemainingBucket = -1L;
            cachedLivePillTask = null;
            cachedLivePillPercentInt = -1;
            cachedPreviewHeaderWidth = -1f;
        }

        private static void EnsureStaticLabels()
        {
            LoadedLanguage activeLang = LanguageDatabase.activeLanguage;
            if (cachedTextLanguage == activeLang && textTopTitle != null)
            {
                return;
            }

            cachedTextLanguage = activeLang;
            textTopTitle = "GR_NaniteReconfigurator_TopTitle".Translate().ToString();
            GameFont oldFont = Text.Font;
            Text.Font = GameFont.Small;
            cachedTopTitleWidth = Mathf.Clamp(Text.CalcSize(textTopTitle).x + 16f, 96f, 196f);
            Text.Font = oldFont;

            textRateHint = "GR_NaniteReconfigurator_RateHint".Translate().ToString();
            textMaterialList = "GR_NaniteReconfigurator_MaterialList".Translate().ToString();
            textMapCountHeader = "GR_NaniteReconfigurator_MapCountHeader".Translate().ToString();
            textSearchPlaceholder = "GR_NaniteReconfigurator_SearchPlaceholder".Translate().ToString();
            textPreviewHint = "GR_NaniteReconfigurator_PreviewHint".Translate().ToString();
            textQuantity = "GR_NaniteReconfigurator_Quantity".Translate().ToString();
            textMaxCount = "GR_NaniteReconfigurator_MaxCount".Translate().ToString();
            textMaxCountTip = "GR_NaniteReconfigurator_MaxCountTip".Translate().ToString();
            textStepHint = "GR_NaniteReconfigurator_StepHint".Translate().ToString();
            textEstTimeLabel = "GR_NaniteReconfigurator_EstimatedTime".Translate(string.Empty).ToString().TrimEnd('：', ':', ' ');
            textEstYieldLabel = "GR_NaniteReconfigurator_EstimatedYield".Translate(string.Empty).ToString().TrimEnd('：', ':', ' ');
            textMapAvailableLabel = "GR_NaniteReconfigurator_MapAvailable".Translate(string.Empty).ToString().TrimEnd('：', ':', ' ');
            textNotEnoughMaterial = "GR_NaniteReconfigurator_NotEnoughMaterial".Translate().ToString();
            textAddToQueue = "GR_NaniteReconfigurator_AddToQueue".Translate().ToString();
            textQueue = "GR_NaniteReconfigurator_Queue".Translate().ToString();
            textNoTask = "GR_NaniteReconfigurator_NoTask".Translate().ToString();
            textCurrentBadge = "GR_NaniteReconfigurator_CurrentBadge".Translate().ToString();
            textCancel = "GR_NaniteReconfigurator_Cancel".Translate().ToString();
            textNone = "GR_NaniteReconfigurator_None".Translate().ToString();
            textStatusBroken = "GR_NaniteReconfigurator_StatusBroken".Translate().ToString();
            textStatusNoPower = "GR_NaniteReconfigurator_StatusNoPower".Translate().ToString();
            textStatusActive = "GR_NaniteReconfigurator_StatusActive".Translate().ToString();
            textStatusStandby = "GR_NaniteReconfigurator_StatusStandby".Translate().ToString();
            textDebugCompleteCurrent = "GR_NaniteReconfigurator_DebugCompleteCurrentButton".Translate().ToString();
            textDebugCompleteAll = "GR_NaniteReconfigurator_DebugCompleteAllButton".Translate().ToString();
            textDebugCompleteCurrentTip = "GR_NaniteReconfigurator_DebugCompleteCurrentTip".Translate().ToString();
            textDebugCompleteAllTip = "GR_NaniteReconfigurator_DebugCompleteAllTip".Translate().ToString();
            textPhaseDeconstruct = "GR_NaniteReconfigurator_PhaseDeconstruct".Translate().ToString();
            textPhaseStream = "GR_NaniteReconfigurator_PhaseStream".Translate().ToString();
            textPhaseCondense = "GR_NaniteReconfigurator_PhaseCondense".Translate().ToString();
            textPhaseOutput = "GR_NaniteReconfigurator_PhaseOutput".Translate().ToString();
            textPhaseReset = "GR_NaniteReconfigurator_PhaseReset".Translate().ToString();
        }

        private void DrawTopBar(Rect rect, Building_NaniteReconfigurator building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.HullOutline);
            bool isRepaint = Event.current.type == EventType.Repaint;
            bool isAutoWorking = building.IsAutoWorking;
            int taskCount = building.Tasks.Count;

            if (DebugSettings.godMode)
            {
                DrawDebugButtons(inner, building, taskCount > 0);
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

            if (!isRepaint)
            {
                return;
            }

            float leftBlockWidth = Mathf.Min(520f, inner.width * 0.55f);

            // 左上：源质图标 + 标题 + 状态胶囊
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
            Widgets.Label(new Rect(titleX, inner.y - 1f, cachedTopTitleWidth, 24f), "<b>" + textTopTitle + "</b>");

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
            NaniteIndustrialUI.DrawSingleLinePill(
                new Rect(titleX + cachedTopTitleWidth, inner.y + 1f, 96f, 20f),
                statusText,
                statusColor);

            // 左下：分解速率说明框
            Rect rateBox = new Rect(inner.x, inner.y + 30f, leftBlockWidth, 26f);
            Widgets.DrawBoxSolidWithOutline(
                rateBox,
                NaniteIndustrialUI.FieldBg,
                new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.25f));
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.RowLabelText;
            Widgets.Label(
                new Rect(rateBox.x + 8f, rateBox.y, rateBox.width - 16f, rateBox.height),
                textRateHint);

            // 垂直分隔线
            float dividerX = inner.x + leftBlockWidth + 12f;
            Widgets.DrawBoxSolid(
                new Rect(dividerX, inner.y + 2f, 1f, inner.height - 4f),
                GrayMechDrydockTabStyle.HeaderLineColor);

            // 右下：队列任务与总产出双框遥测卡
            if (taskCount != cachedQueuedTaskCount)
            {
                cachedQueuedTaskCount = taskCount;
                cachedQueuedTaskCountText = taskCount.ToString();
                cachedQueuedTasksCardText = "<b>" + "GR_NaniteReconfigurator_QueuedTasks".Translate(taskCount) + "</b>";
            }

            int queuedOutput = building.QueuedOutput;
            if (queuedOutput != cachedQueuedOutput)
            {
                cachedQueuedOutput = queuedOutput;
                cachedQueuedOutputCardText = "<b>" + "GR_NaniteReconfigurator_QueuedOutput".Translate(queuedOutput) + "</b>";
            }

            float cardStartX = dividerX + 12f;
            float cardY = inner.y + 30f;
            float availableW = inner.xMax - cardStartX;
            float taskCardW = Mathf.Min(138f, availableW * 0.36f);
            float yieldCardW = Mathf.Max(120f, availableW - taskCardW - 8f);

            Rect tasksCard = new Rect(cardStartX, cardY, taskCardW, 26f);
            Color taskColor = taskCount > 0 ? GrayMechDrydockTabStyle.EngineColor : NaniteIndustrialUI.SubTextColor;
            Widgets.DrawBoxSolidWithOutline(
                tasksCard,
                NaniteIndustrialUI.FieldBg,
                new Color(taskColor.r, taskColor.g, taskColor.b, 0.42f));
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = taskColor;
            Widgets.Label(tasksCard, cachedQueuedTasksCardText);

            Rect yieldCard = new Rect(tasksCard.xMax + 8f, cardY, yieldCardW, 26f);
            Color yieldColor = queuedOutput > 0 ? GrayMechDrydockTabStyle.ReadyColor : NaniteIndustrialUI.SubTextColor;
            Widgets.DrawBoxSolidWithOutline(
                yieldCard,
                NaniteIndustrialUI.FieldBg,
                new Color(yieldColor.r, yieldColor.g, yieldColor.b, 0.42f));
            GUI.color = yieldColor;
            Widgets.Label(yieldCard, cachedQueuedOutputCardText);

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawDebugButtons(Rect innerRect, Building_NaniteReconfigurator building, bool hasTasks)
        {
            const float buttonHeight = 24f;
            const float gap = 4f;
            const float buttonWidth = 78f;
            float x = innerRect.xMax - NaniteIndustrialUI.CloseButtonReserveRight - (buttonWidth * 2f + gap);
            float y = innerRect.y;

            Rect completeCurrentRect = new Rect(x, y, buttonWidth, buttonHeight);
            Rect completeAllRect = new Rect(x + buttonWidth + gap, y, buttonWidth, buttonHeight);

            if (Mouse.IsOver(completeCurrentRect))
            {
                TooltipHandler.TipRegion(completeCurrentRect, hasTasks ? textDebugCompleteCurrentTip : textNoTask);
            }

            if (Mouse.IsOver(completeAllRect))
            {
                TooltipHandler.TipRegion(completeAllRect, hasTasks ? textDebugCompleteAllTip : textNoTask);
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

        private void DrawMaterialColumn(Rect rect, Building_NaniteReconfigurator building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.HullOutline);

            float y = NaniteIndustrialUI.DrawSectionHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                textMaterialList,
                GrayMechDrydockTabStyle.AuxiliaryColor,
                rightSubtitle: textMapCountHeader);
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
            EnsureFilteredMaterials(viewWidth - 118f);

            float totalHeight = filteredMaterials.Count * MaterialRowStride + 6f;
            Rect viewRect = new Rect(0f, 0f, viewWidth, totalHeight);
            Widgets.BeginScrollView(scrollOuter, ref materialScroll, viewRect);

            int totalCount = filteredMaterials.Count;
            if (totalCount > 0)
            {
                int firstIndex = Mathf.Max(0, Mathf.FloorToInt(materialScroll.y / MaterialRowStride));
                int lastIndex = Mathf.Min(totalCount - 1, Mathf.CeilToInt((materialScroll.y + scrollOuter.height) / MaterialRowStride));
                bool isRepaint = Event.current.type == EventType.Repaint;

                for (int i = firstIndex; i <= lastIndex; i++)
                {
                    DrawMaterialRow(i * MaterialRowStride, viewWidth, building, filteredMaterials[i], isRepaint);
                }
            }

            Widgets.EndScrollView();
        }

        private void EnsureFilteredMaterials(float labelWidth)
        {
            List<MaterialEntry> catalog = GetAllMaterials(labelWidth);
            LoadedLanguage activeLang = LanguageDatabase.activeLanguage;
            string trimmed = searchQuery != null ? searchQuery.Trim() : string.Empty;

            if (!filterDirty
                && lastFilteredLanguage == activeLang
                && string.Equals(lastFilteredQuery, trimmed, StringComparison.Ordinal))
            {
                return;
            }

            filterDirty = false;
            lastFilteredLanguage = activeLang;
            lastFilteredQuery = trimmed;
            filteredMaterials.Clear();

            bool hasQuery = !string.IsNullOrEmpty(trimmed);
            for (int i = 0; i < catalog.Count; i++)
            {
                MaterialEntry entry = catalog[i];
                if (hasQuery && entry.SearchKey.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                filteredMaterials.Add(entry);
            }
        }

        private void DrawMaterialRow(
            float y,
            float width,
            Building_NaniteReconfigurator building,
            MaterialEntry entry,
            bool isRepaint)
        {
            Rect row = new Rect(0f, y, width, MaterialRowHeight);
            ThingDef thingDef = entry.Def;
            bool hovered = Mouse.IsOver(row);

            if (isRepaint)
            {
                bool selected = thingDef == selectedMaterial;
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
                Widgets.Label(new Rect(iconTile.xMax + 8f, row.y, width - 118f, MaterialRowHeight), entry.TruncatedLabel);
                Text.WordWrap = true;

                int mapCount = building.CountMaterialOnMap(thingDef);
                if (entry.CachedCount != mapCount)
                {
                    entry.CachedCount = mapCount;
                    entry.CachedCountText = mapCount.ToString();
                }

                bool enoughMin = mapCount >= Building_NaniteReconfigurator.MinTaskCount;
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = selected
                    ? GrayMechDrydockTabStyle.SelectedColor
                    : (enoughMin ? GrayMechDrydockTabStyle.ReadyColor : Color.gray);
                Widgets.Label(new Rect(width - 78f, row.y, 70f, MaterialRowHeight), entry.CachedCountText);

                GUI.color = Color.white;
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            if (hovered)
            {
                int mapCount = building.CountMaterialOnMap(thingDef);
                TooltipHandler.TipRegion(
                    row,
                    () =>
                    {
                        string countTip = "GR_NaniteReconfigurator_MapCountTip".Translate(mapCount).ToString();
                        return string.IsNullOrEmpty(entry.Description)
                            ? countTip
                            : entry.Description + "\n\n" + countTip;
                    },
                    thingDef.shortHash ^ 0x52E101);
            }

            if (Widgets.ButtonInvisible(row))
            {
                selectedMaterial = thingDef;
                selectedCount = Building_NaniteReconfigurator.MinTaskCount;
                countBuffer = selectedCount.ToString();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        private void DrawPlanningColumn(Rect rect, Building_NaniteReconfigurator building)
        {
            bool isRepaint = Event.current.type == EventType.Repaint;

            // 上方：船坞工程舱风格解构同化预览区
            Rect previewOuter = new Rect(rect.x, rect.y, rect.width, NaniteIndustrialUI.PreviewHeight);
            if (isRepaint)
            {
                Widgets.DrawMenuSection(previewOuter);
                Widgets.DrawBoxSolid(previewOuter.ContractedBy(1f), GrayMechDrydockTabStyle.BgPanelAlt);
            }

            Rect previewBay = previewOuter.ContractedBy(8f);
            ThingDef previewMaterial = selectedMaterial ?? building.ActiveTask?.material;
            DrawPreview(previewBay, previewMaterial, building);

            // 下方：规划控制台
            Rect planRect = new Rect(
                rect.x,
                previewOuter.yMax + NaniteIndustrialUI.ColumnGap,
                rect.width,
                rect.yMax - previewOuter.yMax - NaniteIndustrialUI.ColumnGap);
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(planRect, GrayMechDrydockTabStyle.HullOutline);

            if (selectedMaterial == null)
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

            // 头部材料条
            Rect iconTile = new Rect(inner.x, inner.y, 34f, 34f);
            if (isRepaint)
            {
                NaniteIndustrialUI.DrawThingIconTile(iconTile, selectedMaterial, GrayMechDrydockTabStyle.SelectedColor);

                if (cachedSelectedHeaderDef != selectedMaterial)
                {
                    cachedSelectedHeaderDef = selectedMaterial;
                    cachedSelectedHeaderText = "<b>" + "GR_NaniteReconfigurator_SelectedMaterial".Translate(selectedMaterial.LabelCap) + "</b>";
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

            // 数量输入行
            if (isRepaint)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(new Rect(inner.x, y, inner.width, 18f), textQuantity);
            }

            y += 20f;

            if (NaniteIndustrialUI.DrawFlatButton(new Rect(inner.x, y, 32f, 26f), "-", GrayMechDrydockTabStyle.HullOutline))
            {
                selectedCount = NaniteConsoleUI.AdjustCount(selectedCount, -100 * GenUI.CurrentAdjustmentMultiplier(), Building_NaniteReconfigurator.MinTaskCount);
                countBuffer = selectedCount.ToString();
            }

            countBuffer = NaniteIndustrialUI.DrawIndustrialTextField(
                new Rect(inner.x + 36f, y, 88f, 26f),
                countBuffer,
                new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, 0.42f));
            if (int.TryParse(countBuffer, out int parsed))
            {
                selectedCount = Mathf.Max(Building_NaniteReconfigurator.MinTaskCount, parsed);
            }

            if (NaniteIndustrialUI.DrawFlatButton(new Rect(inner.x + 128f, y, 32f, 26f), "+", GrayMechDrydockTabStyle.HullOutline))
            {
                selectedCount = NaniteConsoleUI.AdjustCount(selectedCount, 100 * GenUI.CurrentAdjustmentMultiplier(), Building_NaniteReconfigurator.MinTaskCount);
                countBuffer = selectedCount.ToString();
            }

            int available = building.CountMaterialOnMap(selectedMaterial);
            Rect maxBtnRect = new Rect(inner.x + 166f, y, 48f, 26f);
            if (Mouse.IsOver(maxBtnRect))
            {
                TooltipHandler.TipRegion(maxBtnRect, textMaxCountTip);
            }

            if (NaniteIndustrialUI.DrawFlatButton(
                    maxBtnRect,
                    textMaxCount,
                    GrayMechDrydockTabStyle.AuxiliaryColor,
                    enabled: available >= Building_NaniteReconfigurator.MinTaskCount))
            {
                selectedCount = available;
                countBuffer = selectedCount.ToString();
            }

            if (isRepaint)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(new Rect(maxBtnRect.xMax + 8f, y, inner.xMax - (maxBtnRect.xMax + 8f), 26f), textStepHint);
            }

            y += 32f;

            // 船坞分体式键值遥测行
            bool enough = available >= selectedCount;
            if (isRepaint)
            {
                if (cachedPlanDef != selectedMaterial || cachedPlanCount != selectedCount)
                {
                    cachedPlanDef = selectedMaterial;
                    cachedPlanCount = selectedCount;

                    long ticks = building.GetTaskWorkTicks(selectedCount);
                    if (ticks != cachedPlanTicks)
                    {
                        cachedPlanTicks = ticks;
                        cachedPlanTimeText = NaniteConsoleUI.FormatTicks(ticks);
                    }

                    int output = building.GetOutputNanites(selectedMaterial, selectedCount);
                    if (output != cachedPlanOutput)
                    {
                        cachedPlanOutput = output;
                        cachedPlanOutputText = output.ToString();
                    }
                }

                if (available != cachedPlanAvailable)
                {
                    cachedPlanAvailable = available;
                    cachedPlanAvailableText = available.ToString();
                }

                y = NaniteIndustrialUI.DrawSplitInfoRow(
                    inner,
                    y,
                    textEstTimeLabel,
                    cachedPlanTimeText,
                    GrayMechDrydockTabStyle.EngineColor,
                    rowHeight: 24f);
                y = NaniteIndustrialUI.DrawSplitInfoRow(
                    inner,
                    y,
                    textEstYieldLabel,
                    cachedPlanOutputText,
                    GrayMechDrydockTabStyle.AuxiliaryColor,
                    rowHeight: 24f);
                NaniteIndustrialUI.DrawSplitInfoRow(
                    inner,
                    y,
                    textMapAvailableLabel,
                    cachedPlanAvailableText,
                    enough ? GrayMechDrydockTabStyle.ReadyColor : GrayMechDrydockTabStyle.LockedColor,
                    rowHeight: 24f);
            }

            // 底部加入队列按钮
            float btnY = inner.yMax - 30f;
            if (!enough)
            {
                Rect warnRect = new Rect(inner.x, btnY + 3f, 154f, 24f);
                NaniteIndustrialUI.DrawSingleLinePill(warnRect, textNotEnoughMaterial, GrayMechDrydockTabStyle.LockedColor);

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
                    if (building.TryEnqueueTask(selectedMaterial, selectedCount, out string reason))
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

        private void DrawQueueColumn(Rect rect, Building_NaniteReconfigurator building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.EngineColor);
            int taskCount = building.Tasks.Count;
            if (taskCount != cachedQueuedTaskCount)
            {
                cachedQueuedTaskCount = taskCount;
                cachedQueuedTaskCountText = taskCount.ToString();
                cachedQueuedTasksCardText = "<b>" + "GR_NaniteReconfigurator_QueuedTasks".Translate(taskCount) + "</b>";
            }

            float y = NaniteIndustrialUI.DrawSectionHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                textQueue,
                GrayMechDrydockTabStyle.EngineColor,
                rightPillText: cachedQueuedTaskCountText,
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
            NaniteReconfiguratorTask taskToCancel = null;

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
            Building_NaniteReconfigurator building,
            NaniteReconfiguratorTask task,
            bool isRepaint,
            ref NaniteReconfiguratorTask taskToCancel)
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
            NaniteIndustrialUI.DrawThingIconTile(iconTile, task.material, badgeColor);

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
                string materialLabel = task.material != null ? task.material.LabelCap.ToString() : textNone;
                Text.Font = GameFont.Small;
                cachedActiveTitleText = $"<b>{materialLabel} × {task.count}</b>".Truncate(titleWidth);
                cachedActiveOutput = -1;
                cachedActivePercentInt = -1;
                cachedActiveRemainingBucket = -1L;
            }

            if (cachedActiveOutput != task.outputNanites)
            {
                cachedActiveOutput = task.outputNanites;
                cachedActiveOutputText = "GR_NaniteReconfigurator_Output".Translate(task.outputNanites).ToString();
            }

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.RowLabelText;
            Widgets.Label(new Rect(contentX, row.y + 32f, titleWidth, 20f), cachedActiveTitleText);

            Text.Font = GameFont.Tiny;
            GUI.color = GrayMechDrydockTabStyle.AuxiliaryColor;
            Widgets.Label(new Rect(row.x + 8f, row.y + 54f, width - 16f, 16f), cachedActiveOutputText);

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
            NaniteReconfiguratorTask task,
            int index,
            bool isRepaint,
            ref NaniteReconfiguratorTask taskToCancel)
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
            NaniteIndustrialUI.DrawThingIconTile(iconTile, task.material, badgeColor);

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
                $"<b>{(task.material?.LabelCap.ToString() ?? "?")} × {task.count}</b>"
                    .Truncate(row.xMax - 8f - contentX));

            Text.Font = GameFont.Tiny;
            GUI.color = GrayMechDrydockTabStyle.AuxiliaryColor;
            Widgets.Label(
                new Rect(contentX, row.y + 46f, row.xMax - 8f - contentX, 16f),
                "GR_NaniteReconfigurator_Output".Translate(task.outputNanites).ToString());

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawPreview(Rect rect, ThingDef material, Building_NaniteReconfigurator building)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            NaniteIndustrialUI.DrawBayBackdrop(rect);

            float now = Time.realtimeSinceStartup;
            if (material != animatedPreviewMaterial)
            {
                animatedPreviewMaterial = material;
                animatedPreviewStart = now;
                NaniteConsoleUI.ResolveProductTexture(material, out cachedPreviewMaterialIcon, out cachedPreviewMaterialColor);
                cachedPreviewHeaderWidth = -1f;
            }

            Vector2 center = new Vector2(rect.center.x, rect.center.y + 10f);
            float ringRadius = Mathf.Min(rect.width, rect.height) * 0.25f;
            NaniteConsoleUI.DrawPolygonRing(
                center,
                ringRadius,
                20,
                now * 0.16f,
                new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, material != null ? 0.30f : 0.16f),
                1f,
                dashed: false);

            if (material == null)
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

            ThingDef naniteDef = GrayRaceDefOf.GR_Nanites;
            if (cachedPreviewNaniteDef != naniteDef)
            {
                cachedPreviewNaniteDef = naniteDef;
                NaniteConsoleUI.ResolveProductTexture(naniteDef, out cachedPreviewNaniteIcon, out cachedPreviewNaniteColor);
                cachedPreviewHeaderWidth = -1f;
            }

            float time = now - animatedPreviewStart;
            float t = (time % NaniteConsoleUI.PreviewCycleSeconds) / NaniteConsoleUI.PreviewCycleSeconds;

            float deconScan = Mathf.Clamp01(t / 0.42f);
            float condenseScan = Mathf.Clamp01((t - 0.52f) / 0.28f);
            float dissolve = Mathf.Clamp01((t - 0.92f) / 0.08f);
            float masterAlpha = 1f - dissolve;

            float iconBox = Mathf.Min(rect.width * 0.25f, rect.height * 0.40f);
            Vector2 leftCenter = new Vector2(rect.x + rect.width * 0.23f, center.y);
            Vector2 rightCenter = new Vector2(rect.x + rect.width * 0.77f, center.y);
            Rect leftRect = NaniteConsoleUI.ComputeFittedIconRect(leftCenter, iconBox, cachedPreviewMaterialIcon);
            Rect rightRect = NaniteConsoleUI.ComputeFittedIconRect(rightCenter, iconBox, cachedPreviewNaniteIcon);

            EmitterScratch[0] = new Vector2(rect.x + 14f, rect.y + 34f);
            EmitterScratch[1] = new Vector2(rect.xMax - 14f, rect.y + 34f);
            EmitterScratch[2] = new Vector2(rect.x + 14f, rect.yMax - 20f);
            EmitterScratch[3] = new Vector2(rect.xMax - 14f, rect.yMax - 20f);

            DrawDrydockEmitters(EmitterScratch, time, t < 0.82f);
            DrawConduitAndVortex(leftCenter, center, rightCenter, time, t, masterAlpha);

            if (cachedPreviewMaterialIcon != null)
            {
                DrawInputDeconstruction(
                    leftRect,
                    cachedPreviewMaterialIcon,
                    cachedPreviewMaterialColor,
                    center,
                    t,
                    deconScan,
                    masterAlpha,
                    time);
            }

            DrawAssimilationStream(leftCenter, center, rightCenter, time, t, masterAlpha);

            if (cachedPreviewNaniteIcon != null)
            {
                DrawOutputCondensation(
                    rightRect,
                    cachedPreviewNaniteIcon,
                    cachedPreviewNaniteColor,
                    center,
                    t,
                    condenseScan,
                    dissolve,
                    masterAlpha,
                    time);
            }

            if (deconScan > 0.01f && deconScan < 0.99f)
            {
                float beamY = Mathf.Lerp(leftRect.y, leftRect.yMax, deconScan);
                float beamW = leftRect.width + 18f;
                float beamX = leftCenter.x - beamW * 0.5f;
                Widgets.DrawBoxSolid(
                    new Rect(beamX, beamY - 3f, beamW, 6f),
                    new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, 0.20f));
                Widgets.DrawBoxSolid(
                    new Rect(beamX, beamY - 1f, beamW, 2f),
                    new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.90f));
            }

            if (condenseScan > 0.01f && condenseScan < 0.99f)
            {
                float beamY = Mathf.Lerp(rightRect.yMax, rightRect.y, condenseScan);
                float beamW = rightRect.width + 18f;
                float beamX = rightCenter.x - beamW * 0.5f;
                Widgets.DrawBoxSolid(
                    new Rect(beamX, beamY - 3f, beamW, 6f),
                    new Color(GrayMechDrydockTabStyle.AuxiliaryColor.r, GrayMechDrydockTabStyle.AuxiliaryColor.g, GrayMechDrydockTabStyle.AuxiliaryColor.b, 0.22f));
                Widgets.DrawBoxSolid(
                    new Rect(beamX, beamY - 1f, beamW, 2f),
                    new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.92f));
            }

            Widgets.DrawBoxSolid(new Rect(rect.x + 2f, rect.yMax - 4f, rect.width - 4f, 2f), GrayMechDrydockTabStyle.BgDark);
            Widgets.DrawBoxSolid(
                new Rect(rect.x + 2f, rect.yMax - 4f, (rect.width - 4f) * t, 2f),
                GrayMechDrydockTabStyle.HullOutline);

            Rect phaseBadge = new Rect(rect.x + 8f, rect.y + 7f, 162f, 20f);
            NaniteIndustrialUI.DrawSingleLinePill(phaseBadge, GetPhaseLabel(t), GrayMechDrydockTabStyle.HullOutline);

            float headerWidth = rect.width - phaseBadge.width - 24f;
            if (!Mathf.Approximately(cachedPreviewHeaderWidth, headerWidth))
            {
                cachedPreviewHeaderWidth = headerWidth;
                string outputLabel = naniteDef != null ? naniteDef.LabelCap.ToString() : textNone;
                Text.Font = GameFont.Tiny;
                cachedPreviewHeaderText = ("<b>" + material.LabelCap + "</b>  →  " + outputLabel).Truncate(headerWidth);
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(new Rect(phaseBadge.xMax + 6f, rect.y + 5f, headerWidth, 24f), cachedPreviewHeaderText);

            NaniteReconfiguratorTask activeTask = building.ActiveTask;
            if (activeTask != null && activeTask.material == material)
            {
                float liveProgress = building.GetLiveProgressPercent(activeTask);
                int percentInt = Mathf.RoundToInt(liveProgress * 100f);
                if (cachedLivePillTask != activeTask || percentInt != cachedLivePillPercentInt || cachedLiveTaskPillText == null)
                {
                    cachedLivePillTask = activeTask;
                    cachedLivePillPercentInt = percentInt;
                    cachedLiveTaskPillText = "GR_NaniteReconfigurator_LiveTask".Translate(liveProgress.ToStringPercent()).ToString();
                }

                Rect liveRect = new Rect(rect.center.x - 74f, rect.yMax - 28f, 148f, 20f);
                NaniteIndustrialUI.DrawSingleLinePill(
                    liveRect,
                    cachedLiveTaskPillText,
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

        private static void DrawConduitAndVortex(
            Vector2 leftCenter,
            Vector2 center,
            Vector2 rightCenter,
            float time,
            float t,
            float masterAlpha)
        {
            Color railColor = new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.28f * masterAlpha);
            float railX = leftCenter.x + 26f;
            float railW = Mathf.Max(0f, (rightCenter.x - 26f) - railX);
            Widgets.DrawBoxSolid(new Rect(railX, center.y - 12.5f, railW, 1f), railColor);
            Widgets.DrawBoxSolid(new Rect(railX, center.y + 11.5f, railW, 1f), railColor);

            float vortexIntensity = t < 0.78f ? (0.45f + 0.55f * Mathf.Sin(Mathf.Clamp01(t / 0.78f) * Mathf.PI)) : 0.25f;
            float pulse = 0.75f + 0.25f * Mathf.Sin(time * 5.8f);
            NaniteConsoleUI.DrawPolygonRing(
                center,
                22f,
                16,
                time * 1.4f,
                new Color(GrayMechDrydockTabStyle.AuxiliaryColor.r, GrayMechDrydockTabStyle.AuxiliaryColor.g, GrayMechDrydockTabStyle.AuxiliaryColor.b, 0.45f * vortexIntensity * masterAlpha),
                1f,
                dashed: true);
            NaniteConsoleUI.DrawPolygonRing(
                center,
                13f,
                12,
                -time * 2.2f,
                new Color(GrayMechDrydockTabStyle.EngineColor.r, GrayMechDrydockTabStyle.EngineColor.g, GrayMechDrydockTabStyle.EngineColor.b, 0.55f * vortexIntensity * masterAlpha),
                1f,
                dashed: false);

            float coreSize = 8f * pulse;
            Widgets.DrawBoxSolid(
                new Rect(center.x - coreSize * 0.5f, center.y - coreSize * 0.5f, coreSize, coreSize),
                new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.55f * vortexIntensity * masterAlpha));

            Color accent = GrayMechDrydockTabStyle.HullAccentColor;
            for (int k = 0; k < 4; k++)
            {
                float p = Mathf.Repeat(time * 0.9f + k * 0.25f, 1f);
                float px = Mathf.Lerp(leftCenter.x + 28f, rightCenter.x - 28f, p);
                float alpha = Mathf.Sin(p * Mathf.PI) * 0.65f * masterAlpha;
                Widgets.DrawBoxSolid(
                    new Rect(px - 1.5f, center.y - 1.5f, 3f, 3f),
                    new Color(accent.r, accent.g, accent.b, alpha));
            }
        }

        private static void DrawInputDeconstruction(
            Rect leftRect,
            Texture icon,
            Color baseColor,
            Vector2 vortexCenter,
            float t,
            float deconScan,
            float masterAlpha,
            float time)
        {
            const int gridN = NaniteConsoleUI.AssemblyGridSize;
            float cellW = leftRect.width / gridN;
            float cellH = leftRect.height / gridN;
            Color latticeTeal = GrayMechDrydockTabStyle.HullOutline;
            Color accentColor = GrayMechDrydockTabStyle.HullAccentColor;
            Color selectedColor = GrayMechDrydockTabStyle.SelectedColor;
            Color savedColor = GUI.color;

            int sparkCount = 0;
            float deconScanScaled = deconScan * 1.15f;
            float time4 = time * 4f;

            // Pass 1：连续提交所有 icon 分片，避免与 WhiteTex 火星交替打断 IMGUI 合批
            for (int gy = 0; gy < gridN; gy++)
            {
                float normTop = (gy + 0.5f) / gridN;
                float targetY = leftRect.y + gy * cellH;
                float originY = targetY + cellH * 0.5f;
                float holoFactor = Mathf.Clamp01((deconScanScaled - normTop) / 0.20f);
                Color staticCellColor = Color.Lerp(baseColor, latticeTeal, holoFactor);
                staticCellColor.a = masterAlpha;

                for (int gx = 0; gx < gridN; gx++)
                {
                    int idx = gy * gridN + gx;
                    float peel = Mathf.Clamp01((t - NaniteConsoleUI.CellPeelStart[idx]) / 0.22f);
                    if (peel >= 1f)
                    {
                        continue;
                    }

                    Rect uvRect = NaniteConsoleUI.CellUvRects[idx];
                    float targetX = leftRect.x + gx * cellW;

                    if (peel <= 0.001f)
                    {
                        GUI.color = staticCellColor;
                        GUI.DrawTextureWithTexCoords(new Rect(targetX, targetY, cellW + 0.35f, cellH + 0.35f), icon, uvRect);
                        continue;
                    }

                    float ease = peel * peel;
                    float originX = targetX + cellW * 0.5f;
                    float curX = Mathf.Lerp(originX, vortexCenter.x, ease);
                    float curY = Mathf.Lerp(originY, vortexCenter.y, ease)
                        + Mathf.Sin(peel * Mathf.PI) * Mathf.Sin(idx * 1.7f + time4) * 14f;

                    float scale = Mathf.Lerp(1f, 0.28f, ease);
                    float w = cellW * scale;
                    float h = cellH * scale;
                    Color peelColor = Color.Lerp(latticeTeal, accentColor, peel);
                    peelColor.a = (1f - peel) * masterAlpha;

                    GUI.color = peelColor;
                    GUI.DrawTextureWithTexCoords(new Rect(curX - w * 0.5f, curY - h * 0.5f, w, h), icon, uvRect);

                    PeelSparkPos[sparkCount] = new Vector2(curX, curY);
                    PeelSparkAlpha[sparkCount] = (1f - peel) * 0.85f * masterAlpha;
                    sparkCount++;
                }
            }

            // Pass 2：集中绘制全部剥离火星（统一使用 WhiteTex，保持合批）
            for (int i = 0; i < sparkCount; i++)
            {
                Vector2 p = PeelSparkPos[i];
                Widgets.DrawBoxSolid(
                    new Rect(p.x - 1f, p.y - 1f, 2f, 2f),
                    new Color(selectedColor.r, selectedColor.g, selectedColor.b, PeelSparkAlpha[i]));
            }

            GUI.color = savedColor;
        }

        private static void DrawAssimilationStream(
            Vector2 leftCenter,
            Vector2 center,
            Vector2 rightCenter,
            float time,
            float t,
            float masterAlpha)
        {
            float streamIntensity = t < 0.78f ? 1f : Mathf.Lerp(1f, 0.25f, Mathf.Clamp01((t - 0.78f) / 0.14f));
            Color auxColor = GrayMechDrydockTabStyle.AuxiliaryColor;
            Color accentColor = GrayMechDrydockTabStyle.HullAccentColor;
            Color ironMuted = new Color(0.55f, 0.64f, 0.65f);
            float time3 = time * 3f;
            float time75 = time * 7.5f;

            for (int i = 0; i < ConduitSwarmCount; i++)
            {
                float p = Mathf.Repeat(time * (0.42f + (i & 3) * 0.05f) + i / (float)ConduitSwarmCount, 1f);
                float baseX;
                float baseY;
                if (p < 0.5f)
                {
                    float u = p * 2f;
                    baseX = Mathf.Lerp(leftCenter.x, center.x, u);
                    baseY = Mathf.Lerp(leftCenter.y, center.y, u);
                }
                else
                {
                    float u = (p - 0.5f) * 2f;
                    baseX = Mathf.Lerp(center.x, rightCenter.x, u);
                    baseY = Mathf.Lerp(center.y, rightCenter.y, u);
                }

                float sinP = Mathf.Sin(p * Mathf.PI);
                float wave = Mathf.Sin(p * Mathf.PI * 3f + i * 1.6f + time3) * 14f * sinP;
                float py = baseY + wave;

                float alpha = sinP
                    * (0.40f + 0.60f * Mathf.Abs(Mathf.Sin(i * 1.9f + time75)))
                    * streamIntensity
                    * masterAlpha;
                float moteSize = Mathf.Lerp(4.2f, 1.8f, p);

                Color sourceColor = i % 3 == 0 ? auxColor : ironMuted;
                Color targetColor = (i & 3) == 0 ? accentColor : auxColor;
                Color c = Color.Lerp(sourceColor, targetColor, Mathf.SmoothStep(0.25f, 0.75f, p));
                c.a = alpha;

                Widgets.DrawBoxSolid(new Rect(baseX - moteSize * 0.5f, py - moteSize * 0.5f, moteSize, moteSize), c);
            }
        }

        private static void DrawOutputCondensation(
            Rect rightRect,
            Texture icon,
            Color baseColor,
            Vector2 vortexCenter,
            float t,
            float condenseScan,
            float dissolve,
            float masterAlpha,
            float time)
        {
            if (condenseScan >= 0.99f && dissolve <= 0.001f)
            {
                Color old = GUI.color;
                GUI.color = new Color(baseColor.r, baseColor.g, baseColor.b, masterAlpha);
                GUI.DrawTexture(rightRect, icon, ScaleMode.ScaleToFit, true);
                GUI.color = old;

                Vector2 iconCenter = rightRect.center;
                float orbitRadius = Mathf.Max(rightRect.width, rightRect.height) * 0.56f;
                Color aux = GrayMechDrydockTabStyle.AuxiliaryColor;
                for (int s = 0; s < 6; s++)
                {
                    float ang = s * (Mathf.PI * 2f / 6f) + time * 1.15f;
                    float r = orbitRadius + Mathf.Sin(time * 3.5f + s * 1.4f) * 4f;
                    float sx = iconCenter.x + Mathf.Cos(ang) * r;
                    float sy = iconCenter.y + Mathf.Sin(ang) * r;
                    float sa = (0.45f + 0.45f * Mathf.Abs(Mathf.Sin(time * 5f + s))) * masterAlpha;
                    Widgets.DrawBoxSolid(
                        new Rect(sx - 1.5f, sy - 1.5f, 3f, 3f),
                        new Color(aux.r, aux.g, aux.b, sa));
                }

                return;
            }

            const int gridN = NaniteConsoleUI.AssemblyGridSize;
            float cellW = rightRect.width / gridN;
            float cellH = rightRect.height / gridN;
            Color latticeTeal = GrayMechDrydockTabStyle.HullOutline;
            Color auxColor = GrayMechDrydockTabStyle.AuxiliaryColor;
            Color accentColor = GrayMechDrydockTabStyle.HullAccentColor;
            Color savedColor = GUI.color;
            float condenseScanScaled = condenseScan * 1.18f;
            bool isDissolving = dissolve > 0.001f;
            float dissolveSq42 = dissolve * dissolve * 42f;
            float dissolveShrink = Mathf.Lerp(1f, 0.45f, dissolve);
            float dissolveAngleOffset = dissolve * 1.8f;

            for (int gy = 0; gy < gridN; gy++)
            {
                float cellNormY = 1f - (gy + 0.5f) / gridN;
                float targetY = rightRect.y + gy * cellH;
                float targetCenterY = targetY + cellH * 0.5f;
                float matFactor = Mathf.Clamp01((condenseScanScaled - cellNormY) / 0.18f);
                Color rowCellColor = Color.Lerp(latticeTeal, baseColor, matFactor);
                float rowCellAlpha = Mathf.Lerp(0.70f, 1f, matFactor) * masterAlpha;

                for (int gx = 0; gx < gridN; gx++)
                {
                    int idx = gy * gridN + gx;
                    float assemble = Mathf.Clamp01((t - NaniteConsoleUI.CellCondenseStart[idx]) / 0.16f);
                    if (assemble <= 0.001f)
                    {
                        continue;
                    }

                    Rect uvRect = NaniteConsoleUI.CellUvRects[idx];
                    float targetX = rightRect.x + gx * cellW;
                    float targetCenterX = targetX + cellW * 0.5f;

                    if (assemble < 1f)
                    {
                        float inv = 1f - assemble;
                        float ease = 1f - inv * inv * inv;
                        float spawnX = Mathf.Lerp(vortexCenter.x, targetCenterX, 0.25f) + NaniteConsoleUI.CellScatterCos[idx] * 18f;
                        float spawnY = Mathf.Lerp(vortexCenter.y, targetCenterY, 0.25f) + NaniteConsoleUI.CellScatterSin[idx] * 18f;
                        float curX = Mathf.Lerp(spawnX, targetCenterX, ease);
                        float curY = Mathf.Lerp(spawnY, targetCenterY, ease);

                        float scale = Mathf.Lerp(0.42f, 1.02f, ease);
                        float w = cellW * scale;
                        float h = cellH * scale;
                        float lockFlash = Mathf.Clamp01(1f - Mathf.Abs(assemble - 0.90f) * 9f);
                        Color flyColor = Color.Lerp(auxColor, accentColor, lockFlash);
                        flyColor.a = assemble * masterAlpha;

                        GUI.color = flyColor;
                        GUI.DrawTextureWithTexCoords(new Rect(curX - w * 0.5f, curY - h * 0.5f, w, h), icon, uvRect);
                        continue;
                    }

                    Color cellColor = rowCellColor;
                    Rect drawRect;
                    if (isDissolving)
                    {
                        float disperse = dissolveSq42 * NaniteConsoleUI.CellScatterDist[idx];
                        float ang = NaniteConsoleUI.CellScatterAngle[idx] + dissolveAngleOffset;
                        float dispersedX = targetCenterX + Mathf.Cos(ang) * disperse;
                        float dispersedY = targetCenterY + Mathf.Sin(ang) * disperse;
                        float dw = cellW * dissolveShrink;
                        float dh = cellH * dissolveShrink;
                        drawRect = new Rect(dispersedX - dw * 0.5f, dispersedY - dh * 0.5f, dw, dh);
                        cellColor = Color.Lerp(cellColor, auxColor, dissolve * 0.8f);
                    }
                    else
                    {
                        drawRect = new Rect(targetX, targetY, cellW + 0.35f, cellH + 0.35f);
                    }

                    cellColor.a = rowCellAlpha;
                    GUI.color = cellColor;
                    GUI.DrawTextureWithTexCoords(drawRect, icon, uvRect);
                }
            }

            GUI.color = savedColor;
        }

        private static string GetPhaseLabel(float t)
        {
            if (t < 0.34f)
            {
                return textPhaseDeconstruct;
            }

            if (t < 0.52f)
            {
                return textPhaseStream;
            }

            if (t < 0.80f)
            {
                return textPhaseCondense;
            }

            if (t < 0.92f)
            {
                return textPhaseOutput;
            }

            return textPhaseReset;
        }

        private static List<MaterialEntry> GetAllMaterials(float labelWidth)
        {
            LoadedLanguage activeLang = LanguageDatabase.activeLanguage;
            if (allMaterials == null || cachedCatalogLanguage != activeLang)
            {
                cachedCatalogLanguage = activeLang;
                cachedCatalogLabelWidth = -1f;
                allMaterials = new List<MaterialEntry>();

                foreach (ThingDef thingDef in DefDatabase<ThingDef>.AllDefs)
                {
                    if (!Building_NaniteReconfigurator.HasMetallicStuffCategory(thingDef)
                        || Building_NaniteReconfigurator.GetCachedMass(thingDef) <= 0f)
                    {
                        continue;
                    }

                    string labelCap = thingDef.LabelCap.ToString();
                    allMaterials.Add(new MaterialEntry
                    {
                        Def = thingDef,
                        LabelCap = labelCap,
                        SearchKey = thingDef.label ?? thingDef.defName,
                        Description = thingDef.description
                    });
                }

                allMaterials.Sort((left, right) =>
                    string.Compare(left.Def.LabelCap.RawText, right.Def.LabelCap.RawText, StringComparison.OrdinalIgnoreCase));
            }

            if (!Mathf.Approximately(cachedCatalogLabelWidth, labelWidth))
            {
                cachedCatalogLabelWidth = labelWidth;
                GameFont oldFont = Text.Font;
                Text.Font = GameFont.Small;
                for (int i = 0; i < allMaterials.Count; i++)
                {
                    MaterialEntry entry = allMaterials[i];
                    entry.TruncatedLabel = entry.LabelCap.Truncate(labelWidth);
                }

                Text.Font = oldFont;
            }

            return allMaterials;
        }
    }
}
