using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using SD.GrayRace.Defs;
using SD.GrayRace.Hediffs;
using SD.GrayRace.Modules;
using SD.GrayRace.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs;

/// <summary>
/// 机体升级页面（铁灰 × 科技蓝科幻风格）：
/// 明确区分「纳米变形」（瞬时形态重构，无材料消耗）与「硬件插件」（物理模块装配，消耗材料与工时）。
/// </summary>
public class Page_Upgrade : BasePageITab
{
    private enum UpgradeFilterMode
    {
        All,
        Transformation,
        Plugin
    }

    private bool _refreshRequested;
    private readonly List<BodyPartRecord> _upgradeableParts = new List<BodyPartRecord>();
    private readonly HashSet<BodyPartRecord> _upgradeablePartSet = new HashSet<BodyPartRecord>();
    private readonly Dictionary<BodyPartRecord, (bool hasTransform, bool hasPlugin)> _partActiveKinds =
        new Dictionary<BodyPartRecord, (bool, bool)>();
    private readonly List<GRUpgradeDef> _availableUpgradesForSelectedPart = new List<GRUpgradeDef>();
    private readonly List<GRUpgradeDef> _transformationsBuffer = new List<GRUpgradeDef>();
    private readonly List<GRUpgradeDef> _pluginsBuffer = new List<GRUpgradeDef>();

    private BodyPartRecord _selectedPart;
    private UpgradeFilterMode _filterMode = UpgradeFilterMode.All;
    private Vector2 _detailScrollPosition = Vector2.zero;
    private float _detailViewHeight;
    private bool _lastPendingInstall;
    private int _lastHediffCount = -1;

    private UpgradeModule UpgradeComp => pawn?.GetManager()?.upgradeModule;

    public override string PageLabel => "升级";

    public override string GetPageTitle() => "机体升级";

    public override void OnPawnChanged()
    {
        _upgradeableParts.Clear();
        _upgradeablePartSet.Clear();
        _partActiveKinds.Clear();
        _availableUpgradesForSelectedPart.Clear();
        _selectedPart = null;
        _detailScrollPosition = Vector2.zero;
        _detailViewHeight = 0f;

        if (pawn == null || UpgradeComp == null) return;

        RebuildUpgradeableParts();
        SetDefaultSelection();
        RefreshAvailableUpgrades();
        SyncStateSnapshot();
    }

    public override void DrawTopTelemetry(Rect rect)
    {
        if (UpgradeComp == null) return;

        if (UpgradeComp.TryGetPendingPluginInstall(out GRUpgradeDef pendingDef, out BodyPartRecord pendingPart))
        {
            float badgeWidth = Mathf.Min(rect.width, 250f);
            NaniteConsoleUI.DrawPillBadge(
                new Rect(rect.xMax - badgeWidth, rect.y, badgeWidth, rect.height),
                $"安装中: {pendingDef.LabelCap} → {pendingPart?.LabelCap}",
                NaniteConsoleUI.WarnAmber);
            return;
        }

        int transformCount = 0;
        int pluginCount = 0;
        foreach ((bool hasTransform, bool hasPlugin) entry in _partActiveKinds.Values)
        {
            if (entry.hasTransform) transformCount++;
            if (entry.hasPlugin) pluginCount++;
        }

        float plugW = 104f;
        float transW = 104f;
        Rect plugRect = new Rect(rect.xMax - plugW, rect.y, plugW, rect.height);
        Rect transRect = new Rect(plugRect.x - 6f - transW, rect.y, transW, rect.height);
        NaniteConsoleUI.DrawPillBadge(transRect, $"已变形部位: {transformCount}", NaniteConsoleUI.NaniteCyan);
        NaniteConsoleUI.DrawPillBadge(plugRect, $"已插槽部位: {pluginCount}", NaniteConsoleUI.PluginViolet);
    }

    public override void DrawPartList(Rect rect)
    {
        DrawSciFiPartList(
            rect,
            "可改造部位",
            _upgradeableParts,
            _selectedPart,
            part =>
            {
                _selectedPart = part;
                _detailScrollPosition = Vector2.zero;
                _detailViewHeight = 0f;
                RefreshAvailableUpgrades();
            },
            DrawPartListRow);
    }

    private void DrawPartListRow(Rect rowRect, BodyPartRecord part, bool selected)
    {
        _partActiveKinds.TryGetValue(part, out (bool hasTransform, bool hasPlugin) kinds);
        bool isPendingTarget = UpgradeComp != null
            && UpgradeComp.TryGetPendingPluginInstall(out _, out BodyPartRecord pendingPart)
            && pendingPart == part;

        float rightEdge = rowRect.xMax - 6f;

        if (isPendingTarget)
        {
            Rect pendingBadge = new Rect(rightEdge - 26f, rowRect.y + 7f, 26f, 20f);
            NaniteConsoleUI.DrawPillBadge(pendingBadge, "装", NaniteConsoleUI.WarnAmber);
            rightEdge = pendingBadge.x - 4f;
        }

        if (kinds.hasPlugin)
        {
            Rect plugBadge = new Rect(rightEdge - 24f, rowRect.y + 7f, 24f, 20f);
            NaniteConsoleUI.DrawPillBadge(plugBadge, "插", NaniteConsoleUI.PluginViolet);
            rightEdge = plugBadge.x - 4f;
        }

        if (kinds.hasTransform)
        {
            Rect transBadge = new Rect(rightEdge - 24f, rowRect.y + 7f, 24f, 20f);
            NaniteConsoleUI.DrawPillBadge(transBadge, "变", NaniteConsoleUI.NaniteCyan);
            rightEdge = transBadge.x - 4f;
        }

        Color dotColor = kinds.hasTransform && kinds.hasPlugin
            ? NaniteConsoleUI.ReadyTeal
            : (kinds.hasTransform
                ? NaniteConsoleUI.NaniteCyan
                : (kinds.hasPlugin ? NaniteConsoleUI.PluginViolet : NaniteConsoleUI.IronBorder));
        Widgets.DrawBoxSolid(new Rect(rowRect.x + 8f, rowRect.center.y - 2.5f, 5f, 5f), dotColor);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        Text.WordWrap = false;
        GUI.color = selected
            ? NaniteConsoleUI.NaniteCore
            : ((kinds.hasTransform || kinds.hasPlugin) ? NaniteConsoleUI.ReadyTeal : NaniteConsoleUI.TextPrimary);
        Rect labelRect = new Rect(rowRect.x + 18f, rowRect.y, Mathf.Max(20f, rightEdge - (rowRect.x + 18f)), rowRect.height);
        Widgets.Label(labelRect, part.LabelCap.ToString().Truncate(labelRect.width));
        Text.WordWrap = true;

        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    public override void DrawDetailPanel(Rect rect)
    {
        NaniteConsoleUI.DrawSciFiPanel(rect, NaniteConsoleUI.TechBlue);

        string headerRight = _selectedPart != null ? _selectedPart.LabelCap.ToString() : null;
        Rect headerRect = NaniteConsoleUI.DrawPanelHeader(rect, "改造方案矩阵", rightSubtitle: headerRight);

        if (_selectedPart == null)
        {
            DrawEmptyPanel(rect, headerRect, "请先在左侧选择一个身体部位。", NaniteConsoleUI.TextMuted);
            return;
        }

        if (UpgradeComp == null)
        {
            DrawEmptyPanel(rect, headerRect, "升级模块不可用。", NaniteConsoleUI.AlertRed);
            return;
        }

        // 若后台安装任务完成或健康状态变化，自动刷新激活徽章与可用方案
        bool pendingNow = UpgradeComp.HasPendingPluginInstall;
        int hediffCountNow = pawn?.health?.hediffSet?.hediffs?.Count ?? -1;
        if (pendingNow != _lastPendingInstall || hediffCountNow != _lastHediffCount)
        {
            _lastPendingInstall = pendingNow;
            _lastHediffCount = hediffCountNow;
            RefreshPartActiveKinds();
            RefreshAvailableUpgrades();
        }

        // 将当前部位方案按「纳米变形」与「硬件插件」分离统计
        _transformationsBuffer.Clear();
        _pluginsBuffer.Clear();
        for (int i = 0; i < _availableUpgradesForSelectedPart.Count; i++)
        {
            GRUpgradeDef def = _availableUpgradesForSelectedPart[i];
            if (def.IsTransformation)
            {
                _transformationsBuffer.Add(def);
            }
            else
            {
                _pluginsBuffer.Add(def);
            }
        }

        float x = rect.x + 10f;
        float y = headerRect.yMax + 8f;
        float width = rect.width - 20f;

        // 待安装插件任务提示条（若有）
        if (UpgradeComp.TryGetPendingPluginInstall(out GRUpgradeDef pendingDef, out BodyPartRecord pendingPart))
        {
            Rect pendingRect = new Rect(x, y, width, 24f);
            Widgets.DrawBoxSolidWithOutline(
                pendingRect,
                new Color(NaniteConsoleUI.WarnAmber.r, NaniteConsoleUI.WarnAmber.g, NaniteConsoleUI.WarnAmber.b, 0.14f),
                new Color(NaniteConsoleUI.WarnAmber.r, NaniteConsoleUI.WarnAmber.g, NaniteConsoleUI.WarnAmber.b, 0.72f),
                1);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = NaniteConsoleUI.WarnAmber;
            Widgets.Label(
                new Rect(pendingRect.x + 8f, pendingRect.y, pendingRect.width - 16f, pendingRect.height),
                $"正在等待安装插件：{pendingDef.LabelCap} → {pendingPart?.LabelCap}（安装完成前无法再下达新插件任务）");
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            y += 30f;
        }

        // 分类筛选栏：全部 / 纳米变形 / 硬件插件
        DrawFilterBar(new Rect(x, y, width, 28f));
        y += 34f;

        Rect outRect = new Rect(x, y, width, rect.yMax - y - 10f);
        Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, Mathf.Max(_detailViewHeight, outRect.height));

        Widgets.BeginScrollView(outRect, ref _detailScrollPosition, viewRect);

        float curY = 0f;
        float contentW = viewRect.width;

        bool showTransformations = _filterMode == UpgradeFilterMode.All || _filterMode == UpgradeFilterMode.Transformation;
        bool showPlugins = _filterMode == UpgradeFilterMode.All || _filterMode == UpgradeFilterMode.Plugin;

        if (_availableUpgradesForSelectedPart.Count == 0)
        {
            DrawEmptyScrollCard(ref curY, contentW, "该部位暂无可用改造方案。");
        }
        else
        {
            if (showTransformations)
            {
                if (_transformationsBuffer.Count > 0)
                {
                    DrawSectionBanner(
                        ref curY,
                        contentW,
                        "纳米变形",
                        "瞬时重构 · 无材料消耗 · 同部位互斥",
                        NaniteConsoleUI.NaniteCyan,
                        _transformationsBuffer.Count);

                    for (int i = 0; i < _transformationsBuffer.Count; i++)
                    {
                        DrawUpgradeCard(ref curY, contentW, _transformationsBuffer[i]);
                    }

                    curY += 6f;
                }
                else if (_filterMode == UpgradeFilterMode.Transformation)
                {
                    DrawEmptyScrollCard(ref curY, contentW, "该部位暂无可用纳米变形形态。");
                }
            }

            if (showPlugins)
            {
                if (_pluginsBuffer.Count > 0)
                {
                    DrawSectionBanner(
                        ref curY,
                        contentW,
                        "硬件插件",
                        "物理装配 · 消耗材料与工时 · 按标签共存",
                        NaniteConsoleUI.PluginViolet,
                        _pluginsBuffer.Count);

                    for (int i = 0; i < _pluginsBuffer.Count; i++)
                    {
                        DrawUpgradeCard(ref curY, contentW, _pluginsBuffer[i]);
                    }
                }
                else if (_filterMode == UpgradeFilterMode.Plugin)
                {
                    DrawEmptyScrollCard(ref curY, contentW, "该部位暂无可用硬件插件。");
                }
            }
        }

        if (Event.current.type == EventType.Layout)
        {
            _detailViewHeight = Mathf.Max(curY + 6f, outRect.height);
        }

        Widgets.EndScrollView();

        if (_refreshRequested)
        {
            _refreshRequested = false;
            RefreshPartActiveKinds();
            RefreshAvailableUpgrades();
            SyncStateSnapshot();
        }
    }

    private void SyncStateSnapshot()
    {
        _lastPendingInstall = UpgradeComp != null && UpgradeComp.HasPendingPluginInstall;
        _lastHediffCount = pawn?.health?.hediffSet?.hediffs?.Count ?? -1;
    }

    private void DrawFilterBar(Rect rect)
    {
        const float gap = 8f;
        float btnWidth = (rect.width - gap * 2f) / 3f;

        Rect allRect = new Rect(rect.x, rect.y, btnWidth, rect.height);
        Rect transRect = new Rect(allRect.xMax + gap, rect.y, btnWidth, rect.height);
        Rect plugRect = new Rect(transRect.xMax + gap, rect.y, btnWidth, rect.height);

        if (NaniteConsoleUI.DrawSciFiButton(
                allRect,
                $"全部方案 ({_availableUpgradesForSelectedPart.Count})",
                NaniteConsoleUI.TechBlue,
                enabled: true,
                primary: _filterMode == UpgradeFilterMode.All))
        {
            _filterMode = UpgradeFilterMode.All;
            _detailScrollPosition = Vector2.zero;
        }

        if (NaniteConsoleUI.DrawSciFiButton(
                transRect,
                $"纳米变形 ({_transformationsBuffer.Count})",
                NaniteConsoleUI.NaniteCyan,
                enabled: true,
                primary: _filterMode == UpgradeFilterMode.Transformation))
        {
            _filterMode = UpgradeFilterMode.Transformation;
            _detailScrollPosition = Vector2.zero;
        }

        if (NaniteConsoleUI.DrawSciFiButton(
                plugRect,
                $"硬件插件 ({_pluginsBuffer.Count})",
                NaniteConsoleUI.PluginViolet,
                enabled: true,
                primary: _filterMode == UpgradeFilterMode.Plugin))
        {
            _filterMode = UpgradeFilterMode.Plugin;
            _detailScrollPosition = Vector2.zero;
        }
    }

    private static void DrawSectionBanner(
        ref float y,
        float width,
        string title,
        string subtitle,
        Color accent,
        int count)
    {
        const float bannerHeight = 26f;
        Rect banner = new Rect(0f, y, width, bannerHeight);
        Widgets.DrawBoxSolidWithOutline(
            banner,
            new Color(accent.r, accent.g, accent.b, 0.10f),
            new Color(accent.r, accent.g, accent.b, 0.45f),
            1);
        Widgets.DrawBoxSolid(new Rect(banner.x + 1f, banner.y + 1f, 3f, banner.height - 2f), accent);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = accent;
        Widgets.Label(new Rect(banner.x + 10f, banner.y, 110f, bannerHeight), $"<b>{title}</b>");

        Text.Font = GameFont.Tiny;
        GUI.color = NaniteConsoleUI.TextMuted;
        Widgets.Label(new Rect(banner.x + 96f, banner.y, width - 148f, bannerHeight), subtitle);

        NaniteConsoleUI.DrawPillBadge(
            new Rect(banner.xMax - 42f, banner.y + 4f, 34f, 18f),
            count.ToString(),
            accent);

        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        y += bannerHeight + 6f;
    }

    private static void DrawEmptyScrollCard(ref float y, float width, string message)
    {
        Rect box = new Rect(0f, y, width, 64f);
        Widgets.DrawBoxSolidWithOutline(box, NaniteConsoleUI.SlotDark, NaniteConsoleUI.IronBorderSoft, 1);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = NaniteConsoleUI.TextMuted;
        Widgets.Label(box, message);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        y += 70f;
    }

    private static void DrawEmptyPanel(Rect panelRect, Rect headerRect, string message, Color color)
    {
        Rect box = new Rect(
            panelRect.x + 16f,
            headerRect.yMax + 16f,
            panelRect.width - 32f,
            panelRect.yMax - headerRect.yMax - 32f);
        Widgets.DrawBoxSolidWithOutline(box, NaniteConsoleUI.SlotDark, NaniteConsoleUI.IronBorderSoft, 1);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = color;
        Widgets.Label(box, message);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawUpgradeCard(ref float y, float width, GRUpgradeDef def)
    {
        bool isActive = UpgradeComp != null && UpgradeComp.IsUpgradeActive(def, _selectedPart);
        string reason = string.Empty;
        bool canApply = isActive || (UpgradeComp != null && UpgradeComp.CanApplyUpgrade(def, _selectedPart, out reason));

        bool isTransformation = def.IsTransformation;
        Color categoryAccent = isTransformation ? NaniteConsoleUI.NaniteCyan : NaniteConsoleUI.PluginViolet;
        Color borderAccent = isActive
            ? NaniteConsoleUI.ReadyTeal
            : (canApply ? new Color(categoryAccent.r, categoryAccent.g, categoryAccent.b, 0.55f) : NaniteConsoleUI.IronBorderSoft);

        string typeTag = isTransformation ? "[纳米变形]" : "[硬件插件]";
        string labelName = def.LabelCap.ToString();

        string replaceHint = string.Empty;
        if (!isActive && UpgradeComp != null)
        {
            replaceHint = UpgradeComp.GetReplacementHint(def, _selectedPart);
        }

        string slotTagText = def.exclusionTags != null && def.exclusionTags.Count > 0
            ? $"槽位: {string.Join("/", def.exclusionTags)}"
            : string.Empty;

        string titleText = $"{typeTag} {labelName}"
            + (slotTagText.NullOrEmpty() ? string.Empty : $"  [{slotTagText}]")
            + (replaceHint.NullOrEmpty() ? string.Empty : $"  {replaceHint}");

        string descText = def.description ?? string.Empty;
        string effectSummary = BuildCompactEffectSummary(def);

        List<ResearchProjectDef> researchProjects = def.EnumerateResearchPrerequisites().ToList();
        bool researchDone = researchProjects.Count == 0 || researchProjects.All(p => p.IsFinished);
        string researchText;
        if (researchProjects.Count == 0)
        {
            researchText = "科技: 无前置";
        }
        else
        {
            int finishedCount = researchProjects.Count(project => project.IsFinished);
            string statusText = finishedCount == researchProjects.Count
                ? "已解锁"
                : $"未解锁 {researchProjects.Count - finishedCount}/{researchProjects.Count}";
            researchText = $"科技: {researchProjects.Select(project => project.LabelCap.ToString()).ToCommaList()} ({statusText})";
        }

        string requirementText;
        if (def.IsPlugin)
        {
            string baseReq = UpgradeComp?.BuildPluginRequirementSummary(def) ?? "需求: 无";
            string durationText = UpgradeComp != null
                ? NaniteConsoleUI.FormatTicks(UpgradeComp.GetInstallDurationTicks(def))
                : string.Empty;
            string stationText = def.requiredInstallationBuilding != null
                ? $" · 设备: {def.requiredInstallationBuilding.LabelCap}"
                : string.Empty;
            requirementText = durationText.NullOrEmpty()
                ? baseReq + stationText
                : $"{baseReq} · 耗时 {durationText}{stationText}";
        }
        else
        {
            requirementText = "纳米形态重构 · 无材料消耗 · 瞬时切换";
        }

        bool showStateLine = false;
        string stateText = string.Empty;
        Color stateColor = NaniteConsoleUI.TextPrimary;
        if (!isActive && !canApply && !reason.NullOrEmpty())
        {
            showStateLine = true;
            stateText = reason;
            stateColor = NaniteConsoleUI.AlertRed;
        }
        else if (isActive)
        {
            showStateLine = true;
            stateText = isTransformation ? "当前形态已激活" : "当前插件已装配";
            stateColor = NaniteConsoleUI.ReadyTeal;
        }

        bool prevWordWrap = Text.WordWrap;
        Text.WordWrap = true;

        const float iconSize = 46f;
        const float btnWidth = 84f;
        const float leftPad = 10f;
        const float rightPad = 8f;
        float textXOffset = leftPad + iconSize + 10f;
        float textWidth = Mathf.Max(120f, width - textXOffset - btnWidth - 10f - rightPad);

        Text.Font = GameFont.Small;
        float titleHeight = Mathf.Max(20f, Text.CalcHeight(titleText, textWidth));

        Text.Font = GameFont.Tiny;
        float descHeight = descText.NullOrEmpty() ? 0f : Mathf.Max(16f, Text.CalcHeight(descText, textWidth));
        float effectHeight = effectSummary.NullOrEmpty() ? 0f : Mathf.Max(16f, Text.CalcHeight(effectSummary, textWidth));
        float researchHeight = Mathf.Max(16f, Text.CalcHeight(researchText, textWidth));
        float requirementHeight = Mathf.Max(16f, Text.CalcHeight(requirementText, textWidth));
        float stateHeight = showStateLine ? Mathf.Max(16f, Text.CalcHeight(stateText, textWidth)) : 0f;

        const float lineGap = 2f;
        float totalTextHeight = titleHeight
            + (descHeight > 0f ? lineGap + descHeight : 0f)
            + (effectHeight > 0f ? lineGap + effectHeight : 0f)
            + lineGap + researchHeight
            + lineGap + requirementHeight
            + (showStateLine ? lineGap + stateHeight : 0f);

        float cardHeight = Mathf.Max(86f, totalTextHeight + 14f);
        Rect rowRect = new Rect(0f, y, width, cardHeight);
        bool hovered = Mouse.IsOver(rowRect);

        Color cardFill = isActive
            ? new Color(NaniteConsoleUI.ReadyTeal.r, NaniteConsoleUI.ReadyTeal.g, NaniteConsoleUI.ReadyTeal.b, hovered ? 0.13f : 0.08f)
            : (hovered
                ? new Color(categoryAccent.r, categoryAccent.g, categoryAccent.b, 0.10f)
                : NaniteConsoleUI.SlotDark);
        Color cardOutline = hovered ? NaniteConsoleUI.NaniteCore : borderAccent;

        Widgets.DrawBoxSolidWithOutline(rowRect, cardFill, cardOutline, 1);
        Widgets.DrawBoxSolid(
            new Rect(rowRect.x + 1f, rowRect.y + 1f, 3f, rowRect.height - 2f),
            isActive ? NaniteConsoleUI.ReadyTeal : categoryAccent);

        // 左侧图标槽
        Rect iconRect = new Rect(rowRect.x + leftPad, rowRect.y + 10f, iconSize, iconSize);
        Widgets.DrawBoxSolidWithOutline(iconRect, NaniteConsoleUI.ChamberBg, categoryAccent, 1);
        Texture2D icon = def.uiIcon;
        if (icon == null || icon == BaseContent.BadTex)
        {
            icon = BaseContent.PlaceholderImage;
        }
        Widgets.DrawTextureFitted(iconRect.ContractedBy(2f), icon, 1f);

        // 文本区
        float curX = rowRect.x + textXOffset;
        float curY = rowRect.y + 7f;

        string coloredTitle = $"{typeTag.Colorize(categoryAccent)} {labelName}"
            + (slotTagText.NullOrEmpty() ? string.Empty : $"  {($"[{slotTagText}]").Colorize(NaniteConsoleUI.TextMuted)}")
            + (replaceHint.NullOrEmpty() ? string.Empty : $"  {replaceHint.Colorize(NaniteConsoleUI.WarnAmber)}");

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = NaniteConsoleUI.TextPrimary;
        Widgets.Label(new Rect(curX, curY, textWidth, titleHeight), coloredTitle);
        curY += titleHeight + lineGap;

        Text.Font = GameFont.Tiny;
        if (descHeight > 0f)
        {
            GUI.color = NaniteConsoleUI.TextMuted;
            Widgets.Label(new Rect(curX, curY, textWidth, descHeight), descText);
            curY += descHeight + lineGap;
        }

        if (effectHeight > 0f)
        {
            GUI.color = categoryAccent;
            Widgets.Label(new Rect(curX, curY, textWidth, effectHeight), effectSummary);
            curY += effectHeight + lineGap;
        }

        GUI.color = researchDone ? NaniteConsoleUI.ReadyTeal : NaniteConsoleUI.AlertRed;
        Widgets.Label(new Rect(curX, curY, textWidth, researchHeight), researchText);
        curY += researchHeight + lineGap;

        GUI.color = isTransformation ? NaniteConsoleUI.NaniteCyan : NaniteConsoleUI.TextPrimary;
        Widgets.Label(new Rect(curX, curY, textWidth, requirementHeight), requirementText);
        curY += requirementHeight + lineGap;

        if (showStateLine && !stateText.NullOrEmpty())
        {
            GUI.color = stateColor;
            Widgets.Label(new Rect(curX, curY, textWidth, stateHeight), stateText);
        }

        // 右侧操作按钮
        Rect btnRect = new Rect(rowRect.xMax - rightPad - btnWidth, rowRect.center.y - 15f, btnWidth, 30f);
        string buttonLabel = isActive
            ? (isTransformation ? "停用" : "卸载")
            : (isTransformation ? "启用" : "安装");
        Color buttonAccent = isActive ? NaniteConsoleUI.AlertRed : categoryAccent;

        if (NaniteConsoleUI.DrawSciFiButton(
                btnRect,
                buttonLabel,
                buttonAccent,
                enabled: canApply,
                primary: !isActive && canApply,
                playClickSound: false,
                allowClickWhenDisabled: true))
        {
            TryToggleUpgrade(def);
        }

        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.WordWrap = prevWordWrap;

        TooltipHandler.TipRegion(rowRect, BuildUpgradeTooltip(def));

        y += cardHeight + 6f;
    }

    private void TryToggleUpgrade(GRUpgradeDef def)
    {
        if (_selectedPart == null || pawn == null || def == null || UpgradeComp == null) return;

        bool success = UpgradeComp.TryToggleUpgrade(def, _selectedPart, out string feedback, out MessageTypeDef msgType);

        if (!feedback.NullOrEmpty())
        {
            Messages.Message(feedback, pawn, msgType);
        }

        if (success)
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            _refreshRequested = true;
        }
        else
        {
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
        }
    }

    private string BuildUpgradeTooltip(GRUpgradeDef def)
    {
        if (def == null) return string.Empty;

        string effectText = BuildEffectTooltipText(def);
        return $"{def.LabelCap}\n{def.description}\n\n{effectText}";
    }

    private string BuildCompactEffectSummary(GRUpgradeDef def)
    {
        List<string> lines = CollectEffectLines(def, includeStagePrefix: false);
        if (lines.Count == 0) return string.Empty;

        const int maxItems = 3;
        if (lines.Count <= maxItems)
        {
            return "增益: " + string.Join(" · ", lines);
        }

        return $"增益: {string.Join(" · ", lines.Take(maxItems))} 等{lines.Count}项";
    }

    private string BuildEffectTooltipText(GRUpgradeDef def)
    {
        if (def?.hediffToApply == null) return "效果: 无";

        List<string> lines = CollectEffectLines(def, includeStagePrefix: true);
        if (lines.Count == 0) return "效果: 无明确数值加成";
        return "效果:\n" + string.Join("\n", lines);
    }

    private static List<string> CollectEffectLines(GRUpgradeDef def, bool includeStagePrefix)
    {
        List<string> lines = new List<string>();
        HediffDef hediffDef = def?.hediffToApply;
        if (hediffDef == null) return lines;

        if (hediffDef.addedPartProps != null)
        {
            float partEfficiency = hediffDef.addedPartProps.partEfficiency;
            if (Mathf.Abs(partEfficiency - 1f) > 0.0001f)
            {
                lines.Add($"部位效率 {FormatPercentDelta(partEfficiency - 1f)}");
            }
        }

        if (hediffDef.stages != null && hediffDef.stages.Count > 0)
        {
            bool multiStage = includeStagePrefix && hediffDef.stages.Count > 1;
            for (int i = 0; i < hediffDef.stages.Count; i++)
            {
                HediffStage stage = hediffDef.stages[i];
                if (stage == null) continue;

                string stagePrefix = multiStage ? $"阶段{i + 1} " : string.Empty;
                AppendStatOffsets(lines, stage.statOffsets, stagePrefix);
                AppendStatFactors(lines, stage.statFactors, stagePrefix);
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

    private static void AppendStatOffsets(List<string> output, List<StatModifier> modifiers, string prefix)
    {
        if (output == null || modifiers == null || modifiers.Count == 0) return;

        foreach (StatModifier modifier in modifiers)
        {
            if (modifier?.stat == null || Mathf.Abs(modifier.value) <= 0.0001f) continue;

            string valueText = modifier.value.ToStringByStyle(modifier.stat.toStringStyle);
            if (modifier.value > 0f && !valueText.StartsWith("+", StringComparison.Ordinal))
            {
                valueText = "+" + valueText;
            }

            output.Add($"{prefix}{modifier.stat.LabelCap}: {valueText}");
        }
    }

    private static void AppendStatFactors(List<string> output, List<StatModifier> modifiers, string prefix)
    {
        if (output == null || modifiers == null || modifiers.Count == 0) return;

        foreach (StatModifier modifier in modifiers)
        {
            if (modifier?.stat == null || Mathf.Abs(modifier.value - 1f) <= 0.0001f) continue;

            output.Add($"{prefix}{modifier.stat.LabelCap}: x{modifier.value:0.##} ({FormatPercentDelta(modifier.value - 1f)})");
        }
    }

    private static string FormatPercentDelta(float delta)
    {
        float percent = delta * 100f;
        string sign = percent >= 0f ? "+" : string.Empty;
        return $"{sign}{percent:0.#}%";
    }

    private void RebuildUpgradeableParts()
    {
        _upgradeableParts.Clear();
        _upgradeablePartSet.Clear();

        List<BodyPartRecord> allParts = pawn?.RaceProps?.body?.AllParts;
        if (allParts == null || allParts.Count == 0) return;

        List<GRUpgradeDef> allDefs = DefDatabase<GRUpgradeDef>.AllDefsListForReading;
        for (int i = 0; i < allDefs.Count; i++)
        {
            GRUpgradeDef def = allDefs[i];
            if (!IsValidUpgradeDef(def)) continue;

            for (int j = 0; j < allParts.Count; j++)
            {
                BodyPartRecord part = allParts[j];
                if (part == null) continue;

                if (UpgradeTargetMatcher.Matches(def, part) && _upgradeablePartSet.Add(part))
                {
                    _upgradeableParts.Add(part);
                }
            }
        }

        if (UpgradeComp != null)
        {
            for (int j = 0; j < allParts.Count; j++)
            {
                BodyPartRecord part = allParts[j];
                if (part == null) continue;

                if (UpgradeComp.HasAnyActiveUpgrade(part) && _upgradeablePartSet.Add(part))
                {
                    _upgradeableParts.Add(part);
                }
            }
        }

        _upgradeableParts.Sort(CompareParts);
        RefreshPartActiveKinds();
    }

    private void RefreshPartActiveKinds()
    {
        _partActiveKinds.Clear();
        if (UpgradeComp == null) return;

        List<GRUpgradeDef> allDefs = DefDatabase<GRUpgradeDef>.AllDefsListForReading;
        for (int i = 0; i < _upgradeableParts.Count; i++)
        {
            BodyPartRecord part = _upgradeableParts[i];
            bool hasTrans = false;
            bool hasPlugin = false;

            for (int j = 0; j < allDefs.Count; j++)
            {
                GRUpgradeDef def = allDefs[j];
                if (!IsValidUpgradeDef(def) || !UpgradeTargetMatcher.Matches(def, part)) continue;
                if (!UpgradeComp.IsUpgradeActive(def, part)) continue;

                if (def.IsTransformation)
                {
                    hasTrans = true;
                }
                else
                {
                    hasPlugin = true;
                }

                if (hasTrans && hasPlugin) break;
            }

            _partActiveKinds[part] = (hasTrans, hasPlugin);
        }
    }

    private void SetDefaultSelection()
    {
        if (_selectedPart == null || !_upgradeableParts.Contains(_selectedPart))
        {
            _selectedPart = _upgradeableParts.FirstOrDefault();
        }
    }

    private void RefreshAvailableUpgrades()
    {
        if (_selectedPart == null || UpgradeComp == null)
        {
            _availableUpgradesForSelectedPart.Clear();
            return;
        }

        _availableUpgradesForSelectedPart.Clear();
        _availableUpgradesForSelectedPart.AddRange(UpgradeComp.GetAvailableUpgradesForPart(_selectedPart));
    }

    private static bool IsValidUpgradeDef(GRUpgradeDef def)
    {
        return def != null
               && def.hediffToApply != null
               && UpgradeTargetMatcher.HasAnyTargetRule(def);
    }

    private static float GetListPriority(BodyPartRecord rec)
    {
        if (rec == null) return 9999999f;
        return ((int)rec.height * 10000) + rec.coverageAbsWithChildren;
    }

    private static int CompareParts(BodyPartRecord a, BodyPartRecord b)
    {
        if (a == b) return 0;
        if (a == null) return 1;
        if (b == null) return -1;

        int priorityCompare = GetListPriority(a).CompareTo(GetListPriority(b));
        if (priorityCompare != 0) return priorityCompare;

        return string.CompareOrdinal(a.LabelCap.ToString(), b.LabelCap.ToString());
    }
}
