using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PaxMind.Ui;

/// <summary>The parts of a <see cref="Sheet"/> about the state: the chamber, policies and the text of an address (TASARIM.md §12.12).</summary>
public partial class SheetView
{
    // the camps out of government; the government has the accent colour
    private static readonly Color[] CampInks = [new("#a89a6a"), new("#7089a0"), new("#8a6f86"), new("#6f8f7a")];

    /// <summary>
    /// The chamber as it sits: a half circle with one dot for each seat, the government at the right,
    /// and under it who holds how many.
    /// </summary>
    private (Control, Action<Block>) Chamber(ChamberBlock shape)
    {
        var look = Look.Now;
        ChamberBlock? now = null;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 6);
        float outer = _width / 2 - 14, height = outer + 12;
        var hall = new Control { CustomMinimumSize = new Vector2(_width, height), MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(hall);

        Color Ink(int camp) => shape.Camps[camp].Government ? look.Accent : CampInks[shape.Camps.Take(camp).Count(c => !c.Government) % CampInks.Length].Darkened(look.OnPaper ? 0.32f : 0);
        hall.Draw += () =>
        {
            if (now is null) return;
            int total = now.Camps.Sum(c => c.Seats);
            if (total == 0) return;
            var middle = new Vector2(hall.Size.X / 2, height - 6);
            int rows = Math.Clamp((int)Math.Round(Math.Sqrt(total) / 2.2), 2, 11);
            float inner = outer * 0.46f, gap = (outer - inner) / (rows - 1);
            var radii = Enumerable.Range(0, rows).Select(r => inner + gap * r).ToArray();
            float length = Mathf.Pi * radii.Sum(), dot = Mathf.Min(gap, length / total) * 0.41f;
            var seats = new List<(float Angle, float Radius)>();
            int left = total;
            for (int r = 0; r < rows; r++)
            {
                // each row as many as its length allows; the last takes what is left
                int n = r == rows - 1 ? left : Math.Min(left, (int)Math.Round(total * Mathf.Pi * radii[r] / length));
                left -= n;
                for (int i = 0; i < n; i++) seats.Add((n == 1 ? Mathf.Pi / 2 : Mathf.Pi * i / (n - 1), radii[r]));
            }
            int at = 0;
            var ordered = seats.OrderBy(s => s.Angle).ThenBy(s => s.Radius).ToList();
            for (int c = 0; c < now.Camps.Count; c++)
                for (int i = 0; i < now.Camps[c].Seats; i++, at++)
                {
                    var (angle, radius) = ordered[at];
                    hall.DrawCircle(middle + new Vector2(-Mathf.Cos(angle), -Mathf.Sin(angle)) * radius, dot, Ink(c), true, -1, true);
                }
        };
        // in the hollow of the half circle: what the government has, and what it takes
        var words = new VBoxContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1, GrowHorizontal = GrowDirection.Both, GrowVertical = GrowDirection.Begin, MouseFilter = MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", -4);
        var big = Chrome.Label("", 34, look.Ink, font: look.Number);
        var small = Small(side: HorizontalAlignment.Center);
        big.HorizontalAlignment = HorizontalAlignment.Center;
        big.MouseFilter = small.MouseFilter = MouseFilterEnum.Ignore;
        words.AddChild(big);
        words.AddChild(small);
        hall.AddChild(words);

        var fills = new List<Action<ChamberBlock>>();
        for (int i = 0; i < shape.Camps.Count; i++)
        {
            int at = i;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            var patch = new ColorRect { Color = Ink(i), CustomMinimumSize = new Vector2(11, 11), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(patch);
            var name = Chrome.Label("", 15, look.Ink);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(name);
            var share = Small(side: HorizontalAlignment.Right);
            row.AddChild(share);
            var seats = Chrome.Label("", 15, look.Ink, font: look.Number);
            seats.HorizontalAlignment = HorizontalAlignment.Right;
            seats.CustomMinimumSize = new Vector2(36, 0);
            row.AddChild(seats);
            column.AddChild(row);
            fills.Add(x =>
            {
                var c = x.Camps[at];
                name.Text = c.Name;
                share.Text = c.Note;
                seats.Text = $"{c.Seats}";
            });
        }
        return (column, x =>
        {
            if (now is { } old && old.Camps.SequenceEqual(((ChamberBlock)x).Camps)) return;
            now = (ChamberBlock)x;
            (big.Text, small.Text) = (now.Big, now.Small);
            foreach (var f in fills) f(now);
            hall.QueueRedraw();
        });
    }

    /// <summary>A policy: its name, how it is changed, and its levels as one switch across the row.</summary>
    private (Control, Action<Block>) PolicyLine(PolicyBlock shape)
    {
        var look = Look.Now;
        PolicyBlock? now = null;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 3);
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 8);
        column.AddChild(top);
        var name = Chrome.Label("", 15, look.Ink, font: look.Ui);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        top.AddChild(name);
        var route = Small(side: HorizontalAlignment.Right);
        route.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        top.AddChild(route);
        Explain(top, () => now?.Tip);
        var levels = new HBoxContainer();
        levels.AddThemeConstantOverride("separation", 2);
        column.AddChild(levels);
        var buttons = new Button[shape.Levels.Count];
        for (int i = 0; i < buttons.Length; i++)
        {
            int at = i;
            var b = buttons[i] = new Button
            {
                FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1,
                CustomMinimumSize = new Vector2((_width - 2 * (buttons.Length - 1)) / buttons.Length, 0), ClipText = true,
            };
            b.AddThemeFontSizeOverride("font_size", 14);
            b.Pressed += () => { if (now?.Levels[at] is { Meta: { } meta, Refused: null }) Click(meta); };
            levels.AddChild(b);
        }
        var state = Chrome.Label("", 14, look.OnPaper ? look.Trim : look.Trim.Lightened(0.2f));
        state.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        state.CustomMinimumSize = new Vector2(_width * 0.9f, 0);
        column.AddChild(state);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        return (column, x =>
        {
            now = (PolicyBlock)x;
            (name.Text, route.Text, state.Text) = (now.Name, now.Route, now.State);
            state.Visible = now.State != "";
            for (int i = 0; i < buttons.Length; i++)
            {
                var l = now.Levels[i];
                bool dead = !l.On && (l.Meta is null || l.Refused is not null);
                buttons[i].Text = l.Text;
                buttons[i].Disabled = dead;
                buttons[i].TooltipText = l.Hint;
                Chrome.Push(buttons[i], on: l.On, dead: dead);
            }
        });
    }

    /// <summary>Words to be read out, on a slip of their own, with who says them under it.</summary>
    private (Control, Action<Block>) Letter()
    {
        var look = Look.Now;
        var slip = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        slip.AddThemeStyleboxOverride("panel", Chrome.Box(Chrome.Slip, new Color(look.Ink, 0.16f), 14, 12));
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        slip.AddChild(column);
        var text = Chrome.Label("", 18, look.Ink, font: look.Head);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(_width - 32, 0);
        column.AddChild(text);
        var sign = Small(side: HorizontalAlignment.Right);
        column.AddChild(sign);
        return (slip, x => (text.Text, sign.Text) = (((LetterBlock)x).Text, ((LetterBlock)x).Sign));
    }
}
