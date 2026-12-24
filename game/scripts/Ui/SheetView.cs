using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace PaxMind.Ui;

/// <summary>One number: icon, name, value. Only one that leads somewhere has a plate of its own.</summary>
public partial class StatBox : PanelContainer
{
    private readonly TextureRect _icon;
    private readonly Label _name, _value, _note;
    private Figure? _shown;

    public StatBox(Figure s, SheetView? view, Action<string>? click = null, Action<string>? hover = null, Action? leave = null)
    {
        click ??= view is null ? null : view.Click;
        hover ??= view is null ? null : view.Hover;
        leave ??= view is null ? null : view.Leave;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 7);
        AddChild(row);
        row.AddChild(_icon = Icons.Rect(s.Icon == "" ? "more" : s.Icon, 24, Chrome.IconInk));
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", -1);
        row.AddChild(column);
        column.AddChild(_name = Line(13, Look.Now.InkFaint, Look.Now.Ui));
        column.AddChild(_value = Line(17, Look.Now.Ink, Look.Now.Number));
        column.AddChild(_note = Line(13, Look.Now.InkFaint));
        MouseEntered += () =>
        {
            if (_shown?.Meta is not null) AddThemeStyleboxOverride("panel", Chrome.CellBox(7, 4, hover: true));
            if (_shown?.Tip is { } tip) hover?.Invoke(tip);
        };
        MouseExited += () =>
        {
            if (_shown?.Meta is not null) AddThemeStyleboxOverride("panel", Chrome.CellBox(7, 4));
            leave?.Invoke();
        };
        GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } && _shown?.Meta is { } meta) click?.Invoke(meta);
        };
        AddThemeStyleboxOverride("panel", s.Meta is null ? new StyleBoxEmpty { ContentMarginLeft = 4, ContentMarginTop = 1, ContentMarginBottom = 1 } : Chrome.CellBox(7, 4));
        Fill(s);
    }

    private static Label Line(int size, Color ink, Font? font = null)
    {
        var l = Chrome.Label("", size, ink, font: font);
        l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        l.MouseFilter = MouseFilterEnum.Ignore;
        return l;
    }

    public void Fill(Figure s)
    {
        if (s == _shown) return;
        if (s.Icon != _shown?.Icon && s.Icon != "") _icon.Texture = Icons.Get(s.Icon);
        _icon.Visible = s.Icon != ""; // a badge: name, number, word
        if (s.Mood != _shown?.Mood) _value.AddThemeColorOverride("font_color", Chrome.Mood(s.Mood));
        _name.Text = s.Label;
        _value.Text = s.Value;
        _note.Text = s.Note;
        _note.Visible = s.Note != "";
        MouseDefaultCursorShape = s.Meta is null ? CursorShape.Arrow : CursorShape.PointingHand;
        _shown = s;
    }
}

/// <summary>
/// Draws a <see cref="Sheet"/>. The panels are written again every day, so a block of the same
/// shape keeps its controls and only takes new words: nothing flickers and a button under the
/// mouse stays the same button.
/// </summary>
public partial class SheetView : VBoxContainer
{
    private sealed record Row(string Shape, Control Node, Action<Block> Fill);

    private static readonly Regex Acting = new(@"\[url=((?!policy:)[^\]]*:[^\]]*)\](.*?)\[/url\]", RegexOptions.Compiled);

    private readonly List<Row> _rows = [];
    private readonly float _width;

    public Action<string> Click { get; }
    public Action<string> Hover { get; }
    public Action Leave { get; }
    public string Source { get; private set; } = "";

    public SheetView(float width, Action<string> click, Action<string> hover, Action leave)
    {
        _width = width;
        // after the event that caused it: a click may take the button itself away
        Click = meta => Callable.From(() => click(meta)).CallDeferred();
        Hover = hover;
        Leave = leave;
        CustomMinimumSize = new Vector2(width, 0);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", 6);
    }

    public void Show(Sheet sheet)
    {
        string source = sheet.Source;
        if (source == Source && _rows.Count > 0) return;
        Source = source;
        var blocks = sheet.Blocks;
        for (int i = 0; i < blocks.Count; i++)
        {
            string shape = ShapeOf(blocks[i]);
            if (i < _rows.Count && _rows[i].Shape == shape)
            {
                _rows[i].Fill(blocks[i]);
                continue;
            }
            var (node, fill) = Build(blocks[i]);
            if (i < _rows.Count)
            {
                Drop(_rows[i].Node);
                _rows[i] = new Row(shape, node, fill);
            }
            else _rows.Add(new Row(shape, node, fill));
            AddChild(node);
            MoveChild(node, i);
            fill(blocks[i]);
        }
        while (_rows.Count > blocks.Count)
        {
            Drop(_rows[^1].Node);
            _rows.RemoveAt(_rows.Count - 1);
        }
    }

    /// <summary>The tallest view of at most <paramref name="room"/> that does not cut a block in two; the room itself if that would waste much of it.</summary>
    public float Snap(float room)
    {
        const string heading = nameof(HeadBlock);
        float best = 0;
        foreach (var r in _rows)
        {
            if (r.Shape == heading) continue; // a heading alone at the bottom says nothing
            var inside = r.Shape == "split" ? r.Node.GetChildren().OfType<SheetView>().MaxBy(v => v.GetCombinedMinimumSize().Y) : // the longer column is the one that gets cut
                 r.Node is GridContainer ? r.Node : null;
            var parts = inside is null ? [r.Node.Size.Y] : (inside is SheetView v ? v._rows.Where(x => x.Shape != heading).Select(x => x.Node) : inside.GetChildren().OfType<Control>()).Select(c => c.Position.Y + c.Size.Y);
            foreach (float part in parts)
                if (r.Node.Position.Y + part <= room) best = Mathf.Max(best, r.Node.Position.Y + part);
        }
        return best > room * 0.75f ? best + 2 : room;
    }

    private void Drop(Control node)
    {
        RemoveChild(node);
        node.QueueFree();
    }

    /// <summary>What decides which controls a block needs; the words are filled in afterwards.</summary>
    private static string ShapeOf(Block b) => b switch
    {
        StatsBlock s => $"stats {s.Columns} {string.Concat(s.Items.Select(i => i.Meta is null ? '-' : '+'))}",
        BarsBlock s => $"bars {s.Items.Count}",
        PhotoBlock p => $"photo {p.Key}",
        EffectsBlock s => $"effects {s.Items.Count}",
        ButtonsBlock s => $"buttons {s.Items.Count}",
        RosterBlock r => $"roster {r.Items.Count}",
        ChamberBlock h => $"chamber {string.Concat(h.Camps.Select(c => c.Government ? 'g' : 'o'))}",
        GroupsBlock g => $"groups {g.Items.Count} {string.Join(',', g.Heads)}",
        DuelBlock d => $"duel {d.Rows.Count}",
        LadderBlock l => $"ladder {l.Rungs.Count}",
        WorthBlock => "worth",
        ArticlesBlock a => $"articles {string.Join('|', a.Items.Select(x => x.Group))}",
        SharesBlock h => $"shares {h.Items.Count}",
        SitesBlock h => $"sites {string.Join(',', h.Items.Select(s => s.Icon + s.Most))}",
        ScalesBlock h => $"scales {h.Items.Count}",
        TrendsBlock t => $"trends {t.Items.Count}",
        LedgerBlock l => $"ledger {l.Items.Count} {l.Total is null}",
        PolicyBlock p => $"policy {p.Levels.Count}",
        LetterBlock => "letter",
        UnitsBlock u => $"units {u.Items.Count}",
        KindsBlock k => $"kinds {k.Items.Count} {k.Items.Any(i => i.Mark is not null)} {string.Join(',', k.Heads)}",
        FacingBlock f => $"facing {f.Left.Reasons.Count} {f.Right.Reasons.Count}",
        StepsBlock s => $"steps {string.Join(' ', s.Items.Select(i => i.More?.Count ?? -1))}",
        SplitBlock => "split",
        Card c => $"card {c.Icon} {c.Small} {c.Pips.Most} {c.Chips.Count} {c.Effects.Count} {c.Bars.Count} {c.Choices.Count} {c.Buttons.Count} {c.Body != ""} {c.Right != ""}",
        _ => b.GetType().Name,
    };

    private (Control, Action<Block>) Build(Block b)
    {
        switch (b)
        {
            case TextBlock:
            {
                var (text, set) = Text(_width);
                return (text, x => set(((TextBlock)x).Text));
            }
            case HeadBlock: return Head();
            case PhotoBlock p: return (Photos.Get(p.Key) is null ? new Control() : Photos.Frame(p.Key, Mathf.Round(_width * 0.4f)), _ => { });
            case StatsBlock s:
            {
                var grid = new GridContainer { Columns = s.Columns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                grid.AddThemeConstantOverride("h_separation", 4);
                grid.AddThemeConstantOverride("v_separation", 4);
                var boxes = s.Items.Select(i => new StatBox(i, this)).ToList();
                foreach (var box in boxes) grid.AddChild(box);
                bool leads = s.Items.Any(i => i.Meta is not null); // numbers only to read lie together in one well
                return (leads ? grid : Celled(grid), x => { for (int i = 0; i < boxes.Count; i++) boxes[i].Fill(((StatsBlock)x).Items[i]); });
            }
            case BarsBlock s:
            {
                var (node, fill) = Bars(s.Items.Count, _width);
                return (Celled(node), x => fill(((BarsBlock)x).Items));
            }
            case EffectsBlock s:
            {
                var (node, fill) = Effects(s.Items.Count);
                return (Celled(node), x => fill(((EffectsBlock)x).Items));
            }
            case ButtonsBlock s:
            {
                var (node, fill) = Buttons(s.Items.Count, 4);
                return (node, x => fill(((ButtonsBlock)x).Items));
            }
            case RosterBlock s: return Roster(s.Items.Count);
            case ChamberBlock h: return Chamber(h);
            case GroupsBlock g: return Groups(g);
            case DuelBlock d: return Duel(d);
            case LadderBlock l: return Ladder(l);
            case WorthBlock: return Worth();
            case ArticlesBlock a: return Articles(a);
            case SharesBlock h: return Shares(h);
            case SitesBlock h: return Sites(h);
            case ScalesBlock h: return Scales(h);
            case TrendsBlock t: return Trends(t);
            case LedgerBlock l: return Ledger(l);
            case PolicyBlock p: return PolicyLine(p);
            case LetterBlock: return Letter();
            case UnitsBlock u: return Units(u.Items.Count);
            case KindsBlock k: return Kinds(k);
            case FacingBlock f: return Facing(f);
            case StepsBlock s: return Steps(s);
            case SplitBlock s: return Split(s);
            case Card c: return BuildCard(c);
            default: throw new InvalidOperationException(b.GetType().Name);
        }
    }

    private static PanelContainer Celled(Control inside)
    {
        var cell = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cell.AddThemeStyleboxOverride("panel", Chrome.CellBox(9, 6));
        cell.AddChild(inside);
        return cell;
    }

    /// <summary>Shows the explanation of whatever key the control stands for at the moment.</summary>
    private void Explain(Control c, Func<string?> key)
    {
        c.MouseFilter = MouseFilterEnum.Pass;
        c.MouseEntered += () => { if (key() is { } k) Hover(k); };
        c.MouseExited += Leave;
    }

    private (Control, Action<string>) Text(float width)
    {
        var label = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, MetaUnderlined = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(width, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        label.AddThemeColorOverride("default_color", Look.Now.Ink);
        label.MetaHoverStarted += m => Hover(m.AsString());
        label.MetaHoverEnded += _ => Leave();
        label.MetaClicked += m => Click(m.AsString());
        string shown = "";
        string plate = Chrome.CellHover.Lightened(0.05f).ToHtml(false), ink = Look.Now.Ink.ToHtml(false);
        return (label, text =>
        {
            if (text == shown) return;
            shown = text;
            // a link that acts looks like a button, a glossary link like text
            label.Text = Acting.Replace(text, $"[url=$1][bgcolor=#{plate}][color=#{ink}]\u00A0$2\u00A0[/color][/bgcolor][/url]");
        });
    }

    private (Control, Action<Block>) Head()
    {
        var look = Look.Now;
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 30) };
        row.AddThemeConstantOverride("separation", 8);
        var title = Chrome.Label("", 16, look.Raised ? look.Trim.Lightened(0.25f) : look.Ink, font: look.Section);
        row.AddChild(title);
        if (look.Raised)
        {
            // a line carries the heading across the panel
            var rule = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            rule.Draw += () => rule.DrawRect(new Rect2(0, Mathf.Floor(rule.Size.Y / 2), rule.Size.X, 1), new Color(look.Trim, 0.35f));
            row.AddChild(rule);
        }
        else title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var note = Chrome.Label("", 13, look.InkFaint);
        row.AddChild(note);
        HeadBlock? now = null;
        Explain(row, () => now?.Tip);
        return (row, x =>
        {
            now = (HeadBlock)x;
            title.Text = look.Title(now.Title);
            note.Text = now.Note;
            note.Visible = now.Note != "";
        });
    }

    private (Control, Action<IReadOnlyList<Btn>>) Buttons(int count, int gap)
    {
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", gap);
        flow.AddThemeConstantOverride("v_separation", gap);
        var items = new (Button Node, Btn? Now)[count];
        for (int i = 0; i < count; i++)
        {
            int at = i;
            var b = new Button { FocusMode = FocusModeEnum.None };
            b.AddThemeFontSizeOverride("font_size", 15);
            b.Pressed += () => { if (items[at].Now is { Meta: { } meta, Refused: null }) Click(meta); };
            // a policy named by its button explains itself
            items[i].Node = b;
            flow.AddChild(b);
        }
        return (flow, now =>
        {
            for (int i = 0; i < count; i++)
            {
                if (items[i].Now == now[i]) continue;
                items[i].Now = now[i];
                var (b, x) = (items[i].Node, now[i]);
                bool dead = x.Refused is not null || (x.Meta is null && !x.On);
                b.Text = x.Refused is { Length: > 0 } why ? $"{x.Text} · {why}" : x.Text;
                b.Disabled = dead;
                b.TooltipText = x.Hint;
                Chrome.Push(b, x.On, x.Main, dead);
            }
        });
    }

    private static (Control, Action<IReadOnlyList<Effect>>) Effects(int count, int size = 15)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 1);
        var rows = new (Label Name, Label Value)[count];
        for (int i = 0; i < count; i++)
        {
            var row = new HBoxContainer();
            row.AddChild(rows[i].Name = Chrome.Label("", size, Look.Now.InkFaint.Lerp(Look.Now.Ink, 0.45f)));
            rows[i].Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            rows[i].Name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.AddChild(rows[i].Value = Chrome.Label("", size, Look.Now.Ink, font: Look.Now.Number));
            column.AddChild(row);
        }
        return (column, now =>
        {
            for (int i = 0; i < count; i++)
            {
                rows[i].Name.Text = now[i].Label;
                rows[i].Value.Text = now[i].Value;
                rows[i].Value.AddThemeColorOverride("font_color", Chrome.Mood(now[i].Mood));
            }
        });
    }

    private (Control, Action<IReadOnlyList<Bar>>) Bars(int count, float width)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 4);
        var fills = new Action<Bar>[count];
        for (int i = 0; i < count; i++)
        {
            Bar? now = null;
            var item = new VBoxContainer();
            item.AddThemeConstantOverride("separation", 0);
            column.AddChild(item);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            item.AddChild(row);
            var name = Chrome.Label("", 15, Look.Now.Ink);
            name.CustomMinimumSize = new Vector2(width * 0.52f, 0);
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart; // a long name takes a second line, it is not cut
            row.AddChild(name);
            var track = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(40, 7), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            track.Draw += () =>
            {
                track.DrawRect(new Rect2(Vector2.Zero, track.Size), new Color(0, 0, 0, Look.Now.OnPaper ? 0.16f : 0.38f));
                if (now is null) return;
                track.DrawRect(new Rect2(0, 0, Mathf.Floor(track.Size.X * Mathf.Clamp((float)now.Share, 0, 1)), track.Size.Y), now.Strong ? Look.Now.Accent : Look.Now.Trim);
                if (now.Mark >= 0) track.DrawRect(new Rect2(Mathf.Floor(track.Size.X * (float)now.Mark), -4, 2, track.Size.Y + 8), Look.Now.Ink);
            };
            row.AddChild(track);
            var value = Chrome.Label("", 15, Look.Now.Ink, font: Look.Now.Number);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.CustomMinimumSize = new Vector2(46, 0);
            row.AddChild(value);
            var note = Chrome.Label("", 13, Look.Now.InkFaint);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.CustomMinimumSize = new Vector2(width * 0.9f, 0);
            item.AddChild(note);
            Explain(row, () => now?.Tip);
            fills[i] = x =>
            {
                if (now == x) return;
                now = x;
                name.Text = x.Label;
                value.Text = x.Value;
                note.Text = x.Note;
                note.Visible = x.Note != "";
                track.QueueRedraw();
            };
        }
        return (column, now => { for (int i = 0; i < count; i++) fills[i](now[i]); });
    }

    private (Control, Action<Block>) BuildCard(Card shape)
    {
        var look = Look.Now;
        Card? now = null;
        var fills = new List<Action<Card>>();
        var plate = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        plate.AddThemeStyleboxOverride("panel", Chrome.CardBox());
        var outer = new HBoxContainer();
        outer.AddThemeConstantOverride("separation", 0);
        plate.AddChild(outer);
        float width = _width - 24;
        if (shape.Icon is { } icon)
        {
            // the picture: a dark well as tall as the card
            var well = new PanelContainer();
            well.AddThemeStyleboxOverride("panel", Chrome.WellBox(shape.Small ? 8 : 11, 8));
            well.AddChild(Icons.Rect(icon, shape.Small ? 22 : 40, Chrome.IconInk));
            outer.AddChild(well);
            width -= shape.Small ? 38 : 62;
        }
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var (side, by) in new[] { ("left", 10), ("right", 10), ("top", 6), ("bottom", 7) }) margin.AddThemeConstantOverride("margin_" + side, by);
        outer.AddChild(margin);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 5);
        margin.AddChild(column);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 8);
        column.AddChild(top);
        var title = Chrome.Label("", shape.Small ? 16 : 17, look.Ink, font: look.Raised && shape.Icon == "leader" ? look.Head : look.Ui);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(width * 0.55f, 0);
        top.AddChild(title);
        Explain(top, () => now?.Tip);
        fills.Add(c => title.Text = c.Title);
        if (shape.Right != "")
        {
            var right = Chrome.Label("", 14, look.InkFaint);
            top.AddChild(right);
            fills.Add(c => right.Text = c.Right);
        }
        if (shape.Pips.Most > 0)
        {
            const float w = 13, h = 10, gap = 4;
            int most = shape.Pips.Most;
            var pips = new Control { CustomMinimumSize = new Vector2(most * (w + gap) - gap, h), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            pips.Draw += () =>
            {
                for (int i = 0; i < most; i++)
                {
                    var r = new Rect2(i * (w + gap), 0, w, h);
                    pips.DrawRect(r, i < (now?.Pips.Level ?? 0) ? look.Trim : Chrome.Well);
                    pips.DrawRect(r.Grow(-0.5f), new Color(look.Ink, 0.35f), false, 1);
                }
            };
            top.AddChild(pips);
            fills.Add(_ => pips.QueueRedraw());
        }
        if (shape.Chips.Count > 0)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            column.AddChild(row);
            for (int i = 0; i < shape.Chips.Count; i++)
            {
                int at = i;
                var cell = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                cell.AddThemeStyleboxOverride("panel", Chrome.WellBox(7, 2));
                var inside = new HBoxContainer();
                inside.AddThemeConstantOverride("separation", 7);
                cell.AddChild(inside);
                var picture = Icons.Rect(shape.Chips[i].Icon, 17, look.InkFaint);
                inside.AddChild(picture);
                var text = Chrome.Label("", 15, look.Ink, font: look.Ui);
                inside.AddChild(text);
                row.AddChild(cell);
                fills.Add(c =>
                {
                    text.Text = c.Chips[at].Text;
                    picture.Texture = Icons.Get(c.Chips[at].Icon);
                });
            }
        }
        if (shape.Body != "")
        {
            var (body, set) = Text(width);
            column.AddChild(body);
            fills.Add(c => set(c.Body));
        }
        if (shape.Bars.Count > 0)
        {
            var (node, fill) = Bars(shape.Bars.Count, width);
            column.AddChild(node);
            fills.Add(c => fill(c.Bars));
        }
        if (shape.Effects.Count > 0)
        {
            var (node, fill) = Effects(shape.Effects.Count);
            column.AddChild(node);
            fills.Add(c => fill(c.Effects));
        }
        if (shape.Choices.Count > 0)
        {
            var (node, fill) = Buttons(shape.Choices.Count, 2);
            column.AddChild(node);
            fills.Add(c => fill(c.Choices));
        }
        if (shape.Buttons.Count > 0)
        {
            var (node, fill) = Buttons(shape.Buttons.Count, 4);
            column.AddChild(node);
            fills.Add(c => fill(c.Buttons));
        }
        return (plate, x =>
        {
            now = (Card)x;
            foreach (var f in fills) f(now);
        });
    }
}
