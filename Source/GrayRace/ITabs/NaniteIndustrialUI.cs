using System;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs
{
    /// <summary>
    /// 纳米变形器与纳米重塑台共享的重工业建筑 UI 样式与绘制辅助，
    /// 直接沿用船坞（GrayMechDrydock）的冷青灰装甲、网格工程舱、分段键值条与 4px 顶边条卡片规范。
    /// </summary>
    internal static class NaniteIndustrialUI
    {
        internal static readonly Vector2 TabSize = new Vector2(1000f, 660f);
        internal const float Margin = 10f;
        internal const float TopBarHeight = 86f;
        internal const float ColumnGap = 10f;
        internal const float SideColumnWidth = 290f;
        internal const float PreviewHeight = 290f;
        internal const float CloseButtonReserveRight = 22f;

        internal static readonly Color FieldBg = new Color(0.05f, 0.08f, 0.09f, 0.98f);
        internal static readonly Color RowLabelBg = new Color(0.05f, 0.08f, 0.09f, 0.95f);
        internal static readonly Color RowLabelText = new Color(0.88f, 0.94f, 0.92f);
        internal static readonly Color SubTextColor = new Color(0.70f, 0.80f, 0.79f);

        private const string DesignerGridTexturePath = "UI/GrayMechDrydock/DesignerGridTile";
        private static Texture2D designerGridTexture;
        private static bool designerGridTextureInitialized;

        /// <summary>
        /// 绘制外层窗口暗青灰底框，并返回收缩后的内容区。
        /// </summary>
        internal static Rect DrawTabShell(Vector2 tabSize)
        {
            Rect fullRect = new Rect(0f, 0f, tabSize.x, tabSize.y);
            if (Event.current.type == EventType.Repaint)
            {
                Widgets.DrawBoxSolid(fullRect, GrayMechDrydockTabStyle.BgDark);
            }

            return fullRect.ContractedBy(Margin);
        }

        /// <summary>
        /// 按船坞面板规范绘制：MenusSection + BgPanel + 内框 CardFillMuted + accent 描边。
        /// 返回内框内容区域（已内缩 8px）。
        /// </summary>
        internal static Rect DrawIndustrialPanel(Rect rect, Color outlineColor)
        {
            Rect innerFrame = rect.ContractedBy(5f);
            if (Event.current.type == EventType.Repaint)
            {
                Widgets.DrawMenuSection(rect);
                Widgets.DrawBoxSolid(rect.ContractedBy(1f), GrayMechDrydockTabStyle.BgPanel);
                Widgets.DrawBoxSolidWithOutline(innerFrame, GrayMechDrydockTabStyle.CardFillMuted, outlineColor);
            }

            return innerFrame.ContractedBy(8f);
        }

        /// <summary>
        /// 船坞同款节标题：粗体主色文字 + 底部 2px 半透明下划线，可选右侧副标题或状态胶囊。
        /// </summary>
        internal static float DrawSectionHeader(
            Rect rect,
            string title,
            Color accentColor,
            string rightSubtitle = null,
            string rightPillText = null,
            Color? rightPillColor = null)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return rect.yMax;
            }

            Widgets.DrawBoxSolid(
                new Rect(rect.x, rect.yMax - 2f, rect.width, 2f),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.30f));

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.WordWrap = false;
            GUI.color = accentColor;

            float rightReserve = !string.IsNullOrEmpty(rightSubtitle) ? 120f : (!string.IsNullOrEmpty(rightPillText) ? 54f : 4f);
            Widgets.Label(
                new Rect(rect.x, rect.y, Mathf.Max(20f, rect.width - rightReserve), rect.height - 2f),
                "<b>" + title + "</b>");

            if (!string.IsNullOrEmpty(rightSubtitle))
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = SubTextColor;
                Widgets.Label(new Rect(rect.xMax - 118f, rect.y, 118f, rect.height - 2f), rightSubtitle);
            }
            else if (!string.IsNullOrEmpty(rightPillText))
            {
                Rect pillRect = new Rect(rect.xMax - 44f, rect.y + 1f, 44f, rect.height - 5f);
                DrawSingleLinePill(pillRect, rightPillText, rightPillColor ?? accentColor);
            }

            GUI.color = oldColor;
            Text.WordWrap = oldWrap;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            return rect.yMax;
        }

        /// <summary>
        /// 单行工业状态胶囊：视觉与船坞 DrawPill 一致，避免为动态数字/百分比反复测量多行文本并污染缓存。
        /// </summary>
        internal static void DrawSingleLinePill(Rect rect, string label, Color color)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            Widgets.DrawBoxSolidWithOutline(
                rect,
                new Color(color.r, color.g, color.b, 0.18f),
                new Color(color.r, color.g, color.b, 0.92f));

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Tiny;
            Text.WordWrap = false;
            GUI.color = Color.white;
            Widgets.Label(new Rect(rect.x + 4f, rect.y, Mathf.Max(4f, rect.width - 8f), rect.height), label ?? string.Empty);

            GUI.color = oldColor;
            Text.WordWrap = oldWrap;
            Text.Anchor = oldAnchor;
            Text.Font = oldFont;
        }

        /// <summary>
        /// 船坞同款双栏分体式遥测行（左侧深色标签框 + 右侧着色数值框）。
        /// </summary>
        internal static float DrawSplitInfoRow(
            Rect areaRect,
            float y,
            string label,
            string value,
            Color valueColor,
            float rowHeight = 26f)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return y + rowHeight + 4f;
            }

            const float valueGap = 8f;
            float labelWidth = Mathf.Min(124f, areaRect.width * 0.40f);
            float valueWidth = areaRect.width - labelWidth - valueGap;

            Rect labelRect = new Rect(areaRect.x, y, labelWidth, rowHeight);
            Rect valueRect = new Rect(labelRect.xMax + valueGap, y, valueWidth, rowHeight);

            Widgets.DrawBoxSolidWithOutline(
                labelRect,
                RowLabelBg,
                new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.22f));
            Widgets.DrawBoxSolidWithOutline(
                valueRect,
                FieldBg,
                new Color(valueColor.r, valueColor.g, valueColor.b, 0.45f));

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Font = GameFont.Tiny;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = RowLabelText;
            Widgets.Label(new Rect(labelRect.x + 6f, labelRect.y, labelRect.width - 12f, labelRect.height),
                (label ?? string.Empty).Truncate(labelRect.width - 12f));

            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = valueColor;
            Widgets.Label(new Rect(valueRect.x + 6f, valueRect.y, valueRect.width - 12f, valueRect.height),
                "<b>" + (value ?? string.Empty).Truncate(valueRect.width - 12f) + "</b>");

            GUI.color = oldColor;
            Text.WordWrap = oldWrap;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            return y + rowHeight + 4f;
        }

        /// <summary>
        /// 船坞同款带阴影与深槽的物品图标方砖。
        /// </summary>
        internal static void DrawThingIconTile(Rect rect, ThingDef def, Color accent)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            Rect shadowRect = rect;
            shadowRect.x += 2f;
            shadowRect.y += 2f;
            Widgets.DrawBoxSolid(shadowRect, new Color(0f, 0f, 0f, 0.26f));

            Widgets.DrawBoxSolidWithOutline(
                rect,
                new Color(accent.r, accent.g, accent.b, 0.14f),
                accent);

            Rect innerRect = rect.ContractedBy(3f);
            Widgets.DrawBoxSolid(innerRect, GrayMechDrydockTabStyle.SlotInnerColor);
            if (def != null && (def.uiIcon != null || def.DrawMatSingle?.mainTexture != null))
            {
                Widgets.ThingIcon(innerRect, def);
            }
        }

        /// <summary>
        /// 使用船坞 `DesignerGridTile` 铺设工程舱网格底板并加绘 2px HullOutline 边框。
        /// </summary>
        internal static void DrawBayBackdrop(Rect rect)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            Texture2D texture = GetDesignerGridTexture();
            if (texture == null)
            {
                Widgets.DrawBoxSolid(rect, GrayMechDrydockTabStyle.BgDark);
            }
            else
            {
                float tileWidth = texture.width;
                float tileHeight = texture.height;

                for (float y = rect.y; y < rect.yMax; y += tileHeight)
                {
                    for (float x = rect.x; x < rect.xMax; x += tileWidth)
                    {
                        float width = Mathf.Min(tileWidth, rect.xMax - x);
                        float height = Mathf.Min(tileHeight, rect.yMax - y);
                        if (width <= 0f || height <= 0f)
                        {
                            continue;
                        }

                        GUI.DrawTextureWithTexCoords(
                            new Rect(x, y, width, height),
                            texture,
                            new Rect(0f, 0f, width / tileWidth, height / tileHeight));
                    }
                }
            }

            Widgets.DrawBoxSolidWithOutline(rect, new Color(0f, 0f, 0f, 0.18f), GrayMechDrydockTabStyle.HullOutline, 2);
        }

        /// <summary>
        /// 船坞深色输入框（匹配 GrayMechDrydockFocusPanel.DrawDesignNameField）。
        /// </summary>
        internal static string DrawIndustrialTextField(Rect rect, string value, Color? outlineColor = null)
        {
            if (Event.current.type == EventType.Repaint)
            {
                Color border = outlineColor ?? new Color(GrayMechDrydockTabStyle.HullOutline.r, GrayMechDrydockTabStyle.HullOutline.g, GrayMechDrydockTabStyle.HullOutline.b, 0.45f);
                Widgets.DrawBoxSolidWithOutline(rect, FieldBg, border);
            }

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.white;
            string result = Widgets.TextField(rect.ContractedBy(2f), value ?? string.Empty);
            GUI.color = oldColor;
            Text.Anchor = oldAnchor;
            Text.Font = oldFont;
            return result;
        }

        /// <summary>
        /// 搜索框 + 占位提示 + 清空按钮。
        /// </summary>
        internal static void DrawSearchBox(Rect searchRect, ref string searchQuery, string placeholder)
        {
            bool hasQuery = !string.IsNullOrEmpty(searchQuery);
            Rect fieldRect = hasQuery
                ? new Rect(searchRect.x, searchRect.y, searchRect.width - 28f, searchRect.height)
                : searchRect;
            searchQuery = DrawIndustrialTextField(fieldRect, searchQuery ?? string.Empty);

            if (!hasQuery)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    TextAnchor oldAnchor = Text.Anchor;
                    GameFont oldFont = Text.Font;
                    Color oldColor = GUI.color;
                    Text.Font = GameFont.Tiny;
                    Text.Anchor = TextAnchor.MiddleLeft;
                    GUI.color = new Color(SubTextColor.r, SubTextColor.g, SubTextColor.b, 0.65f);
                    Widgets.Label(new Rect(fieldRect.x + 6f, fieldRect.y, fieldRect.width - 10f, fieldRect.height), placeholder);
                    GUI.color = oldColor;
                    Text.Font = oldFont;
                    Text.Anchor = oldAnchor;
                }
            }
            else
            {
                Rect clearRect = new Rect(fieldRect.xMax + 4f, searchRect.y, 24f, searchRect.height);
                if (DrawFlatButton(clearRect, "×", GrayMechDrydockTabStyle.HullOutline))
                {
                    searchQuery = string.Empty;
                }
            }
        }

        /// <summary>
        /// Windows 8/10 / 彩虹六号围攻风格扁平战术按钮：
        /// 无倒角无木纹纯色块、高对比悬停翻转与按压反馈、左侧（窄按钮为底边）战术识别条。
        /// </summary>
        internal static bool DrawFlatButton(
            Rect rect,
            string label,
            Color? accentOverride = null,
            bool enabled = true,
            bool primary = false,
            bool playClickSound = true)
        {
            if (Event.current.type == EventType.Repaint)
            {
                Color accent = accentOverride ?? GrayMechDrydockTabStyle.AuxiliaryColor;
                bool hovered = enabled && Mouse.IsOver(rect);
                bool pressed = hovered && Input.GetMouseButton(0);

                Color fill;
                Color border;
                if (!enabled)
                {
                    fill = new Color(0.06f, 0.08f, 0.09f, 0.88f);
                    border = new Color(0.18f, 0.24f, 0.25f, 0.55f);
                }
                else if (primary)
                {
                    float mult = pressed ? 0.38f : (hovered ? 0.62f : 0.46f);
                    fill = new Color(accent.r * mult, accent.g * mult, accent.b * mult, 0.98f);
                    border = hovered
                        ? GrayMechDrydockTabStyle.HullAccentColor
                        : new Color(accent.r, accent.g, accent.b, 0.90f);
                }
                else
                {
                    fill = pressed
                        ? new Color(0.05f, 0.07f, 0.08f, 1.00f)
                        : (hovered
                            ? new Color(0.14f, 0.21f, 0.22f, 1.00f)
                            : new Color(0.09f, 0.13f, 0.14f, 0.98f));
                    border = hovered
                        ? accent
                        : new Color(0.22f, 0.31f, 0.33f, 0.88f);
                }

                Widgets.DrawBoxSolidWithOutline(rect, fill, border, 1);

                if (enabled)
                {
                    Color stripColor = primary
                        ? (hovered ? Color.white : GrayMechDrydockTabStyle.HullAccentColor)
                        : (hovered ? accent : new Color(accent.r, accent.g, accent.b, 0.55f));

                    if (rect.width <= 40f)
                    {
                        Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.yMax - 2f, rect.width - 2f, 2f), stripColor);
                    }
                    else
                    {
                        float stripW = primary ? 3f : 2f;
                        Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, stripW, rect.height - 2f), stripColor);
                    }
                }

                TextAnchor oldAnchor = Text.Anchor;
                GameFont oldFont = Text.Font;
                Color oldColor = GUI.color;
                bool oldWrap = Text.WordWrap;

                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.WordWrap = false;
                GUI.color = !enabled
                    ? new Color(0.42f, 0.50f, 0.50f)
                    : (primary
                        ? new Color(0.95f, 0.99f, 0.98f)
                        : (hovered ? Color.white : RowLabelText));

                float pad = rect.width <= 40f ? 2f : 6f;
                float textWidth = Mathf.Max(4f, rect.width - pad * 2f);
                string rawLabel = label ?? string.Empty;
                string displayLabel = primary ? "<b>" + rawLabel.Truncate(textWidth) + "</b>" : rawLabel.Truncate(textWidth);
                Widgets.Label(
                    new Rect(rect.x + pad, rect.y, textWidth, rect.height),
                    displayLabel);

                GUI.color = oldColor;
                Text.WordWrap = oldWrap;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
            }

            if (!Widgets.ButtonInvisible(rect))
            {
                return false;
            }

            if (!enabled)
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                return false;
            }

            if (playClickSound)
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            return true;
        }

        /// <summary>
        /// 船坞同款分段进度/存储量表（SlotInnerColor 深槽 + 4 格刻度 + HullOutline/EngineColor 填充）。
        /// </summary>
        internal static void DrawIndustrialGauge(
            Rect rect,
            float fillRatio,
            Color barColor,
            Color sheenColor,
            bool activePulse,
            string overlayLabel)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            float ratio = Mathf.Clamp01(fillRatio);
            Widgets.DrawBoxSolidWithOutline(rect, GrayMechDrydockTabStyle.SlotInnerColor, new Color(barColor.r, barColor.g, barColor.b, 0.55f));

            Rect inner = rect.ContractedBy(2f);
            if (ratio > 0.001f)
            {
                float fillW = inner.width * ratio;
                Rect fillRect = new Rect(inner.x, inner.y, fillW, inner.height);
                Widgets.DrawBoxSolid(fillRect, new Color(barColor.r, barColor.g, barColor.b, 0.68f));
                Widgets.DrawBoxSolid(
                    new Rect(fillRect.x, fillRect.y, fillRect.width, Mathf.Max(2f, fillRect.height * 0.25f)),
                    new Color(sheenColor.r, sheenColor.g, sheenColor.b, 0.55f));

                if (activePulse && fillW > 12f)
                {
                    float pulseX = fillRect.x + Mathf.Repeat(Time.realtimeSinceStartup * 0.5f, 1f) * (fillW - 10f);
                    Widgets.DrawBoxSolid(
                        new Rect(pulseX, fillRect.y, 10f, fillRect.height),
                        new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.35f));
                }

                Widgets.DrawBoxSolid(
                    new Rect(fillRect.xMax - 2f, fillRect.y, 2f, fillRect.height),
                    GrayMechDrydockTabStyle.HullAccentColor);
            }

            for (int tick = 1; tick <= 3; tick++)
            {
                float tx = inner.x + inner.width * (tick * 0.25f);
                Widgets.DrawBoxSolid(new Rect(tx, inner.y, 1f, inner.height), new Color(0.03f, 0.05f, 0.06f, 0.65f));
            }

            if (!string.IsNullOrEmpty(overlayLabel))
            {
                TextAnchor oldAnchor = Text.Anchor;
                GameFont oldFont = Text.Font;
                Color oldColor = GUI.color;
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = RowLabelText;
                Widgets.Label(rect, "<b>" + overlayLabel + "</b>");
                GUI.color = oldColor;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
            }
        }

        internal static void DrawPowerPill(Rect topInnerRect, ThingWithComps building, bool isAutoWorking)
        {
            if (Event.current.type != EventType.Repaint || building == null)
            {
                return;
            }

            DrawPowerPill(topInnerRect, building.GetComp<CompPowerTrader>(), isAutoWorking);
        }

        internal static void DrawPowerPill(
            Rect topInnerRect,
            CompPowerTrader powerComp,
            bool isAutoWorking,
            string cachedWattsLabel = null)
        {
            if (Event.current.type != EventType.Repaint || powerComp == null)
            {
                return;
            }

            Color pillColor = !powerComp.PowerOn
                ? GrayMechDrydockTabStyle.SelectedColor
                : (isAutoWorking ? GrayMechDrydockTabStyle.EngineColor : GrayMechDrydockTabStyle.AuxiliaryColor);
            Rect pillRect = new Rect(topInnerRect.xMax - CloseButtonReserveRight - 86f, topInnerRect.y, 86f, 22f);
            string label = cachedWattsLabel ?? ((powerComp.PowerOn ? Mathf.Abs(powerComp.PowerOutput) : 0f).ToString("0") + " W");
            DrawSingleLinePill(pillRect, label, pillColor);
        }

        internal static void GetMachineStatus(
            ThingWithComps building,
            bool isAutoWorking,
            string keyPrefix,
            out string label,
            out Color color)
        {
            CompBreakdownable breakdownComp = building.GetComp<CompBreakdownable>();
            if (breakdownComp != null && breakdownComp.BrokenDown)
            {
                label = (keyPrefix + "_StatusBroken").Translate().ToString();
                color = GrayMechDrydockTabStyle.LockedColor;
                return;
            }

            CompPowerTrader powerComp = building.GetComp<CompPowerTrader>();
            if (powerComp != null && !powerComp.PowerOn)
            {
                label = (keyPrefix + "_StatusNoPower").Translate().ToString();
                color = GrayMechDrydockTabStyle.SelectedColor;
                return;
            }

            if (isAutoWorking)
            {
                label = (keyPrefix + "_StatusActive").Translate().ToString();
                color = GrayMechDrydockTabStyle.EngineColor;
                return;
            }

            label = (keyPrefix + "_StatusStandby").Translate().ToString();
            color = GrayMechDrydockTabStyle.ReadyColor;
        }

        internal static void GetMachineStatus(
            CompPowerTrader powerComp,
            CompBreakdownable breakdownComp,
            bool isAutoWorking,
            string brokenLabel,
            string noPowerLabel,
            string activeLabel,
            string standbyLabel,
            out string label,
            out Color color)
        {
            if (breakdownComp != null && breakdownComp.BrokenDown)
            {
                label = brokenLabel;
                color = GrayMechDrydockTabStyle.LockedColor;
                return;
            }

            if (powerComp != null && !powerComp.PowerOn)
            {
                label = noPowerLabel;
                color = GrayMechDrydockTabStyle.SelectedColor;
                return;
            }

            if (isAutoWorking)
            {
                label = activeLabel;
                color = GrayMechDrydockTabStyle.EngineColor;
                return;
            }

            label = standbyLabel;
            color = GrayMechDrydockTabStyle.ReadyColor;
        }

        private static Texture2D GetDesignerGridTexture()
        {
            if (designerGridTextureInitialized)
            {
                return designerGridTexture;
            }

            designerGridTextureInitialized = true;
            designerGridTexture = ContentFinder<Texture2D>.Get(DesignerGridTexturePath, false);
            if (designerGridTexture == BaseContent.BadTex)
            {
                designerGridTexture = null;
            }

            return designerGridTexture;
        }
    }
}
