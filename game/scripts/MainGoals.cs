using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PaxMind.Core.Conflict;
using PaxMind.Core.Goals;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// National goals and the length of a game (TASARIM.md §5.3, §12.25): the three goals picked with the
/// country, how they stand, and what history says of the term. The score is kept here, beside the
/// simulation: the world does not know what the player is after.
/// </summary>
public partial class Main
{
    /// <summary>What the player set out to do.</summary>
    /// <param name="Years">Length of the term, 0 = no end.</param>
    /// <param name="Judged">The term is over and judged; the game goes on without one.</param>
    private sealed record Charter(int Years, int From, List<Goal> Goals, Chronicle Past, bool Judged = false);

    private static readonly (int Years, string Name)[] Terms = [(10, "10 yıl"), (25, "25 yıl"), (0, "Sınırsız")];

    private static readonly (string Key, string Name)[] GoalAreas = [("economy", "Ekonomi"), ("people", "Toplum"), ("abroad", "Dış siyaset"), ("defence", "Savunma")];

    private GoalDefinition _goalDefs = null!;
    private Charter? _charter;

    // the page of the new game where they are picked
    private Control _filePage = null!, _goalPage = null!;
    private SheetView _goalSheet = null!, _goalNote = null!; // the list, and what the last one touched asks
    private ScrollContainer _goalScroll = null!;
    private Label _goalTitle = null!;
    private Button _termButton = null!;
    private readonly Dictionary<int, Button> _termButtons = [];
    private readonly List<string> _goalPicks = [];
    private int _pickYears = 10;
    private string _goalShown = "";

    // ---- picking ---------------------------------------------------------------------------------

    private void BuildGoalPage(PanelContainer plate)
    {
        var page = new VBoxContainer { Visible = false };
        page.AddThemeConstantOverride("separation", 10);
        plate.AddChild(page);
        _goalPage = page;
        page.AddChild(_goalTitle = Chrome.Label("", 26, Ink, head: true));
        var terms = new HBoxContainer();
        terms.AddThemeConstantOverride("separation", 6);
        page.AddChild(terms);
        foreach (var (years, name) in Terms)
        {
            var b = TabButton(name, () =>
            {
                _pickYears = years;
                ShowGoalPage();
            });
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _termButtons[years] = b;
            terms.AddChild(b);
        }
        _goalSheet = NewSheet(FileText, PickGoal);
        _goalSheet.CustomMinimumSize = new Vector2(FileText, 0);
        // a low window scrolls the list; the button stays in sight
        _goalScroll = Scrolled(_goalSheet, FileText);
        page.AddChild(_goalScroll);
        _goalNote = NewSheet(FileText, _ => { });
        _goalNote.CustomMinimumSize = new Vector2(FileText, 96); // the page keeps its size from goal to goal
        page.AddChild(_goalNote);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        page.AddChild(row);
        var back = SmallButton("Geri", true);
        back.Pressed += () => TurnFile(goals: false);
        row.AddChild(back);
        _termButton = ActionButton("Göreve başla", StartPicked);
        _termButton.AddThemeFontSizeOverride("font_size", 19);
        _termButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(_termButton);
    }

    /// <summary>The country's file, or the page of its goals behind it.</summary>
    private void TurnFile(bool goals)
    {
        _filePage.Visible = !goals;
        _goalPage.Visible = goals;
        if (goals) ShowGoalPage();
        _filePlate.ResetSize();
    }

    private List<(GoalDef Def, Goal Goal, double Suit)> OfferTo(int country, int years) => National.Offer(World, _goalDefs, country, years);

    /// <summary>The first three offered are picked until the player says otherwise.</summary>
    private void ResetGoals()
    {
        _goalPicks.Clear();
        _goalPicks.AddRange(OfferTo(_pick, _pickYears).Take(National.Chosen).Select(x => x.Goal.Key));
        _goalShown = _goalPicks[0];
    }

    private void PickGoal(string meta)
    {
        if (!meta.StartsWith("goal:")) return;
        string key = _goalShown = meta["goal:".Length..];
        if (!_goalPicks.Remove(key) && _goalPicks.Count < National.Chosen) _goalPicks.Add(key);
        ShowGoalPage();
    }

    private void ShowGoalPage()
    {
        var offer = OfferTo(_pick, _pickYears);
        _goalPicks.RemoveAll(k => offer.All(x => x.Goal.Key != k)); // the rival within reach depends on the term
        _goalTitle.Text = Look.Now.Title("Ulusal hedefler");
        foreach (var (years, b) in _termButtons) Chrome.Tab(b, years == _pickYears);
        string faint = InkFaint.ToHtml(false);
        Sheet sb = new(), note = new();
        sb.Append($"[color=#{faint}]" + (_pickYears > 0 ? $"{_pickYears} yıl sonra tarih bu hedeflere göre değerlendirir."
            : $"Değerlendirmeyi istediğin gün alırsın; hedefler {National.LongTerm} yıllıktır.") + "[/color]");
        sb.Head("Üç hedef seç", Tip("goals"), $"{_goalPicks.Count}/{National.Chosen}{(_goalPicks.Count == National.Chosen && !_goalPicks.Contains(_goalShown) ? ", önce birini bırak" : "")}");
        sb.Add(new ArticlesBlock([.. GoalAreas.SelectMany(a => offer.Where(x => x.Def.Area == a.Key)
            .Select(x => new ArticleRow(a.Name, GoalName(x.Def, x.Goal), GoalAim(x.Def, x.Goal), 0, "goal:" + x.Goal.Key, _goalPicks.Contains(x.Goal.Key))))]));
        if (offer.FirstOrDefault(x => x.Goal.Key == _goalShown) is { Def: { } def } shown)
        {
            note.Head(GoalName(def, shown.Goal), Tip(def.Tip));
            note.Append($"{GoalText(def, shown.Goal)}\n[color=#{faint}]{GoalHelp(def, shown.Goal)}[/color]");
        }
        _goalSheet.Show(sb);
        _goalNote.Show(note);
        bool ready = _goalPicks.Count == National.Chosen;
        _termButton.Disabled = !ready;
        _termButton.Text = ready ? "Göreve başla" : $"{National.Chosen - _goalPicks.Count} hedef daha seç";
        Chrome.Push(_termButton, main: ready, dead: !ready, x: 14, y: 6);
        CallDeferred(MethodName.FitGoalPage); // once the sheet knows how tall it is
    }

    private void FitGoalPage()
    {
        float room = GetViewport().GetVisibleRect().Size.Y - 200 - _goalNote.GetCombinedMinimumSize().Y;
        _goalScroll.CustomMinimumSize = new Vector2(FileText + 16, Mathf.Min(_goalSheet.GetCombinedMinimumSize().Y, room));
        _filePlate.ResetSize();
    }

    /// <summary>The player takes office: the goals are set and the score starts. A debug run takes the first three offered.</summary>
    private void BeginCharter(int country, bool picked)
    {
        int years = _pickYears;
        if (!picked) years = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--term=")) is { } t ? int.Parse(t["--term=".Length..], CultureInfo.InvariantCulture) : National.LongTerm;
        var offer = OfferTo(country, years);
        var goals = picked ? [.. _goalPicks.Select(k => offer.First(x => x.Goal.Key == k).Goal)] : offer.Take(National.Chosen).Select(x => x.Goal).ToList();
        _charter = new Charter(years, World.Day, goals, Chronicle.Begin(World));
    }

    // ---- words -----------------------------------------------------------------------------------

    private string GoalAbout(GoalDef d, Goal g) => d.Kind == GoalKind.Land ? ClaimName(Cr.Claim(g.About)) : g.About >= 0 ? CountryName(g.About) : "";

    private string GoalName(GoalDef d, Goal g) => string.Format(CultureInfo.InvariantCulture, d.NameTr, GoalAbout(d, g));

    private string GoalText(GoalDef d, Goal g)
        => Esc(string.Format(CultureInfo.InvariantCulture, AtSea(d, g) ? d.TextSeaTr : d.TextTr, d.Kind == GoalKind.Rival || d.Kind == GoalKind.Army ? Suffix.Of(GoalAbout(d, g)) : GoalAbout(d, g)));

    private string GoalHelp(GoalDef d, Goal g) => Esc(AtSea(d, g) ? d.HelpSeaTr : d.HelpTr);

    /// <summary>A claim without provinces: all it can win is recognition.</summary>
    private bool AtSea(GoalDef d, Goal g) => d.Kind == GoalKind.Land && National.LandOf(World, Cr.Claim(g.About)).Count == 0;

    private string GoalValue(GoalKind kind, double v, int about = -1) => kind switch
    {
        GoalKind.Income => $"{Thousands(v < 10000 ? Math.Round(v) : Math.Round(v / 100) * 100)} $",
        GoalKind.Rival or GoalKind.Army or GoalKind.Support or GoalKind.Trust => $"%{Percent(v)}",
        GoalKind.Debt => $"%{Math.Round(v).ToString(CultureInfo.InvariantCulture)}",
        GoalKind.Jobs or GoalKind.Prices => $"%{Dec(v)}",
        GoalKind.Land => about >= 0 && National.LandOf(World, Cr.Claim(about)) is { Count: > 0 } land ? $"{Math.Round(v * land.Count).ToString(CultureInfo.InvariantCulture)}/{land.Count} il"
            : v >= 1 || about >= 0 && Cr.Status(about) == ClaimStatus.Recognised ? "tanındı" : "tanınmadı",
        GoalKind.Borders => v >= 1 ? "tamamı" : $"%{Dec(Math.Min(99.9, v * 100))}",
        GoalKind.Respect or GoalKind.Neutral => Signed(v),
        GoalKind.Treaties => Math.Round(v).ToString(CultureInfo.InvariantCulture),
        GoalKind.Peace => v <= 0 ? "savaşsız" : $"%{Dec(v * 100)} savaşta",
        GoalKind.Arms => Bn(v),
        GoalKind.Services => Dec2(v),
        _ => Dec(v),
    };

    /// <summary>What has to be reached, from where: "%35 → %32".</summary>
    private string GoalAim(GoalDef d, Goal g) => d.Kind switch
    {
        GoalKind.Peace => "savaşsız",
        GoalKind.Support => $"en az {GoalValue(d.Kind, g.Target)}",
        GoalKind.Neutral => $"en az {GoalValue(d.Kind, g.Target)}",
        GoalKind.Borders => g.Start >= 1 ? "korunacak" : $"{GoalValue(d.Kind, g.Start)} → tamamı",
        GoalKind.Land => National.LandOf(World, Cr.Claim(g.About)) is { Count: > 0 } land ? $"{land.Count} il" : "tanınması",
        GoalKind.Rival or GoalKind.Army => $"{GoalValue(d.Kind, g.Start)} → %100",
        _ => $"{GoalValue(d.Kind, g.Start)} → {GoalValue(d.Kind, g.Target)}",
    };

    private static string GradeWord(Grade g) => g switch
    {
        Grade.Met => "ulaşıldı",
        Grade.Partly => "kısmen",
        _ => "ulaşılmadı",
    };

    private static string RankText(Progress p) => p.Rank == 0 ? "" : $"{p.Of} ülke arasında {p.Rank}.";

    private List<(GoalDef Def, Goal Goal, Progress Now)> GoalsNow(Charter k)
        => [.. k.Goals.Where(g => _goalDefs.Find(g.Key) is not null).Select(g => (_goalDefs.Find(g.Key)!, g)).Select(x => (x.Item1, x.g, National.Of(World, k.Past, x.Item1, x.g, _player)))];

    private DateOnly TermEnd(Charter k) => Def.StartDate.AddDays(k.From).AddYears(k.Years);

    // ---- the view --------------------------------------------------------------------------------

    /// <summary>Devlet, Hedefler: at the left the three goals and how far they have come, at the right the term and the country's place in the world.</summary>
    private void DescribeGoals(Sheet sb, int country)
    {
        if (_charter is not { } k) return;
        string faint = InkFaint.ToHtml(false);
        Sheet left = new(), right = new();
        var now = GoalsNow(k);
        left.Head("Hedefler", Tip("goals"), $"{now.Count(x => x.Now.Grade == Grade.Met)}/{now.Count} tutuyor");
        foreach (var (def, goal, at) in now)
        {
            string word = GradeWord(at.Grade);
            left.Add(new Card(GoalName(def, goal))
            {
                Icon = def.Icon, Tip = Tip(def.Tip), Right = at.Grade == Grade.Missed ? "" : at.Grade == Grade.Met ? "tutuyor" : word,
                Bars = [new Bar("Bugün", at.Share, GoalValue(def.Kind, at.Value, goal.About), Tip(def.Tip))],
                Body = $"Hedef: {GoalAim(def, goal)}. {GoalText(def, goal)}\n[color=#{faint}]{GoalHelp(def, goal)}[/color]",
            });
        }

        var from = Def.StartDate.AddDays(k.From);
        right.Head("Dönem", Tip("term"), k.Judged ? "değerlendirildi" : "");
        if (k.Years > 0 && !k.Judged)
        {
            double gone = (double)(World.Today.DayNumber - from.DayNumber) / Math.Max(1, TermEnd(k).DayNumber - from.DayNumber);
            right.Bars(new Bar($"{k.Years} yıllık dönem", Math.Clamp(gone, 0, 1), $"{Span(World.Today, TermEnd(k))} kaldı", Tip("term")));
            right.Append($"[color=#{faint}]{FormatDate(from)} – {FormatDate(TermEnd(k))}[/color]");
        }
        else
        {
            right.Append($"[color=#{faint}]{FormatDate(from)} gününden beri {Span(from, World.Today)}.[/color]");
            right.Buttons(new Btn("Değerlendirmeyi al", "goals:judge", World.Day - k.From < 365 ? "ilk yıl dolmadan olmaz" : null, Hint: "Oyun durur, tarih bugüne kadarki döneme bakar. Sonra sürdürebilirsin."));
        }
        if (k.Past.Weeks > 0)
            right.Append($"\nBugün değerlendirilse: {VerdictTitle(now, null)}.");

        right.Head("Dünyadaki yerin", Tip("goal_rank"), "başlangıçtan beri değişim");
        right.Add(new KindsBlock(["başta", "bugün", "sıra"], [.. _goalDefs.Goals.Where(d => Chronicle.Ranked(d.Kind)).Select(d =>
        {
            var (rank, of) = National.Rank(World, k.Past, d.Kind, country);
            int mood = k.Past.Weeks == 0 ? 0 : rank <= of / 4 ? 1 : rank > of * 3 / 4 ? -1 : 0;
            return new KindRow(d.Icon, MeasureNames[d.Kind], [GoalValue(d.Kind, k.Past.Start[d.Kind][country]), GoalValue(d.Kind, National.Raw(World, k.Past, d.Kind, country)),
                k.Past.Weeks == 0 ? "–" : $"{rank}."], Tip(d.Tip), false, Moods: [0, 0, mood]);
        })], Narrow: true));
        right.Append($"[color=#{faint}]{Enumerable.Range(0, Def.CountryCount).Count(c => National.Counts(World, c))} ülke arasında.[/color]");
        sb.Add(new SplitBlock(left, right, HalfText, HalfText));
    }

    private static readonly Dictionary<GoalKind, string> MeasureNames = new()
    {
        [GoalKind.Income] = "Kişi başı gelir", [GoalKind.Debt] = "Borç", [GoalKind.Jobs] = "İşsizlik", [GoalKind.Prices] = "Enflasyon", [GoalKind.Support] = "Ortalama onay",
        [GoalKind.Trust] = "Güven", [GoalKind.Respect] = "Dışarıdan bakış", [GoalKind.Treaties] = "Anlaşmalar", [GoalKind.Services] = "Hastane, üniversite",
    };

    private bool GoalClick(string meta)
    {
        if (meta != "goals:judge") return false;
        if (_charter is { } k && World.Day - k.From >= 365 && _ending is null) JudgeTerm();
        return true;
    }

    // ---- the end of the term ---------------------------------------------------------------------

    /// <summary>Every day, before the fall of a ruler is looked for: the weekly notes, and whether the term is over.</summary>
    private bool TermOver()
    {
        if (_charter is not { } k) return false;
        if (World.Day % 7 == 0) k.Past.Note(World);
        return k.Years > 0 && !k.Judged && World.Today >= TermEnd(k);
    }

    private void JudgeTerm()
    {
        if (World.Day != _reign!.From) _reign = _reign with { Last = Stand(_player), Against = AgainstUs(_player) };
        _ending = new Ending(World.Day, null, "", Term: true);
        Fall();
    }

    private void GoOnAfterTerm()
    {
        if (_charter is { Years: > 0 } k) _charter = k with { Judged = true };
        _ending = null;
        _endingUnseen = false;
        _endScreen.Visible = false;
        _clock.Locked = false;
        UpdateAgenda();
        ShowSelection();
    }

    // ---- history ---------------------------------------------------------------------------------

    /// <summary>The term in two or three words. A goal reached counts twice one half reached.</summary>
    private string VerdictTitle(IReadOnlyList<(GoalDef Def, Goal Goal, Progress Now)> goals, Ending? end)
    {
        double score = goals.Count == 0 ? 0 : goals.Sum(g => (int)g.Now.Grade) / (2.0 * goals.Count);
        bool cut = end is { Term: false, Kind: not null };
        if (cut && score < 0.45 && end!.Day - _charter!.From < 730) return "kısa süren bir iktidar";
        return score >= 0.8 ? cut ? "başarılı ama yarım kalmış bir dönem" : "başarılı bir dönem"
            : score >= 0.45 ? cut ? "yarım kalmış bir dönem" : "karışık bir miras"
            : score > 0 ? "kaçırılmış fırsatlar" : "boşa geçen yıllar";
    }

    /// <summary>What a history book would say: the goals, then the two things most remarkable about the years.</summary>
    private string Verdict(Charter k, IReadOnlyList<(GoalDef Def, Goal Goal, Progress Now)> goals, Ending end)
    {
        int c = _player;
        string who = _mode == PlayMode.Leader ? _reign!.Leader : CountryName(c);
        int met = goals.Count(g => g.Now.Grade == Grade.Met), half = goals.Count(g => g.Now.Grade == Grade.Partly);
        string[] one = ["", "birine", "ikisine", "üçüne"], at = ["", "birinde", "ikisinde", "üçünde"];
        string s = met == goals.Count ? $"{who} üç hedefin üçüne de ulaştı."
            : met > 0 ? $"{who} üç hedefin {one[met]} ulaştı{(half > 0 ? $", {at[half]} yarı yolu geçti" : "")}."
            : half > 0 ? $"{who} hiçbir hedefe tam olarak ulaşamadı; {at[half]} yarı yolu geçti."
            : $"{who} koyduğu hedeflerin hiçbirine yaklaşamadı.";

        var facts = new List<(double Weight, string Text)>();
        if (k.Past.Weeks >= 26)
        {
            double years = (end.Day - k.From) / 365.25;
            double was = k.Past.Start[GoalKind.Income][c], now = National.Raw(World, k.Past, GoalKind.Income, c);
            var (rank, of) = National.Rank(World, k.Past, GoalKind.Income, c);
            string grew = now >= was ? $"Kişi başı gelir yüzde {Percent(now / was - 1)} arttı" : $"Kişi başı gelir yüzde {Percent(1 - now / was)} düştü";
            if (rank == 1) facts.Add((1, $"{grew}; hiçbir ülke daha hızlı büyümedi."));
            else if (rank <= of / 5) facts.Add((0.7, $"{grew}; yalnızca {rank - 1} ülke daha hızlı büyüdü."));
            else if (now < was) facts.Add((0.95, $"{grew}."));
            else if (rank > of * 4 / 5) facts.Add((0.65, $"{grew}, ama ülkelerin çoğu daha hızlı büyüdü."));
            else facts.Add((0.2, $"{grew}."));

            int land = Land(c) - _reign!.Start.Provinces;
            if (land > 0) facts.Add((1.1, $"Topraklara {land} il katıldı."));
            if (land < 0) facts.Add((1.2, $"Ülke {-land} ilini yitirdi."));
            int war = k.Past.War[c] * 7 / 30;
            if (k.Past.War[c] > 0) facts.Add((0.6 + 0.4 * k.Past.War[c] / k.Past.Weeks, war < 2 ? "Kısa bir savaş yaşandı." : $"Ülke {war} ayını savaşta geçirdi."));
            else if (years >= 5) facts.Add((0.3, "Dönem savaşsız geçti."));

            double support = National.Raw(World, k.Past, GoalKind.Support, c);
            if (support >= 0.55) facts.Add((0.6, $"Halkın çoğu yönetimin arkasındaydı: ortalama onay yüzde {Percent(support)}."));
            else if (support <= 0.33) facts.Add((0.75, $"Halk yönetimi benimsemedi: ortalama onay yüzde {Percent(support)}."));

            double debt = k.Past.Start[GoalKind.Debt][c], owed = World.Economy.Of(c).Debt;
            if (owed - debt >= 30) facts.Add((0.8, $"Borç yüzde {Math.Round(debt).ToString(CultureInfo.InvariantCulture)} iken {Math.Round(owed).ToString(CultureInfo.InvariantCulture)} oldu; ödemesi sonrakilere kaldı."));
            else if (debt - owed >= 30) facts.Add((0.6, $"Borç yüzde {Math.Round(debt).ToString(CultureInfo.InvariantCulture)} iken {Math.Round(owed).ToString(CultureInfo.InvariantCulture)} oldu."));
        }
        return Esc(string.Join(" ", facts.OrderByDescending(f => f.Weight).Take(2).Select(f => f.Text).Prepend(s)));
    }

    /// <summary>The goals as lines of the account: how far each came, what it was and is, and the place in the world.</summary>
    private void AppendGoals(Sheet sb, IReadOnlyList<(GoalDef Def, Goal Goal, Progress Now)> goals)
    {
        sb.Head("Hedefler", Tip("goals"));
        sb.Bars(goals.Select(g => new Bar(GoalName(g.Def, g.Goal), g.Now.Share, GradeWord(g.Now.Grade), Tip(g.Def.Tip),
            string.Join(" · ", new[] { $"hedef {GoalAim(g.Def, g.Goal)}", $"sonuç {GoalValue(g.Def.Kind, g.Now.Value, g.Goal.About)}", RankText(g.Now) }.Where(x => x != "")))));
    }
}
