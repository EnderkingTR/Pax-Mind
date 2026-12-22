using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PaxMind.Ui;

/// <summary>The parts of a <see cref="Sheet"/> about a place and who rules it: shares, buildings and scales (TASARIM.md §12.15).</summary>
public partial class SheetView
{
    /// <summary>A whole cut into its parts: one strip, and under it what each part is.</summary>
    private (Control, Action<Block>) Shares(SharesBlock shape)
    {
        var look = Look.Now;
        SharesBlock? now = null;
        Color Ink(int i) => i == 0 ? look.Trim : CampInks[i % CampInks.Length].Darkened(look.OnPaper ? 0.32f : 0);
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 5);
        var strip = new Control { CustomMinimumSize = new Vector2(_width, 12), MouseFilter = MouseFilterEnum.Ignore };
        strip.Draw += () =>
        {
            if (now is null) return;
            double total = now.Items.Sum(p => p.Share), at = 0;
            for (int i = 0; i < now.Items.Count; i++)
            {
                float from = Mathf.Round((float)(at / total) * strip.Size.X);
                at += now.Items[i].Share;
                float to = Mathf.Round((float)(at / total) * strip.Size.X);
                strip.DrawRect(new Rect2(from, 0, Mathf.Max(1, to - from - (i < now.Items.Count - 1 ? 1 : 0)), 12), Ink(i));
            }
        };
        column.AddChild(strip);
        var names = new HFlowContainer();
        names.AddThemeConstantOverride("h_separation", 16);
        names.AddThemeConstantOverride("v_separation", 2);
        column.AddChild(names);
        var labels = new Label[shape.Items.Count];
        for (int i = 0; i < labels.Length; i++)
        {
            var one = new HBoxContainer();
            one.AddThemeConstantOverride("separation", 6);
            one.AddChild(new ColorRect { Color = Ink(i), CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
            one.AddChild(labels[i] = Chrome.Label("", 14, look.Ink, font: look.Ui));
            names.AddChild(one);
        }
        return (column, x =>
        {
            now = (SharesBlock)x;
            for (int i = 0; i < labels.Length; i++) labels[i].Text = $"{now.Items[i].Name} {now.Items[i].Text}";
            strip.QueueRedraw();
        });
    }

    /// <summary>What stands in a place, two a row: symbol, name and a box for each level.</summary>
    private (Control, Action<Block>) Sites(SitesBlock shape)
    {
        var look = Look.Now;
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 4);
        var fills = new List<Action<Site>>();
        foreach (var s in shape.Items)
        {
            Site? now = null;
            var cell = new PanelContainer { CustomMinimumSize = new Vector2((_width - 6) / 2, 0) };
            cell.AddThemeStyleboxOverride("panel", Chrome.WellBox(8, 4));
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 9);
            cell.AddChild(row);
            row.AddChild(Icons.Rect(s.Icon, 26, Chrome.IconInk));
            var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            words.AddThemeConstantOverride("separation", 2);
            row.AddChild(words);
            var name = Chrome.Label("", 14, look.Ink, font: look.Ui);
            name.MouseFilter = MouseFilterEnum.Ignore;
            words.AddChild(name);
            const float w = 18, h = 6, gap = 3;
            var pips = new Control { CustomMinimumSize = new Vector2(s.Most * (w + gap), h + 2), MouseFilter = MouseFilterEnum.Ignore };
            pips.Draw += () =>
            {
                for (int i = 0; i < (now?.Most ?? 0); i++)
                {
                    var r = new Rect2(i * (w + gap), 0, w, h);
                    pips.DrawRect(r, i < now!.Level ? look.Trim : new Color(0, 0, 0, look.OnPaper ? 0.16f : 0.38f));
                }
            };
            words.AddChild(pips);
            Explain(cell, () => now?.Tip);
            grid.AddChild(cell);
            fills.Add(x =>
            {
                now = x;
                name.Text = x.Name;
                pips.QueueRedraw();
            });
        }
        return (grid, x => { for (int i = 0; i < fills.Count; i++) fills[i](((SitesBlock)x).Items[i]); });
    }

    /// <summary>Where someone stands between two opposites: a word at each end and a mark between them.</summary>
    private (Control, Action<Block>) Scales(ScalesBlock shape)
    {
        var look = Look.Now;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 2);
        var fills = new List<Action<Scale>>();
        foreach (var _ in shape.Items)
        {
            Scale? now = null;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            Label End(HorizontalAlignment side)
            {
                var l = Chrome.Label("", 14, look.Ink, font: look.Ui);
                l.HorizontalAlignment = side;
                l.CustomMinimumSize = new Vector2(_width * 0.27f, 0);
                return l;
            }
            var low = End(HorizontalAlignment.Right);
            var track = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(60, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            track.Draw += () =>
            {
                if (now is null) return;
                float w = track.Size.X, y = track.Size.Y / 2, x = Mathf.Round(6 + (w - 12) * Mathf.Clamp((float)now.At, 0, 1));
                track.DrawRect(new Rect2(0, y - 1, w, 2), new Color(look.Ink, 0.22f));
                track.DrawRect(new Rect2(Mathf.Floor(w / 2), y - 4, 1, 8), new Color(look.Ink, 0.45f));
                track.DrawRect(new Rect2(x - 3, y - 6, 6, 12), look.Trim);
            };
            var high = End(HorizontalAlignment.Left);
            row.AddChild(low);
            row.AddChild(track);
            row.AddChild(high);
            Explain(row, () => now?.Tip);
            column.AddChild(row);
            fills.Add(x =>
            {
                now = x;
                (low.Text, high.Text) = (x.Low, x.High);
                // the end it leans to is written plainly, the other fades
                low.AddThemeColorOverride("font_color", x.At <= 0.42 ? look.Ink : look.InkFaint);
                high.AddThemeColorOverride("font_color", x.At >= 0.58 ? look.Ink : look.InkFaint);
                track.QueueRedraw();
            });
        }
        return (column, x => { for (int i = 0; i < fills.Count; i++) fills[i](((ScalesBlock)x).Items[i]); });
    }
}
