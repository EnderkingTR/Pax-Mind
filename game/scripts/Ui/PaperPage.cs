using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PaxMind.Map;

namespace PaxMind.Ui;

/// <summary>
/// Sets one <see cref="Issue"/> as a newspaper page (TASARIM.md §12.20): a weekly front page, or a special
/// edition with one huge headline. Everything is measured first and placed by columns, so a page is full
/// but never runs over. The type and the paper are the paper's own, whatever the style of the interface.
/// </summary>
public partial class PaperPage : Control
{
    private const float W = 800, H = 967, Margin = 34, Left = Margin, Right = W - Margin, Full = Right - Left, Gap = 22;
    private static readonly Color Sheet = new("#ddd8ca"), Ink = new("#1f1d19"), Faint = new("#5b564a"), Red = new("#a3281f"), OnRed = new("#eee8d8");
    private static readonly CultureInfo Turkish = new("tr-TR");

    /// <summary>A headline or footer was clicked: "place:ID" or "view:NAME".</summary>
    public event Action<string>? Followed;
    /// <summary>-1 the issue before, +1 the next.</summary>
    public event Action<int>? Turned;
    /// <summary>The mouse rests on something with a term to explain; null = no longer.</summary>
    public event Action<string?>? Hovered;

    public Func<int, string> NameOf { get; set; } = _ => "";
    public Func<int, string> ProvinceOf { get; set; } = _ => "";
    public float FullScale { get; private set; } = 1;
    /// <summary>What did not fit though it had to; empty when the page is sound. For the link scan.</summary>
    public List<string> Faults { get; } = [];
    public IEnumerable<(string Link, string? Tip)> Links => _links.Select(l => (l.Link, l.Tip));

    private readonly record struct Link_(Rect2 Area, string Link, string? Tip);

    private readonly Font _text = Look.Now.Named("PTSerif-Regular"), _bold = Look.Now.Named("PTSerif-Bold"), _italic = Look.Now.Named("PTSerif-Italic"),
        _narrow = Look.Now.Named("BarlowSemiCondensed-Medium"), _black = Look.Now.Named("BarlowSemiCondensed-Bold");
    private readonly List<Action> _draw = [];
    private readonly List<Link_> _links = [];
    private readonly PaperMap _map;
    private int _hover = -1;

    public PaperPage(ShaderMaterial material, MapData data)
    {
        Size = new Vector2(W, H);
        PivotOffset = Size / 2;
        ClipContents = false;
        AddChild(_map = new PaperMap(material, data, _bold, _text) { NameOf = c => NameOf(c), ProvinceOf = p => ProvinceOf(p) });
        MouseExited += () => Hover(-1);
    }

    public PaperPage() => _map = null!; // Godot needs one

    /// <summary>As large as the window allows, in its middle.</summary>
    public void Fit()
    {
        if (!IsInsideTree()) return;
        var view = GetViewportRect().Size;
        FullScale = Mathf.Min(1, Mathf.Min((view.Y - 28) / H, (view.X - 28) / W));
        Position = (view - Size) / 2;
        Scale = Vector2.One * FullScale;
    }

    public void Show(Issue issue, Issue? before, Issue? after)
    {
        _draw.Clear();
        _links.Clear();
        Faults.Clear();
        _hover = -1;
        if (issue.Special) SetSpecial(issue);
        else SetWeekly(issue);
        SetFooter(before, after);
        Fit();
        QueueRedraw();
    }

    // ---- the two pages -----------------------------------------------------------------------

    private void SetWeekly(Issue issue)
    {
        _onRed = false;
        Words(Left, 20, Full, "DÜNYA POSTASI", _bold, 62, Ink, center: true, leading: 1.0f);
        float y = 98;
        Rule(Left, y, Full, 1);
        Words(Left + 2, y + 4, Full, issue.Date, _text, 14, Ink);
        Words(Left, y + 4, Full, issue.Edition, _text, 14, Ink, center: true);
        Words(Left, y + 4, Full - 2, $"Sayı {issue.Number}", _text, 14, Ink, right: true);
        Double(Left, y + 27, Full);

        y = 138;
        int size = 44;
        while (size > 30 && Lines(issue.Lead.Head, _bold, size, Full) > 2) size -= 2;
        y += Headline(Left, y, Full, issue.Lead, issue.Lead.Head, _bold, size, center: true, leading: 1.08f) + 10;

        const float bottom = 706, wide = 478;
        float side = Left + wide + 2 * Gap, sideWidth = Right - side;
        LeadBlock(issue, y, bottom, wide, 180, 400);
        Upright(Left + wide + Gap, y + 4, bottom);

        var rest = new Queue<Story>(issue.Stories);
        float end = bottom;
        if (issue.Figures.Count > 0) end = Figures(issue, side, bottom, sideWidth) - 12;
        var boards = issue.Boards.ToList();
        Boards(boards, side, Fill(rest, side, y, sideWidth, end, first: 22), sideWidth, end, leave: 3);

        Double(Left, bottom + 10, Full);
        const float low = bottom + 24, floor = 922;
        float third = (Full - 4 * Gap) / 3;
        float[] at = [Left, Left + third + 2 * Gap, Left + 2 * (third + 2 * Gap)];
        Upright(at[1] - Gap, low, floor);
        Upright(at[2] - Gap, low, floor);
        var quotes = new Queue<Quote>(issue.Quotes);
        // the last column belongs to the standing ones; they also fill what the news leaves
        Quoted(quotes, at[2], Boards(boards, at[2], low, third, floor), third, floor, 1);
        for (int k = 0; k < 2; k++) Quoted(quotes, at[k], Boards(boards, at[k], Fill(rest, at[k], low, third, floor), third, floor), third, floor, 2);
    }

    private void SetSpecial(Issue issue)
    {
        _onRed = true;
        _draw.Add(() => DrawRect(new Rect2(0, 0, W, 78), Red));
        Words(Left, 13, Full, "DÜNYA POSTASI", _black, 46, OnRed, leading: 1.1f);
        Words(Left, 15, Full, "ÖZEL BASKI", _black, 20, OnRed, right: true);
        Words(Left, 41, Full, issue.Date, _narrow, 17, OnRed, right: true);

        string shout = (issue.Lead.Shout.Length > 0 ? issue.Lead.Shout : issue.Lead.Head).ToUpper(Turkish);
        int size = 150;
        while (size > 64 && Wide(shout, _black, size) > Full) size -= 2;
        float y = 92 + Headline(Left, 92, Full, issue.Lead, shout, _black, size, center: false, leading: 1.02f);
        if (issue.Lead.Shout.Length > 0) y += Words(Left, y + 6, Full, issue.Lead.Head, _narrow, 27, Ink, leading: 1.12f) + 6;
        y += 12;

        const float low = 728, floor = 922;
        LeadBlock(issue, y, low - 14, Full, 200, 460, issue.Lead.Photo);

        _draw.Add(() => DrawRect(new Rect2(Left, low - 4, Full, 4), Red));
        float third = (Full - 4 * Gap) / 3;
        float[] at = [Left, Left + third + 2 * Gap, Left + 2 * (third + 2 * Gap)];
        Upright(at[1] - Gap, low + 10, floor);
        Upright(at[2] - Gap, low + 10, floor);
        var rest = new Queue<Story>(issue.Stories);
        var quotes = new Queue<Quote>(issue.Quotes);
        var boards = issue.Boards.ToList();
        for (int k = 0; k < 2; k++) Quoted(quotes, at[k], Boards(boards, at[k], Fill(rest, at[k], low + 10, third, floor), third, floor), third, floor, 1);
        if (issue.Figures.Count > 0) Figures(issue, at[2], low + 10 + FiguresHeight(issue), third);
        else Boards(boards, at[2], low + 10, third, floor);
    }

    /// <summary>The picture takes what the text under it leaves.</summary>
    private void LeadBlock(Issue issue, float top, float bottom, float width, float least, float most, string? photo = null)
    {
        const int size = 16;
        const float leading = 1.33f;
        float half = (width - Gap) / 2;
        string body = issue.LeadMore.Length > 0 ? $"{issue.Lead.Body} {issue.LeadMore}" : issue.Lead.Body;
        bool steps = issue.Background.Count > 0;
        float Past() => 25 + issue.Background.Sum(d => High([(d.Date + ": ", _bold), (d.Text, _text)], 14.5f, half, 1.3f) + 3);
        float text = steps ? Mathf.Max(High([(body, _text)], size, half, leading), Past()) : High([(body, _text)], size, width, leading);
        float picture = Mathf.Clamp(bottom - top - text - 28, least, most);
        if (top + picture + text + 27 > bottom + 4) Faults.Add($"lead runs over by {top + picture + text + 27 - bottom:0}");

        var place = new Rect2(Left, top, width, picture);
        string caption = issue.Map.Share.Any(s => s > 0) && issue.Lead.Countries.Any(c => Touched(issue.Map, c)) ? "Taralı yerler işgal altında." : "Harita: Dünya Postası.";
        if (photo is not null && Photos.Get(photo) is { } picked)
        {
            _draw.Add(() => Printed(picked, place));
            var inset = new Rect2(place.End.X - 270, place.End.Y - 168, 262, 160);
            _draw.Add(() => DrawRect(inset.Grow(6), Sheet));
            _draw.Add(() => DrawRect(inset.Grow(6), Ink, false, 1));
            _map.Print(issue, inset);
            caption = "Fotoğraf: arşiv. " + (caption.StartsWith("Taralı") ? caption : "");
        }
        else _map.Print(issue, place);
        float y = place.End.Y + 4;
        Words(Left, y, width, caption, _italic, 13, Ink);
        y += 23;
        Words(Left, y, steps ? half : width, body, _text, size, Ink, leading: leading);
        if (!steps) return;
        float x = Left + half + Gap;
        y = Heading(x, y - 1, half, "Nasıl gelindi");
        foreach (var d in issue.Background) y += Runs(x, y, half, [(d.Date + ": ", _bold), (d.Text, _text)], 14.5f, 1.3f) + 3;
    }

    private static bool Touched(MapMoment map, int country)
    {
        for (int p = 1; p < map.Owner.Length; p++)
            if (map.Share[p] > 0 && (map.Owner[p] == country + 1 || map.Occupier[p] == country + 1)) return true;
        return false;
    }

    private void SetFooter(Issue? before, Issue? after)
    {
        const float y = 934;
        Rule(Left, y, Full, 1);
        static string Name(Issue i) => i.Special ? $"{i.Date} özel baskısı" : $"{i.Date} sayısı";
        if (before is not null) FootLink(Left, y + 4, "‹ " + Name(before), "turn:-1", false);
        if (after is not null) FootLink(Left, y + 4, Name(after) + " ›", "turn:+1", true);
        if (before is null || after is null)
            Words(Left, y + 4, Full, "Haberin yerine gitmek için başlığa tıkla", _italic, 13.5f, Faint, center: before is null && after is null, right: after is null && before is not null);
        // the corner that closes it
        bool red = _onRed;
        var c = new Vector2(W - 15, 15);
        _links.Add(new(new Rect2(c - new Vector2(13, 13), new Vector2(26, 26)), "close:", null));
        _draw.Add(() =>
        {
            var ink = red ? OnRed : Faint;
            DrawLine(c - new Vector2(5, 5), c + new Vector2(5, 5), ink, 1.6f, true);
            DrawLine(c + new Vector2(-5, 5), c + new Vector2(5, -5), ink, 1.6f, true);
        });
    }

    private bool _onRed;

    private void FootLink(float x, float y, string text, string link, bool right)
    {
        float w = Wide(text, _text, 14);
        float at = right ? Right - w : x;
        Words(at, y, w + 4, text, _text, 14, Ink);
        _links.Add(new(new Rect2(at, y, w, 20), link, null));
    }

    // ---- columns -------------------------------------------------------------------------------

    /// <summary>Stories one under another while they fit whole; returns where the column ends.</summary>
    private float Fill(Queue<Story> rest, float x, float y, float width, float bottom, float first = 18)
    {
        bool any = false;
        var skipped = new List<Story>();
        while (rest.Count > 0)
        {
            var s = rest.Dequeue();
            float size = any ? 17.5f : first;
            float head = High([(s.Head, _bold)], size, width, 1.14f), body = High([(s.Body, _text)], 15, width, 1.32f);
            float need = head + 2 + body + (any ? 17 : 0);
            if (y + need > bottom)
            {
                skipped.Add(s);
                if (skipped.Count > 3) break;
                continue;
            }
            if (any)
            {
                Rule(x, y + 8, width, 1, 0.35f);
                y += 17;
            }
            y += Headline(x, y, width, s, s.Head, _bold, size, false, 1.14f) + 2;
            y += Words(x, y, width, s.Body, _text, 15, Ink, leading: 1.32f);
            any = true;
        }
        // what was too long for this column may suit the next
        var left = skipped.Concat(rest).ToList();
        rest.Clear();
        foreach (var s in left) rest.Enqueue(s);
        return any ? y + 14 : y;
    }

    private void Quoted(Queue<Quote> quotes, float x, float y, float width, float bottom, int most)
    {
        for (; most > 0 && quotes.Count > 0; most--)
        {
            var q = quotes.Peek();
            float need = High([(q.Text, _italic)], 16.5f, width - 12, 1.25f) + High([(q.By, _text)], 13, width - 12, 1.3f) + 4;
            if (y + need > bottom) return;
            quotes.Dequeue();
            float top = y;
            y += Words(x + 12, y, width - 12, q.Text, _italic, 16.5f, Ink, leading: 1.25f) + 4;
            y += Words(x + 12, y, width - 12, q.By, _text, 13, Faint, leading: 1.3f);
            float end = y;
            _draw.Add(() => DrawRect(new Rect2(x, top + 2, 3, end - top - 4), Ink));
            y += 12;
        }
    }

    /// <summary>Standing columns, each with as many lines as there is room for but never fewer than two of several.</summary>
    private float Boards(List<Board> boards, float x, float y, float width, float bottom, int leave = 0)
    {
        foreach (var board in boards.ToList())
        {
            if (boards.Count <= leave) break;
            float need = 25 + board.Briefs.Take(2).Sum(b => BriefHeight(b, width) + 3);
            if (y + need > bottom) continue;
            boards.Remove(board);
            y = Heading(x, y, width, board.Title);
            foreach (var b in board.Briefs)
            {
                if (y + BriefHeight(b, width) > bottom) break;
                y += Runs(x, y, width, [(b.Who + ": ", _bold), (b.Text, _text)], 14.5f, 1.28f) + 3;
            }
            y += 10;
        }
        return y;
    }

    private float BriefHeight(Brief b, float width) => High([(b.Who + ": ", _bold), (b.Text, _text)], 14.5f, width, 1.28f);

    private static float FiguresHeight(Issue issue) => 26 + issue.Figures.Count * 25;

    /// <summary>The table of numbers, its foot at the given line; returns where it begins.</summary>
    private float Figures(Issue issue, float x, float bottom, float width)
    {
        float top = bottom - FiguresHeight(issue), y = Heading(x, top, width, "Rakamlar");
        foreach (var f in issue.Figures)
        {
            Words(x, y, width, f.Name, _text, 15, Ink);
            Words(x, y, width - 40, f.Value, _bold, 15, Ink, right: true);
            Words(x, y + 1, width, f.Change, _narrow, 14, Faint, right: true);
            _links.Add(new(new Rect2(x, y, width, 24), "", f.Tip));
            y += 25;
            Rule(x, y - 3, width, 1, 0.22f);
        }
        return top;
    }

    private float Heading(float x, float y, float width, string text)
    {
        Words(x, y, width, text.ToUpper(Turkish), _black, 15, Ink);
        Rule(x, y + 19, width, 1);
        return y + 25;
    }

    // ---- setting type --------------------------------------------------------------------------

    private static float Wide(string text, Font font, float size) => font.GetStringSize(text, HorizontalAlignment.Left, -1, (int)size).X * size / (int)size;

    private int Lines(string text, Font font, float size, float width) => Set([(text, font)], size, width).GetLineCount();

    private static TextParagraph Set((string Text, Font Font)[] runs, float size, float width)
    {
        var p = new TextParagraph { Width = width, BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.TrimStartEdgeSpaces | TextServer.LineBreakFlag.TrimEndEdgeSpaces };
        foreach (var (text, font) in runs) p.AddString(text, font, (int)Mathf.Round(size));
        return p;
    }

    private static float High((string Text, Font Font)[] runs, float size, float width, float leading) => Mathf.Ceil(Set(runs, size, width).GetLineCount() * size * leading);

    private float Runs(float x, float y, float width, (string Text, Font Font)[] runs, float size, float leading, Color? color = null, bool center = false, bool right = false)
    {
        var p = Set(runs, size, width);
        int n = p.GetLineCount();
        float step = size * leading;
        var ink = color ?? Ink;
        _draw.Add(() =>
        {
            for (int i = 0; i < n; i++)
            {
                float w = p.GetLineWidth(i), high = p.GetLineSize(i).Y;
                p.DrawLine(GetCanvasItem(), new Vector2(x + (center ? (width - w) / 2 : right ? width - w : 0), y + i * step + (step - high) / 2), i, ink);
            }
        });
        return Mathf.Ceil(n * step);
    }

    private float Words(float x, float y, float width, string text, Font font, float size, Color ink, bool center = false, bool right = false, float leading = 1.3f)
        => text.Length == 0 ? 0 : Runs(x, y, width, [(text, font)], size, leading, ink, center, right);

    private float Headline(float x, float y, float width, Story s, string text, Font font, float size, bool center, float leading)
    {
        float high = Words(x, y, width, text, font, size, Ink, center, leading: leading);
        int me = _links.Count;
        _links.Add(new(new Rect2(x, y, width, high), s.Link, s.Tip));
        _draw.Add(() =>
        {
            if (_hover == me) DrawRect(new Rect2(x, y + high - 1, width, 1.5f), Red);
        });
        return high;
    }

    private void Rule(float x, float y, float width, float thick, float strength = 1) => _draw.Add(() => DrawRect(new Rect2(x, y, width, thick), new Color(Ink, strength)));

    private void Double(float x, float y, float width)
    {
        Rule(x, y, width, 1);
        Rule(x, y + 3, width, 1);
    }

    private void Upright(float x, float top, float bottom) => _draw.Add(() => DrawRect(new Rect2(x, top, 1, bottom - top), new Color(Ink, 0.45f)));

    // ---- printing ------------------------------------------------------------------------------

    private void Printed(Texture2D picture, Rect2 place)
    {
        // cut to the frame, never stretched
        var full = picture.GetSize();
        float scale = Mathf.Max(place.Size.X / full.X, place.Size.Y / full.Y);
        var part = place.Size / scale;
        DrawTextureRectRegion(picture, place, new Rect2((full - part) / 2, part), Sheet);
        Dots(this, place);
        DrawRect(place, Ink, false, 1);
    }

    private static ImageTexture? _screen;

    /// <summary>The dots of the press over a picture.</summary>
    public static void Dots(CanvasItem on, Rect2 place)
    {
        if (_screen is null)
        {
            const int n = 64; // rows of dots at forty-five degrees
            var image = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    image.SetPixel(x, y, new Color(0, 0, 0, x % 4 == y % 4 && x % 2 == 0 ? 0.26f : 0));
            _screen = ImageTexture.CreateFromImage(image);
        }
        on.DrawTextureRect(_screen, place, true);
    }

    public override void _Draw()
    {
        // the sheet, its shadow, a fold across the middle and paper a little darker at the edges
        for (int i = 6; i > 0; i--) DrawRect(new Rect2(-i * 2, 2 - i, W + i * 4, H + i * 4), new Color(0, 0, 0, 0.055f));
        DrawRect(new Rect2(0, 0, W, H), Sheet);
        for (int i = 0; i < 26; i++) DrawRect(new Rect2(i, i, W - 2 * i, H - 2 * i), new Color(0.29f, 0.25f, 0.14f, 0.075f * (1 - i / 26f) * (1 - i / 26f)), false, 1);
        foreach (var d in _draw) d();
        for (int i = 0; i < 9; i++) DrawRect(new Rect2(0, H / 2 + i, W, 1), new Color(0.15f, 0.12f, 0.05f, 0.09f * (1 - i / 9f)));
        DrawRect(new Rect2(0, H / 2 - 1, W, 1), new Color(1, 1, 0.95f, 0.18f));
    }

    // ---- the mouse -----------------------------------------------------------------------------

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m) Hover(_links.FindLastIndex(l => l.Area.HasPoint(m.Position)));
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } b) return;
        AcceptEvent();
        int at = _links.FindLastIndex(l => l.Area.HasPoint(b.Position));
        if (at < 0 || _links[at].Link.Length == 0) return;
        Click(_links[at].Link);
    }

    public void Click(string link)
    {
        if (link.StartsWith("turn:")) Turned?.Invoke(link == "turn:-1" ? -1 : 1);
        else Followed?.Invoke(link);
    }

    private void Hover(int at)
    {
        if (at == _hover) return;
        _hover = at;
        MouseDefaultCursorShape = at >= 0 && _links[at].Link.Length > 0 ? CursorShape.PointingHand : CursorShape.Arrow;
        Hovered?.Invoke(at >= 0 ? _links[at].Tip : null);
        QueueRedraw();
    }
}
