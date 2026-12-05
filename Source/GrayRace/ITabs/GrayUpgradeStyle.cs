using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs
{
    /// <summary>
    /// 灰裔个人终端（Window_GrayUpgrade）专用的半透明墨绿 × 亮蓝/亮绿视觉样式与纳米侵蚀边框渲染。
    /// </summary>
    internal static class GrayUpgradeStyle
    {
        private const string PanelFrameTexturePath = "UI/GrayUpgrade/PanelFrame";
        private static Texture2D panelFrameTexture;
        private static bool panelFrameInitialized;

        // 半透明墨绿底 + 亮蓝与亮绿配色
        internal static readonly Color InkGreenSurface = new Color(0.045f, 0.145f, 0.110f, 0.68f);
        internal static readonly Color InkGreenDeep = new Color(0.030f, 0.105f, 0.080f, 0.84f);
        internal static readonly Color InkGreenPopup = new Color(0.035f, 0.125f, 0.095f, 0.96f);

        internal static readonly Color BrightBlue = new Color(0.24f, 0.88f, 1.00f, 1.00f);
        internal static readonly Color BrightGreen = new Color(0.28f, 0.96f, 0.64f, 1.00f);
        internal static readonly Color SoftInkLine = new Color(0.18f, 0.56f, 0.45f, 0.55f);
        internal static readonly Color WarnAmber = new Color(1.00f, 0.78f, 0.30f, 1.00f);
        internal static readonly Color AlertRed = new Color(1.00f, 0.42f, 0.42f, 1.00f);

        internal static readonly Color TextMain = new Color(0.90f, 0.99f, 0.96f, 1.00f);
        internal static readonly Color TextBlue = new Color(0.55f, 0.93f, 1.00f, 1.00f);
        internal static readonly Color TextGreen = new Color(0.56f, 0.98f, 0.75f, 1.00f);
        internal static readonly Color TextMuted = new Color(0.52f, 0.75f, 0.67f, 1.00f);

        /// <summary>
        /// 绘制带纳米侵蚀羽化效果的半透明墨绿外框，并在外缘叠加实时微漂浮的亮蓝/亮绿纳米微粒。
        /// </summary>
        internal static void DrawErodedWindowBackdrop(Rect inRect, float time)
        {
            Texture2D frame = GetPanelFrameTexture();
            if (frame != null)
            {
                GUI.DrawTexture(inRect, frame, ScaleMode.StretchToFill, true);
            }
            else
            {
                Widgets.DrawBoxSolidWithOutline(inRect.ContractedBy(14f), InkGreenDeep, SoftInkLine, 1);
            }

            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            // 边缘动态纳米侵蚀微粒（28 颗沿四周羽化带轻轻漂浮闪烁）
            for (int i = 0; i < 28; i++)
            {
                int side = i % 4;
                float seed = ((i * 73 + 19) % 100) / 100f;
                float drift = Mathf.Sin(time * (0.9f + (i % 3) * 0.25f) + i * 1.7f) * 6f;
                float bandOffset = 10f + ((i * 37) % 18) + drift * 0.5f;

                float px;
                float py;
                if (side == 0)
                {
                    px = Mathf.Lerp(inRect.x + 28f, inRect.xMax - 28f, seed) + drift;
                    py = inRect.y + bandOffset;
                }
                else if (side == 1)
                {
                    px = Mathf.Lerp(inRect.x + 28f, inRect.xMax - 28f, seed) - drift;
                    py = inRect.yMax - bandOffset;
                }
                else if (side == 2)
                {
                    px = inRect.x + bandOffset;
                    py = Mathf.Lerp(inRect.y + 28f, inRect.yMax - 28f, seed) + drift;
                }
                else
                {
                    px = inRect.xMax - bandOffset;
                    py = Mathf.Lerp(inRect.y + 28f, inRect.yMax - 28f, seed) - drift;
                }

                float alpha = 0.25f + 0.55f * Mathf.Abs(Mathf.Sin(time * 2.4f + i * 1.3f));
                float sz = (i % 3 == 0) ? 3.5f : 2.5f;
                Color c = (i % 2 == 0) ? BrightBlue : BrightGreen;
                c.a = alpha;
                Widgets.DrawBoxSolid(new Rect(px, py, sz, sz), c);
            }
        }

        internal static void DrawZoneFrame(Rect rect, Color borderColor)
        {
            Widgets.DrawBoxSolid(rect, InkGreenSurface);
            Widgets.DrawBoxSolidWithOutline(
                rect,
                Color.clear,
                new Color(borderColor.r, borderColor.g, borderColor.b, 0.42f),
                1);
        }

        internal static float DrawZoneHeader(Rect rect, string title, Color accentColor, string rightTag = null)
        {
            Widgets.DrawBoxSolid(
                new Rect(rect.x, rect.yMax - 1f, rect.width, 1f),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.55f));

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.WordWrap = false;
            GUI.color = accentColor;
            float reserve = string.IsNullOrEmpty(rightTag) ? 4f : 110f;
            Widgets.Label(new Rect(rect.x + 2f, rect.y, Mathf.Max(20f, rect.width - reserve), rect.height - 2f), $"<b>{title}</b>");

            if (!string.IsNullOrEmpty(rightTag))
            {
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleRight;
                GUI.color = TextMuted;
                Widgets.Label(new Rect(rect.xMax - 108f, rect.y, 106f, rect.height - 2f), rightTag);
            }

            GUI.color = oldColor;
            Text.WordWrap = oldWrap;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            return rect.yMax;
        }

        internal static void DrawPill(Rect rect, string text, Color accent)
        {
            Widgets.DrawBoxSolidWithOutline(
                rect,
                new Color(accent.r, accent.g, accent.b, 0.14f),
                new Color(accent.r, accent.g, accent.b, 0.78f),
                1);

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.WordWrap = false;
            GUI.color = TextMain;
            Widgets.Label(new Rect(rect.x + 4f, rect.y, Mathf.Max(4f, rect.width - 8f), rect.height),
                (text ?? string.Empty).Truncate(Mathf.Max(4f, rect.width - 8f)));

            GUI.color = oldColor;
            Text.WordWrap = oldWrap;
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
        }

        internal static bool DrawFlatButton(
            Rect rect,
            string label,
            Color accent,
            bool enabled = true,
            bool primary = false,
            bool playClickSound = true,
            bool allowClickWhenDisabled = false,
            GameFont font = GameFont.Small)
        {
            bool interactive = enabled || allowClickWhenDisabled;
            bool hovered = interactive && Mouse.IsOver(rect);
            bool pressed = hovered && Input.GetMouseButton(0);

            Color fill;
            Color border;
            if (!enabled)
            {
                fill = new Color(0.03f, 0.08f, 0.06f, hovered ? 0.88f : 0.75f);
                border = hovered ? SoftInkLine : new Color(0.14f, 0.34f, 0.28f, 0.45f);
            }
            else if (primary)
            {
                float mult = pressed ? 0.36f : (hovered ? 0.54f : 0.38f);
                fill = new Color(accent.r * mult, accent.g * mult, accent.b * mult, 0.94f);
                border = hovered ? TextMain : accent;
            }
            else
            {
                fill = pressed
                    ? new Color(0.03f, 0.10f, 0.08f, 0.95f)
                    : (hovered
                        ? new Color(accent.r * 0.24f, accent.g * 0.24f, accent.b * 0.24f, 0.92f)
                        : InkGreenDeep);
                border = hovered ? accent : new Color(accent.r, accent.g, accent.b, 0.55f);
            }

            Widgets.DrawBoxSolid(rect, fill);
            Widgets.DrawBoxSolidWithOutline(rect, Color.clear, border, 1);

            if (enabled)
            {
                Color strip = hovered ? TextMain : accent;
                if (rect.width <= 44f)
                {
                    Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.yMax - 2f, rect.width - 2f, 2f), strip);
                }
                else
                {
                    Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, primary ? 3f : 2f, rect.height - 2f), strip);
                }
            }

            TextAnchor oldAnchor = Text.Anchor;
            GameFont oldFont = Text.Font;
            Color oldColor = GUI.color;
            bool oldWrap = Text.WordWrap;

            Text.Font = font;
            Text.Anchor = TextAnchor.MiddleCenter;
            Text.WordWrap = false;
            GUI.color = !enabled
                ? new Color(0.45f, 0.62f, 0.56f)
                : (hovered || primary ? TextMain : accent);

            float pad = rect.width <= 44f ? 2f : 6f;
            string text = primary ? $"<b>{label}</b>" : (label ?? string.Empty);
            Widgets.Label(
                new Rect(rect.x + pad, rect.y, Mathf.Max(4f, rect.width - pad * 2f), rect.height),
                text.Truncate(Mathf.Max(4f, rect.width - pad * 2f)));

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

        internal static void DrawInkGauge(Rect rect, float ratio, Color barColor, string overlayLabel = null)
        {
            float clamped = Mathf.Clamp01(ratio);
            Widgets.DrawBoxSolidWithOutline(rect, InkGreenDeep, new Color(barColor.r, barColor.g, barColor.b, 0.55f), 1);

            Rect inner = rect.ContractedBy(2f);
            if (clamped > 0.001f)
            {
                float fillW = inner.width * clamped;
                Rect fillRect = new Rect(inner.x, inner.y, fillW, inner.height);
                Widgets.DrawBoxSolid(fillRect, new Color(barColor.r, barColor.g, barColor.b, 0.65f));
                Widgets.DrawBoxSolid(new Rect(fillRect.xMax - 2f, fillRect.y, 2f, fillRect.height), TextMain);
            }

            if (!string.IsNullOrEmpty(overlayLabel))
            {
                TextAnchor oldAnchor = Text.Anchor;
                GameFont oldFont = Text.Font;
                Color oldColor = GUI.color;
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = TextMain;
                Widgets.Label(rect, $"<b>{overlayLabel}</b>");
                GUI.color = oldColor;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
            }
        }

        private static Texture2D GetPanelFrameTexture()
        {
            if (panelFrameInitialized)
            {
                return panelFrameTexture;
            }

            panelFrameInitialized = true;
            panelFrameTexture = ContentFinder<Texture2D>.Get(PanelFrameTexturePath, false);
            if (panelFrameTexture == BaseContent.BadTex)
            {
                panelFrameTexture = null;
            }

            return panelFrameTexture;
        }
    }
}
