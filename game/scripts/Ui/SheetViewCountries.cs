using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PaxMind.Ui;

/// <summary>The parts of a <see cref="Sheet"/> that show countries and what can be done toward them (TASARIM.md §12.10).</summary>
public partial class SheetView
{
    private (Control, Action<Block>) Split(SplitBlock s)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 10);
        var left = new SheetView(s.LeftWidth, Click, Hover, Leave) { SizeFlagsHorizontal = SizeFlags.Fill };
        if (s.LeftWidth < s.RightWidth) left.AddThemeConstantOverride("separation", 2); // a list beside what it lists
        var right = new SheetView(s.RightWidth, Click, Hover, Leave);
        row.AddChild(left);
        row.AddChild(new ColorRect { Color = Chrome.Line, CustomMinimumSize = new Vector2(1, 0), MouseFilter = MouseFilterEnum.Ignore });
        row.AddChild(right);
        KeepInView(row, left, right);
        return (row, x =>
        {
            left.Show(((SplitBlock)x).Left);
            right.Show(((SplitBlock)x).Right);
        });
    }

    /// <summary>Of two columns that scroll together, the shorter one stays in view once its end is reached.</summary>
    private static void KeepInView(Container row, params SheetView[] columns)
    {
        ScrollContainer? scroll = null;
        foreach (var c in columns) c.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        void Place()
        {
            if (scroll is null) return;
            // how far the row's top is above the top of the view
            float above = scroll.ScrollVertical - (row.GlobalPosition.Y - ((Control)scroll.GetChild(0)).GlobalPosition.Y);
            foreach (var c in columns)
                c.Position = new Vector2(c.Position.X, Mathf.Clamp(above + Mathf.Min(0, scroll.Size.Y - c.Size.Y), 0, Mathf.Max(0, row.Size.Y - c.Size.Y)));
        }
        void Scrolled(double _) => Place();
        row.TreeEntered += () =>
        {
            Node? up = row.GetParent();
            while (up is not null and not ScrollContainer) up = up.GetParent();
            scroll = up as ScrollContainer;
            if (scroll is not null) scroll.GetVScrollBar().ValueChanged += Scrolled;
        };
        row.TreeExiting += () =>
        {
            if (scroll is not null) scroll.GetVScrollBar().ValueChanged -= Scrolled;
            scroll = null;
        };
        row.SortChildren += Place;
    }

    private static CountryMark MarkOf(float w, float h) => new(new Vector2(w, h), new Vector2(w, h));

    private static Label Small(string text = "", HorizontalAlignment side = HorizontalAlignment.Left)
    {
        var l = Chrome.Label(text, 13, Look.Now.InkFaint);
        l.HorizontalAlignment = side;
        return l;
    }

    private (Control, Action<Block>) Roster(int count)
    {
        var look = Look.Now;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 0);
        var rows = new (Button Row, CountryMark Mark, Label Name, Label Value, RosterRow? Now)[count];
        for (int i = 0; i < count; i++)
        {
            int at = i;
            var b = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 27) };
            b.Pressed += () => Click(rows[at].Now!.Meta);
            var inside = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 8, OffsetRight = -6 };
            inside.AddThemeConstantOverride("separation", 8);
            b.AddChild(inside);
            var mark = MarkOf(24, 16);
            inside.AddChild(mark);
            var name = Chrome.Label("", 14, look.Ink, font: look.Ui);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            inside.AddChild(name);
            var value = Chrome.Label("", 14, look.Ink, font: look.Number);
            inside.AddChild(value);
            column.AddChild(b);
            rows[i] = (b, mark, name, value, null);
        }
        return (column, x =>
        {
            var items = ((RosterBlock)x).Items;
            for (int i = 0; i < count; i++)
            {
                if (rows[i].Now == items[i]) continue;
                var r = rows[i].Now = items[i];
                rows[i].Mark.Set(r.Mark.Tag, new Color(r.Mark.Colour));
                rows[i].Name.Text = r.Name;
                rows[i].Value.Text = r.Value;
                var plain = r.On && look.OnPaper ? new Color("#f6f2e4") : look.Ink;
                rows[i].Name.AddThemeColorOverride("font_color", plain);
                rows[i].Value.AddThemeColorOverride("font_color", r.Mood == 0 || r.On && look.OnPaper ? plain : Chrome.Mood(r.Mood));
                Chrome.ListRow(rows[i].Row, r.On);
            }
        });
    }

    /// <summary>
    /// Two governments face to face: flags at the sides, between them one scale from hostile to close
    /// with a pointer for each side's view of the other, and under each flag its reasons.
    /// </summary>
    private (Control, Action<Block>) Facing(FacingBlock shape)
    {
        var look = Look.Now;
        bool wide = _width > 430;
        FacingBlock? now = null;
        var fills = new List<Action<FacingBlock>>();
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 8);
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 12);
        column.AddChild(top);

        Control Side(Func<FacingBlock, Party> of, HorizontalAlignment side)
        {
            var box = new VBoxContainer { CustomMinimumSize = new Vector2(wide ? 132 : 104, 0) };
            box.AddThemeConstantOverride("separation", 0);
            var mark = MarkOf(wide ? 96 : 66, wide ? 64 : 44);
            mark.SizeFlagsHorizontal = side == HorizontalAlignment.Left ? SizeFlags.ShrinkBegin : SizeFlags.ShrinkEnd;
            box.AddChild(mark);
            box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 5) });
            Label Words(Label l)
            {
                l.HorizontalAlignment = side;
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                box.AddChild(l);
                return l;
            }
            var name = Words(Chrome.Label("", wide ? 18 : 16, look.Ink, head: true));
            var leader = Words(Chrome.Label("", 14, look.Ink));
            var title = Words(Small());
            fills.Add(f =>
            {
                var p = of(f);
                mark.Set(p.Mark.Tag, new Color(p.Mark.Colour));
                name.Text = p.Name;
                (leader.Text, title.Text) = (p.Leader, p.Title);
                leader.Visible = title.Visible = p.Leader != "";
            });
            return box;
        }

        top.AddChild(Side(f => f.Left, HorizontalAlignment.Left));
        var middle = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        middle.AddThemeConstantOverride("separation", 2);
        top.AddChild(middle);
        top.AddChild(Side(f => f.Right, HorizontalAlignment.Right));

        var word = Chrome.Label("", wide ? 22 : 18, look.Ink, head: true);
        word.HorizontalAlignment = HorizontalAlignment.Center;
        middle.AddChild(word);
        var theirs = Small(side: HorizontalAlignment.Center);
        middle.AddChild(theirs);
        var scale = new Control { CustomMinimumSize = new Vector2(60, 34), MouseFilter = MouseFilterEnum.Ignore };
        scale.Draw += () =>
        {
            if (now is null) return;
            float w = Mathf.Floor(scale.Size.X) - 12, y = Mathf.Floor(scale.Size.Y / 2);
            // hostile to close: the two outer quarters carry the colour, the middle is neither
            var bar = new Rect2(6, y - 3, w, 6);
            scale.DrawRect(bar.Grow(1), new Color(0, 0, 0, 0.45f));
            scale.DrawRect(bar, look.Ink.Lerp(look.Paper, 0.72f));
            scale.DrawRect(new Rect2(bar.Position, new Vector2(w * 0.375f, 6)), new Color(look.Bad, 0.55f));
            scale.DrawRect(new Rect2(bar.Position + new Vector2(w * 0.625f, 0), new Vector2(w * 0.375f, 6)), new Color(look.Good, 0.55f));
            void Pointer(double view, int dir)
            {
                float x = 6 + w * (Mathf.Clamp((float)view, -1, 1) + 1) / 2;
                var tip = new Vector2(x, y + 4 * dir);
                scale.DrawColoredPolygon([tip, tip + new Vector2(6, 11 * dir), tip + new Vector2(-6, 11 * dir)], look.Ink);
            }
            Pointer(now.Right.View, -1);
            Pointer(now.Left.View, 1);
        };
        middle.AddChild(scale);
        var ours = Small(side: HorizontalAlignment.Center);
        middle.AddChild(ours);
        Explain(middle, () => now?.Tip);

        var under = Chrome.Label("", 14, look.Ink);
        under.HorizontalAlignment = HorizontalAlignment.Center;
        under.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        under.CustomMinimumSize = new Vector2(_width * 0.9f, 0);
        column.AddChild(under);

        if (shape.Left.Reasons.Count + shape.Right.Reasons.Count > 0)
        {
            var ledger = new HBoxContainer();
            ledger.AddThemeConstantOverride("separation", 14);
            column.AddChild(ledger);
            Control Reasons(Func<FacingBlock, Party> of, string title, int count)
            {
                var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1, CustomMinimumSize = new Vector2(_width / 2 - 8, 0) };
                box.AddThemeConstantOverride("separation", 2);
                box.AddChild(Small(title));
                if (count == 0) box.AddChild(Chrome.Label("belirgin bir neden yok", 14, new Color(look.InkFaint, 0.8f)));
                var (list, fill) = Effects(count, 14);
                box.AddChild(list);
                fills.Add(f => fill(of(f).Reasons));
                return box;
            }
            ledger.AddChild(Reasons(f => f.Left, "Biz neden böyle bakıyoruz", shape.Left.Reasons.Count));
            ledger.AddChild(Reasons(f => f.Right, "Onlar neden böyle bakıyor", shape.Right.Reasons.Count));
        }
        return (column, x =>
        {
            now = (FacingBlock)x;
            word.Text = look.Title(now.Word);
            word.AddThemeColorOverride("font_color", Chrome.Mood(now.Mood));
            theirs.Text = $"onların bize bakışı {now.Right.ViewText}";
            ours.Text = $"bizim onlara bakışımız {now.Left.ViewText}";
            under.Text = now.Under;
            under.Visible = now.Under != "";
            foreach (var f in fills) f(now);
            scale.QueueRedraw();
        });
    }

    /// <summary>Steps under each other, all buttons of one width, and beside each what comes of it.</summary>
    private (Control, Action<Block>) Steps(StepsBlock shape)
    {
        var look = Look.Now;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 4);
        var fills = new Action<StepRow>[shape.Items.Count];
        for (int i = 0; i < fills.Length; i++)
        {
            StepRow? now = null;
            if (shape.Items[i].More is { } more)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 8);
                var words = new VBoxContainer { CustomMinimumSize = new Vector2(_width * 0.42f, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
                words.AddThemeConstantOverride("separation", 0);
                var name = Chrome.Label("", 15, look.Ink, font: look.Ui);
                name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                var note = Small();
                note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                words.AddChild(name);
                words.AddChild(note);
                var track = new Control { CustomMinimumSize = new Vector2(40, 5), MouseFilter = MouseFilterEnum.Ignore };
                track.Draw += () =>
                {
                    if (now is null) return;
                    track.DrawRect(new Rect2(Vector2.Zero, track.Size), new Color(0, 0, 0, look.OnPaper ? 0.16f : 0.38f));
                    track.DrawRect(new Rect2(0, 0, Mathf.Floor(track.Size.X * Mathf.Clamp((float)now.Share, 0, 1)), 5), now.Mood < 0 ? look.Bad : look.Trim);
                };
                words.AddChild(track);
                row.AddChild(words);
                var (choices, fill) = Buttons(more.Count, 4);
                ((FlowContainer)choices).Alignment = FlowContainer.AlignmentMode.End;
                choices.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(choices);
                var framed = new PanelContainer();
                var line = Chrome.Box(new Color(0, 0, 0, 0), null, 8, 4);
                line.BorderColor = new Color(look.Ink, 0.09f);
                line.BorderWidthBottom = 1;
                framed.AddThemeStyleboxOverride("panel", line);
                framed.AddChild(row);
                column.AddChild(framed);
                fills[i] = x =>
                {
                    now = x;
                    track.Visible = x.Share >= 0;
                    track.QueueRedraw();
                    name.Text = x.Act.Text;
                    note.Text = x.Outcome;
                    note.Visible = x.Outcome != "";
                    fill(x.More!);
                };
                continue;
            }
            var pair = new HBoxContainer();
            pair.AddThemeConstantOverride("separation", 12);
            var b = new Button { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(_width * 0.47f, 0) };
            b.AddThemeFontSizeOverride("font_size", 15);
            b.Pressed += () => { if (now?.Act is { Meta: { } meta, Refused: null }) Click(meta); };
            var outcome = Chrome.Label("", 14, look.InkFaint);
            outcome.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            outcome.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            pair.AddChild(b);
            pair.AddChild(outcome);
            column.AddChild(pair);
            fills[i] = x =>
            {
                if (now == x) return;
                now = x;
                bool dead = x.Act.Refused is not null || x.Act.Meta is null;
                b.Text = x.Act.Text;
                b.Disabled = dead;
                b.TooltipText = x.Act.Hint;
                Chrome.Push(b, main: x.Act.Main && !dead, dead: dead);
                outcome.Text = x.Act.Refused is { Length: > 0 } why ? why : x.Outcome;
                outcome.AddThemeColorOverride("font_color", dead || x.Mood == 0 ? look.InkFaint : Chrome.Mood(x.Mood));
            };
        }
        return (column, x => { for (int i = 0; i < fills.Length; i++) fills[i](((StepsBlock)x).Items[i]); });
    }
}
