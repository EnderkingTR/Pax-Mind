using System;
using System.Linq;
using Godot;

namespace PaxMind.Ui;

/// <summary>The parts of a <see cref="Sheet"/> about the people: groups side by side (TASARIM.md §12.14).</summary>
public partial class SheetView
{
    /// <summary>A line for each group: how many they are, a bar with a mark at the country's average, and what share protests.</summary>
    private (Control, Action<Block>) Groups(GroupsBlock shape)
    {
        var look = Look.Now;
        float narrow = _width * 0.12f, wide = _width * 0.2f;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 0);
        if (shape.Heads.Any(h => h != ""))
        {
            var heads = new HBoxContainer();
            heads.AddThemeConstantOverride("separation", 9);
            heads.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            for (int i = 0; i < 3; i++)
            {
                var l = Small(shape.Heads[i], HorizontalAlignment.Right);
                l.CustomMinimumSize = new Vector2(i == 1 ? wide + 9 + 34 : narrow, 0);
                heads.AddChild(l);
            }
            heads.AddChild(new Control());
            column.AddChild(heads);
        }
        var fills = new Action<GroupRow, double>[shape.Items.Count];
        for (int i = 0; i < fills.Length; i++)
        {
            GroupRow? now = null;
            double mean = 0;
            var (b, inside) = LineOf(column, 26);
            b.Pressed += () => Click(now!.Meta);
            var name = Chrome.Label("", 15, look.Ink, font: look.Ui);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; // so that the columns stay in line
            inside.AddChild(name);
            Label Number(float width)
            {
                var l = Chrome.Label("", 14, look.Ink, font: look.Number);
                l.HorizontalAlignment = HorizontalAlignment.Right;
                l.CustomMinimumSize = new Vector2(width, 0);
                return l;
            }
            var share = Number(narrow);
            inside.AddChild(share);
            var track = new Control { CustomMinimumSize = new Vector2(wide, 8), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            track.Draw += () =>
            {
                if (now is null) return;
                var lit = now.On && look.OnPaper;
                track.DrawRect(new Rect2(Vector2.Zero, track.Size), lit ? new Color(1, 1, 1, 0.16f) : new Color(0, 0, 0, look.OnPaper ? 0.16f : 0.38f));
                track.DrawRect(new Rect2(0, 0, Mathf.Floor(track.Size.X * Mathf.Clamp((float)now.Value, 0, 1)), track.Size.Y), lit ? RowInk(true) : look.Trim);
                track.DrawRect(new Rect2(Mathf.Floor(track.Size.X * (float)mean), -3, 2, track.Size.Y + 6), RowInk(now.On));
            };
            inside.AddChild(track);
            var value = Number(34);
            inside.AddChild(value);
            var last = Number(narrow);
            inside.AddChild(last);
            fills[i] = (x, m) =>
            {
                (now, mean) = (x, m);
                (name.Text, share.Text, value.Text, last.Text) = (x.Name, x.Share, x.ValueText, x.Last);
                foreach (var l in new[] { name, share, last }) l.AddThemeColorOverride("font_color", RowInk(x.On));
                // on a dark lit row the paper styles' red and green do not read
                value.AddThemeColorOverride("font_color", x.Mood == 0 || x.On && look.OnPaper ? RowInk(x.On) : Chrome.Mood(x.Mood));
                track.QueueRedraw();
                Chrome.ListRow(b, x.On);
            };
        }
        return (column, x =>
        {
            var g = (GroupsBlock)x;
            for (int i = 0; i < fills.Length; i++) fills[i](g.Items[i], g.Mean);
        });
    }
}
