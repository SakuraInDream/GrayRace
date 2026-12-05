using System.Collections.Generic;
using System.Linq;
using RimWorld;
using SD.GrayRace.Utilities;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace SD.GrayRace.ITabs;

public class ITab_GrayRaceUpgrade : ITab
{
    private Pawn _cachedPawn;
    private readonly List<BasePageITab> _pages = new List<BasePageITab>()
    {
        new Page_Overclock(),
        new Page_Upgrade()
    };
    private int _currentPageIndex = 0;

    private const float PanelWidth = 760f;
    private const float PanelHeight = 540f;
    private const float TopBarHeight = 40f;

    public ITab_GrayRaceUpgrade()
    {
        size = new Vector2(PanelWidth, PanelHeight);
        labelKey = _pages.FirstOrDefault()?.PageLabel;
    }

    public override bool IsVisible => base.IsVisible && SelPawn.IsGrayRace() && !SelPawn.Dead && SelPawn.IsPlayerControlled;

    protected override void FillTab()
    {
        if (SelPawn != _cachedPawn)
        {
            _cachedPawn = SelPawn;
            foreach (BasePageITab page in _pages)
            {
                page.Initialize(SelPawn);
            }
        }

        Color oldColor = GUI.color;
        TextAnchor oldAnchor = Text.Anchor;
        GameFont oldFont = Text.Font;
        bool oldWrap = Text.WordWrap;

        try
        {
            Rect rect = NaniteConsoleUI.DrawTabBackdrop(size);

            Rect headerRect = new Rect(rect.x, rect.y, rect.width, TopBarHeight);
            DrawModeSwitcher(headerRect);

            float topOffset = TopBarHeight + NaniteConsoleUI.ColumnGap;
            Rect contentRect = new Rect(rect.x, rect.y + topOffset, rect.width, rect.height - topOffset);

            Rect leftRect = new Rect(contentRect.x, contentRect.y, BasePageITab.LeftPanelWidth, contentRect.height);
            Rect rightRect = new Rect(
                leftRect.xMax + NaniteConsoleUI.ColumnGap,
                contentRect.y,
                contentRect.width - BasePageITab.LeftPanelWidth - NaniteConsoleUI.ColumnGap,
                contentRect.height);

            BasePageITab activePage = _pages[_currentPageIndex];
            activePage.DrawPartList(leftRect);
            activePage.DrawDetailPanel(rightRect);
        }
        finally
        {
            GUI.color = oldColor;
            Text.Anchor = oldAnchor;
            Text.Font = oldFont;
            Text.WordWrap = oldWrap;
        }
    }

    private void DrawModeSwitcher(Rect rect)
    {
        NaniteConsoleUI.DrawSciFiPanel(rect, NaniteConsoleUI.TechBlue);

        float x = rect.x + 8f;
        float y = rect.y + 6f;
        const float btnWidth = 112f;
        const float btnHeight = 28f;
        const float gap = 8f;

        for (int i = 0; i < _pages.Count; i++)
        {
            Rect btnRect = new Rect(x + i * (btnWidth + gap), y, btnWidth, btnHeight);
            BasePageITab page = _pages[i];
            bool active = i == _currentPageIndex;

            if (NaniteConsoleUI.DrawSciFiButton(
                    btnRect,
                    page.GetPageTitle(),
                    active ? NaniteConsoleUI.NaniteCyan : NaniteConsoleUI.IronBorder,
                    enabled: true,
                    primary: active,
                    playClickSound: false))
            {
                SwitchToPage(i);
            }
        }

        float telemetryLeft = x + _pages.Count * (btnWidth + gap) + 8f;
        float telemetryWidth = Mathf.Max(0f, rect.xMax - NaniteConsoleUI.CloseButtonReserveRight - telemetryLeft);
        if (telemetryWidth > 60f)
        {
            _pages[_currentPageIndex].DrawTopTelemetry(new Rect(telemetryLeft, y + 3f, telemetryWidth, 22f));
        }
    }

    private void SwitchToPage(int index)
    {
        if (_currentPageIndex == index) return;

        _currentPageIndex = index;
        labelKey = _pages[_currentPageIndex].PageLabel;
        SoundDefOf.Click.PlayOneShotOnCamera();
    }
}
