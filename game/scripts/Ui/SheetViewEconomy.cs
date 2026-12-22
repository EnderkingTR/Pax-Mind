using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PaxMind.Ui;

/// <summary>The parts of a <see cref="Sheet"/> about the economy: lines over time and accounts (TASARIM.md §12.13).</summary>
public partial class SheetView
{
    /// <summary>One number a row: what it is now at the left, how it got there at the right against where it began.</summary>
    private (Control, Action<Block>) Trends(TrendsBlock shape)
    {
        var look = Look.Now;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 6);
        var fills = new List<Action<Trend>>();
        foreach (var _ in shape.Items)
        {
            Trend? now = null;
            var well = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            well.AddThemeStyleboxOverride("panel", Chrome.WellBox(10, 6));
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 10);
            well.AddChild(row);
            var words = new VBoxContainer { CustomMinimumSize = new Vector2(_width * 0.36f, 0), MouseFilter = MouseFilterEnum.Ignore };
            words.AddThemeConstantOverride("separation", look.OnPaper ? 1 : -3);
            var name = Small();
            var value = Chrome.Label("", 21, look.Ink, font: look.Number);
            var note = Small();
            foreach (var l in new[] { name, value, note })
            {
                l.MouseFilter = MouseFilterEnum.Ignore;
                words.AddChild(l);
            }
            row.AddChild(words);
            var graph = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(80, 52), MouseFilter = MouseFilterEnum.Ignore };
            graph.Draw += () =>
            {
                if (now is null) return;
                var size = graph.Size;
                var points = now.Points;
                double low = Math.Min(now.Start, points.Min()), high = Math.Max(now.Start, points.Max());
                // a small move must not look like a leap
                double room = Math.Max(high - low, now.Span), middle = (high + low) / 2;
                float Y(double v) => (float)(size.Y * (0.5 - (v - middle) / room * 0.84));
                for (float x = 0; x < size.X; x += 7) // where it began
                    graph.DrawRect(new Rect2(x, Mathf.Round(Y(now.Start)), 3, 1), new Color(look.Ink, 0.38f));
                // a year is the least the graph spans, so that a new game does not stretch two months across it
                float step = (size.X - 4) / Math.Max(12, points.Count - 1);
                var line = points.Select((p, i) => new Vector2(i * step, Y(p))).ToArray();
                if (line.Length > 1) graph.DrawPolyline(line, look.Trim, 2, true);
                graph.DrawCircle(line[^1], 3, now.Mood == 0 ? look.Trim : Chrome.Mood(now.Mood), true, -1, true);
            };
            row.AddChild(graph);
            Explain(well, () => now?.Tip);
            column.AddChild(well);
            fills.Add(x =>
            {
                now = x;
                (name.Text, value.Text, note.Text) = (x.Label, x.Value, x.Note);
                value.AddThemeColorOverride("font_color", Chrome.Mood(x.Mood));
                graph.QueueRedraw();
            });
        }
        return (column, x => { for (int i = 0; i < fills.Count; i++) fills[i](((TrendsBlock)x).Items[i]); });
    }

    /// <summary>An account: entries one under another, a line, and what they come to.</summary>
    private (Control, Action<Block>) Ledger(LedgerBlock shape)
    {
        var look = Look.Now;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 1);
        var fills = new List<Action<Entry>>();
        void Row(bool total)
        {
            Entry? now = null;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            var name = Chrome.Label("", 15, total ? look.Ink : new Color(look.Ink, 0.82f), font: total ? look.Ui : null);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(name);
            var value = Chrome.Label("", total ? 17 : 15, look.Ink, font: look.Number);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(value);
            Explain(row, () => now?.Tip);
            column.AddChild(row);
            fills.Add(x =>
            {
                now = x;
                (name.Text, value.Text) = (x.Label, x.Value);
                value.AddThemeColorOverride("font_color", Chrome.Mood(x.Mood));
            });
        }
        foreach (var _ in shape.Items) Row(false);
        if (shape.Total is not null)
        {
            column.AddChild(new ColorRect { Color = Chrome.Line, CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore });
            Row(true);
        }
        return (column, x =>
        {
            var l = (LedgerBlock)x;
            for (int i = 0; i < l.Items.Count; i++) fills[i](l.Items[i]);
            if (l.Total is not null) fills[^1](l.Total);
        });
    }
}
