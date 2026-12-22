using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PaxMind.Ui;

/// <summary>The parts of a <see cref="Sheet"/> about a war and its peace: the two sides against each other, the worth of an offer, its articles (TASARIM.md §12.16).</summary>
public partial class SheetView
{
    /// <summary>Two sides at war: flags and allies at the ends, how it goes between them, and under that each number for both, growing from the middle.</summary>
    private (Control, Action<Block>) Duel(DuelBlock shape)
    {
        var look = Look.Now;
        DuelBlock? now = null;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 8);
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 12);
        column.AddChild(top);
        var fills = new List<Action<DuelBlock>>();
        Control Side(Func<DuelBlock, Belligerent> of, bool left)
        {
            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2 }; // the view may be wider than it was made
            row.AddThemeConstantOverride("separation", 12);
            var mark = MarkOf(78, 52);
            mark.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            words.AddThemeConstantOverride("separation", 0);
            var side = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            var name = Chrome.Label("", 18, look.Ink, head: true);
            var allies = Small();
            foreach (var l in new[] { name, allies })
            {
                l.HorizontalAlignment = side;
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                words.AddChild(l);
            }
            row.AddChild(left ? mark : words);
            row.AddChild(left ? words : mark);
            fills.Add(d =>
            {
                var b = of(d);
                mark.Set(b.Mark.Tag, new Color(b.Mark.Colour));
                (name.Text, allies.Text) = (b.Name, b.Allies);
            });
            return row;
        }
        top.AddChild(Side(d => d.Left, true));
        var middle = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        middle.AddThemeConstantOverride("separation", -2);
        var score = Chrome.Label("", 26, look.Ink, font: look.Number);
        score.HorizontalAlignment = HorizontalAlignment.Center;
        var word = Small(side: HorizontalAlignment.Center);
        middle.AddChild(score);
        middle.AddChild(word);
        Explain(middle, () => now?.Tip);
        top.AddChild(middle);
        top.AddChild(Side(d => d.Right, false));

        var well = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        well.AddThemeStyleboxOverride("panel", Chrome.WellBox(10, 6));
        var lines = new VBoxContainer();
        lines.AddThemeConstantOverride("separation", 3);
        well.AddChild(lines);
        column.AddChild(well);
        for (int i = 0; i < shape.Rows.Count; i++)
        {
            int at = i;
            DuelRow? r = null;
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 10);
            Label Number(HorizontalAlignment side)
            {
                var l = Chrome.Label("", 15, look.Ink, font: look.Number);
                l.HorizontalAlignment = side;
                l.CustomMinimumSize = new Vector2(44, 0);
                return l;
            }
            Control Track(bool left)
            {
                var t = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(60, 8), MouseFilter = MouseFilterEnum.Ignore };
                t.Draw += () =>
                {
                    if (r is null) return;
                    t.DrawRect(new Rect2(Vector2.Zero, t.Size), new Color(0, 0, 0, look.OnPaper ? 0.16f : 0.38f));
                    float w = Mathf.Round(t.Size.X * Mathf.Clamp((float)(left ? r.Left : r.Right), 0, 1));
                    t.DrawRect(new Rect2(left ? t.Size.X - w : 0, 0, w, t.Size.Y), left ? look.Trim : new Color(look.Ink, 0.55f));
                };
                return t;
            }
            Label ours = Number(HorizontalAlignment.Left), theirs = Number(HorizontalAlignment.Right);
            Control a = Track(true), b = Track(false);
            var label = Chrome.Label("", 14, look.Ink, font: look.Ui);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.CustomMinimumSize = new Vector2(126, 0);
            foreach (var c in new[] { ours, a, label, b, theirs }) line.AddChild(c);
            Explain(line, () => r?.Tip);
            lines.AddChild(line);
            fills.Add(d =>
            {
                r = d.Rows[at];
                (ours.Text, label.Text, theirs.Text) = (r.LeftText, r.Label, r.RightText);
                a.QueueRedraw();
                b.QueueRedraw();
            });
        }
        return (column, x =>
        {
            now = (DuelBlock)x;
            (score.Text, word.Text) = (now.Score, now.Word);
            score.AddThemeColorOverride("font_color", Chrome.Mood(now.Mood));
            foreach (var f in fills) f(now);
        });
    }

    /// <summary>The ladder of a crisis from left to right, each rung a little higher; the climbed ones are lit, the one stood on in red.</summary>
    private (Control, Action<Block>) Ladder(LadderBlock shape)
    {
        var look = Look.Now;
        LadderBlock? now = null;
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 4);
        var fills = new Action[shape.Rungs.Count];
        for (int i = 0; i < fills.Length; i++)
        {
            int at = i;
            var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1, CustomMinimumSize = new Vector2(60, 0) };
            column.AddThemeConstantOverride("separation", 0);
            var step = new Control { CustomMinimumSize = new Vector2(0, 10 + 9 * (fills.Length - 1)), MouseFilter = MouseFilterEnum.Ignore };
            step.Draw += () =>
            {
                if (now is null) return;
                float top = 9 * (fills.Length - 1 - at), w = step.Size.X, foot = step.Size.Y;
                step.DrawRect(new Rect2(0, top, w, foot - top), new Color(0, 0, 0, look.OnPaper ? 0.10f : 0.25f));
                step.DrawRect(new Rect2(0, top, w, 6), at == now.At ? look.Bad : at < now.At ? look.Trim : new Color(look.Ink, 0.22f));
            };
            column.AddChild(step);
            column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
            var name = Chrome.Label("", 15, look.Ink, font: look.Ui);
            Label note = Small(), price = Small();
            foreach (var l in new[] { name, note, price })
            {
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                column.AddChild(l);
            }
            Explain(column, () => now?.Tip);
            row.AddChild(column);
            fills[i] = () =>
            {
                var r = now!.Rungs[at];
                (name.Text, note.Text, price.Text) = (r.Name, r.Note, r.Price);
                note.Visible = r.Note != "";
                name.AddThemeColorOverride("font_color", at <= now.At ? look.Ink : look.InkFaint);
                note.AddThemeColorOverride("font_color", at == now.At ? look.Ink : look.InkFaint);
                step.QueueRedraw();
            };
        }
        return (row, x =>
        {
            now = (LadderBlock)x;
            foreach (var f in fills) f();
        });
    }

    /// <summary>What an offer is worth on one line, and the green part of it where it would be signed.</summary>
    private (Control, Action<Block>) Worth()
    {
        var look = Look.Now;
        WorthBlock? now = null;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 2);
        var words = new HBoxContainer();
        words.AddThemeConstantOverride("separation", 12);
        var value = Chrome.Label("", 15, look.Ink, font: look.Ui);
        value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Explain(value, () => now?.ValueTip);
        var limit = Chrome.Label("", 15, look.InkFaint, font: look.Ui);
        Explain(limit, () => now?.LimitTip);
        // a minus sign may come from another font and make its line taller: two of these side by side stay level
        words.CustomMinimumSize = new Vector2(0, 26);
        value.SizeFlagsVertical = limit.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        words.AddChild(value);
        words.AddChild(limit);
        column.AddChild(words);
        var line = new Control { CustomMinimumSize = new Vector2(_width, 26), MouseFilter = MouseFilterEnum.Ignore };
        line.Draw += () =>
        {
            if (now is null) return;
            float w = Mathf.Floor(line.Size.X), y = 9;
            float X(double v) => Mathf.Round(w * (Mathf.Clamp((float)v, -1, 1) + 1) / 2);
            var bar = new Rect2(0, y, w, 8);
            line.DrawRect(bar.Grow(1), new Color(0, 0, 0, 0.45f));
            line.DrawRect(bar, look.Ink.Lerp(look.Paper, 0.78f));
            float from = now.Least ? X(now.Limit) : 0, to = now.Least ? w : X(now.Limit);
            line.DrawRect(new Rect2(from, y, to - from, 8), new Color(look.Good, 0.5f));
            line.DrawRect(new Rect2(w / 2, y - 2, 1, 12), new Color(look.Ink, 0.6f)); // worth nothing to either
            line.DrawRect(new Rect2(X(now.Limit) - 1, y - 5, 2, 18), look.Ink);
            float x = Mathf.Clamp(X(now.Value), 7, w - 7);
            line.DrawColoredPolygon([new Vector2(x, y + 5), new Vector2(x + 7, y + 17), new Vector2(x - 7, y + 17)], look.Trim);
        };
        column.AddChild(line);
        var guess = Chrome.Label("", 15, look.Ink);
        column.AddChild(guess);
        return (column, x =>
        {
            now = (WorthBlock)x;
            (value.Text, limit.Text, guess.Text) = (now.ValueText, now.LimitText, now.Guess);
            guess.AddThemeColorOverride("font_color", Chrome.Mood(now.Mood));
            line.QueueRedraw();
        });
    }

    /// <summary>Articles of a peace as a list to tick, under the name of their kind.</summary>
    private (Control, Action<Block>) Articles(ArticlesBlock shape)
    {
        var look = Look.Now;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 0);
        var fills = new Action<ArticleRow>[shape.Items.Count];
        float room = _width - 8 - 6 - 16 - 44 - 2 * 9;
        for (int i = 0; i < fills.Length; i++)
        {
            if (i == 0 || shape.Items[i].Group != shape.Items[i - 1].Group)
            {
                if (i > 0) column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 7) });
                column.AddChild(Small(shape.Items[i].Group));
            }
            ArticleRow? now = null;
            var (b, inside) = LineOf(column, 28);
            b.Pressed += () => Click(now!.Meta);
            var box = new Control { CustomMinimumSize = new Vector2(16, 16), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            box.Draw += () =>
            {
                var ink = RowInk(now?.On == true);
                box.DrawRect(new Rect2(1.5f, 1.5f, 13, 13), new Color(ink, 0.7f), false, 1);
                if (now?.On == true) box.DrawPolyline([new Vector2(4, 8), new Vector2(7, 11.5f), new Vector2(13, 3)], ink, 2, true);
            };
            inside.AddChild(box);
            var name = Chrome.Label("", 15, look.Ink, font: look.Ui);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            name.VerticalAlignment = VerticalAlignment.Center;
            inside.AddChild(name);
            var value = Chrome.Label("", 15, look.Ink, font: look.Number);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.CustomMinimumSize = new Vector2(44, 0);
            inside.AddChild(value);
            fills[i] = x =>
            {
                now = x;
                (name.Text, value.Text) = (x.Text, x.Value);
                name.AddThemeColorOverride("font_color", RowInk(x.On));
                value.AddThemeColorOverride("font_color", x.Mood == 0 || x.On && look.OnPaper ? RowInk(x.On) : Chrome.Mood(x.Mood));
                float tall = look.Ui.GetMultilineStringSize(x.Text, HorizontalAlignment.Left, room, 15).Y;
                b.CustomMinimumSize = new Vector2(0, Mathf.Max(28, tall + 8));
                Chrome.ListRow(b, x.On);
                box.QueueRedraw();
            };
        }
        return (column, x => { for (int i = 0; i < fills.Length; i++) fills[i](((ArticlesBlock)x).Items[i]); });
    }
}
