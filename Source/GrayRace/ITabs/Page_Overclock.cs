using System.Collections.Generic;
using System.Linq;
using RimWorld;
using SD.GrayRace.Modules;
using SD.GrayRace.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs;

/// <summary>
/// 灰裔身体部位超频控制面板（铁灰 × 科技蓝科幻风格）。
/// </summary>
public class Page_Overclock : BasePageITab
{
    private readonly List<BodyPartRecord> _overclockableParts = new List<BodyPartRecord>();
    private readonly Dictionary<BodyPartRecord, float> _draftValues = new Dictionary<BodyPartRecord, float>();
    private BodyPartRecord _selectedPart;

    private OverclockModule Comp => pawn?.GetManager()?.overclockModule;

    public override string PageLabel => "超频".Translate();

    public override string GetPageTitle() => "超频控制";

    public override void OnPawnChanged()
    {
        _draftValues.Clear();
        _overclockableParts.Clear();
        _selectedPart = null;

        if (Comp == null || pawn?.RaceProps?.body?.AllParts == null) return;

        foreach (BodyPartRecord part in pawn.RaceProps.body.AllParts)
        {
            if (OverclockUtility.IsOverclockable(part))
            {
                _overclockableParts.Add(part);
                float currentLevel = Comp.GetOverclockLevel(part);
                if (currentLevel > 0f) _draftValues[part] = currentLevel;
            }
        }

        SetDefaultSelection();
    }

    public override void DrawTopTelemetry(Rect rect)
    {
        if (Comp == null) return;

        CalculateTotalEnergy(out float draftEnergy, out float appliedEnergy);
        bool modified = HasAnyUnsavedChanges();

        Color badgeColor = modified
            ? NaniteConsoleUI.WarnAmber
            : (draftEnergy > 0.001f ? NaniteConsoleUI.NaniteCyan : NaniteConsoleUI.IronBorder);

        string text = modified
            ? $"总能耗 +{draftEnergy:P0} (待应用)"
            : $"超频总能耗 +{appliedEnergy:P0}";

        float badgeWidth = Mathf.Min(rect.width, 190f);
        Rect badgeRect = new Rect(rect.xMax - badgeWidth, rect.y, badgeWidth, rect.height);
        NaniteConsoleUI.DrawPillBadge(badgeRect, text, badgeColor);
    }

    public override void DrawPartList(Rect rect)
    {
        DrawSciFiPartList(
            rect,
            "超频部位",
            _overclockableParts,
            _selectedPart,
            part => { _selectedPart = part; },
            DrawPartListRow);
    }

    private void DrawPartListRow(Rect rowRect, BodyPartRecord part, bool selected)
    {
        float draftLevel = GetDraftLevel(part);
        float appliedLevel = Comp != null ? Comp.GetOverclockLevel(part) : 0f;
        float maxLevel = Comp != null ? Comp.GetMaxOverclockLevel(part) : 1f;
        bool isCore = OverclockUtility.IsCorePart(part);
        bool dirty = Mathf.Abs(draftLevel - appliedLevel) > 0.001f;

        // 右侧百分比标签与核心标记
        const float levelWidth = 48f;
        float rightX = rowRect.xMax - 6f - levelWidth;

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = dirty
            ? NaniteConsoleUI.WarnAmber
            : (draftLevel > 0.001f ? NaniteConsoleUI.NaniteCyan : NaniteConsoleUI.TextMuted);
        Widgets.Label(new Rect(rightX, rowRect.y, levelWidth, rowRect.height - 3f), $"{draftLevel:P0}");

        float nameRight = rightX - 4f;
        if (isCore)
        {
            Rect coreRect = new Rect(rightX - 38f, rowRect.y + 7f, 34f, 18f);
            NaniteConsoleUI.DrawPillBadge(coreRect, "核心", NaniteConsoleUI.WarnAmber);
            nameRight = coreRect.x - 4f;
        }

        // 左侧状态点与部位名称
        Color dotColor = dirty
            ? NaniteConsoleUI.WarnAmber
            : (draftLevel > 0.001f ? NaniteConsoleUI.NaniteCyan : NaniteConsoleUI.IronBorder);
        Widgets.DrawBoxSolid(new Rect(rowRect.x + 8f, rowRect.center.y - 3f, 5f, 5f), dotColor);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        Text.WordWrap = false;
        GUI.color = selected
            ? NaniteConsoleUI.NaniteCore
            : (isCore ? new Color(1f, 0.88f, 0.56f) : NaniteConsoleUI.TextPrimary);
        Rect labelRect = new Rect(rowRect.x + 18f, rowRect.y, Mathf.Max(20f, nameRight - (rowRect.x + 18f)), rowRect.height - 3f);
        Widgets.Label(labelRect, part.LabelCap.ToString().Truncate(labelRect.width));
        Text.WordWrap = true;

        // 底部超频占比微进度线
        float ratio = maxLevel > 0.001f ? Mathf.Clamp01(draftLevel / maxLevel) : 0f;
        if (ratio > 0.001f)
        {
            Color barColor = isCore ? NaniteConsoleUI.WarnAmber : NaniteConsoleUI.TechBlue;
            Widgets.DrawBoxSolid(
                new Rect(rowRect.x + 4f, rowRect.yMax - 3f, (rowRect.width - 8f) * ratio, 2f),
                barColor);
        }

        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    public override void DrawDetailPanel(Rect rect)
    {
        NaniteConsoleUI.DrawSciFiPanel(rect, NaniteConsoleUI.TechBlue);
        Rect headerRect = NaniteConsoleUI.DrawPanelHeader(
            rect,
            "超频控制台",
            rightSubtitle: _selectedPart != null ? OverclockUtility.GetAffectedStatLabel(_selectedPart) : null);

        if (Comp == null)
        {
            DrawEmptyMessage(rect, headerRect, "超频模块不可用。", NaniteConsoleUI.AlertRed);
            return;
        }

        if (_selectedPart == null)
        {
            DrawEmptyMessage(rect, headerRect, "请在左侧选择要超频的身体部位。", NaniteConsoleUI.TextMuted);
            return;
        }

        float x = rect.x + 12f;
        float y = headerRect.yMax + 10f;
        float width = rect.width - 24f;

        // 1. 当前部位信息头卡片
        bool isCore = OverclockUtility.IsCorePart(_selectedPart);
        string affectedStat = OverclockUtility.GetAffectedStatLabel(_selectedPart);
        Rect partCard = new Rect(x, y, width, 46f);
        Widgets.DrawBoxSolidWithOutline(
            partCard,
            NaniteConsoleUI.PanelBgAlt,
            isCore ? NaniteConsoleUI.WarnAmber : NaniteConsoleUI.IronBorderSoft,
            1);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = NaniteConsoleUI.NaniteCore;
        Widgets.Label(new Rect(partCard.x + 10f, partCard.y + 4f, partCard.width - 140f, 22f),
            $"<b>{_selectedPart.LabelCap}</b>");

        Text.Font = GameFont.Tiny;
        GUI.color = NaniteConsoleUI.TextMuted;
        Widgets.Label(new Rect(partCard.x + 10f, partCard.y + 24f, partCard.width - 140f, 18f),
            $"关联属性：{affectedStat}");

        Rect roleBadge = new Rect(partCard.xMax - 122f, partCard.y + 13f, 112f, 20f);
        NaniteConsoleUI.DrawPillBadge(
            roleBadge,
            isCore ? "核心部件 · 2×能耗" : "标准部件 · 1×能耗",
            isCore ? NaniteConsoleUI.WarnAmber : NaniteConsoleUI.TechBlue);

        y = partCard.yMax + 10f;

        // 2. 超频输出调节卡
        float maxLevel = Comp.GetMaxOverclockLevel(_selectedPart);
        float appliedVal = Comp.GetOverclockLevel(_selectedPart);
        float currentVal = Mathf.Clamp(GetDraftLevel(_selectedPart), 0f, maxLevel);
        _draftValues[_selectedPart] = currentVal;

        bool capBoosted = maxLevel > Comp.BaseOverclockCap + 0.001f;
        bool partDirty = Mathf.Abs(currentVal - appliedVal) > 0.001f;

        Rect controlCard = new Rect(x, y, width, 142f);
        Widgets.DrawBoxSolidWithOutline(controlCard, NaniteConsoleUI.SlotDark, NaniteConsoleUI.IronBorderSoft, 1);

        float cx = controlCard.x + 10f;
        float cy = controlCard.y + 8f;
        float cw = controlCard.width - 20f;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = NaniteConsoleUI.NaniteCyan;
        string levelTitle = partDirty
            ? $"输出功率：{currentVal:P0} / {maxLevel:P0}  (已应用 {appliedVal:P0})"
            : $"输出功率：{currentVal:P0} / {maxLevel:P0}";
        Widgets.Label(new Rect(cx, cy, cw - 132f, 22f), levelTitle);

        NaniteConsoleUI.DrawPillBadge(
            new Rect(controlCard.xMax - 134f, cy + 1f, 124f, 20f),
            capBoosted ? $"上限已强化 ({maxLevel:P0})" : $"基础上限 ({Comp.BaseOverclockCap:P0})",
            capBoosted ? NaniteConsoleUI.ReadyTeal : NaniteConsoleUI.IronBorder);

        cy += 28f;

        // 分段科技蓝能量槽
        float barPercent = maxLevel > 0.0001f ? currentVal / maxLevel : 0f;
        Rect gaugeRect = new Rect(cx, cy, cw, 24f);
        NaniteConsoleUI.DrawSegmentedGauge(
            gaugeRect,
            barPercent,
            isCore ? NaniteConsoleUI.WarnAmber : NaniteConsoleUI.TechBlue,
            NaniteConsoleUI.NaniteCore,
            currentVal > 0.001f,
            $"{currentVal:P0}");
        cy += 28f;

        // 交互滑块
        Rect sliderRect = new Rect(cx, cy, cw, 24f);
        GUI.color = NaniteConsoleUI.TechBlue;
        float newVal = Widgets.HorizontalSlider(sliderRect, currentVal, 0f, maxLevel, true);
        GUI.color = Color.white;
        if (Mathf.Abs(newVal - currentVal) > 0.001f)
        {
            _draftValues[_selectedPart] = newVal;
            currentVal = newVal;
        }

        cy += 28f;

        // 快捷挡位按钮（0% / 25% / 50% / 75% / 100%）
        const float presetGap = 6f;
        float presetWidth = (cw - presetGap * 4f) / 5f;
        for (int i = 0; i <= 4; i++)
        {
            float pct = maxLevel * (i * 0.25f);
            bool activePreset = Mathf.Abs(currentVal - pct) < 0.015f;
            Rect bRect = new Rect(cx + i * (presetWidth + presetGap), cy, presetWidth, 26f);
            if (NaniteConsoleUI.DrawSciFiButton(
                    bRect,
                    $"{pct:P0}",
                    activePreset ? NaniteConsoleUI.NaniteCyan : NaniteConsoleUI.TechBlue,
                    enabled: maxLevel > 0f || i == 0,
                    primary: activePreset))
            {
                _draftValues[_selectedPart] = pct;
                currentVal = pct;
            }
        }

        y = controlCard.yMax + 10f;

        // 3. 双列遥测预览区（左：部位增益；右：灰潮能耗）
        float statBonus = OverclockUtility.GetStatBonus(_selectedPart, currentVal);
        float appliedStatBonus = OverclockUtility.GetStatBonus(_selectedPart, appliedVal);
        float statDelta = statBonus - appliedStatBonus;

        float partEnergy = OverclockUtility.GetEnergyCost(_selectedPart, currentVal);
        CalculateTotalEnergy(out float draftTotalEnergy, out float appliedTotalEnergy);
        float totalEnergyDelta = draftTotalEnergy - appliedTotalEnergy;

        float halfW = (width - 10f) * 0.5f;
        Rect boostCard = new Rect(x, y, halfW, 96f);
        Rect energyCard = new Rect(boostCard.xMax + 10f, y, halfW, 96f);

        DrawTelemetryCard(
            boostCard,
            "部位性能增益",
            NaniteConsoleUI.ReadyTeal,
            $"{affectedStat}: +{statBonus:P0}",
            Mathf.Abs(statDelta) > 0.001f ? $"较当前 {(statDelta >= 0f ? "+" : string.Empty)}{statDelta:P0}" : "与当前生效配置一致");

        DrawTelemetryCard(
            energyCard,
            "灰潮能源负载",
            NaniteConsoleUI.WarnAmber,
            $"本部件: +{partEnergy:P0}  ·  总计: +{draftTotalEnergy:P0}",
            Mathf.Abs(totalEnergyDelta) > 0.001f
                ? $"总负载变化 {(totalEnergyDelta >= 0f ? "+" : string.Empty)}{totalEnergyDelta:P0}"
                : $"当前已生效总负载: +{appliedTotalEnergy:P0}");

        // 4. 底部操作按钮区
        bool anyDirty = HasAnyUnsavedChanges();
        bool anyActive = _draftValues.Values.Any(v => v > 0.001f);
        float actionY = rect.yMax - 46f;
        const float actionGap = 10f;
        float actionWidth = (width - actionGap * 2f) / 3f;

        Rect applyRect = new Rect(x, actionY, actionWidth, 34f);
        Rect discardRect = new Rect(applyRect.xMax + actionGap, actionY, actionWidth, 34f);
        Rect resetRect = new Rect(discardRect.xMax + actionGap, actionY, actionWidth, 34f);

        if (NaniteConsoleUI.DrawSciFiButton(
                applyRect,
                anyDirty ? "应用更改 *" : "应用更改",
                anyDirty ? NaniteConsoleUI.ReadyTeal : NaniteConsoleUI.TechBlue,
                enabled: true,
                primary: anyDirty))
        {
            ApplyChanges();
        }

        if (NaniteConsoleUI.DrawSciFiButton(
                discardRect,
                "放弃更改",
                NaniteConsoleUI.IronBorder,
                enabled: anyDirty))
        {
            OnPawnChanged();
        }

        if (NaniteConsoleUI.DrawSciFiButton(
                resetRect,
                "全部归零",
                NaniteConsoleUI.AlertRed,
                enabled: anyActive))
        {
            foreach (BodyPartRecord part in _overclockableParts)
            {
                _draftValues[part] = 0f;
            }
        }

        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private static void DrawEmptyMessage(Rect panelRect, Rect headerRect, string message, Color color)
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

    private static void DrawTelemetryCard(Rect rect, string title, Color accent, string mainValue, string subValue)
    {
        Widgets.DrawBoxSolidWithOutline(rect, NaniteConsoleUI.SlotDark, NaniteConsoleUI.IronBorderSoft, 1);
        Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 2f), accent);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = NaniteConsoleUI.TextMuted;
        Widgets.Label(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, 18f), title);

        Text.Font = GameFont.Small;
        GUI.color = accent;
        Widgets.Label(new Rect(rect.x + 10f, rect.y + 30f, rect.width - 20f, 26f), $"<b>{mainValue}</b>");

        Text.Font = GameFont.Tiny;
        GUI.color = NaniteConsoleUI.TextMuted;
        Widgets.Label(new Rect(rect.x + 10f, rect.y + 62f, rect.width - 20f, 20f), subValue);
    }

    private float GetDraftLevel(BodyPartRecord part)
    {
        return part != null && _draftValues.TryGetValue(part, out float val) ? val : 0f;
    }

    private void CalculateTotalEnergy(out float draftTotal, out float appliedTotal)
    {
        draftTotal = 0f;
        appliedTotal = 0f;
        if (Comp == null) return;

        for (int i = 0; i < _overclockableParts.Count; i++)
        {
            BodyPartRecord part = _overclockableParts[i];
            float maxLevel = Comp.GetMaxOverclockLevel(part);
            float draft = Mathf.Clamp(GetDraftLevel(part), 0f, maxLevel);
            float applied = Mathf.Clamp(Comp.GetOverclockLevel(part), 0f, maxLevel);
            draftTotal += OverclockUtility.GetEnergyCost(part, draft);
            appliedTotal += OverclockUtility.GetEnergyCost(part, applied);
        }
    }

    private bool HasAnyUnsavedChanges()
    {
        if (Comp == null) return false;

        for (int i = 0; i < _overclockableParts.Count; i++)
        {
            BodyPartRecord part = _overclockableParts[i];
            if (Mathf.Abs(GetDraftLevel(part) - Comp.GetOverclockLevel(part)) > 0.001f)
            {
                return true;
            }
        }

        return false;
    }

    private void SetDefaultSelection()
    {
        if (_selectedPart == null || !_overclockableParts.Contains(_selectedPart))
        {
            _selectedPart = _overclockableParts.FirstOrDefault();
        }
    }

    private void ApplyChanges()
    {
        if (Comp == null) return;

        foreach (BodyPartRecord part in _overclockableParts)
        {
            float maxLevel = Comp.GetMaxOverclockLevel(part);
            float val = _draftValues.TryGetValue(part, out float v) ? Mathf.Clamp(v, 0f, maxLevel) : 0f;
            Comp.SetOverclockLevel(part, val);
        }
    }
}
