using System;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs
{
    /// <summary>
    /// 纳米变形器与纳米重塑台共享的铁灰 × 科技蓝科幻 UI 绘制组件与微粒组装辅助。
    /// </summary>
    internal static class NaniteConsoleUI
    {
        internal static readonly Vector2 TabSize = new Vector2(1000f, 660f);
        internal const float Margin = 10f;
        internal const float TopBarHeight = 86f;
        internal const float ColumnGap = 10f;
        internal const float SideColumnWidth = 290f;
        internal const float PreviewHeight = 290f;
        internal const float CloseButtonReserveRight = 24f;

        internal const int AssemblyGridSize = 10;
        internal const int AssemblyCellCount = AssemblyGridSize * AssemblyGridSize;
        internal const float PreviewCycleSeconds = 6.5f;

        // 铁灰 × 科技蓝科幻调色板（贴合 GrayRace Mod 整体视觉）
        internal static readonly Color BgOuter = new Color(0.05f, 0.07f, 0.09f, 0.98f);
        internal static readonly Color PanelBg = new Color(0.09f, 0.12f, 0.15f, 0.96f);
        internal static readonly Color PanelBgAlt = new Color(0.11f, 0.15f, 0.19f, 0.96f);
        internal static readonly Color ChamberBg = new Color(0.04f, 0.06f, 0.08f, 0.98f);
        internal static readonly Color SlotDark = new Color(0.06f, 0.08f, 0.11f, 0.96f);
        internal static readonly Color IronBorder = new Color(0.25f, 0.32f, 0.38f, 0.95f);
        internal static readonly Color IronBorderSoft = new Color(0.20f, 0.27f, 0.33f, 0.68f);

        internal static readonly Color TechBlue = new Color(0.28f, 0.76f, 1.00f, 1.00f);
        internal static readonly Color NaniteCyan = new Color(0.45f, 0.90f, 1.00f, 1.00f);
        internal static readonly Color NaniteCore = new Color(0.80f, 0.96f, 1.00f, 1.00f);
        internal static readonly Color IronParticle = new Color(0.56f, 0.64f, 0.71f, 1.00f);
        internal static readonly Color ReadyTeal = new Color(0.32f, 0.85f, 0.78f, 1.00f);
        internal static readonly Color PluginViolet = new Color(0.64f, 0.56f, 1.00f, 1.00f);
        internal static readonly Color AlertRed = new Color(0.94f, 0.38f, 0.36f, 1.00f);
        internal static readonly Color WarnAmber = new Color(0.95f, 0.72f, 0.30f, 1.00f);
        internal static readonly Color TextPrimary = new Color(0.90f, 0.95f, 0.99f, 1.00f);
        internal static readonly Color TextMuted = new Color(0.58f, 0.67f, 0.75f, 1.00f);

        internal static readonly float[] CellOrder = new float[AssemblyCellCount];
        internal static readonly float[] CellScatterAngle = new float[AssemblyCellCount];
        internal static readonly float[] CellScatterCos = new float[AssemblyCellCount];
        internal static readonly float[] CellScatterSin = new float[AssemblyCellCount];
        internal static readonly float[] CellScatterDist = new float[AssemblyCellCount];
        internal static readonly float[] CellPeelStart = new float[AssemblyCellCount];
        internal static readonly float[] CellCondenseStart = new float[AssemblyCellCount];
        internal static readonly float[] CellAssembleStart = new float[AssemblyCellCount];
        internal static readonly Rect[] CellUvRects = new Rect[AssemblyCellCount];
        internal static readonly int[] CellEmitterIndex = new int[AssemblyCellCount];
        private static bool assemblyTableInitialized;

        internal static void EnsureAssemblyTables()
        {
            if (assemblyTableInitialized)
            {
                return;
            }

            assemblyTableInitialized = true;
            const float uvStep = 1f / AssemblyGridSize;
            for (int gy = 0; gy < AssemblyGridSize; gy++)
            {
                float normTop = (gy + 0.5f) / AssemblyGridSize;
                float normY = 1f - normTop;
                float uvV = 1f - (float)(gy + 1) / AssemblyGridSize;
                for (int gx = 0; gx < AssemblyGridSize; gx++)
                {
                    int idx = gy * AssemblyGridSize + gx;
                    float dx = (gx + 0.5f) / AssemblyGridSize - 0.5f;
                    float dy = normTop - 0.5f;
                    float radial = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / 0.7071f);
                    float hash = DeterministicHash(gx, gy);

                    float cellOrder = Mathf.Clamp01(normY * 0.52f + radial * 0.24f + hash * 0.24f);
                    float scatterAngle = Mathf.Atan2(dy, dx) + (hash - 0.5f) * 1.9f;

                    CellOrder[idx] = cellOrder;
                    CellScatterAngle[idx] = scatterAngle;
                    CellScatterCos[idx] = Mathf.Cos(scatterAngle);
                    CellScatterSin[idx] = Mathf.Sin(scatterAngle);
                    CellScatterDist[idx] = 0.65f + hash * 0.55f;
                    CellPeelStart[idx] = Mathf.Clamp01(normTop * 0.56f + (1f - cellOrder) * 0.44f) * 0.34f;
                    CellCondenseStart[idx] = 0.30f + cellOrder * 0.28f;
                    CellAssembleStart[idx] = cellOrder * 0.42f;
                    CellUvRects[idx] = new Rect((float)gx / AssemblyGridSize, uvV, uvStep, uvStep);
                    CellEmitterIndex[idx] = (dy < 0f ? 0 : 2) + (dx < 0f ? 0 : 1);
                }
            }
        }

        internal static float DeterministicHash(int x, int y)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263;
                n = (n ^ (n >> 13)) * 1274126177;
                n ^= n >> 16;
                return (n & 0x7FFFFFFF) / (float)int.MaxValue;
            }
        }

        internal static Rect DrawTabBackdrop(Vector2 tabSize)
        {
            Rect fullRect = new Rect(0f, 0f, tabSize.x, tabSize.y);
            Widgets.DrawBoxSolidWithOutline(fullRect, BgOuter, IronBorder, 1);
            Widgets.DrawBoxSolid(
                new Rect(fullRect.x + 1f, fullRect.y + 1f, fullRect.width - 2f, 2f),
                new Color(TechBlue.r, TechBlue.g, TechBlue.b, 0.55f));
            return fullRect.ContractedBy(Margin);
        }

        internal static void DrawSciFiPanel(Rect rect, Color accentColor)
        {
            Widgets.DrawBoxSolidWithOutline(rect, PanelBg, IronBorder, 1);
            Widgets.DrawBoxSolid(
                new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 2f),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.75f));
        }

        internal static Rect DrawPanelHeader(
            Rect panelRect,
            string title,
            string rightSubtitle = null,
            string countBadgeText = null,
            Color? countBadgeColor = null)
        {
            Rect headerRect = new Rect(panelRect.x + 1f, panelRect.y + 3f, panelRect.width - 2f, 28f);
            Widgets.DrawBoxSolid(headerRect, PanelBgAlt);
            Widgets.DrawBoxSolid(new Rect(headerRect.x, headerRect.yMax - 1f, headerRect.width, 1f), IronBorderSoft);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteCyan;
            float rightReserve = !string.IsNullOrEmpty(rightSubtitle) ? 130f : (!string.IsNullOrEmpty(countBadgeText) ? 62f : 16f);
            Widgets.Label(
                new Rect(headerRect.x + 10f, headerRect.y, headerRect.width - rightReserve, headerRect.height),
                "<b>" + title + "</b>");

            if (!string.IsNullOrEmpty(rightSubtitle))
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = TextMuted;
                Widgets.Label(
                    new Rect(headerRect.xMax - 126f, headerRect.y, 118f, headerRect.height),
                    rightSubtitle);
            }
            else if (!string.IsNullOrEmpty(countBadgeText))
            {
                Rect countBadge = new Rect(headerRect.xMax - 44f, headerRect.y + 4f, 36f, 20f);
                DrawPillBadge(countBadge, countBadgeText, countBadgeColor ?? TechBlue);
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            return headerRect;
        }

        internal static void DrawSearchField(Rect searchRect, ref string searchQuery, string placeholder)
        {
            bool hasQuery = !string.IsNullOrEmpty(searchQuery);
            Rect fieldRect = hasQuery
                ? new Rect(searchRect.x, searchRect.y, searchRect.width - 28f, searchRect.height)
                : searchRect;
            searchQuery = DrawStyledTextField(fieldRect, searchQuery ?? string.Empty);

            if (!hasQuery)
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = new Color(TextMuted.r, TextMuted.g, TextMuted.b, 0.72f);
                Widgets.Label(
                    new Rect(fieldRect.x + 6f, fieldRect.y, fieldRect.width - 10f, fieldRect.height),
                    placeholder);
            }
            else
            {
                Rect clearSearchRect = new Rect(fieldRect.xMax + 4f, searchRect.y, 24f, searchRect.height);
                if (DrawSciFiButton(clearSearchRect, "×", IronBorder))
                {
                    searchQuery = string.Empty;
                }
            }

            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        internal static void DrawChamberBackground(
            Rect rect,
            Vector2 ringCenter,
            float baseRadius,
            float now,
            bool active)
        {
            const float gridStep = 24f;
            Color gridColor = new Color(0.20f, 0.46f, 0.62f, active ? 0.11f : 0.06f);
            for (float gx = rect.x + gridStep; gx < rect.xMax; gx += gridStep)
            {
                Widgets.DrawBoxSolid(new Rect(gx, rect.y + 1f, 1f, rect.height - 2f), gridColor);
            }

            for (float gy = rect.y + gridStep; gy < rect.yMax; gy += gridStep)
            {
                Widgets.DrawBoxSolid(new Rect(rect.x + 1f, gy, rect.width - 2f, 1f), gridColor);
            }

            DrawPolygonRing(
                ringCenter,
                baseRadius,
                24,
                now * 0.18f,
                new Color(TechBlue.r, TechBlue.g, TechBlue.b, active ? 0.28f : 0.14f),
                1f,
                dashed: false);

            DrawPolygonRing(
                ringCenter,
                baseRadius * 0.72f,
                20,
                -now * 0.34f,
                new Color(NaniteCyan.r, NaniteCyan.g, NaniteCyan.b, active ? 0.34f : 0.15f),
                1f,
                dashed: true);

            Color crosshairColor = new Color(TechBlue.r, TechBlue.g, TechBlue.b, 0.16f);
            Widgets.DrawBoxSolid(new Rect(ringCenter.x - baseRadius * 1.08f, ringCenter.y, baseRadius * 0.22f, 1f), crosshairColor);
            Widgets.DrawBoxSolid(new Rect(ringCenter.x + baseRadius * 0.86f, ringCenter.y, baseRadius * 0.22f, 1f), crosshairColor);
            Widgets.DrawBoxSolid(new Rect(ringCenter.x, ringCenter.y - baseRadius * 1.08f, 1f, baseRadius * 0.22f), crosshairColor);
            Widgets.DrawBoxSolid(new Rect(ringCenter.x, ringCenter.y + baseRadius * 0.86f, 1f, baseRadius * 0.22f), crosshairColor);
        }

        internal static void DrawStandbyNanites(Vector2 center, float maxRadius, float now)
        {
            for (int i = 0; i < 18; i++)
            {
                float angle = i * (Mathf.PI * 2f / 18f) + now * (i % 2 == 0 ? 0.25f : -0.18f);
                float radius = maxRadius * (0.45f + 0.45f * Mathf.Sin(i * 1.7f + now * 0.6f));
                float px = center.x + Mathf.Cos(angle) * radius;
                float py = center.y + Mathf.Sin(angle) * radius;
                float alpha = 0.20f + 0.22f * Mathf.Abs(Mathf.Sin(now * 2f + i));
                Color c = i % 3 == 0 ? NaniteCyan : IronParticle;
                c.a = alpha;
                Widgets.DrawBoxSolid(new Rect(px - 1f, py - 1f, 2.5f, 2.5f), c);
            }
        }

        internal static void DrawEmitterNodes(Vector2[] emitters, float time, bool activeGlow)
        {
            float activity = activeGlow ? 1f : 0.45f;
            float pulse = 0.65f + 0.35f * Mathf.Sin(time * 5.2f);
            for (int i = 0; i < emitters.Length; i++)
            {
                Vector2 p = emitters[i];
                Widgets.DrawBoxSolidWithOutline(
                    new Rect(p.x - 4f, p.y - 4f, 8f, 8f),
                    new Color(TechBlue.r, TechBlue.g, TechBlue.b, 0.25f * activity),
                    new Color(NaniteCyan.r, NaniteCyan.g, NaniteCyan.b, 0.85f * activity * pulse),
                    1);
                Widgets.DrawBoxSolid(
                    new Rect(p.x - 1.5f, p.y - 1.5f, 3f, 3f),
                    new Color(NaniteCore.r, NaniteCore.g, NaniteCore.b, activity * pulse));
            }
        }

        internal static void DrawSentinelOrbit(Rect iconRect, float time, float masterAlpha, int count = 8)
        {
            Vector2 iconCenter = iconRect.center;
            float orbitRadius = Mathf.Max(iconRect.width, iconRect.height) * 0.56f;
            for (int s = 0; s < count; s++)
            {
                float ang = s * (Mathf.PI * 2f / count) + time * 1.15f;
                float r = orbitRadius + Mathf.Sin(time * 3.5f + s * 1.4f) * 4f;
                float sx = iconCenter.x + Mathf.Cos(ang) * r;
                float sy = iconCenter.y + Mathf.Sin(ang) * r;
                float sa = (0.45f + 0.45f * Mathf.Abs(Mathf.Sin(time * 5f + s))) * masterAlpha;
                Widgets.DrawBoxSolid(
                    new Rect(sx - 1.5f, sy - 1.5f, 3f, 3f),
                    new Color(NaniteCyan.r, NaniteCyan.g, NaniteCyan.b, sa));
            }
        }

        internal static void DrawCornerBrackets(Rect rect, Color color, float length)
        {
            Color c = new Color(color.r, color.g, color.b, 0.85f);
            const float t = 2f;
            const float inset = 2f;

            Widgets.DrawBoxSolid(new Rect(rect.x + inset, rect.y + inset, length, t), c);
            Widgets.DrawBoxSolid(new Rect(rect.x + inset, rect.y + inset, t, length), c);

            Widgets.DrawBoxSolid(new Rect(rect.xMax - inset - length, rect.y + inset, length, t), c);
            Widgets.DrawBoxSolid(new Rect(rect.xMax - inset - t, rect.y + inset, t, length), c);

            Widgets.DrawBoxSolid(new Rect(rect.x + inset, rect.yMax - inset - t, length, t), c);
            Widgets.DrawBoxSolid(new Rect(rect.x + inset, rect.yMax - inset - length, t, length), c);

            Widgets.DrawBoxSolid(new Rect(rect.xMax - inset - length, rect.yMax - inset - t, length, t), c);
            Widgets.DrawBoxSolid(new Rect(rect.xMax - inset - t, rect.yMax - inset - length, t, length), c);
        }

        internal static void DrawPolygonRing(
            Vector2 center,
            float radius,
            int segments,
            float rotation,
            Color color,
            float thickness,
            bool dashed)
        {
            if (segments <= 0)
            {
                return;
            }

            float step = Mathf.PI * 2f / segments;
            float cosStep = Mathf.Cos(step);
            float sinStep = Mathf.Sin(step);
            float cosA = Mathf.Cos(rotation);
            float sinA = Mathf.Sin(rotation);
            Vector2 p0 = new Vector2(center.x + cosA * radius, center.y + sinA * radius);

            for (int i = 0; i < segments; i++)
            {
                float nextCos = cosA * cosStep - sinA * sinStep;
                float nextSin = sinA * cosStep + cosA * sinStep;
                Vector2 p1 = new Vector2(center.x + nextCos * radius, center.y + nextSin * radius);

                if (!dashed || (i & 1) == 0)
                {
                    Widgets.DrawLine(p0, p1, color, thickness);
                }

                cosA = nextCos;
                sinA = nextSin;
                p0 = p1;
            }
        }

        internal static void DrawPillBadge(Rect rect, string label, Color accent)
        {
            Widgets.DrawBoxSolidWithOutline(
                rect,
                new Color(accent.r, accent.g, accent.b, 0.16f),
                new Color(accent.r, accent.g, accent.b, 0.85f),
                1);

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.WordWrap = false;
            GUI.color = TextPrimary;
            Widgets.Label(new Rect(rect.x + 3f, rect.y, rect.width - 6f, rect.height),
                (label ?? string.Empty).Truncate(rect.width - 6f));

            GUI.color = oldColor;
            Text.WordWrap = oldWrap;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
        }

        internal static void DrawSegmentedGauge(
            Rect rect,
            float fillRatio,
            Color baseFill,
            Color highlightFill,
            bool activePulse,
            string overlayLabel)
        {
            float ratio = Mathf.Clamp01(fillRatio);
            Widgets.DrawBoxSolidWithOutline(rect, SlotDark, IronBorderSoft, 1);

            Rect inner = rect.ContractedBy(2f);
            if (ratio > 0.001f)
            {
                float fillW = inner.width * ratio;
                Rect fillRect = new Rect(inner.x, inner.y, fillW, inner.height);
                Widgets.DrawBoxSolid(fillRect, new Color(baseFill.r, baseFill.g, baseFill.b, 0.72f));
                Widgets.DrawBoxSolid(
                    new Rect(fillRect.x, fillRect.y, fillRect.width, Mathf.Max(2f, fillRect.height * 0.28f)),
                    new Color(highlightFill.r, highlightFill.g, highlightFill.b, 0.65f));

                if (activePulse && fillW > 12f)
                {
                    float pulseX = fillRect.x + Mathf.Repeat(Time.realtimeSinceStartup * 0.55f, 1f) * (fillW - 10f);
                    Widgets.DrawBoxSolid(
                        new Rect(pulseX, fillRect.y, 10f, fillRect.height),
                        new Color(NaniteCore.r, NaniteCore.g, NaniteCore.b, 0.35f));
                }

                Widgets.DrawBoxSolid(
                    new Rect(fillRect.xMax - 2f, fillRect.y, 2f, fillRect.height),
                    NaniteCore);
            }

            for (int tick = 1; tick <= 3; tick++)
            {
                float tx = inner.x + inner.width * (tick * 0.25f);
                Widgets.DrawBoxSolid(
                    new Rect(tx, inner.y, 1f, inner.height),
                    new Color(0.04f, 0.06f, 0.08f, 0.55f));
            }

            if (!string.IsNullOrEmpty(overlayLabel))
            {
                TextAnchor oldAnchor = Text.Anchor;
                GameFont oldFont = Text.Font;
                Color oldColor = GUI.color;
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = NaniteCore;
                Widgets.Label(rect, overlayLabel);
                GUI.color = oldColor;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
            }
        }

        internal static string DrawStyledTextField(Rect rect, string value)
        {
            bool hovered = Mouse.IsOver(rect);
            Widgets.DrawBoxSolidWithOutline(
                rect,
                ChamberBg,
                hovered ? TechBlue : IronBorder,
                1);
            return Widgets.TextField(rect.ContractedBy(1f), value ?? string.Empty);
        }

        internal static bool DrawSciFiButton(
            Rect rect,
            string label,
            Color accent,
            bool enabled = true,
            bool primary = false,
            bool playClickSound = true,
            bool allowClickWhenDisabled = false)
        {
            bool hovered = (enabled || allowClickWhenDisabled) && Mouse.IsOver(rect);
            Color fill = !enabled
                ? new Color(0.09f, 0.11f, 0.13f, hovered ? 0.95f : 0.85f)
                : (primary
                    ? new Color(accent.r, accent.g, accent.b, hovered ? 0.30f : 0.20f)
                    : new Color(accent.r, accent.g, accent.b, hovered ? 0.20f : 0.10f));
            Color outline = !enabled
                ? (hovered ? IronBorder : IronBorderSoft)
                : (hovered ? NaniteCore : new Color(accent.r, accent.g, accent.b, 0.85f));

            Widgets.DrawBoxSolidWithOutline(rect, fill, outline, 1);
            if (enabled && primary)
            {
                Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 2f), accent);
            }

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.WordWrap = false;
            GUI.color = enabled ? (hovered ? NaniteCore : TextPrimary) : TextMuted;
            Widgets.Label(new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height),
                (label ?? string.Empty).Truncate(rect.width - 8f));

            GUI.color = oldColor;
            Text.WordWrap = oldWrap;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;

            if (!Widgets.ButtonInvisible(rect))
            {
                return false;
            }

            if (enabled)
            {
                if (playClickSound)
                {
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }

                return true;
            }

            if (allowClickWhenDisabled)
            {
                return true;
            }

            SoundDefOf.ClickReject.PlayOneShotOnCamera();
            return false;
        }

        internal static void DrawTelemetryLine(Rect rect, string text, Color valueColor)
        {
            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;

            Widgets.DrawBoxSolid(new Rect(rect.x, rect.center.y - 2f, 4f, 4f), valueColor);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = valueColor;
            Widgets.Label(new Rect(rect.x + 10f, rect.y, rect.width - 10f, rect.height), text);

            GUI.color = oldColor;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
        }

        internal static void DrawPowerBadge(Rect topBarRect, ThingWithComps building, bool isAutoWorking)
        {
            CompPowerTrader powerComp = building.GetComp<CompPowerTrader>();
            if (powerComp == null)
            {
                return;
            }

            float watts = powerComp.PowerOn ? Mathf.Abs(powerComp.PowerOutput) : 0f;
            Rect powerBadge = new Rect(topBarRect.xMax - CloseButtonReserveRight - 88f, topBarRect.y + 9f, 88f, 20f);
            DrawPillBadge(
                powerBadge,
                watts.ToString("0") + " W",
                powerComp.PowerOn ? (isAutoWorking ? NaniteCyan : TechBlue) : WarnAmber);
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
                color = AlertRed;
                return;
            }

            CompPowerTrader powerComp = building.GetComp<CompPowerTrader>();
            if (powerComp != null && !powerComp.PowerOn)
            {
                label = (keyPrefix + "_StatusNoPower").Translate().ToString();
                color = WarnAmber;
                return;
            }

            if (isAutoWorking)
            {
                label = (keyPrefix + "_StatusActive").Translate().ToString();
                color = NaniteCyan;
                return;
            }

            label = (keyPrefix + "_StatusStandby").Translate().ToString();
            color = ReadyTeal;
        }

        internal static void ResolveProductTexture(ThingDef def, out Texture icon, out Color baseColor)
        {
            icon = def?.uiIcon;
            if (icon == null && def?.DrawMatSingle != null)
            {
                icon = def.DrawMatSingle.mainTexture;
            }

            baseColor = def != null ? def.uiIconColor : Color.white;
            if (baseColor.a <= 0.01f)
            {
                baseColor = Color.white;
            }
        }

        internal static Rect ComputeFittedIconRect(Vector2 center, float maxBox, Texture icon)
        {
            float w = maxBox;
            float h = maxBox;

            if (icon != null && icon.width > 0 && icon.height > 0)
            {
                float aspect = (float)icon.width / icon.height;
                if (aspect >= 1f)
                {
                    h = maxBox / aspect;
                }
                else
                {
                    w = maxBox * aspect;
                }
            }

            return new Rect(center.x - w * 0.5f, center.y - h * 0.5f, w, h);
        }

        internal static int AdjustCount(int current, int delta, int minCount)
        {
            long next = (long)current + delta;
            if (next < minCount)
            {
                return minCount;
            }

            return next > int.MaxValue ? int.MaxValue : (int)next;
        }

        internal static string FormatTicks(long ticks)
        {
            if (ticks <= 0L)
            {
                return "0";
            }

            int clamped = (int)Math.Min((long)int.MaxValue, ticks);
            return clamped.ToStringTicksToPeriod();
        }
    }
}
