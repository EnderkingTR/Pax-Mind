using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PaxMind.Ui;

/// <summary>A step the player can take. No meta or a reason in <paramref name="Refused"/> = greyed out.</summary>
public sealed record Btn(string Text, string? Meta, string? Refused = null, bool On = false, bool Main = false, string Hint = "");

/// <summary>One number with its icon and name. <paramref name="Tip"/> is a glossary key; mood +1 good, −1 bad.</summary>
public sealed record Figure(string Icon, string Label, string Value, string? Tip = null, string Note = "", int Mood = 0, string? Meta = null);

/// <summary>A cause and its size: "enflasyon  −4", green or red.</summary>
public sealed record Effect(string Label, string Value, int Mood);

/// <summary>A share as a bar with its name on the left and its number on the right; <paramref name="Mark"/> is a line to reach.</summary>
public sealed record Bar(string Label, double Share, string Value, string? Tip = null, string Note = "", bool Strong = false, double Mark = -1);

/// <summary>A small icon and text in a card: price, time.</summary>
public sealed record Chip(string Icon, string Text);

public abstract record Block;

/// <summary>Running text with BBCode; links to glossary keys explain, links with a colon act.</summary>
public sealed record TextBlock(string Text) : Block;

public sealed record HeadBlock(string Title, string? Tip, string Note) : Block;

/// <summary>A photograph by icon key (<see cref="Photos"/>), as wide as the column; nothing if there is none.</summary>
public sealed record PhotoBlock(string Key) : Block;

public sealed record StatsBlock(IReadOnlyList<Figure> Items, int Columns) : Block;

public sealed record BarsBlock(IReadOnlyList<Bar> Items) : Block;

public sealed record EffectsBlock(IReadOnlyList<Effect> Items) : Block;

public sealed record ButtonsBlock(IReadOnlyList<Btn> Items) : Block;

/// <summary>How a country is shown: its flag by tag, or a patch of this colour (html).</summary>
public sealed record Mark(string Tag, string Colour);

/// <summary>One country in a list: its mark, name and how things stand with it.</summary>
public sealed record RosterRow(Mark Mark, string Name, string Value, int Mood, string Meta, bool On);

public sealed record RosterBlock(IReadOnlyList<RosterRow> Items) : Block;

/// <summary>One of two governments facing each other, and why it sees the other as it does.</summary>
public sealed record Party(Mark Mark, string Name, string Title, string Leader, double View, string ViewText, IReadOnlyList<Effect> Reasons);

/// <summary>Two governments face to face, with their opinions of each other on one scale between them.</summary>
public sealed record FacingBlock(Party Left, Party Right, string Word, int Mood, string Under, string? Tip) : Block;

/// <summary>One division: its map symbol, name, where it is and its state; the three bars are kit, training and morale.</summary>
public sealed record UnitRow(string Icon, string Name, string Place, int Mood, double Kit, double Training, double Morale, string Meta, bool On, string Hint);

public sealed record UnitsBlock(IReadOnlyList<UnitRow> Items) : Block;

/// <summary>A line of a table of kinds: symbol (or a country's <paramref name="Mark"/>), name and a number under each heading.</summary>
public sealed record KindRow(string Icon, string Name, IReadOnlyList<string> Cells, string Meta, bool On, Mark? Mark = null, IReadOnlyList<int>? Moods = null);

public sealed record KindsBlock(IReadOnlyList<string> Heads, IReadOnlyList<KindRow> Items, bool Narrow = false) : Block;

/// <summary>A number over time. <paramref name="Span"/> is the least the graph covers from top to bottom.</summary>
public sealed record Trend(string Label, string Value, string Note, string Tip, IReadOnlyList<double> Points, double Start, double Span, int Mood);

public sealed record TrendsBlock(IReadOnlyList<Trend> Items) : Block;

/// <summary>A line of an account.</summary>
public sealed record Entry(string Label, string Value, int Mood = 0, string? Tip = null);

/// <summary>An account and what it comes to; with no total, a plain list.</summary>
public sealed record LedgerBlock(IReadOnlyList<Entry> Items, Entry? Total) : Block;

/// <summary>A group of people in a list of them; <paramref name="Value"/> is drawn as a bar.</summary>
public sealed record GroupRow(string Name, string Share, double Value, string ValueText, string Last, int Mood, string Meta, bool On);

/// <summary>Groups one under another. Three headings, or empty ones; <paramref name="Mean"/> is marked on every bar.</summary>
public sealed record GroupsBlock(IReadOnlyList<string> Heads, IReadOnlyList<GroupRow> Items, double Mean) : Block;

/// <summary>Parts of a whole, largest first.</summary>
public sealed record Part(string Name, double Share, string Text);

public sealed record SharesBlock(IReadOnlyList<Part> Items) : Block;

/// <summary>A building in a place and its level.</summary>
public sealed record Site(string Icon, string Name, int Level, int Most, string? Tip);

public sealed record SitesBlock(IReadOnlyList<Site> Items) : Block;

/// <summary>A place between two opposites, 0 at the low end and 1 at the high one.</summary>
public sealed record Scale(string Low, string High, double At, string? Tip);

public sealed record ScalesBlock(IReadOnlyList<Scale> Items) : Block;

/// <summary>One side of a war and who fights beside it.</summary>
public sealed record Belligerent(Mark Mark, string Name, string Allies);

/// <summary>One number for both sides of a war, as shares.</summary>
public sealed record DuelRow(string Label, double Left, string LeftText, double Right, string RightText, string Tip);

public sealed record DuelBlock(Belligerent Left, Belligerent Right, string Score, int Mood, string Word, string Tip, IReadOnlyList<DuelRow> Rows) : Block;

/// <summary>A rung of the ladder of a crisis: what is known of it, and what stepping back from it costs.</summary>
public sealed record Rung(string Name, string Note, string Price);

/// <summary>The ladder of a crisis; the rungs up to <paramref name="At"/> are climbed.</summary>
public sealed record LadderBlock(IReadOnlyList<Rung> Rungs, int At, string Tip) : Block;

/// <summary>What an offer is worth to a side, −1 to 1, and where it is signed: up to <paramref name="Limit"/>, or from it on if <paramref name="Least"/>.</summary>
public sealed record WorthBlock(double Value, string ValueText, string ValueTip, double Limit, string LimitText, string LimitTip, string Guess, int Mood, bool Least = false) : Block;

/// <summary>An article that can be put on the table.</summary>
public sealed record ArticleRow(string Group, string Text, string Value, int Mood, string Meta, bool On);

public sealed record ArticlesBlock(IReadOnlyList<ArticleRow> Items) : Block;

/// <summary>A camp in the chamber.</summary>
public sealed record Camp(string Name, int Seats, bool Government, string Note);

/// <summary>A legislature as it sits, camps from left to right.</summary>
public sealed record ChamberBlock(IReadOnlyList<Camp> Camps, string Big, string Small) : Block;

/// <summary>A policy and its levels; the one in force is on.</summary>
public sealed record PolicyBlock(string Name, string Tip, string Route, string State, IReadOnlyList<Btn> Levels) : Block;

/// <summary>Words to be read out, and who says them.</summary>
public sealed record LetterBlock(string Text, string Sign) : Block;

/// <summary>A step as one line: what it is, what comes of it. With <paramref name="More"/> the choices stand at its right instead, and it may have a bar.</summary>
public sealed record StepRow(Btn Act, string Outcome = "", int Mood = 0, IReadOnlyList<Btn>? More = null, double Share = -1);

public sealed record StepsBlock(IReadOnlyList<StepRow> Items) : Block;

/// <summary>Two sheets side by side.</summary>
public sealed record SplitBlock(Sheet Left, Sheet Right, float LeftWidth, float RightWidth) : Block;

/// <summary>One thing with a name: a building, a policy, a bill, a crisis. Title is plain text, body BBCode.</summary>
public sealed record Card(string Title) : Block
{
    public string? Icon { get; init; }
    /// <summary>A small picture and type, for rows of many.</summary>
    public bool Small { get; init; }
    public string? Tip { get; init; }
    public string Right { get; init; } = "";
    /// <summary>Filled and empty boxes at the right, for a level out of a most.</summary>
    public (int Level, int Most) Pips { get; init; }
    public IReadOnlyList<Chip> Chips { get; init; } = [];
    public IReadOnlyList<Effect> Effects { get; init; } = [];
    public IReadOnlyList<Bar> Bars { get; init; } = [];
    public string Body { get; init; } = "";
    /// <summary>Choices of which one is in force, side by side.</summary>
    public IReadOnlyList<Btn> Choices { get; init; } = [];
    public IReadOnlyList<Btn> Buttons { get; init; } = [];
}

/// <summary>
/// What a panel says (TASARIM.md §12.8), as blocks and without a single control: the views fill
/// one and <see cref="SheetView"/> draws it. Text is appended as to a string builder.
/// </summary>
public sealed class Sheet
{
    private readonly List<Block> _blocks = [];
    private readonly StringBuilder _text = new();

    public Sheet Append(string text)
    {
        _text.Append(text);
        return this;
    }

    public Sheet Append(char c)
    {
        _text.Append(c);
        return this;
    }

    public Sheet Head(string title, string? tip = null, string note = "") => Add(new HeadBlock(title, tip, note));
    public Sheet Stats(int columns, params IEnumerable<Figure> items) => Add(new StatsBlock(items.ToList(), columns));
    public Sheet Bars(params IEnumerable<Bar> items) => items.Any() ? Add(new BarsBlock(items.ToList())) : this;
    public Sheet Effects(params IEnumerable<Effect> items) => items.Any() ? Add(new EffectsBlock(items.ToList())) : this;
    public Sheet Steps(params IEnumerable<StepRow> items) => items.Any() ? Add(new StepsBlock(items.ToList())) : this;
    public Sheet Buttons(params IEnumerable<Btn> items) => items.Any() ? Add(new ButtonsBlock(items.ToList())) : this;

    public Sheet Add(Block b)
    {
        Flush();
        _blocks.Add(b);
        return this;
    }

    private void Flush()
    {
        string t = _text.ToString().Trim('\n');
        _text.Clear();
        if (t.Trim().Length > 0) _blocks.Add(new TextBlock(t));
    }

    public IReadOnlyList<Block> Blocks
    {
        get
        {
            Flush();
            return _blocks;
        }
    }

    /// <summary>Everything as text with its links, for the link scan and for comparing two sheets.</summary>
    public string Source
    {
        get
        {
            var sb = new StringBuilder();
            void Tip(string? key, string text) => sb.Append(key is null ? text : $"[url={key}]{text}[/url]").Append('\n');
            void Pick(string meta, string text, bool on) => sb.Append($"[url={meta}]{text}[/url]").Append(on ? "*\n" : "\n");
            void Buttons(IEnumerable<Btn> bs)
            {
                foreach (var b in bs) sb.Append(b.Meta is not null && b.Refused is null ? $"[url={b.Meta}]{b.Text}[/url]" : $"{b.Text} ({b.Refused})").Append(b.On ? "*\n" : "\n");
            }
            void Effects(IEnumerable<Effect> es) { foreach (var e in es) sb.Append($"{e.Label} {e.Value}\n"); }
            void Bars(IEnumerable<Bar> bs) { foreach (var b in bs) { Tip(b.Tip, b.Label); sb.Append($"{b.Value} {b.Note}\n"); } }
            foreach (var block in Blocks)
                switch (block)
                {
                    case TextBlock t: sb.Append(t.Text).Append('\n'); break;
                    case HeadBlock h: Tip(h.Tip, h.Title); sb.Append(h.Note).Append('\n'); break;
                    case StatsBlock s:
                        foreach (var i in s.Items) { Tip(i.Tip, i.Label); sb.Append($"{i.Value} {i.Note}\n"); if (i.Meta is not null) Tip(i.Meta, i.Label); }
                        break;
                    case BarsBlock b: Bars(b.Items); break;
                    case EffectsBlock e: Effects(e.Items); break;
                    case ButtonsBlock b: Buttons(b.Items); break;
                    case RosterBlock r:
                        foreach (var x in r.Items) { Pick(x.Meta, x.Name, x.On); sb.Append(x.Value).Append('\n'); }
                        break;
                    case TrendsBlock t:
                        foreach (var x in t.Items) { Tip(x.Tip, x.Label); sb.Append($"{x.Value} {x.Note}\n"); }
                        break;
                    case LedgerBlock l:
                        foreach (var x in l.Total is null ? l.Items : l.Items.Append(l.Total)) { Tip(x.Tip, x.Label); sb.Append(x.Value).Append('\n'); }
                        break;
                    case GroupsBlock g:
                        foreach (var x in g.Items) { Pick(x.Meta, x.Name, x.On); sb.Append($"{x.Share} {x.ValueText} {x.Last}\n"); }
                        break;
                    case DuelBlock d:
                        Tip(d.Tip, d.Word);
                        sb.Append($"{d.Score} {d.Left.Name} {d.Left.Allies} {d.Right.Name} {d.Right.Allies}\n");
                        foreach (var x in d.Rows) { Tip(x.Tip, x.Label); sb.Append($"{x.LeftText} {x.RightText}\n"); }
                        break;
                    case LadderBlock l:
                        for (int i = 0; i < l.Rungs.Count; i++) { Tip(l.Tip, l.Rungs[i].Name); sb.Append($"{l.Rungs[i].Note} {l.Rungs[i].Price} {(i <= l.At ? "+" : "")}\n"); }
                        break;
                    case WorthBlock w:
                        Tip(w.ValueTip, w.ValueText);
                        Tip(w.LimitTip, w.LimitText);
                        sb.Append(w.Guess).Append('\n');
                        break;
                    case ArticlesBlock a:
                        foreach (var x in a.Items) { Pick(x.Meta, x.Text, x.On); sb.Append($"{x.Group} {x.Value}\n"); }
                        break;
                    case SharesBlock h: sb.Append(string.Join(' ', h.Items.Select(x => $"{x.Name} {x.Text}"))).Append('\n'); break;
                    case SitesBlock h:
                        foreach (var x in h.Items) { Tip(x.Tip, x.Name); sb.Append($"{x.Level}/{x.Most}\n"); }
                        break;
                    case ScalesBlock h:
                        foreach (var x in h.Items) { Tip(x.Tip, x.Low); sb.Append(x.High).Append('\n'); }
                        break;
                    case ChamberBlock h:
                        foreach (var c in h.Camps) sb.Append($"{c.Name} {c.Seats} {c.Note}\n");
                        sb.Append($"{h.Big} {h.Small}\n");
                        break;
                    case PolicyBlock p:
                        Tip(p.Tip, p.Name);
                        sb.Append($"{p.Route} {p.State}\n");
                        Buttons(p.Levels);
                        break;
                    case LetterBlock l: sb.Append($"{l.Text} {l.Sign}\n"); break;
                    case UnitsBlock u:
                        foreach (var x in u.Items) { Pick(x.Meta, x.Name, x.On); sb.Append($"{x.Place} {x.Kit:0.00} {x.Training:0.00} {x.Morale:0.00}\n"); }
                        break;
                    case KindsBlock k:
                        foreach (var x in k.Items) { Pick(x.Meta, x.Name, x.On); sb.Append(string.Join(' ', x.Cells)).Append('\n'); }
                        break;
                    case FacingBlock f:
                        Tip(f.Tip, f.Word);
                        foreach (var side in new[] { f.Left, f.Right }) { sb.Append($"{side.Name} {side.Title} {side.Leader} {side.ViewText}\n"); Effects(side.Reasons); }
                        sb.Append(f.Under).Append('\n');
                        break;
                    case StepsBlock s:
                        foreach (var x in s.Items)
                        {
                            if (x.More is null) Buttons([x.Act]);
                            else { sb.Append(x.Act.Text).Append('\n'); Buttons(x.More); }
                            sb.Append(x.Outcome).Append('\n');
                        }
                        break;
                    case SplitBlock s: sb.Append(s.Left.Source).Append(s.Right.Source); break;
                    case Card c:
                        Tip(c.Tip, c.Title);
                        sb.Append($"{c.Right} {c.Pips} {string.Join(" ", c.Chips.Select(x => x.Text))}\n{c.Body}\n");
                        Effects(c.Effects);
                        Bars(c.Bars);
                        Buttons(c.Choices);
                        Buttons(c.Buttons);
                        break;
                }
            return sb.ToString();
        }
    }
}
