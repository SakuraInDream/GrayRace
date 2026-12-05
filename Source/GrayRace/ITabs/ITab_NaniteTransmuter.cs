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

        private static List<ThingDef> allProducts;

        private Building_NaniteTransmuter lastBuilding;
        private ThingDef selectedProduct;
        private int selectedCount = Building_NaniteTransmuter.MinTaskCount;
        private string countBuffer = Building_NaniteTransmuter.MinTaskCount.ToString();
        private string searchQuery = string.Empty;
        private string loadAmountBuffer = "1000";
        private ThingDef animatedPreviewDef;
        private float animatedPreviewStart;

        private Vector2 productScroll;
        private float productScrollHeight;
        private Vector2 queueScroll;
        private float queueScrollHeight;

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

        private void DrawStorageBar(Rect rect, Building_NaniteTransmuter building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.HullOutline);
            float leftBlockWidth = Mathf.Min(520f, inner.width * 0.55f);

            // 左上：源质图标 + 标题 + 状态胶囊 + 地图可用
            float titleX = inner.x;
            ThingDef naniteDef = GrayRaceDefOf.GR_Nanites;
            if (naniteDef?.uiIcon != null)
            {
                Widgets.ThingIcon(new Rect(titleX, inner.y, 22f, 22f), naniteDef);
                titleX += 26f;
            }

            string storageTitle = "GR_NaniteTransmuter_StorageTitle".Translate().ToString();
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayMechDrydockTabStyle.AuxiliaryColor;
            float titleWidth = Mathf.Clamp(Text.CalcSize(storageTitle).x + 16f, 96f, 188f);
            Widgets.Label(new Rect(titleX, inner.y - 1f, titleWidth, 24f), "<b>" + storageTitle + "</b>");

            NaniteIndustrialUI.GetMachineStatus(
                building,
                building.IsAutoWorking,
                "GR_NaniteTransmuter",
                out string statusText,
                out Color statusColor);
            Rect statusRect = new Rect(titleX + titleWidth, inner.y + 1f, 94f, 20f);
            GrayMechDrydockPanelWidgets.DrawPill(statusRect, statusText, statusColor);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(
                new Rect(statusRect.xMax + 8f, inner.y + 1f, Mathf.Max(60f, inner.x + leftBlockWidth - (statusRect.xMax + 8f)), 20f),
                "GR_NaniteTransmuter_AvailableOnMap".Translate(building.NanitesOnMap).ToString());

            // 左下：船坞风分段储量槽
            Rect gaugeRect = new Rect(inner.x, inner.y + 30f, leftBlockWidth, 26f);
            float fillRatio = Mathf.Clamp01(building.StoredNanites / Building_NaniteTransmuter.MaxStoredNanites);
            NaniteIndustrialUI.DrawIndustrialGauge(
                gaugeRect,
                fillRatio,
                GrayMechDrydockTabStyle.EngineColor,
                GrayMechDrydockTabStyle.HullOutline,
                building.IsAutoWorking,
                "GR_NaniteTransmuter_StoredOfMax".Translate(
                    building.StoredNanites.ToStringDecimalIfSmall(),
                    Building_NaniteTransmuter.MaxStoredNanites.ToString("0")).ToString()
                + "  (" + fillRatio.ToStringPercent("0.0") + ")");

            // 分隔线
            float dividerX = inner.x + leftBlockWidth + 12f;
            Widgets.DrawBoxSolid(
                new Rect(dividerX, inner.y + 2f, 1f, inner.height - 4f),
                GrayMechDrydockTabStyle.HeaderLineColor);

            // 右上：God mode 调试按钮或功耗胶囊
            if (DebugSettings.godMode)
            {
                DrawDebugButtons(inner, building);
            }
            else
            {
                NaniteIndustrialUI.DrawPowerPill(inner, building, building.IsAutoWorking);
            }

            // 右下：装填控制台（采用船坞原生 ButtonText 与暗槽输入框）
            float controlX = dividerX + 12f;
            float controlY = inner.y + 30f;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.RowLabelText;
            Widgets.Label(new Rect(controlX, controlY, 68f, 26f),
                "GR_NaniteTransmuter_LoadAmount".Translate().ToString());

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
                    "GR_NaniteTransmuter_Load".Translate().ToString(),
                    GrayMechDrydockTabStyle.AuxiliaryColor,
                    enabled: true,
                    primary: true,
                    playClickSound: false))
            {
                if (!int.TryParse(loadAmountBuffer, out int amount))
                {
                    Messages.Message("GR_NaniteTransmuter_InvalidAmount".Translate().ToString(),
                        MessageTypeDefOf.RejectInput, false);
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
            TooltipHandler.TipRegion(maxBtnRect, "GR_NaniteTransmuter_LoadMaxTip".Translate().ToString());
            if (NaniteIndustrialUI.DrawFlatButton(
                    maxBtnRect,
                    "GR_NaniteTransmuter_LoadMax".Translate().ToString(),
                    GrayMechDrydockTabStyle.HullOutline,
                    enabled: true,
                    primary: false,
                    playClickSound: false))
            {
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

        private static void DrawDebugButtons(Rect innerRect, Building_NaniteTransmuter building)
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

            bool hasTasks = building.Tasks.Count > 0;
            TooltipHandler.TipRegion(fillRect, "GR_NaniteTransmuter_DebugFillTip".Translate().ToString());
            TooltipHandler.TipRegion(clearRect, "GR_NaniteTransmuter_DebugClearTip".Translate().ToString());
            TooltipHandler.TipRegion(completeCurrentRect, hasTasks
                ? "GR_NaniteTransmuter_DebugCompleteCurrentTip".Translate().ToString()
                : "GR_NaniteTransmuter_NoTask".Translate().ToString());
            TooltipHandler.TipRegion(completeAllRect, hasTasks
                ? "GR_NaniteTransmuter_DebugCompleteAllTip".Translate().ToString()
                : "GR_NaniteTransmuter_NoTask".Translate().ToString());

            if (NaniteIndustrialUI.DrawFlatButton(fillRect, "GR_NaniteTransmuter_DebugFillButton".Translate().ToString(), GrayMechDrydockTabStyle.ReadyColor))
            {
                building.DebugFillNanites();
            }

            if (NaniteIndustrialUI.DrawFlatButton(clearRect, "GR_NaniteTransmuter_DebugClearButton".Translate().ToString(), GrayMechDrydockTabStyle.LockedColor))
            {
                building.DebugClearNanites();
            }

            if (NaniteIndustrialUI.DrawFlatButton(
                    completeCurrentRect,
                    "GR_NaniteTransmuter_DebugCompleteCurrentButton".Translate().ToString(),
                    GrayMechDrydockTabStyle.EngineColor,
                    enabled: hasTasks))
            {
                building.DebugCompleteCurrentTask();
            }

            if (NaniteIndustrialUI.DrawFlatButton(
                    completeAllRect,
                    "GR_NaniteTransmuter_DebugCompleteAllButton".Translate().ToString(),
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
                "GR_NaniteTransmuter_ProductList".Translate().ToString(),
                GrayMechDrydockTabStyle.AuxiliaryColor,
                rightSubtitle: "GR_NaniteTransmuter_CostPer100".Translate().ToString());
            y += 6f;

            Rect searchRect = new Rect(inner.x, y, inner.width, 26f);
            NaniteIndustrialUI.DrawSearchBox(
                searchRect,
                ref searchQuery,
                "GR_NaniteTransmuter_SearchPlaceholder".Translate().ToString());
            y = searchRect.yMax + 8f;

            Rect scrollOuter = new Rect(inner.x, y, inner.width, inner.yMax - y);
            Rect viewRect = new Rect(0f, 0f, scrollOuter.width - 16f, productScrollHeight);
            Widgets.BeginScrollView(scrollOuter, ref productScroll, viewRect);

            float curY = 0f;
            string query = searchQuery?.Trim().ToLowerInvariant();
            List<ThingDef> products = AllProducts;
            for (int i = 0; i < products.Count; i++)
            {
                ThingDef thingDef = products[i];
                if (!building.CanTransmute(thingDef))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(query))
                {
                    string label = (thingDef.label ?? thingDef.defName).ToLowerInvariant();
                    if (!label.Contains(query))
                    {
                        continue;
                    }
                }

                DrawProductRow(ref curY, viewRect.width, building, thingDef);
            }

            if (Event.current.type == EventType.Layout)
            {
                productScrollHeight = curY + 6f;
            }

            Widgets.EndScrollView();
        }

        private void DrawProductRow(ref float y, float width, Building_NaniteTransmuter building, ThingDef thingDef)
        {
            const float rowHeight = 38f;
            Rect row = new Rect(0f, y, width, rowHeight);
            bool selected = thingDef == selectedProduct;
            bool hovered = Mouse.IsOver(row);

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
            Widgets.Label(
                new Rect(iconTile.xMax + 8f, row.y, width - 118f, rowHeight),
                thingDef.LabelCap.Truncate(width - 118f));
            Text.WordWrap = true;

            float costPer100 = building.GetCostPerItem(thingDef) * 100f;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = selected ? GrayMechDrydockTabStyle.SelectedColor : GrayMechDrydockTabStyle.AuxiliaryColor;
            Widgets.Label(
                new Rect(width - 78f, row.y, 70f, rowHeight),
                costPer100.ToStringDecimalIfSmall());

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            string tip = thingDef.description;
            string costTip = "GR_NaniteTransmuter_CostPer100Tip"
                .Translate(costPer100.ToStringDecimalIfSmall())
                .ToString();
            tip = string.IsNullOrEmpty(tip) ? costTip : tip + "\n\n" + costTip;
            TooltipHandler.TipRegion(row, tip);

            if (Widgets.ButtonInvisible(row))
            {
                selectedProduct = thingDef;
                selectedCount = Building_NaniteTransmuter.MinTaskCount;
                countBuffer = selectedCount.ToString();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            y += rowHeight + 4f;
        }

        private void DrawPlanningColumn(Rect rect, Building_NaniteTransmuter building)
        {
            // 上方：船坞工程舱风格纳米聚合预览区
            Rect previewOuter = new Rect(rect.x, rect.y, rect.width, NaniteIndustrialUI.PreviewHeight);
            Widgets.DrawMenuSection(previewOuter);
            Widgets.DrawBoxSolid(previewOuter.ContractedBy(1f), GrayMechDrydockTabStyle.BgPanelAlt);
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
                Rect emptyCard = inner.ContractedBy(8f);
                Widgets.DrawBoxSolidWithOutline(
                    emptyCard,
                    GrayMechDrydockTabStyle.CardFill,
                    new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.35f));
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = NaniteIndustrialUI.RowLabelText;
                Widgets.Label(emptyCard, "GR_NaniteTransmuter_PreviewHint".Translate().ToString());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            // 头部目标产物卡条
            Rect iconTile = new Rect(inner.x, inner.y, 34f, 34f);
            NaniteIndustrialUI.DrawThingIconTile(iconTile, selectedProduct, GrayMechDrydockTabStyle.SelectedColor);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(
                new Rect(iconTile.xMax + 8f, inner.y + 4f, inner.width - 42f, 26f),
                "<b>" + "GR_NaniteTransmuter_SelectedProduct".Translate(selectedProduct.LabelCap) + "</b>");

            float y = iconTile.yMax + 6f;
            Widgets.DrawBoxSolid(new Rect(inner.x, y, inner.width, 1f), GrayMechDrydockTabStyle.HeaderLineColor);
            y += 6f;

            // 数量设置行
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(new Rect(inner.x, y, inner.width, 18f),
                "GR_NaniteTransmuter_Quantity".Translate().ToString());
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

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(new Rect(inner.x + 186f, y, inner.width - 186f, 26f),
                "GR_NaniteTransmuter_StepHint".Translate().ToString());
            y += 32f;

            // 船坞分体式键值遥测行
            float cost = building.GetTaskCost(selectedProduct, selectedCount);
            long ticks = building.GetTaskWorkTicks(selectedProduct, selectedCount);
            bool enough = building.StoredNanites + 0.0001f >= cost;

            y = NaniteIndustrialUI.DrawSplitInfoRow(
                inner,
                y,
                "GR_NaniteTransmuter_EstimatedCost".Translate(string.Empty).ToString().TrimEnd('：', ':', ' '),
                cost.ToStringDecimalIfSmall(),
                enough ? GrayMechDrydockTabStyle.EngineColor : GrayMechDrydockTabStyle.LockedColor,
                rowHeight: 24f);
            y = NaniteIndustrialUI.DrawSplitInfoRow(
                inner,
                y,
                "GR_NaniteTransmuter_EstimatedTime".Translate(string.Empty).ToString().TrimEnd('：', ':', ' '),
                NaniteConsoleUI.FormatTicks(ticks),
                GrayMechDrydockTabStyle.AuxiliaryColor,
                rowHeight: 24f);
            NaniteIndustrialUI.DrawSplitInfoRow(
                inner,
                y,
                "GR_NaniteTransmuter_MachineStock".Translate(string.Empty).ToString().TrimEnd('：', ':', ' '),
                building.StoredNanites.ToStringDecimalIfSmall(),
                GrayMechDrydockTabStyle.SelectedColor,
                rowHeight: 24f);

            // 底部按钮行
            float btnY = inner.yMax - 30f;
            if (!enough)
            {
                Rect warnRect = new Rect(inner.x, btnY + 3f, 154f, 24f);
                GrayMechDrydockPanelWidgets.DrawPill(
                    warnRect,
                    "GR_NaniteTransmuter_NotEnoughNanites".Translate().ToString(),
                    GrayMechDrydockTabStyle.LockedColor);

                Rect enqueueRect = new Rect(warnRect.xMax + 8f, btnY, inner.width - 162f, 30f);
                NaniteIndustrialUI.DrawFlatButton(
                    enqueueRect,
                    "GR_NaniteTransmuter_AddToQueue".Translate().ToString(),
                    GrayMechDrydockTabStyle.ReadyColor,
                    enabled: false,
                    primary: false);
            }
            else
            {
                Rect enqueueRect = new Rect(inner.x, btnY, inner.width, 30f);
                if (NaniteIndustrialUI.DrawFlatButton(
                        enqueueRect,
                        "GR_NaniteTransmuter_AddToQueue".Translate().ToString(),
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

            float y = NaniteIndustrialUI.DrawSectionHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                "GR_NaniteTransmuter_Queue".Translate().ToString(),
                GrayMechDrydockTabStyle.EngineColor,
                rightPillText: building.Tasks.Count.ToString(),
                rightPillColor: building.Tasks.Count > 0 ? GrayMechDrydockTabStyle.EngineColor : GrayMechDrydockTabStyle.AuxiliaryColor);
            y += 8f;

            Rect scrollOuter = new Rect(inner.x, y, inner.width, inner.yMax - y);
            Rect viewRect = new Rect(0f, 0f, scrollOuter.width - 16f, queueScrollHeight);
            Widgets.BeginScrollView(scrollOuter, ref queueScroll, viewRect);

            float curY = 0f;
            NaniteTransmuterTask taskToCancel = null;

            if (building.Tasks.Count == 0)
            {
                Rect emptyRect = new Rect(0f, 4f, viewRect.width, 72f);
                Widgets.DrawBoxSolidWithOutline(
                    emptyRect,
                    GrayMechDrydockTabStyle.CardFill,
                    new Color(GrayMechDrydockTabStyle.EngineColor.r, GrayMechDrydockTabStyle.EngineColor.g, GrayMechDrydockTabStyle.EngineColor.b, 0.30f));
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = NaniteIndustrialUI.RowLabelText;
                Widgets.Label(emptyRect, "GR_NaniteTransmuter_NoTask".Translate().ToString());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                curY = 80f;
            }
            else
            {
                for (int i = 0; i < building.Tasks.Count; i++)
                {
                    NaniteTransmuterTask task = building.Tasks[i];
                    if (i == 0)
                    {
                        DrawActiveTaskRow(ref curY, viewRect.width, building, task, ref taskToCancel);
                    }
                    else
                    {
                        DrawQueuedTaskRow(ref curY, viewRect.width, task, i, ref taskToCancel);
                    }
                }
            }

            if (Event.current.type == EventType.Layout)
            {
                queueScrollHeight = curY + 8f;
            }

            Widgets.EndScrollView();

            if (taskToCancel != null)
            {
                building.CancelTask(taskToCancel);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        private void DrawActiveTaskRow(
            ref float y,
            float width,
            Building_NaniteTransmuter building,
            NaniteTransmuterTask task,
            ref NaniteTransmuterTask taskToCancel)
        {
            const float cardHeight = 104f;
            Rect row = new Rect(0f, y, width, cardHeight);
            Color badgeColor = GrayMechDrydockTabStyle.EngineColor;

            Widgets.DrawBoxSolidWithOutline(row, GrayMechDrydockTabStyle.CardFill, badgeColor, 2);
            Widgets.DrawBoxSolid(
                new Rect(row.x + 1f, row.y + 1f, row.width - 2f, 4f),
                new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.90f));

            Rect iconTile = new Rect(row.x + 8f, row.y + 12f, 38f, 38f);
            NaniteIndustrialUI.DrawThingIconTile(iconTile, task.product, badgeColor);

            float contentX = iconTile.xMax + 8f;
            Rect badgeRect = new Rect(contentX, row.y + 10f, 52f, 20f);
            GrayMechDrydockPanelWidgets.DrawPill(badgeRect, "当前", badgeColor);

            if (NaniteIndustrialUI.DrawFlatButton(
                    new Rect(row.xMax - 58f, row.y + 10f, 50f, 22f),
                    "GR_NaniteTransmuter_Cancel".Translate().ToString(),
                    GrayMechDrydockTabStyle.LockedColor,
                    playClickSound: false))
            {
                taskToCancel = task;
            }

            string productLabel = task.product != null
                ? task.product.LabelCap.ToString()
                : "GR_NaniteTransmuter_None".Translate().ToString();

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.RowLabelText;
            Widgets.Label(
                new Rect(contentX, row.y + 32f, row.xMax - 8f - contentX, 20f),
                $"<b>{productLabel} × {task.count}</b>".Truncate(row.xMax - 8f - contentX));

            Text.Font = GameFont.Tiny;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(
                new Rect(row.x + 8f, row.y + 54f, width - 16f, 16f),
                "GR_NaniteTransmuter_Cost".Translate(task.cost.ToStringDecimalIfSmall()).ToString());

            Rect barRect = new Rect(row.x + 8f, row.y + 72f, width - 16f, 14f);
            NaniteIndustrialUI.DrawIndustrialGauge(
                barRect,
                task.ProgressPercent,
                badgeColor,
                GrayMechDrydockTabStyle.HullAccentColor,
                building.IsAutoWorking,
                null);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(
                new Rect(row.x + 8f, row.y + 87f, width - 16f, 16f),
                task.ProgressPercent.ToStringPercent() + "  ·  " + NaniteConsoleUI.FormatTicks(task.RemainingTicks));

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            y += cardHeight + 8f;
        }

        private void DrawQueuedTaskRow(
            ref float y,
            float width,
            NaniteTransmuterTask task,
            int index,
            ref NaniteTransmuterTask taskToCancel)
        {
            const float cardHeight = 64f;
            Rect row = new Rect(0f, y, width, cardHeight);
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
            Rect indexBadge = new Rect(contentX, row.y + 10f, 38f, 18f);
            GrayMechDrydockPanelWidgets.DrawPill(indexBadge, "#" + index, badgeColor);

            if (NaniteIndustrialUI.DrawFlatButton(
                    new Rect(row.xMax - 58f, row.y + 9f, 50f, 22f),
                    "GR_NaniteTransmuter_Cancel".Translate().ToString(),
                    GrayMechDrydockTabStyle.LockedColor,
                    playClickSound: false))
            {
                taskToCancel = task;
            }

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
            y += cardHeight + 6f;
        }

        private void DrawPreview(Rect rect, ThingDef def, Building_NaniteTransmuter building)
        {
            NaniteIndustrialUI.DrawBayBackdrop(rect);

            float now = Time.realtimeSinceStartup;
            if (def != animatedPreviewDef)
            {
                animatedPreviewDef = def;
                animatedPreviewStart = now;
            }

            bool isRepaint = Event.current.type == EventType.Repaint;
            Vector2 center = new Vector2(rect.center.x, rect.center.y + 8f);

            if (isRepaint)
            {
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
            }

            if (def == null)
            {
                if (isRepaint)
                {
                    DrawStandbyNanites(center, Mathf.Min(rect.width, rect.height) * 0.32f, now);
                }

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(rect, "GR_NaniteTransmuter_PreviewHint".Translate().ToString());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            NaniteConsoleUI.ResolveProductTexture(def, out Texture icon, out Color baseColor);

            float time = now - animatedPreviewStart;
            float t = (time % NaniteConsoleUI.PreviewCycleSeconds) / NaniteConsoleUI.PreviewCycleSeconds;

            float scan = Mathf.Clamp01((t - 0.42f) / 0.36f);
            float dissolve = Mathf.Clamp01((t - 0.92f) / 0.08f);
            float masterAlpha = 1f - dissolve;
            float activeFrontierNormalizedY = Mathf.Clamp01(t < 0.42f ? t / 0.42f : scan);

            float maxBox = Mathf.Min(rect.width, rect.height) * 0.50f;
            Rect iconRect = NaniteConsoleUI.ComputeFittedIconRect(center, maxBox, icon);

            if (isRepaint)
            {
                Vector2[] emitters =
                {
                    new Vector2(rect.x + 14f, rect.y + 34f),
                    new Vector2(rect.xMax - 14f, rect.y + 34f),
                    new Vector2(rect.x + 14f, rect.yMax - 20f),
                    new Vector2(rect.xMax - 14f, rect.yMax - 20f)
                };

                DrawDrydockEmitters(emitters, time, t < 0.78f);

                float frontierY = Mathf.Lerp(iconRect.yMax, iconRect.y, activeFrontierNormalizedY);
                Vector2 swarmTarget = new Vector2(center.x, frontierY);
                DrawOuterSwarm(rect, center, swarmTarget, time, t, masterAlpha);

                if (icon != null)
                {
                    DrawNaniteVoxelAssembly(
                        iconRect,
                        icon,
                        baseColor,
                        emitters,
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

                    for (int s = 0; s < 10; s++)
                    {
                        float sx = beamX + Mathf.Repeat(s * 0.137f + time * 1.4f, 1f) * beamWidth;
                        float sy = lineY + Mathf.Sin(time * 18f + s * 2.1f) * 3.5f;
                        Widgets.DrawBoxSolid(new Rect(sx, sy, 2f, 2f), GrayMechDrydockTabStyle.HullAccentColor);
                    }
                }

                Widgets.DrawBoxSolid(new Rect(rect.x + 2f, rect.yMax - 4f, rect.width - 4f, 2f), GrayMechDrydockTabStyle.BgDark);
                Widgets.DrawBoxSolid(
                    new Rect(rect.x + 2f, rect.yMax - 4f, (rect.width - 4f) * t, 2f),
                    GrayMechDrydockTabStyle.HullOutline);
            }

            string phaseKey = GetPhaseKey(t);
            Rect phaseBadge = new Rect(rect.x + 8f, rect.y + 7f, 162f, 20f);
            GrayMechDrydockPanelWidgets.DrawPill(phaseBadge, phaseKey.Translate().ToString(), GrayMechDrydockTabStyle.HullOutline);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(
                new Rect(phaseBadge.xMax + 6f, rect.y + 5f, rect.width - phaseBadge.width - 24f, 24f),
                "<b>" + def.LabelCap + "</b>");

            NaniteTransmuterTask activeTask = building.ActiveTask;
            if (activeTask != null && activeTask.product == def)
            {
                string liveText = "GR_NaniteTransmuter_LiveSynthesis"
                    .Translate(activeTask.ProgressPercent.ToStringPercent())
                    .ToString();
                Rect liveRect = new Rect(rect.center.x - 74f, rect.yMax - 28f, 148f, 20f);
                GrayMechDrydockPanelWidgets.DrawPill(
                    liveRect,
                    liveText,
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
                float angle = i * (Mathf.PI * 2f / 18f) + now * (i % 2 == 0 ? 0.25f : -0.18f);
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
            for (int i = 0; i < emitters.Length; i++)
            {
                Vector2 p = emitters[i];
                Widgets.DrawBoxSolidWithOutline(
                    new Rect(p.x - 4f, p.y - 4f, 8f, 8f),
                    new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.25f * activity),
                    new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.85f * activity * pulse),
                    1);
                Widgets.DrawBoxSolid(
                    new Rect(p.x - 1.5f, p.y - 1.5f, 3f, 3f),
                    new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, activity * pulse));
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

            for (int i = 0; i < AmbientSwarmCount; i++)
            {
                float phase = Mathf.Repeat(time * (0.28f + (i % 5) * 0.04f) + i / (float)AmbientSwarmCount, 1f);
                float ease = 1f - Mathf.Pow(1f - phase, 2.2f);
                float angle = i * 2.399963f + ease * 3.8f + time * 0.35f;
                float radius = maxRadius * (1f - ease * 0.86f) * (0.82f + 0.18f * Mathf.Sin(i * 1.3f + time * 2.5f));

                Vector2 anchor = Vector2.Lerp(center, swarmTarget, ease * 0.75f);
                float px = anchor.x + Mathf.Cos(angle) * radius;
                float py = anchor.y + Mathf.Sin(angle) * radius;

                float fade = Mathf.Sin(phase * Mathf.PI);
                float twinkle = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(time * 8f + i * 1.9f));
                float alpha = fade * twinkle * swarmIntensity * masterAlpha;
                float moteSize = Mathf.Lerp(4.2f, 1.4f, ease);

                Color color;
                if (i % 7 == 0)
                {
                    color = new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, alpha * 0.95f);
                }
                else if (i % 3 == 0)
                {
                    color = new Color(GrayMechDrydockTabStyle.AuxiliaryColor.r, GrayMechDrydockTabStyle.AuxiliaryColor.g, GrayMechDrydockTabStyle.AuxiliaryColor.b, alpha * 0.82f);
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
            float uvStep = 1f / gridN;
            float maxScatter = Mathf.Min(iconRect.width, iconRect.height) * 0.85f;
            Color latticeTeal = GrayMechDrydockTabStyle.HullOutline;
            int tetherBudget = 8;

            Color savedColor = GUI.color;

            for (int gy = 0; gy < gridN; gy++)
            {
                float cellNormY = 1f - (gy + 0.5f) / gridN;
                float uvV = 1f - (float)(gy + 1) / gridN;

                for (int gx = 0; gx < gridN; gx++)
                {
                    int idx = gy * gridN + gx;
                    float cellStart = NaniteConsoleUI.CellOrder[idx] * 0.42f;
                    float assemble = Mathf.Clamp01((t - cellStart) / 0.16f);

                    float targetX = iconRect.x + gx * cellW;
                    float targetY = iconRect.y + gy * cellH;
                    Vector2 targetCenter = new Vector2(targetX + cellW * 0.5f, targetY + cellH * 0.5f);

                    if (assemble <= 0.001f)
                    {
                        float approach = Mathf.Clamp01(t / Mathf.Max(0.05f, cellStart));
                        float angle = NaniteConsoleUI.CellScatterAngle[idx] + (1f - approach) * 2.8f;
                        float dist = maxScatter * NaniteConsoleUI.CellScatterDist[idx] * (1.15f - approach * 0.55f);
                        float px = targetCenter.x + Mathf.Cos(angle) * dist;
                        float py = targetCenter.y + Mathf.Sin(angle) * dist;
                        float alpha = (0.25f + 0.45f * approach) * masterAlpha;
                        Color carrierColor = idx % 3 == 0 ? GrayMechDrydockTabStyle.AuxiliaryColor : new Color(0.55f, 0.64f, 0.65f);
                        carrierColor.a = alpha;
                        Widgets.DrawBoxSolid(new Rect(px - 1.5f, py - 1.5f, 3f, 3f), carrierColor);
                        continue;
                    }

                    Rect uvRect = new Rect((float)gx / gridN, uvV, uvStep, uvStep);

                    if (assemble < 1f)
                    {
                        float ease = 1f - Mathf.Pow(1f - assemble, 3f);
                        float scatter = (1f - ease) * maxScatter * NaniteConsoleUI.CellScatterDist[idx];
                        float angle = NaniteConsoleUI.CellScatterAngle[idx] + (1f - ease) * 2.2f;
                        Vector2 curCenter = targetCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * scatter;

                        float scale = Mathf.Lerp(0.55f, 1.04f, ease);
                        float w = cellW * scale;
                        float h = cellH * scale;
                        Rect cellRect = new Rect(curCenter.x - w * 0.5f, curCenter.y - h * 0.5f, w, h);

                        float lockFlash = Mathf.Clamp01(1f - Mathf.Abs(assemble - 0.90f) * 9f);
                        Color flyColor = Color.Lerp(GrayMechDrydockTabStyle.AuxiliaryColor, GrayMechDrydockTabStyle.HullAccentColor, lockFlash);
                        flyColor.a = Mathf.Clamp01(assemble * 1.15f) * masterAlpha;

                        GUI.color = flyColor;
                        GUI.DrawTextureWithTexCoords(cellRect, icon, uvRect);

                        float botSize = Mathf.Lerp(3f, 2f, ease);
                        Widgets.DrawBoxSolid(
                            new Rect(curCenter.x - botSize * 0.5f, curCenter.y - botSize * 0.5f, botSize, botSize),
                            new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, (0.70f + 0.30f * lockFlash) * masterAlpha));

                        if (lockFlash > 0.25f)
                        {
                            float sparkSize = 4f * lockFlash;
                            Widgets.DrawBoxSolid(
                                new Rect(targetCenter.x - sparkSize * 0.5f, targetCenter.y - sparkSize * 0.5f, sparkSize, sparkSize),
                                new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, lockFlash * 0.70f * masterAlpha));
                        }

                        if (tetherBudget > 0 && assemble > 0.12f && assemble < 0.85f && idx % 3 == 0)
                        {
                            tetherBudget--;
                            Vector2 emitter = emitters[NaniteConsoleUI.CellEmitterIndex[idx]];
                            Widgets.DrawLine(
                                emitter,
                                curCenter,
                                new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.25f * masterAlpha),
                                1f);
                        }

                        continue;
                    }

                    float matFactor = Mathf.Clamp01((scan * 1.18f - cellNormY) / 0.18f);
                    Color cellColor = Color.Lerp(latticeTeal, baseColor, matFactor);
                    float cellAlpha = Mathf.Lerp(0.72f, 1f, matFactor) * masterAlpha;

                    Rect drawRect;
                    if (dissolve > 0.001f)
                    {
                        float disperse = dissolve * dissolve * maxScatter * 0.65f * NaniteConsoleUI.CellScatterDist[idx];
                        float angle = NaniteConsoleUI.CellScatterAngle[idx] + dissolve * 1.8f;
                        Vector2 dispersedCenter = targetCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * disperse;
                        float shrink = Mathf.Lerp(1f, 0.5f, dissolve);
                        float dw = cellW * shrink;
                        float dh = cellH * shrink;
                        drawRect = new Rect(dispersedCenter.x - dw * 0.5f, dispersedCenter.y - dh * 0.5f, dw, dh);
                        cellColor = Color.Lerp(cellColor, GrayMechDrydockTabStyle.AuxiliaryColor, dissolve * 0.8f);
                    }
                    else
                    {
                        drawRect = new Rect(targetX, targetY, cellW + 0.4f, cellH + 0.4f);
                    }

                    cellColor.a = cellAlpha;
                    GUI.color = cellColor;
                    GUI.DrawTextureWithTexCoords(drawRect, icon, uvRect);

                    if (matFactor < 0.90f && (gx + gy) % 2 == 0)
                    {
                        float nodeAlpha = (0.35f + 0.35f * Mathf.Sin(time * 10f + idx)) * (1f - matFactor) * masterAlpha;
                        Widgets.DrawBoxSolid(
                            new Rect(targetCenter.x - 1f, targetCenter.y - 1f, 2f, 2f),
                            new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, nodeAlpha));
                    }
                }
            }

            GUI.color = savedColor;
        }

        private static void DrawDrydockSentinelOrbit(Rect iconRect, float time, float masterAlpha)
        {
            Vector2 iconCenter = iconRect.center;
            float orbitRadius = Mathf.Max(iconRect.width, iconRect.height) * 0.56f;
            for (int s = 0; s < 8; s++)
            {
                float ang = s * (Mathf.PI * 2f / 8f) + time * 1.15f;
                float r = orbitRadius + Mathf.Sin(time * 3.5f + s * 1.4f) * 4f;
                float sx = iconCenter.x + Mathf.Cos(ang) * r;
                float sy = iconCenter.y + Mathf.Sin(ang) * r;
                float sa = (0.45f + 0.45f * Mathf.Abs(Mathf.Sin(time * 5f + s))) * masterAlpha;
                Widgets.DrawBoxSolid(
                    new Rect(sx - 1.5f, sy - 1.5f, 3f, 3f),
                    new Color(GrayMechDrydockTabStyle.AuxiliaryColor.r, GrayMechDrydockTabStyle.AuxiliaryColor.g, GrayMechDrydockTabStyle.AuxiliaryColor.b, sa));
            }
        }

        private static string GetPhaseKey(float t)
        {
            if (t < 0.34f)
            {
                return "GR_NaniteTransmuter_PhaseSwarm";
            }

            if (t < 0.52f)
            {
                return "GR_NaniteTransmuter_PhaseLattice";
            }

            if (t < 0.78f)
            {
                return "GR_NaniteTransmuter_PhaseMaterialize";
            }

            if (t < 0.92f)
            {
                return "GR_NaniteTransmuter_PhaseStabilized";
            }

            return "GR_NaniteTransmuter_PhaseDissolve";
        }

        private static List<ThingDef> AllProducts
        {
            get
            {
                if (allProducts != null)
                {
                    return allProducts;
                }

                allProducts = new List<ThingDef>();
                foreach (ThingDef thingDef in DefDatabase<ThingDef>.AllDefs)
                {
                    if (Building_NaniteTransmuter.HasMetalOrStoneStuffCategory(thingDef))
                    {
                        allProducts.Add(thingDef);
                    }
                }

                allProducts.Sort((left, right) =>
                    string.Compare(left.LabelCap.RawText, right.LabelCap.RawText, StringComparison.OrdinalIgnoreCase));
                return allProducts;
            }
        }
    }
}
