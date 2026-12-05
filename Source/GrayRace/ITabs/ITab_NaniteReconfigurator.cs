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
    /// 顶部为拆解速率与产出遥测栏，左侧为地图金属材料目录，
    /// 中间为工程网格纳米解构同化舱与双栏遥测规划区，右侧为分解任务队列。
    /// </summary>
    public class ITab_NaniteReconfigurator : ITab
    {
        private const int ConduitSwarmCount = 44;

        private static List<ThingDef> allMaterials;

        private Building_NaniteReconfigurator lastBuilding;
        private ThingDef selectedMaterial;
        private int selectedCount = Building_NaniteReconfigurator.MinTaskCount;
        private string countBuffer = Building_NaniteReconfigurator.MinTaskCount.ToString();
        private string searchQuery = string.Empty;

        private Vector2 materialScroll;
        private float materialScrollHeight;
        private Vector2 queueScroll;
        private float queueScrollHeight;

        private ThingDef animatedPreviewMaterial;
        private float animatedPreviewStart;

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

        private void DrawTopBar(Rect rect, Building_NaniteReconfigurator building)
        {
            Rect inner = NaniteIndustrialUI.DrawIndustrialPanel(rect, GrayMechDrydockTabStyle.HullOutline);
            float leftBlockWidth = Mathf.Min(520f, inner.width * 0.55f);

            // 左上：源质图标 + 标题 + 状态胶囊
            float titleX = inner.x;
            ThingDef naniteDef = GrayRaceDefOf.GR_Nanites;
            if (naniteDef?.uiIcon != null)
            {
                Widgets.ThingIcon(new Rect(titleX, inner.y, 22f, 22f), naniteDef);
                titleX += 26f;
            }

            string topTitle = "GR_NaniteReconfigurator_TopTitle".Translate().ToString();
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayMechDrydockTabStyle.AuxiliaryColor;
            float titleWidth = Mathf.Clamp(Text.CalcSize(topTitle).x + 16f, 96f, 196f);
            Widgets.Label(new Rect(titleX, inner.y - 1f, titleWidth, 24f), "<b>" + topTitle + "</b>");

            NaniteIndustrialUI.GetMachineStatus(
                building,
                building.IsAutoWorking,
                "GR_NaniteReconfigurator",
                out string statusText,
                out Color statusColor);
            GrayMechDrydockPanelWidgets.DrawPill(
                new Rect(titleX + titleWidth, inner.y + 1f, 96f, 20f),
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
                "GR_NaniteReconfigurator_RateHint".Translate().ToString());

            // 垂直分隔线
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

            // 右下：队列任务与总产出双框遥测卡
            float cardStartX = dividerX + 12f;
            float cardY = inner.y + 30f;
            float availableW = inner.xMax - cardStartX;
            float taskCardW = Mathf.Min(138f, availableW * 0.36f);
            float yieldCardW = Mathf.Max(120f, availableW - taskCardW - 8f);

            Rect tasksCard = new Rect(cardStartX, cardY, taskCardW, 26f);
            Color taskColor = building.Tasks.Count > 0 ? GrayMechDrydockTabStyle.EngineColor : NaniteIndustrialUI.SubTextColor;
            Widgets.DrawBoxSolidWithOutline(
                tasksCard,
                NaniteIndustrialUI.FieldBg,
                new Color(taskColor.r, taskColor.g, taskColor.b, 0.42f));
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = taskColor;
            Widgets.Label(tasksCard, "<b>" + "GR_NaniteReconfigurator_QueuedTasks".Translate(building.Tasks.Count) + "</b>");

            Rect yieldCard = new Rect(tasksCard.xMax + 8f, cardY, yieldCardW, 26f);
            Color yieldColor = building.QueuedOutput > 0 ? GrayMechDrydockTabStyle.ReadyColor : NaniteIndustrialUI.SubTextColor;
            Widgets.DrawBoxSolidWithOutline(
                yieldCard,
                NaniteIndustrialUI.FieldBg,
                new Color(yieldColor.r, yieldColor.g, yieldColor.b, 0.42f));
            GUI.color = yieldColor;
            Widgets.Label(yieldCard, "<b>" + "GR_NaniteReconfigurator_QueuedOutput".Translate(building.QueuedOutput) + "</b>");

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawDebugButtons(Rect innerRect, Building_NaniteReconfigurator building)
        {
            const float buttonHeight = 24f;
            const float gap = 4f;
            const float buttonWidth = 78f;
            float x = innerRect.xMax - NaniteIndustrialUI.CloseButtonReserveRight - (buttonWidth * 2f + gap);
            float y = innerRect.y;

            Rect completeCurrentRect = new Rect(x, y, buttonWidth, buttonHeight);
            Rect completeAllRect = new Rect(x + buttonWidth + gap, y, buttonWidth, buttonHeight);

            bool hasTasks = building.Tasks.Count > 0;
            TooltipHandler.TipRegion(completeCurrentRect, hasTasks
                ? "GR_NaniteReconfigurator_DebugCompleteCurrentTip".Translate().ToString()
                : "GR_NaniteReconfigurator_NoTask".Translate().ToString());
            TooltipHandler.TipRegion(completeAllRect, hasTasks
                ? "GR_NaniteReconfigurator_DebugCompleteAllTip".Translate().ToString()
                : "GR_NaniteReconfigurator_NoTask".Translate().ToString());

            if (NaniteIndustrialUI.DrawFlatButton(
                    completeCurrentRect,
                    "GR_NaniteReconfigurator_DebugCompleteCurrentButton".Translate().ToString(),
                    GrayMechDrydockTabStyle.EngineColor,
                    enabled: hasTasks))
            {
                building.DebugCompleteCurrentTask();
            }

            if (NaniteIndustrialUI.DrawFlatButton(
                    completeAllRect,
                    "GR_NaniteReconfigurator_DebugCompleteAllButton".Translate().ToString(),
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
                "GR_NaniteReconfigurator_MaterialList".Translate().ToString(),
                GrayMechDrydockTabStyle.AuxiliaryColor,
                rightSubtitle: "GR_NaniteReconfigurator_MapCountHeader".Translate().ToString());
            y += 6f;

            Rect searchRect = new Rect(inner.x, y, inner.width, 26f);
            NaniteIndustrialUI.DrawSearchBox(
                searchRect,
                ref searchQuery,
                "GR_NaniteReconfigurator_SearchPlaceholder".Translate().ToString());
            y = searchRect.yMax + 8f;

            Rect scrollOuter = new Rect(inner.x, y, inner.width, inner.yMax - y);
            Rect viewRect = new Rect(0f, 0f, scrollOuter.width - 16f, materialScrollHeight);
            Widgets.BeginScrollView(scrollOuter, ref materialScroll, viewRect);

            float curY = 0f;
            string query = searchQuery?.Trim().ToLowerInvariant();
            List<ThingDef> materials = AllMaterials;
            for (int i = 0; i < materials.Count; i++)
            {
                ThingDef thingDef = materials[i];
                if (!building.CanDecompose(thingDef))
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

                DrawMaterialRow(ref curY, viewRect.width, building, thingDef);
            }

            if (Event.current.type == EventType.Layout)
            {
                materialScrollHeight = curY + 6f;
            }

            Widgets.EndScrollView();
        }

        private void DrawMaterialRow(
            ref float y,
            float width,
            Building_NaniteReconfigurator building,
            ThingDef thingDef)
        {
            const float rowHeight = 38f;
            Rect row = new Rect(0f, y, width, rowHeight);
            bool selected = thingDef == selectedMaterial;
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

            int mapCount = building.CountMaterialOnMap(thingDef);
            bool enoughMin = mapCount >= Building_NaniteReconfigurator.MinTaskCount;
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = selected
                ? GrayMechDrydockTabStyle.SelectedColor
                : (enoughMin ? GrayMechDrydockTabStyle.ReadyColor : Color.gray);
            Widgets.Label(new Rect(width - 78f, row.y, 70f, rowHeight), mapCount.ToString());

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;

            string tip = thingDef.description;
            string countTip = "GR_NaniteReconfigurator_MapCountTip"
                .Translate(mapCount)
                .ToString();
            tip = string.IsNullOrEmpty(tip) ? countTip : tip + "\n\n" + countTip;
            TooltipHandler.TipRegion(row, tip);

            if (Widgets.ButtonInvisible(row))
            {
                selectedMaterial = thingDef;
                selectedCount = Building_NaniteReconfigurator.MinTaskCount;
                countBuffer = selectedCount.ToString();
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            y += rowHeight + 4f;
        }

        private void DrawPlanningColumn(Rect rect, Building_NaniteReconfigurator building)
        {
            // 上方：船坞工程舱风格解构同化预览区
            Rect previewOuter = new Rect(rect.x, rect.y, rect.width, NaniteIndustrialUI.PreviewHeight);
            Widgets.DrawMenuSection(previewOuter);
            Widgets.DrawBoxSolid(previewOuter.ContractedBy(1f), GrayMechDrydockTabStyle.BgPanelAlt);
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
                Rect emptyCard = inner.ContractedBy(8f);
                Widgets.DrawBoxSolidWithOutline(
                    emptyCard,
                    GrayMechDrydockTabStyle.CardFill,
                    new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.35f));
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = NaniteIndustrialUI.RowLabelText;
                Widgets.Label(emptyCard, "GR_NaniteReconfigurator_PreviewHint".Translate().ToString());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            // 头部材料条
            Rect iconTile = new Rect(inner.x, inner.y, 34f, 34f);
            NaniteIndustrialUI.DrawThingIconTile(iconTile, selectedMaterial, GrayMechDrydockTabStyle.SelectedColor);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(
                new Rect(iconTile.xMax + 8f, inner.y + 4f, inner.width - 42f, 26f),
                "<b>" + "GR_NaniteReconfigurator_SelectedMaterial".Translate(selectedMaterial.LabelCap) + "</b>");

            float y = iconTile.yMax + 6f;
            Widgets.DrawBoxSolid(new Rect(inner.x, y, inner.width, 1f), GrayMechDrydockTabStyle.HeaderLineColor);
            y += 6f;

            // 数量输入行
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(new Rect(inner.x, y, inner.width, 18f),
                "GR_NaniteReconfigurator_Quantity".Translate().ToString());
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
            TooltipHandler.TipRegion(maxBtnRect, "GR_NaniteReconfigurator_MaxCountTip".Translate().ToString());
            if (NaniteIndustrialUI.DrawFlatButton(
                    maxBtnRect,
                    "GR_NaniteReconfigurator_MaxCount".Translate().ToString(),
                    GrayMechDrydockTabStyle.AuxiliaryColor,
                    enabled: available >= Building_NaniteReconfigurator.MinTaskCount))
            {
                selectedCount = available;
                countBuffer = selectedCount.ToString();
            }

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.SubTextColor;
            Widgets.Label(new Rect(maxBtnRect.xMax + 8f, y, inner.xMax - (maxBtnRect.xMax + 8f), 26f),
                "GR_NaniteReconfigurator_StepHint".Translate().ToString());
            y += 32f;

            // 船坞分体式键值遥测行
            long ticks = building.GetTaskWorkTicks(selectedCount);
            int output = building.GetOutputNanites(selectedMaterial, selectedCount);
            bool enough = available >= selectedCount;

            y = NaniteIndustrialUI.DrawSplitInfoRow(
                inner,
                y,
                "GR_NaniteReconfigurator_EstimatedTime".Translate(string.Empty).ToString().TrimEnd('：', ':', ' '),
                NaniteConsoleUI.FormatTicks(ticks),
                GrayMechDrydockTabStyle.EngineColor,
                rowHeight: 24f);
            y = NaniteIndustrialUI.DrawSplitInfoRow(
                inner,
                y,
                "GR_NaniteReconfigurator_EstimatedYield".Translate(string.Empty).ToString().TrimEnd('：', ':', ' '),
                output.ToString(),
                GrayMechDrydockTabStyle.AuxiliaryColor,
                rowHeight: 24f);
            NaniteIndustrialUI.DrawSplitInfoRow(
                inner,
                y,
                "GR_NaniteReconfigurator_MapAvailable".Translate(string.Empty).ToString().TrimEnd('：', ':', ' '),
                available.ToString(),
                enough ? GrayMechDrydockTabStyle.ReadyColor : GrayMechDrydockTabStyle.LockedColor,
                rowHeight: 24f);

            // 底部加入队列按钮
            float btnY = inner.yMax - 30f;
            if (!enough)
            {
                Rect warnRect = new Rect(inner.x, btnY + 3f, 154f, 24f);
                GrayMechDrydockPanelWidgets.DrawPill(
                    warnRect,
                    "GR_NaniteReconfigurator_NotEnoughMaterial".Translate().ToString(),
                    GrayMechDrydockTabStyle.LockedColor);

                Rect enqueueRect = new Rect(warnRect.xMax + 8f, btnY, inner.width - 162f, 30f);
                NaniteIndustrialUI.DrawFlatButton(
                    enqueueRect,
                    "GR_NaniteReconfigurator_AddToQueue".Translate().ToString(),
                    GrayMechDrydockTabStyle.ReadyColor,
                    enabled: false,
                    primary: false);
            }
            else
            {
                Rect enqueueRect = new Rect(inner.x, btnY, inner.width, 30f);
                if (NaniteIndustrialUI.DrawFlatButton(
                        enqueueRect,
                        "GR_NaniteReconfigurator_AddToQueue".Translate().ToString(),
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

            float y = NaniteIndustrialUI.DrawSectionHeader(
                new Rect(inner.x, inner.y, inner.width, 24f),
                "GR_NaniteReconfigurator_Queue".Translate().ToString(),
                GrayMechDrydockTabStyle.EngineColor,
                rightPillText: building.Tasks.Count.ToString(),
                rightPillColor: building.Tasks.Count > 0 ? GrayMechDrydockTabStyle.EngineColor : GrayMechDrydockTabStyle.AuxiliaryColor);
            y += 8f;

            Rect scrollOuter = new Rect(inner.x, y, inner.width, inner.yMax - y);
            Rect viewRect = new Rect(0f, 0f, scrollOuter.width - 16f, queueScrollHeight);
            Widgets.BeginScrollView(scrollOuter, ref queueScroll, viewRect);

            float curY = 0f;
            NaniteReconfiguratorTask taskToCancel = null;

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
                Widgets.Label(emptyRect, "GR_NaniteReconfigurator_NoTask".Translate().ToString());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                curY = 80f;
            }
            else
            {
                for (int i = 0; i < building.Tasks.Count; i++)
                {
                    NaniteReconfiguratorTask task = building.Tasks[i];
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
            Building_NaniteReconfigurator building,
            NaniteReconfiguratorTask task,
            ref NaniteReconfiguratorTask taskToCancel)
        {
            const float cardHeight = 104f;
            Rect row = new Rect(0f, y, width, cardHeight);
            Color badgeColor = GrayMechDrydockTabStyle.EngineColor;

            Widgets.DrawBoxSolidWithOutline(row, GrayMechDrydockTabStyle.CardFill, badgeColor, 2);
            Widgets.DrawBoxSolid(
                new Rect(row.x + 1f, row.y + 1f, row.width - 2f, 4f),
                new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.90f));

            Rect iconTile = new Rect(row.x + 8f, row.y + 12f, 38f, 38f);
            NaniteIndustrialUI.DrawThingIconTile(iconTile, task.material, badgeColor);

            float contentX = iconTile.xMax + 8f;
            Rect badgeRect = new Rect(contentX, row.y + 10f, 52f, 20f);
            GrayMechDrydockPanelWidgets.DrawPill(badgeRect, "当前", badgeColor);

            if (NaniteIndustrialUI.DrawFlatButton(
                    new Rect(row.xMax - 58f, row.y + 10f, 50f, 22f),
                    "GR_NaniteReconfigurator_Cancel".Translate().ToString(),
                    GrayMechDrydockTabStyle.LockedColor,
                    playClickSound: false))
            {
                taskToCancel = task;
            }

            string materialLabel = task.material != null
                ? task.material.LabelCap.ToString()
                : "GR_NaniteReconfigurator_None".Translate().ToString();

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteIndustrialUI.RowLabelText;
            Widgets.Label(
                new Rect(contentX, row.y + 32f, row.xMax - 8f - contentX, 20f),
                $"<b>{materialLabel} × {task.count}</b>".Truncate(row.xMax - 8f - contentX));

            Text.Font = GameFont.Tiny;
            GUI.color = GrayMechDrydockTabStyle.AuxiliaryColor;
            Widgets.Label(
                new Rect(row.x + 8f, row.y + 54f, width - 16f, 16f),
                "GR_NaniteReconfigurator_Output".Translate(task.outputNanites).ToString());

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
            NaniteReconfiguratorTask task,
            int index,
            ref NaniteReconfiguratorTask taskToCancel)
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
            NaniteIndustrialUI.DrawThingIconTile(iconTile, task.material, badgeColor);

            float contentX = iconTile.xMax + 8f;
            Rect indexBadge = new Rect(contentX, row.y + 10f, 38f, 18f);
            GrayMechDrydockPanelWidgets.DrawPill(indexBadge, "#" + index, badgeColor);

            if (NaniteIndustrialUI.DrawFlatButton(
                    new Rect(row.xMax - 58f, row.y + 9f, 50f, 22f),
                    "GR_NaniteReconfigurator_Cancel".Translate().ToString(),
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
            y += cardHeight + 6f;
        }

        private void DrawPreview(Rect rect, ThingDef material, Building_NaniteReconfigurator building)
        {
            NaniteIndustrialUI.DrawBayBackdrop(rect);

            float now = Time.realtimeSinceStartup;
            if (material != animatedPreviewMaterial)
            {
                animatedPreviewMaterial = material;
                animatedPreviewStart = now;
            }

            bool isRepaint = Event.current.type == EventType.Repaint;
            Vector2 center = new Vector2(rect.center.x, rect.center.y + 10f);

            if (isRepaint)
            {
                float ringRadius = Mathf.Min(rect.width, rect.height) * 0.25f;
                NaniteConsoleUI.DrawPolygonRing(
                    center,
                    ringRadius,
                    20,
                    now * 0.16f,
                    new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, material != null ? 0.30f : 0.16f),
                    1f,
                    dashed: false);
            }

            if (material == null)
            {
                if (isRepaint)
                {
                    DrawStandbyNanites(center, Mathf.Min(rect.width, rect.height) * 0.32f, now);
                }

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = NaniteIndustrialUI.SubTextColor;
                Widgets.Label(rect, "GR_NaniteReconfigurator_PreviewHint".Translate().ToString());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            ThingDef naniteDef = GrayRaceDefOf.GR_Nanites;
            NaniteConsoleUI.ResolveProductTexture(material, out Texture materialIcon, out Color materialColor);
            NaniteConsoleUI.ResolveProductTexture(naniteDef, out Texture naniteIcon, out Color naniteColor);

            float time = now - animatedPreviewStart;
            float t = (time % NaniteConsoleUI.PreviewCycleSeconds) / NaniteConsoleUI.PreviewCycleSeconds;

            float deconScan = Mathf.Clamp01(t / 0.42f);
            float condenseScan = Mathf.Clamp01((t - 0.52f) / 0.28f);
            float dissolve = Mathf.Clamp01((t - 0.92f) / 0.08f);
            float masterAlpha = 1f - dissolve;

            float iconBox = Mathf.Min(rect.width * 0.25f, rect.height * 0.40f);
            Vector2 leftCenter = new Vector2(rect.x + rect.width * 0.23f, center.y);
            Vector2 rightCenter = new Vector2(rect.x + rect.width * 0.77f, center.y);
            Rect leftRect = NaniteConsoleUI.ComputeFittedIconRect(leftCenter, iconBox, materialIcon);
            Rect rightRect = NaniteConsoleUI.ComputeFittedIconRect(rightCenter, iconBox, naniteIcon);

            if (isRepaint)
            {
                Vector2[] emitters =
                {
                    new Vector2(rect.x + 14f, rect.y + 34f),
                    new Vector2(rect.xMax - 14f, rect.y + 34f),
                    new Vector2(rect.x + 14f, rect.yMax - 20f),
                    new Vector2(rect.xMax - 14f, rect.yMax - 20f)
                };

                DrawDrydockEmitters(emitters, time, t < 0.82f);
                DrawConduitAndVortex(leftCenter, center, rightCenter, time, t, masterAlpha);

                if (materialIcon != null)
                {
                    DrawInputDeconstruction(
                        leftRect,
                        materialIcon,
                        materialColor,
                        center,
                        t,
                        deconScan,
                        masterAlpha,
                        time);
                }

                DrawAssimilationStream(leftCenter, center, rightCenter, time, t, masterAlpha);

                if (naniteIcon != null)
                {
                    DrawOutputCondensation(
                        rightRect,
                        naniteIcon,
                        naniteColor,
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
            }

            string phaseKey = GetPhaseKey(t);
            Rect phaseBadge = new Rect(rect.x + 8f, rect.y + 7f, 162f, 20f);
            GrayMechDrydockPanelWidgets.DrawPill(phaseBadge, phaseKey.Translate().ToString(), GrayMechDrydockTabStyle.HullOutline);

            string outputLabel = naniteDef != null
                ? naniteDef.LabelCap.ToString()
                : "GR_NaniteReconfigurator_None".Translate().ToString();
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = GrayMechDrydockTabStyle.HullAccentColor;
            Widgets.Label(
                new Rect(phaseBadge.xMax + 6f, rect.y + 5f, rect.width - phaseBadge.width - 24f, 24f),
                ("<b>" + material.LabelCap + "</b>  →  " + outputLabel).Truncate(rect.width - phaseBadge.width - 24f));

            NaniteReconfiguratorTask activeTask = building.ActiveTask;
            if (activeTask != null && activeTask.material == material)
            {
                string liveText = "GR_NaniteReconfigurator_LiveTask"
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

        private static void DrawConduitAndVortex(
            Vector2 leftCenter,
            Vector2 center,
            Vector2 rightCenter,
            float time,
            float t,
            float masterAlpha)
        {
            Color railColor = new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.28f * masterAlpha);
            Widgets.DrawLine(new Vector2(leftCenter.x + 26f, center.y - 12f), new Vector2(rightCenter.x - 26f, center.y - 12f), railColor, 1f);
            Widgets.DrawLine(new Vector2(leftCenter.x + 26f, center.y + 12f), new Vector2(rightCenter.x - 26f, center.y + 12f), railColor, 1f);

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

            for (int k = 0; k < 4; k++)
            {
                float p = Mathf.Repeat(time * 0.9f + k * 0.25f, 1f);
                float px = Mathf.Lerp(leftCenter.x + 28f, rightCenter.x - 28f, p);
                float alpha = Mathf.Sin(p * Mathf.PI) * 0.65f * masterAlpha;
                Widgets.DrawBoxSolid(
                    new Rect(px - 1.5f, center.y - 1.5f, 3f, 3f),
                    new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, alpha));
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
            float uvStep = 1f / gridN;
            Color latticeTeal = GrayMechDrydockTabStyle.HullOutline;
            Color savedColor = GUI.color;

            for (int gy = 0; gy < gridN; gy++)
            {
                float normTop = (gy + 0.5f) / gridN;
                float uvV = 1f - (float)(gy + 1) / gridN;

                for (int gx = 0; gx < gridN; gx++)
                {
                    int idx = gy * gridN + gx;
                    float peelOrder = Mathf.Clamp01(normTop * 0.56f + (1f - NaniteConsoleUI.CellOrder[idx]) * 0.44f);
                    float peelStart = peelOrder * 0.34f;
                    float peel = Mathf.Clamp01((t - peelStart) / 0.22f);
                    if (peel >= 1f)
                    {
                        continue;
                    }

                    Rect uvRect = new Rect((float)gx / gridN, uvV, uvStep, uvStep);
                    float targetX = leftRect.x + gx * cellW;
                    float targetY = leftRect.y + gy * cellH;
                    Vector2 cellOrigin = new Vector2(targetX + cellW * 0.5f, targetY + cellH * 0.5f);

                    if (peel <= 0.001f)
                    {
                        float holoFactor = Mathf.Clamp01((deconScan * 1.15f - normTop) / 0.20f);
                        Color c = Color.Lerp(baseColor, latticeTeal, holoFactor);
                        c.a = masterAlpha;
                        GUI.color = c;
                        GUI.DrawTextureWithTexCoords(new Rect(targetX, targetY, cellW + 0.35f, cellH + 0.35f), icon, uvRect);
                        continue;
                    }

                    float ease = peel * peel;
                    Vector2 curPos = Vector2.Lerp(cellOrigin, vortexCenter, ease);
                    curPos.y += Mathf.Sin(peel * Mathf.PI) * Mathf.Sin(idx * 1.7f + time * 4f) * 14f;

                    float scale = Mathf.Lerp(1f, 0.28f, ease);
                    float w = cellW * scale;
                    float h = cellH * scale;
                    Color peelColor = Color.Lerp(latticeTeal, GrayMechDrydockTabStyle.HullAccentColor, peel);
                    peelColor.a = (1f - peel) * masterAlpha;

                    GUI.color = peelColor;
                    GUI.DrawTextureWithTexCoords(new Rect(curPos.x - w * 0.5f, curPos.y - h * 0.5f, w, h), icon, uvRect);

                    Widgets.DrawBoxSolid(
                        new Rect(curPos.x - 1f, curPos.y - 1f, 2f, 2f),
                        new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, (1f - peel) * 0.85f * masterAlpha));
                }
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
            for (int i = 0; i < ConduitSwarmCount; i++)
            {
                float p = Mathf.Repeat(time * (0.42f + (i % 4) * 0.05f) + i / (float)ConduitSwarmCount, 1f);
                Vector2 basePos = p < 0.5f
                    ? Vector2.Lerp(leftCenter, center, p * 2f)
                    : Vector2.Lerp(center, rightCenter, (p - 0.5f) * 2f);

                float wave = Mathf.Sin(p * Mathf.PI * 3f + i * 1.6f + time * 3f) * 14f * Mathf.Sin(p * Mathf.PI);
                float px = basePos.x;
                float py = basePos.y + wave;

                float alpha = Mathf.Sin(p * Mathf.PI)
                    * (0.40f + 0.60f * Mathf.Abs(Mathf.Sin(i * 1.9f + time * 7.5f)))
                    * streamIntensity
                    * masterAlpha;
                float moteSize = Mathf.Lerp(4.2f, 1.8f, p);

                Color sourceColor = i % 3 == 0 ? GrayMechDrydockTabStyle.AuxiliaryColor : new Color(0.55f, 0.64f, 0.65f);
                Color targetColor = i % 4 == 0 ? GrayMechDrydockTabStyle.HullAccentColor : GrayMechDrydockTabStyle.AuxiliaryColor;
                Color c = Color.Lerp(sourceColor, targetColor, Mathf.SmoothStep(0.25f, 0.75f, p));
                c.a = alpha;

                Widgets.DrawBoxSolid(new Rect(px - moteSize * 0.5f, py - moteSize * 0.5f, moteSize, moteSize), c);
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
                for (int s = 0; s < 6; s++)
                {
                    float ang = s * (Mathf.PI * 2f / 6f) + time * 1.15f;
                    float r = orbitRadius + Mathf.Sin(time * 3.5f + s * 1.4f) * 4f;
                    float sx = iconCenter.x + Mathf.Cos(ang) * r;
                    float sy = iconCenter.y + Mathf.Sin(ang) * r;
                    float sa = (0.45f + 0.45f * Mathf.Abs(Mathf.Sin(time * 5f + s))) * masterAlpha;
                    Widgets.DrawBoxSolid(
                        new Rect(sx - 1.5f, sy - 1.5f, 3f, 3f),
                        new Color(GrayMechDrydockTabStyle.AuxiliaryColor.r, GrayMechDrydockTabStyle.AuxiliaryColor.g, GrayMechDrydockTabStyle.AuxiliaryColor.b, sa));
                }

                return;
            }

            const int gridN = NaniteConsoleUI.AssemblyGridSize;
            float cellW = rightRect.width / gridN;
            float cellH = rightRect.height / gridN;
            float uvStep = 1f / gridN;
            Color latticeTeal = GrayMechDrydockTabStyle.HullOutline;
            Color savedColor = GUI.color;

            for (int gy = 0; gy < gridN; gy++)
            {
                float cellNormY = 1f - (gy + 0.5f) / gridN;
                float uvV = 1f - (float)(gy + 1) / gridN;

                for (int gx = 0; gx < gridN; gx++)
                {
                    int idx = gy * gridN + gx;
                    float cellStart = 0.30f + NaniteConsoleUI.CellOrder[idx] * 0.28f;
                    float assemble = Mathf.Clamp01((t - cellStart) / 0.16f);
                    if (assemble <= 0.001f)
                    {
                        continue;
                    }

                    Rect uvRect = new Rect((float)gx / gridN, uvV, uvStep, uvStep);
                    float targetX = rightRect.x + gx * cellW;
                    float targetY = rightRect.y + gy * cellH;
                    Vector2 targetCenter = new Vector2(targetX + cellW * 0.5f, targetY + cellH * 0.5f);

                    if (assemble < 1f)
                    {
                        float ease = 1f - Mathf.Pow(1f - assemble, 3f);
                        Vector2 spawnPos = Vector2.Lerp(vortexCenter, targetCenter, 0.25f)
                            + new Vector2(Mathf.Cos(NaniteConsoleUI.CellScatterAngle[idx]), Mathf.Sin(NaniteConsoleUI.CellScatterAngle[idx])) * 18f;
                        Vector2 curPos = Vector2.Lerp(spawnPos, targetCenter, ease);

                        float scale = Mathf.Lerp(0.42f, 1.02f, ease);
                        float w = cellW * scale;
                        float h = cellH * scale;
                        float lockFlash = Mathf.Clamp01(1f - Mathf.Abs(assemble - 0.90f) * 9f);
                        Color flyColor = Color.Lerp(GrayMechDrydockTabStyle.AuxiliaryColor, GrayMechDrydockTabStyle.HullAccentColor, lockFlash);
                        flyColor.a = assemble * masterAlpha;

                        GUI.color = flyColor;
                        GUI.DrawTextureWithTexCoords(new Rect(curPos.x - w * 0.5f, curPos.y - h * 0.5f, w, h), icon, uvRect);
                        continue;
                    }

                    float matFactor = Mathf.Clamp01((condenseScan * 1.18f - cellNormY) / 0.18f);
                    Color cellColor = Color.Lerp(latticeTeal, baseColor, matFactor);
                    float cellAlpha = Mathf.Lerp(0.70f, 1f, matFactor) * masterAlpha;

                    Rect drawRect;
                    if (dissolve > 0.001f)
                    {
                        float disperse = dissolve * dissolve * 42f * NaniteConsoleUI.CellScatterDist[idx];
                        float ang = NaniteConsoleUI.CellScatterAngle[idx] + dissolve * 1.8f;
                        Vector2 dispersed = targetCenter + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * disperse;
                        float shrink = Mathf.Lerp(1f, 0.45f, dissolve);
                        float dw = cellW * shrink;
                        float dh = cellH * shrink;
                        drawRect = new Rect(dispersed.x - dw * 0.5f, dispersed.y - dh * 0.5f, dw, dh);
                        cellColor = Color.Lerp(cellColor, GrayMechDrydockTabStyle.AuxiliaryColor, dissolve * 0.8f);
                    }
                    else
                    {
                        drawRect = new Rect(targetX, targetY, cellW + 0.35f, cellH + 0.35f);
                    }

                    cellColor.a = cellAlpha;
                    GUI.color = cellColor;
                    GUI.DrawTextureWithTexCoords(drawRect, icon, uvRect);
                }
            }

            GUI.color = savedColor;
        }

        private static string GetPhaseKey(float t)
        {
            if (t < 0.34f)
            {
                return "GR_NaniteReconfigurator_PhaseDeconstruct";
            }

            if (t < 0.52f)
            {
                return "GR_NaniteReconfigurator_PhaseStream";
            }

            if (t < 0.80f)
            {
                return "GR_NaniteReconfigurator_PhaseCondense";
            }

            if (t < 0.92f)
            {
                return "GR_NaniteReconfigurator_PhaseOutput";
            }

            return "GR_NaniteReconfigurator_PhaseReset";
        }

        private static List<ThingDef> AllMaterials
        {
            get
            {
                if (allMaterials != null)
                {
                    return allMaterials;
                }

                allMaterials = new List<ThingDef>();
                foreach (ThingDef thingDef in DefDatabase<ThingDef>.AllDefs)
                {
                    if (Building_NaniteReconfigurator.HasMetallicStuffCategory(thingDef))
                    {
                        allMaterials.Add(thingDef);
                    }
                }

                allMaterials.Sort((left, right) =>
                    string.Compare(left.LabelCap.RawText, right.LabelCap.RawText, StringComparison.OrdinalIgnoreCase));
                return allMaterials;
            }
        }
    }
}
