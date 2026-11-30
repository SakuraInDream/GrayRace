using SD.GrayRace.Defs;
using SD.GrayRace.Mechs;
using UnityEngine;
using Verse;

namespace SD.GrayRace.ITabs;

[StaticConstructorOnStartup]
public class GrayMechDrydockCanvasRenderer
{
    private const string DesignerGridTexturePath = "UI/GrayMechDrydock/DesignerGridTile";
    private const float DesignerGridTileSize = 136f;

    private Texture2D designerGridTexture;

    public Texture2D DesignerGridBackground
    {
        get
        {
            if (designerGridTexture == null)
            {
                designerGridTexture = ContentFinder<Texture2D>.Get(DesignerGridTexturePath, false);
            }

            return designerGridTexture;
        }
    }

    internal void DrawCanvasFrame(Rect rect)
    {
        Widgets.DrawBoxSolidWithOutline(rect, new Color(0f, 0f, 0f, 0f), GrayMechDrydockTabStyle.HullOutline, 2);
    }

    internal void DrawShipPreview(Rect rect, GrayMechDesignSnapshot draft)
    {
        Texture2D preview = GrayMechDrydockTabStyle.GetChassisPreview(draft?.chassis);
        if (preview != null)
        {
            Color oldColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.92f);
            Widgets.DrawTextureFitted(rect, preview, 1f);
            GUI.color = oldColor;
        }
        else
        {
            DrawMidline(rect);
        }
    }

    internal void DrawSlotBay(Rect rect)
    {
#if RIMWORLD_1_7
        // 1.7 新引擎下 wrapMode 在此处失效，改为手动逐块 UV 对齐。
        float tileWidth = DesignerGridBackground.width;
        float tileHeight = DesignerGridBackground.height;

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

                GUI.DrawTextureWithTexCoords(new Rect(x, y, width, height), DesignerGridBackground, new Rect(0f, 0f, width / tileWidth, height / tileHeight));
            }
        }
#else
        // 1.6 仍使用 wrapMode.Repeat + 一次绘制。
        DesignerGridBackground.wrapMode = TextureWrapMode.Repeat;
        GUI.DrawTextureWithTexCoords(
            rect,
            DesignerGridBackground,
            new Rect(0f, 0f, rect.width / DesignerGridTileSize, rect.height / DesignerGridTileSize));
#endif
    }

    internal void DrawDisabledSlotWidget(Rect rect, Color accent)
    {
        Rect shadowRect = rect;
        shadowRect.x += 2f;
        shadowRect.y += 2f;
        Widgets.DrawBoxSolid(shadowRect, new Color(0f, 0f, 0f, 0.2f));

        Color outline = new Color(accent.r, accent.g, accent.b, 0.22f);
        Color fill = new Color(accent.r, accent.g, accent.b, 0.04f);
        Widgets.DrawBoxSolidWithOutline(rect, fill, outline, 1);

        Rect innerRect = rect.ContractedBy(5f);
        Widgets.DrawBoxSolid(innerRect, new Color(GrayMechDrydockTabStyle.SlotInnerColor.r, GrayMechDrydockTabStyle.SlotInnerColor.g, GrayMechDrydockTabStyle.SlotInnerColor.b, 0.92f));
        Widgets.DrawLine(innerRect.min, innerRect.max, new Color(accent.r, accent.g, accent.b, 0.12f), 1f);
        Widgets.DrawLine(new Vector2(innerRect.x, innerRect.yMax), new Vector2(innerRect.xMax, innerRect.y), new Color(accent.r, accent.g, accent.b, 0.12f), 1f);
    }

    internal void DrawSlotWidget(Rect rect, GRMechSlotEntry slot, GRMechModuleDef module, bool selected, bool drawSlotMarker = true)
    {
        Color accent = GrayMechDrydockTabStyle.GetSlotColor(slot);

        Rect shadowRect = rect;
        shadowRect.x += 2f;
        shadowRect.y += 2f;
        Widgets.DrawBoxSolid(shadowRect, new Color(0f, 0f, 0f, 0.28f));

        bool hovered = Mouse.IsOver(rect);
        Color outline = selected ? GrayMechDrydockTabStyle.SelectedColor : (hovered ? Color.white : accent);
        float fillAlpha = module == null ? (hovered ? 0.15f : 0.08f) : (hovered ? 0.25f : 0.18f);
        Color fill = selected
            ? new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, fillAlpha)
            : new Color(accent.r, accent.g, accent.b, fillAlpha);

        Widgets.DrawBoxSolidWithOutline(rect, fill, outline, selected || hovered ? 2 : 1);
        Rect innerRect = rect.ContractedBy(5f);
        Widgets.DrawBoxSolid(innerRect, GrayMechDrydockTabStyle.SlotInnerColor);
        DrawModuleIconContent(new Rect(innerRect.x + 2f, innerRect.y + 2f, innerRect.width - 4f, innerRect.height - 4f), module);

        if (drawSlotMarker)
        {
            DrawSlotMarkerBadge(rect, slot, accent);
        }

        if (hovered && !selected)
        {
            Widgets.DrawHighlight(rect);
        }
    }

    internal void DrawModuleIconTile(Rect rect, GRMechModuleDef module, GRMechSlotEntry slot)
    {
        Color accent = GrayMechDrydockTabStyle.GetSlotColor(slot);
        Widgets.DrawBoxSolidWithOutline(rect, new Color(accent.r, accent.g, accent.b, 0.12f), accent);
        Rect innerRect = rect.ContractedBy(4f);
        Widgets.DrawBoxSolid(innerRect, GrayMechDrydockTabStyle.SlotInnerColor);
        DrawModuleIconContent(innerRect, module);
    }

    internal void DrawInlineModuleOption(Rect rect, GRMechSlotEntry slot, GRMechModuleDef module, bool selected)
    {
        Color accent = GrayMechDrydockTabStyle.GetSlotColor(slot);
        bool hovered = Mouse.IsOver(rect);
        Color outline = selected
            ? GrayMechDrydockTabStyle.SelectedColor
            : (hovered ? Color.white : new Color(accent.r, accent.g, accent.b, 0.78f));
        Color fill = selected
            ? new Color(GrayMechDrydockTabStyle.SelectedColor.r, GrayMechDrydockTabStyle.SelectedColor.g, GrayMechDrydockTabStyle.SelectedColor.b, hovered ? 0.22f : 0.15f)
            : new Color(accent.r, accent.g, accent.b, hovered ? 0.16f : 0.1f);
        Widgets.DrawBoxSolidWithOutline(rect, fill, outline, selected || hovered ? 2 : 1);

        Rect innerRect = rect.ContractedBy(4f);
        Widgets.DrawBoxSolid(innerRect, GrayMechDrydockTabStyle.SlotInnerColor);
        DrawModuleIconContent(innerRect, module);

        if (hovered && !selected)
        {
            Widgets.DrawHighlight(rect);
        }
    }

    private static void DrawSlotMarkerBadge(Rect rect, GRMechSlotEntry slot, Color accent)
    {
        if ((slot?.slotCategory ?? GRMechSlotCategory.Undefined) == GRMechSlotCategory.CoreSystem)
        {
            return;
        }

        string marker = GetSlotMarker(slot);
        if (marker.NullOrEmpty())
        {
            return;
        }

        bool compactMarker = marker.Length > 1;
        float badgeWidth = compactMarker ? 22f : 18f;
        float badgeHeight = 18f;
        Rect badgeRect = new Rect(rect.x + 2f, rect.y + 2f, badgeWidth, badgeHeight);
        Widgets.DrawBoxSolidWithOutline(badgeRect, accent, new Color(0f, 0f, 0f, 0.65f));

        Color oldColor = GUI.color;
        TextAnchor oldAnchor = Text.Anchor;
        GameFont oldFont = Text.Font;
        GUI.color = Color.black;
        Text.Anchor = TextAnchor.MiddleCenter;
        Text.Font = compactMarker ? GameFont.Tiny : GameFont.Small;
        Widgets.Label(badgeRect, marker);
        GUI.color = oldColor;
        Text.Anchor = oldAnchor;
        Text.Font = oldFont;
    }

    private static string GetSlotMarker(GRMechSlotEntry slot)
    {
        return slot?.glyph ?? string.Empty;
    }

    private void DrawModuleIconContent(Rect rect, GRMechModuleDef module)
    {
        Texture2D moduleIcon = GrayMechDrydockTabStyle.GetModuleIcon(module);
        if (moduleIcon != null)
        {
            Widgets.DrawTextureFitted(rect, moduleIcon, 1f);
            return;
        }

        if (module?.equipmentDef != null)
        {
            Widgets.ThingIcon(rect, module.equipmentDef, module.equipmentStuff, null, 0.85f);
            return;
        }

    }

    private void DrawMidline(Rect rect)
    {
        float y = rect.center.y;
        Widgets.DrawLine(new Vector2(rect.x + 24f, y), new Vector2(rect.xMax - 24f, y), new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.22f), 2f);
        Widgets.DrawLine(new Vector2(rect.center.x, rect.y + rect.height * 0.16f), new Vector2(rect.center.x, rect.y + rect.height * 0.84f), new Color(GrayMechDrydockTabStyle.HullAccentColor.r, GrayMechDrydockTabStyle.HullAccentColor.g, GrayMechDrydockTabStyle.HullAccentColor.b, 0.12f), 1.5f);
    }

}
