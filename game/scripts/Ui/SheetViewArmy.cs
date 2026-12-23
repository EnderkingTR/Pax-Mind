using System.Linq;
using System;
using Godot;

namespace PaxMind.Ui;

/// <summary>The parts of a <see cref="Sheet"/> that show divisions and their kinds (TASARIM.md §12.11).</summary>
public partial class SheetView
{
    /// <summary>A button as wide as the list, and a row over it that lets the mouse through.</summary>
    private static (Button Row, HBoxContainer Inside) LineOf(VBoxContainer column, float height)
    {
        var b = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, height) };
        var inside = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 8, OffsetRight = -8 };
        inside.AddThemeConstantOverride("separation", 9);
        b.AddChild(inside);
        column.AddChild(b);
        return (b, inside);
    }

    private static Color RowInk(bool on) => on && Look.Now.OnPaper ? new Color("#f6f2e4") : Look.Now.Ink;

    private (Control, Action<Block>) Units(int count)
    {
        var look = Look.Now;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 0);
        var fills = new Action<UnitRow>[count];
        for (int i = 0; i < count; i++)
        {
            UnitRow? now = null;
            var (b, inside) = LineOf(column, 42);
            b.Pressed += () => Click(now!.Meta);
            var icon = Icons.Rect("u_infantry", 26, Chrome.IconInk);
            inside.AddChild(icon);
            var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            words.AddThemeConstantOverride("separation", -2);
            inside.AddChild(words);
            var name = Chrome.Label("", 14, look.Ink, font: look.Ui);
            var place = Chrome.Label("", 13, look.InkFaint);
            foreach (var l in new[] { name, place })
            {
                l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
                l.MouseFilter = MouseFilterEnum.Ignore;
                words.AddChild(l);
            }
            var state = new Control { CustomMinimumSize = new Vector2(64, 20), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            state.Draw += () =>
            {
                if (now is null) return;
                float y = 0;
                foreach (double v in new[] { now.Kit, now.Training, now.Morale })
                {
                    float w = state.Size.X;
                    state.DrawRect(new Rect2(0, y, w, 4), new Color(0, 0, 0, look.OnPaper ? 0.16f : 0.38f));
                    state.DrawRect(new Rect2(0, y, Mathf.Floor(w * Mathf.Clamp((float)v, 0, 1)), 4), v < 0.35 ? look.Bad : now.On && look.OnPaper ? RowInk(true) : look.Trim);
                    y += 8;
                }
            };
            inside.AddChild(state);
            fills[i] = x =>
            {
                if (now == x) return;
                if (now?.Icon != x.Icon) icon.Texture = Icons.Get(x.Icon);
                now = x;
                name.Text = x.Name;
                place.Text = x.Place;
                name.AddThemeColorOverride("font_color", RowInk(x.On));
                place.AddThemeColorOverride("font_color", x.On && look.OnPaper ? RowInk(true) : x.Mood != 0 ? Chrome.Mood(x.Mood) : look.InkFaint);
                icon.Modulate = x.On && look.OnPaper ? RowInk(true) : Chrome.IconInk;
                b.TooltipText = x.Hint;
                Chrome.ListRow(b, x.On);
                state.QueueRedraw();
            };
        }
        return (column, x => { for (int i = 0; i < count; i++) fills[i](((UnitsBlock)x).Items[i]); });
    }

    private (Control, Action<Block>) Kinds(KindsBlock shape)
    {
        var look = Look.Now;
        float cell = _width * (shape.Narrow || shape.Heads.Count > 2 && shape.Items.Any(i => i.Mark is not null) ? 0.14f : 0.19f);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 0);
        var heads = new HBoxContainer();
        heads.AddThemeConstantOverride("separation", 9);
        heads.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        foreach (string h in shape.Heads)
        {
            var l = Small(h, HorizontalAlignment.Right);
            l.CustomMinimumSize = new Vector2(cell, 0);
            heads.AddChild(l);
        }
        heads.AddChild(new Control()); // the rows end a little before the edge
        heads.Visible = shape.Heads.Any(h => h != "");
        column.AddChild(heads);
        var fills = new Action<KindRow>[shape.Items.Count];
        for (int i = 0; i < fills.Length; i++)
        {
            KindRow? now = null;
            var (b, inside) = LineOf(column, 31);
            b.Pressed += () => Click(now!.Meta);
            TextureRect? icon = null;
            CountryMark? mark = null;
            if (shape.Items[i].Mark is null) inside.AddChild(icon = Icons.Rect(shape.Items[i].Icon, 24, Chrome.IconInk));
            else inside.AddChild(mark = MarkOf(24, 16));
            var name = Chrome.Label("", 15, look.Ink, font: look.Ui);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            inside.AddChild(name);
            var cells = new Label[shape.Heads.Count];
            for (int c = 0; c < cells.Length; c++)
            {
                cells[c] = Chrome.Label("", 14, look.Ink, font: look.Number);
                cells[c].HorizontalAlignment = HorizontalAlignment.Right;
                cells[c].CustomMinimumSize = new Vector2(cell, 0);
                inside.AddChild(cells[c]);
            }
            fills[i] = x =>
            {
                now = x;
                name.Text = x.Name;
                name.AddThemeColorOverride("font_color", RowInk(x.On));
                if (x.Mark is { } m) mark?.Set(m.Tag, new Color(m.Colour));
                if (icon is not null) icon.Modulate = x.On && look.OnPaper ? RowInk(true) : Chrome.IconInk;
                for (int c = 0; c < cells.Length; c++)
                {
                    cells[c].Text = x.Cells[c];
                    int mood = x.Moods?[c] ?? 0;
                    cells[c].AddThemeColorOverride("font_color", mood == 0 || x.On && look.OnPaper ? RowInk(x.On) : Chrome.Mood(mood));
                }
                Chrome.ListRow(b, x.On);
            };
        }
        return (column, x => { for (int i = 0; i < fills.Length; i++) fills[i](((KindsBlock)x).Items[i]); });
    }
}
