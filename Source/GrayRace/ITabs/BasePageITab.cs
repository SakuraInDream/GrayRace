using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs;

public abstract class BasePageITab
{
    public abstract string PageLabel { get; }
    protected Pawn pawn;
    protected Vector2 scrollPosition = Vector2.zero;

    public const float LeftPanelWidth = 224f;
    public const float Margin = 10f;
    public const float RowHeight = 34f;

    public virtual void Initialize(Pawn vPawn)
    {
        pawn = vPawn;
        OnPawnChanged();
    }

    /// <summary>
    /// 重置页面数据，在切换角色时调用
    /// </summary>
    public abstract void OnPawnChanged();

    /// <summary>
    /// 绘制顶部栏右侧页面专属遥测徽章
    /// </summary>
    public virtual void DrawTopTelemetry(Rect rect)
    {
    }

    /// <summary>
    /// 绘制左侧部位列表
    /// </summary>
    public abstract void DrawPartList(Rect rect);

    /// <summary>
    /// 绘制右侧详情面板
    /// </summary>
    public abstract void DrawDetailPanel(Rect rect);

    /// <summary>
    /// 获取页面标题
    /// </summary>
    public abstract string GetPageTitle();

    /// <summary>
    /// 绘制铁灰 × 科技蓝科幻风格的左侧身体部位列表
    /// </summary>
    protected void DrawSciFiPartList(
        Rect rect,
        string headerTitle,
        List<BodyPartRecord> parts,
        BodyPartRecord selectedPart,
        Action<BodyPartRecord> onSelectPart,
        Action<Rect, BodyPartRecord, bool> drawRowContent)
    {
        NaniteConsoleUI.DrawSciFiPanel(rect, NaniteConsoleUI.TechBlue);
        Rect headerRect = NaniteConsoleUI.DrawPanelHeader(
            rect,
            headerTitle,
            countBadgeText: parts.Count.ToString(),
            countBadgeColor: parts.Count > 0 ? NaniteConsoleUI.TechBlue : NaniteConsoleUI.IronBorder);

        Rect scrollOuter = new Rect(rect.x + 6f, headerRect.yMax + 8f, rect.width - 12f, rect.yMax - headerRect.yMax - 14f);
        if (parts.Count == 0)
        {
            Rect emptyRect = new Rect(scrollOuter.x, scrollOuter.y, scrollOuter.width, 64f);
            Widgets.DrawBoxSolidWithOutline(emptyRect, NaniteConsoleUI.SlotDark, NaniteConsoleUI.IronBorderSoft, 1);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = NaniteConsoleUI.TextMuted;
            Widgets.Label(emptyRect, "无可用部位");
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return;
        }

        float totalHeight = parts.Count * (RowHeight + 2f);
        float viewWidth = totalHeight > scrollOuter.height ? scrollOuter.width - 16f : scrollOuter.width;
        Rect viewRect = new Rect(0f, 0f, viewWidth, totalHeight);
        Widgets.BeginScrollView(scrollOuter, ref scrollPosition, viewRect);

        float y = 0f;
        for (int i = 0; i < parts.Count; i++)
        {
            BodyPartRecord part = parts[i];
            Rect rowRect = new Rect(0f, y, viewWidth, RowHeight);
            bool selected = selectedPart == part;
            bool hovered = Mouse.IsOver(rowRect);

            Color fill = selected
                ? new Color(NaniteConsoleUI.TechBlue.r, NaniteConsoleUI.TechBlue.g, NaniteConsoleUI.TechBlue.b, 0.16f)
                : (hovered
                    ? new Color(NaniteConsoleUI.TechBlue.r, NaniteConsoleUI.TechBlue.g, NaniteConsoleUI.TechBlue.b, 0.08f)
                    : (i % 2 == 0 ? NaniteConsoleUI.SlotDark : new Color(0.08f, 0.11f, 0.14f, 0.92f)));
            Color outline = selected
                ? NaniteConsoleUI.TechBlue
                : (hovered
                    ? new Color(NaniteConsoleUI.TechBlue.r, NaniteConsoleUI.TechBlue.g, NaniteConsoleUI.TechBlue.b, 0.55f)
                    : new Color(NaniteConsoleUI.IronBorderSoft.r, NaniteConsoleUI.IronBorderSoft.g, NaniteConsoleUI.IronBorderSoft.b, 0.35f));

            Widgets.DrawBoxSolidWithOutline(rowRect, fill, outline, 1);
            if (selected)
            {
                Widgets.DrawBoxSolid(new Rect(rowRect.x + 1f, rowRect.y + 1f, 3f, rowRect.height - 2f), NaniteConsoleUI.NaniteCyan);
            }

            drawRowContent?.Invoke(rowRect, part, selected);

            if (Widgets.ButtonInvisible(rowRect))
            {
                onSelectPart?.Invoke(part);
                SoundDefOf.Click.PlayOneShotOnCamera();
            }

            y += RowHeight + 2f;
        }

        Widgets.EndScrollView();
    }

    /// <summary>
    /// 绘制通用的部位列表UI（兼容子类调用）
    /// </summary>
    protected void DrawPartListGeneric(Rect rect, List<BodyPartRecord> parts, BodyPartRecord selectedPart, Action<BodyPartRecord> onSelectPart, Func<BodyPartRecord, string> getLabel, Func<BodyPartRecord, Color> getLabelColor)
    {
        DrawSciFiPartList(
            rect,
            GetPageTitle(),
            parts,
            selectedPart,
            onSelectPart,
            (rowRect, part, _) =>
            {
                string label = getLabel?.Invoke(part) ?? part.LabelCap;
                Color labelColor = getLabelColor?.Invoke(part) ?? NaniteConsoleUI.TextPrimary;

                Rect textRect = new Rect(rowRect.x + 8f, rowRect.y, rowRect.width - 14f, rowRect.height);
                GUI.color = labelColor;
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.WordWrap = false;
                Widgets.Label(textRect, label.Truncate(textRect.width));
                Text.WordWrap = true;
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            });
    }

    /// <summary>
    /// 获取可显示的身体部位列表（过滤掉手指脚趾等琐碎部位）
    /// </summary>
    protected List<BodyPartRecord> GetDisplayableBodyParts()
    {
        List<BodyPartRecord> result = new List<BodyPartRecord>();

        foreach (BodyPartRecord part in pawn.RaceProps.body.AllParts)
        {
            if (IsPartDisplayable(part))
            {
                result.Add(part);
            }
        }

        return result;
    }

    /// <summary>
    /// 判断部位是否应该在UI中显示
    /// </summary>
    private bool IsPartDisplayable(BodyPartRecord part)
    {
        if (part.def.tags.Contains(BodyPartTagDefOf.ManipulationLimbDigit)) return false;
        if (part.def.tags.Contains(BodyPartTagDefOf.MovingLimbDigit)) return false;
        if (part.def.defName.ToLower().Contains("rib")) return false;
        if (part.def.defName.ToLower().Contains("clavicle")) return false;

        return true;
    }
}
