using System;
using System.Collections.Generic;
using Godot;

namespace PaxMind.Ui;

/// <summary>
/// The frames, buttons and cells every panel is made of (TASARIM.md §12.8), in the colours of
/// <see cref="Look.Now"/>. Nothing here knows about the game.
/// </summary>
public static class Chrome
{
    private static Look L => Look.Now;

    public static Color Cell => L.Paper.Lightened(L.OnPaper ? 0.16f : 0.055f);
    public static Color CellHover => L.Paper.Lightened(L.OnPaper ? 0.34f : 0.13f);
    public static Color Well => L.Paper.Darkened(L.OnPaper ? 0.10f : 0.28f);
    /// <summary>The slip of paper an explanation is written on.</summary>
    public static Color Slip => L.OnPaper ? L.Paper.Lightened(0.55f) : L.Paper.Darkened(0.35f);
    public static Color Line => new(L.Ink, L.OnPaper ? 0.32f : 0.20f);
    /// <summary>Edge of a panel: one line of ink or steel.</summary>
    public static Color Edge => L.OnPaper ? L.Ink : L.Trim.Darkened(0.2f);
    public static Color IconInk => L.OnPaper ? L.Trim : L.Trim.Lightened(0.15f);
    /// <summary>Ground and ink of what is in force or open: on paper the one dark thing in its row.</summary>
    private static Color Lit => L.OnPaper ? L.Trim.Darkened(0.3f) : L.Trim.Darkened(0.35f);
    private static readonly Color OnDark = new("#f6f2e4");
    public static Color Mood(int m) => m > 0 ? L.Good : m < 0 ? L.Bad : L.Ink;

    public static StyleBoxFlat Box(Color fill, Color? line = null, float x = 8, float y = 5)
    {
        var s = new StyleBoxFlat { BgColor = fill, ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y, AntiAliasing = false };
        if (line is { } c)
        {
            s.BorderColor = c;
            s.SetBorderWidthAll(1);
        }
        return s;
    }

    private static readonly Dictionary<(Color, Color, Color, bool), Texture2D> Bevels = [];

    /// <summary>A plate with an edge that catches the light: standing out of the panel, or sunk into it.</summary>
    public static StyleBoxTexture Bevel(Color top, Color bottom, Color line, bool sunk = false, float x = 8, float y = 5)
    {
        const int n = 24;
        if (!Bevels.TryGetValue((top, bottom, line, sunk), out var texture))
        {
            var image = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
            var dark = L.Paper.Darkened(0.7f);
            Color lit = new(1, 1, 0.92f, sunk ? 0.05f : 0.15f), shade = new(0, 0, 0, sunk ? 0.38f : 0.32f);
            for (int py = 0; py < n; py++)
                for (int px = 0; px < n; px++)
                {
                    int edge = Math.Min(Math.Min(px, py), Math.Min(n - 1 - px, n - 1 - py));
                    var c = edge == 0 ? dark : edge == 1 ? line : top.Lerp(bottom, (py - 2) / (n - 5f));
                    if (edge == 2 && py == 2) c = c.Blend(sunk ? shade : lit);
                    else if (edge == 2 && py == n - 3) c = c.Blend(sunk ? lit : shade);
                    image.SetPixel(px, py, c);
                }
            Bevels[(top, bottom, line, sunk)] = texture = ImageTexture.CreateFromImage(image);
        }
        return new StyleBoxTexture
        {
            Texture = texture, TextureMarginLeft = 4, TextureMarginRight = 4, TextureMarginTop = 4, TextureMarginBottom = 4,
            ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y,
        };
    }

    /// <summary>What a number or a list lies in.</summary>
    public static StyleBox CellBox(float x, float y, bool hover = false)
        => L.Raised
            ? hover ? Bevel(L.Paper.Lightened(0.10f), L.Paper.Lightened(0.03f), L.Trim, x: x, y: y) : Bevel(L.Paper.Darkened(0.34f), L.Paper.Darkened(0.20f), new Color(L.Trim, 1).Lerp(L.Paper, 0.74f), true, x, y)
            : Box(hover ? CellHover : Cell, hover ? Line : null, x, y);

    /// <summary>A card's own plate.</summary>
    public static StyleBox CardBox() => L.Raised ? Bevel(L.Paper.Lightened(0.09f), L.Paper.Lightened(0.035f), L.Trim.Lerp(L.Paper, 0.72f), x: 2, y: 2) : Box(Cell, new Color(L.Ink, 0.10f), 0, 0);

    /// <summary>A darker hollow: a card's picture, its chips, the clock.</summary>
    public static StyleBox WellBox(float x, float y, Color? line = null)
        => L.Raised ? Bevel(L.Paper.Darkened(0.46f), L.Paper.Darkened(0.32f), L.Trim.Lerp(L.Paper, 0.70f), true, x, y) : Box(Well, line, x, y);

    /// <summary>A panel's own frame: a flat sheet with one thin line around it, no shadow.</summary>
    public static StyleBoxFlat Plate(float x = 0, float y = 0) => Box(new Color(L.Paper, L.PanelAlpha), Edge, x, y);

    /// <summary>The tab a panel's title is written on: it sticks out of the sheet like a folder's, one corner cut.</summary>
    public static StyleBoxFlat Band()
    {
        var s = Box(L.Band, Edge, 12, 5);
        s.BorderWidthBottom = 0;
        s.ContentMarginRight = 8;
        s.CornerRadiusTopRight = 12;
        s.CornerDetail = 1;
        s.AntiAliasing = true;
        return s;
    }

    /// <summary>A patch of a country's colour, outlined so it shows on any ground.</summary>
    public static ColorRect Swatch(float w, float h)
    {
        var c = new ColorRect { CustomMinimumSize = new Vector2(w, h), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        c.Draw += () => c.DrawRect(new Rect2(0.5f, 0.5f, c.Size.X - 1, c.Size.Y - 1), new Color(L.Ink, 0.6f), false, 1);
        return c;
    }

    /// <summary>
    /// While a list has more than it can show, the wheel over it is the list's alone; without this the
    /// map behind zooms once the list reaches its end. A list that shows everything lets the wheel through.
    /// </summary>
    public static void KeepWheel(ScrollContainer scroll)
    {
        var bar = scroll.GetVScrollBar();
        void Fit()
        {
            scroll.MouseFilter = bar.Visible ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Pass;
            scroll.MouseForcePassScrollEvents = !bar.Visible;
        }
        bar.VisibilityChanged += Fit;
        Fit();
    }

    public static Label Label(string text, int size, Color ink, bool head = false, Font? font = null)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", ink);
        if (head) l.AddThemeFontOverride("font", L.Head);
        else if (font is not null) l.AddThemeFontOverride("font", font);
        return l;
    }

    private static readonly string[] InkStates = ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color"];

    /// <summary>Paints every state of a button.</summary>
    public static void Paint(Button b, StyleBox normal, StyleBox hover, Color ink, Color hoverInk, StyleBox? pressed = null)
    {
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("disabled", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        foreach (string s in new[] { "pressed", "hover_pressed" }) b.AddThemeStyleboxOverride(s, pressed ?? hover);
        b.AddThemeFontOverride("font", L.Ui);
        foreach (string s in InkStates) b.AddThemeColorOverride(s, s.Contains("hover") || s.Contains("pressed") ? hoverInk : ink);
        b.AddThemeColorOverride("font_disabled_color", L.InkFaint);
        b.AddThemeColorOverride("icon_disabled_color", L.InkFaint);
    }

    /// <summary>An ordinary button: raised plate; <paramref name="on"/> = in force, lit in the trim colour.</summary>
    public static void Push(Button b, bool on = false, bool main = false, bool dead = false, float x = 9, float y = 4)
    {
        if (L.Raised)
        {
            PushRaised(b, on, main, dead, x, y);
            return;
        }
        var fill = main && !dead ? L.Accent : on ? Lit : dead ? Well : CellHover;
        var line = on ? L.Trim : main && !dead ? L.Accent.Lightened(0.25f) : dead ? new Color(L.Ink, 0.10f) : new Color(L.Ink, 0.28f);
        var ink = !dead && (on || main) ? OnDark : L.Ink;
        Paint(b, Box(fill, line, x, y), Box(on ? fill : fill.Lightened(0.12f), on ? L.Trim : new Color(L.Ink, 0.6f), x, y), ink, ink);
    }

    private static void PushRaised(Button b, bool on, bool main, bool dead, float x, float y)
    {
        if (dead)
        {
            var flat = Bevel(L.Paper.Darkened(0.14f), L.Paper.Darkened(0.10f), L.Ink.Lerp(L.Paper, 0.86f), true, x, y);
            Paint(b, flat, flat, L.InkFaint, L.InkFaint);
            return;
        }
        var (top, bottom, line) = main ? (L.Accent.Lightened(0.06f), L.Accent.Darkened(0.24f), L.Accent.Lightened(0.28f))
            : on ? (L.Trim.Darkened(0.56f), L.Trim.Darkened(0.42f), L.Trim)
            : (L.Paper.Lightened(0.19f), L.Paper.Lightened(0.08f), L.Ink.Lerp(L.Paper, 0.66f));
        // sunk: a button in force stays down, any other goes down with its text while the mouse holds it
        Paint(b,
            Bevel(top, bottom, line, on, x, y),
            Bevel(top.Lightened(0.08f), bottom.Lightened(0.08f), on ? L.Trim.Lightened(0.2f) : main ? L.Accent.Lightened(0.5f) : L.Trim, on, x, y),
            on || main ? OnDark : L.Ink, OnDark,
            Pressed(Bevel(bottom.Darkened(0.12f), top.Darkened(0.12f), L.Trim, true, x, y)));
    }

    private static StyleBoxTexture Pressed(StyleBoxTexture s)
    {
        s.ContentMarginTop += 1;
        s.ContentMarginBottom -= 1;
        return s;
    }

    private static Color Open => L.OnPaper ? Lit : CellHover;
    /// <summary>The ink on what is open or chosen in a list.</summary>
    public static Color OpenInk => L.OnPaper ? OnDark : L.Ink;

    /// <summary>A tile: icon over its name. Lit with a bar along one edge while open.</summary>
    public static void Tile(Button b, bool on, Side bar)
    {
        var normal = Box(on ? Open : new Color(Cell, 0), null, 6, 6);
        normal.BorderColor = L.Accent;
        normal.SetBorderWidth(bar, on ? 3 : 0);
        var hover = (StyleBoxFlat)normal.Duplicate();
        if (!on) hover.BgColor = CellHover;
        Paint(b, normal, hover, on ? OpenInk : new Color(L.Ink, 0.86f), on ? OpenInk : L.Ink);
    }

    public static void Tab(Button b, bool on)
    {
        var normal = Box(on ? Open : Well, null, 9, 5);
        normal.BorderColor = L.Accent;
        normal.BorderWidthBottom = 2;
        if (!on) normal.BorderColor = Well;
        var hover = (StyleBoxFlat)normal.Duplicate();
        if (!on) hover.BgColor = CellHover;
        Paint(b, normal, hover, on ? OpenInk : L.OnPaper ? L.Ink : L.InkFaint, on ? OpenInk : L.Ink);
    }

    /// <summary>One line of a list the mouse can pick: no plate of its own, a thin line under it, lit when open.</summary>
    public static void ListRow(Button b, bool on)
    {
        StyleBoxFlat Row(Color fill)
        {
            var r = Box(fill, null, 8, 5);
            r.BorderColor = on ? L.Accent : new Color(L.Ink, 0.09f);
            if (on) r.BorderWidthLeft = 3;
            else r.BorderWidthBottom = 1;
            return r;
        }
        Paint(b, Row(on ? Open : new Color(Cell, 0)), Row(on ? Open : CellHover), on ? OpenInk : L.Ink, on ? OpenInk : L.Ink);
    }

    public static Button IconButton(string icon, float size, Action press, string hint = "")
    {
        var b = new Button { FocusMode = Control.FocusModeEnum.None, Icon = Icons.Get(icon), TooltipText = hint, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
        b.AddThemeConstantOverride("icon_max_width", (int)size);
        b.Pressed += press;
        return b;
    }
}
