using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Military;
using PaxMind.Map;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// The newspaper (TASARIM.md §12.20): every week the log becomes an issue, weightiest news first; a war,
/// a coup or a peace brings a special edition the next day. It opens from the top bar or with H, never by itself.
/// </summary>
public partial class Main
{
    private const int PaperWeek = 7, PapersKept = 60;
    private static readonly CultureInfo TurkishText = new("tr-TR");

    private readonly List<Issue> _issues = [];
    private readonly HashSet<WorldEvent> _printedLeads = new(ReferenceEqualityComparer.Instance);
    private Dictionary<string, double> _lastFigures = [];
    private int _issueNumber, _issueFrom;
    private bool _specialUnread, _paperWasRunning;
    private int _issueShown;
    private ColorRect _paperDim = null!;
    private PaperPage _paper = null!;
    private Button _paperButton = null!;
    private Tween? _paperTween;

    private bool PaperOpen => _paperDim.Visible;

    // ---- opening and closing -----------------------------------------------------------------

    private void BuildPaper(CanvasLayer layer)
    {
        _paperDim = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.72f), AnchorRight = 1, AnchorBottom = 1, Visible = false };
        _paperDim.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) ClosePaper();
        };
        layer.AddChild(_paperDim);
        _paper = new PaperPage(_material, _data) { Visible = false, NameOf = CountryName, ProvinceOf = ProvinceName };
        _paper.Followed += FollowNews;
        _paper.Turned += step => TurnPaper(step);
        _paper.Hovered += tip =>
        {
            if (tip is null) _tip.Visible = false;
            else ShowTip(tip);
        };
        layer.AddChild(_paper);
        GetViewport().SizeChanged += FitPaper;
        StylePaperButton();
        _clock.DayPassed += PaperDay;
        PrintIssue(false);
    }

    private void TogglePaper()
    {
        if (PaperOpen) ClosePaper();
        else OpenPaper();
    }

    /// <summary>The paper comes spinning out of the distance, as in old films; time stands still while it is read.</summary>
    private void OpenPaper(bool atOnce = false)
    {
        _paperTween?.Kill();
        _specialUnread = false;
        _paperWasRunning = !_clock.Paused;
        if (_paperWasRunning) _clock.SetPaused(true);
        if (GetViewport().GetCamera2D() is { } camera) camera.SetProcess(false); // the arrows turn issues now
        _tip.Visible = false;
        _issueShown = _issues.Count - 1;
        ShowIssue();
        _paperDim.Visible = _paper.Visible = true;
        StylePaperButton();
        _paper.Scale = Vector2.One * _paper.FullScale;
        _paper.Rotation = 0;
        _paper.Modulate = _paperDim.Modulate = Colors.White;
        if (atOnce) return;
        _paper.Scale *= 0.04f;
        _paper.Rotation = -Mathf.Tau * 1.5f;
        _paperDim.Modulate = Colors.Transparent;
        _paperTween = CreateTween().SetParallel();
        _paperTween.TweenProperty(_paper, "scale", Vector2.One * _paper.FullScale, 0.65).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _paperTween.TweenProperty(_paper, "rotation", 0.0, 0.65).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _paperTween.TweenProperty(_paperDim, "modulate", Colors.White, 0.4);
    }

    private void ClosePaper()
    {
        if (!PaperOpen) return;
        _paperTween?.Kill();
        _tip.Visible = false;
        _paperDim.Visible = false;
        if (GetViewport().GetCamera2D() is { } camera) camera.SetProcess(true);
        if (_paperWasRunning && _clock.Paused) _clock.SetPaused(false);
        StylePaperButton();
        _paperTween = CreateTween();
        _paperTween.TweenProperty(_paper, "scale", Vector2.One * 0.04f, 0.32).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        _paperTween.Parallel().TweenProperty(_paper, "rotation", Mathf.Tau * 0.75f, 0.32).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        _paperTween.TweenCallback(Callable.From(() => _paper.Visible = false));
        ShowEnding(); // the paper was the news of it
    }

    private void TurnPaper(int step)
    {
        int to = Math.Clamp(_issueShown + step, 0, _issues.Count - 1);
        if (to == _issueShown) return;
        _issueShown = to;
        _tip.Visible = false;
        ShowIssue();
    }

    private void ShowIssue()
        => _paper.Show(_issues[_issueShown], _issueShown > 0 ? _issues[_issueShown - 1] : null, _issueShown < _issues.Count - 1 ? _issues[_issueShown + 1] : null);

    /// <summary>Red while a special edition waits to be read.</summary>
    private void StylePaperButton()
    {
        Chrome.Push(_paperButton, on: PaperOpen, main: _specialUnread && !PaperOpen, x: 7, y: 5);
        _paperButton.TooltipText = _specialUnread ? "Gazete: özel baskı çıktı (H)" : "Gazete: haftanın haberleri (H)";
    }

    /// <summary>A headline leads to the place it is about, or to the player's own screen for it.</summary>
    private void FollowNews(string link)
    {
        ClosePaper();
        if (link == "close:") return;
        var (kind, what) = (link[..link.IndexOf(':')], link[(link.IndexOf(':') + 1)..]);
        if (kind == "view")
        {
            Open(what)();
            return;
        }
        int province = int.Parse(what, CultureInfo.InvariantCulture);
        SelectProvince(province);
        if (_player >= 0 && World.Provinces.Owner(province) != _player) OpenTab(InfoTab.Dealings);
        if (GetViewport().GetCamera2D() is MapCamera camera) camera.GlideTo(_map.ToGlobal(Center(province)));
    }

    // ---- printing ------------------------------------------------------------------------------

    private void PaperDay()
    {
        if (World.Day % PaperWeek == 0) PrintIssue(false);
        else if (NewsBetween(World.Day - 1, World.Day).Any(e => Tell(e) is { Great: true })) PrintIssue(true);
    }

    /// <summary>The paper is the player's country's from the start: what lay ready before it was chosen is set again.</summary>
    private void FirstIssue()
    {
        if (World.Day > 0) return;
        _issues.Clear();
        _issueNumber = 0;
        PrintIssue(false);
    }

    private IEnumerable<WorldEvent> NewsBetween(int from, int before)
        => World.Events.Recent(EventLog.Capacity).TakeWhile(e => e.Day >= from).Where(e => e.Day < before).Reverse();

    /// <summary>
    /// Writes an issue: a weekly one tells the days since the last weekly one, a special one leads with
    /// yesterday's great news. What a special edition led with does not lead again.
    /// </summary>
    private void PrintIssue(bool special)
    {
        int today = World.Day;
        var news = NewsBetween(_issueFrom, today).ToList();
        var told = news.Select(e => (Event: e, Story: Tell(e))).Where(x => x.Story is not null)
            .Select(x => (x.Event, Story: Weighed(x.Story!), Old: _printedLeads.Contains(x.Event))).ToList();
        // several provinces taken by one side are one piece of news
        for (int i = 0; i < told.Count; i++)
            if (told[i].Event.Kind == EventKind.ProvinceTaken) told[i] = (told[i].Event, Conquest(told[i].Event, told[i].Story, news), told[i].Old);

        var order = told.OrderByDescending(x => (special && x.Story.Great && x.Event.Day == today - 1 ? 1000 : 0) + x.Story.Weight * (x.Old ? 0.4 : 1))
            .ThenByDescending(x => x.Event.Day).ToList();
        // no news from a war is news too, unless something weightier happened
        var going = special ? [] : StillGoing().Where(g => told.All(t => t.Story.Key != g.Key || t.Story.Weight < 45)).Select(Weighed).OrderByDescending(g => g.Weight).ToList();
        Story lead;
        WorldEvent? leadEvent = null;
        if (going.Count > 0 && (order.Count == 0 || going[0].Weight > order[0].Story.Weight * (order[0].Old ? 0.4 : 1))) lead = going[0];
        else if (order.Count > 0 && (special || order[0].Story.Weight >= 15))
        {
            lead = order[0].Story;
            leadEvent = order[0].Event;
            _printedLeads.Add(leadEvent);
        }
        else lead = QuietLead();

        var stories = new List<Story>();
        var keys = new HashSet<string> { lead.Key };
        var perCountry = new Dictionary<int, int>();
        foreach (var s in order.Select(x => x.Story).Concat(going))
        {
            if (ReferenceEquals(s, lead) || !keys.Add(s.Key)) continue;
            int who = s.Countries[0];
            if (perCountry.GetValueOrDefault(who) >= 2) continue;
            perCountry[who] = perCountry.GetValueOrDefault(who) + 1;
            stories.Add(s);
            if (stories.Count == 14) break;
        }

        if (!special) _issueNumber++;
        var issue = new Issue(_issueNumber, special, FormatDate(World.Today), _player >= 0 ? $"{CountryName(_player)} baskısı" : "Genel baskı",
            lead, LeadMore(lead, leadEvent), Background(lead, leadEvent), stories, Boards(news), Quotes(news), Figures(special), Moment());
        _issues.Add(issue);
        if (_issues.Count > PapersKept) _issues.RemoveAt(0);
        if (special)
        {
            _specialUnread = true;
            StylePaperButton();
        }
        else _issueFrom = today;
    }

    /// <summary>What touches the player's country weighs most, then its neighbours.</summary>
    private Story Weighed(Story s)
        => s with { Weight = s.Weight * (_player < 0 ? 1 : s.Countries.Contains(_player) ? 1.8 : s.Countries.Any(IsNeighbour) ? 1.2 : 1) };

    private bool IsNeighbour(int country)
        => _player >= 0 && country >= 0 && country != _player && World.Contacts.Near(country, _player);

    private Story Conquest(WorldEvent e, Story one, List<WorldEvent> news)
    {
        string from = e.Subject[(e.Subject.IndexOf(':') + 1)..];
        var taken = news.Where(x => x.Kind == EventKind.ProvinceTaken && x.Country == e.Country && x.Subject.EndsWith(':' + from))
            .Select(x => (Id: ProvinceId(x.Subject), x.Day)).ToList();
        if (taken.Count < 2) return one;
        string loser = ByTag(from) is var c and >= 0 ? CountryName(c) : from;
        return one with
        {
            Head = $"{CountryName(e.Country)}, {Suffix.From(loser)} {taken.Count} il aldı",
            Body = $"Alınan iller: {string.Join(", ", taken.Select(t => ProvinceName(t.Id)).Distinct())}.",
            Places = [.. taken.Select(t => t.Id).Distinct()],
        };
    }

    private static int ProvinceId(string subject) => int.Parse(subject[..subject.IndexOf(':')], CultureInfo.InvariantCulture);

    private string DayMonth(int day)
    {
        var d = Def.StartDate.AddDays(day);
        return $"{d.Day} {Months[d.Month - 1]}";
    }

    /// <summary>Text the event lines give, without their markup.</summary>
    private static string Unmarked(string s) => StripBbcode(s.Replace("[lb]", "["));

    private int Seat(int country)
    {
        int at = Def.Countries[country].Playable ? World.Crises.Definition.Capital(country) : 0;
        return at > 0 ? at : Def.Provinces.FirstOrDefault(p => World.Provinces.Owner(p.Id) == country)?.Id ?? 0;
    }

    private string LinkTo(int country) => $"place:{Seat(country)}";

    /// <summary>Turns a line of the log into news, or null for what only the small columns print.</summary>
    private Story? Tell(WorldEvent e)
    {
        int c = e.Country;
        string who = CountryName(c);
        var s = e.Subject.Split(':');
        int other = -1;
        string on = $"{Suffix.In(DayMonth(e.Day))}";

        Story Make(double weight, string key, string head, string shout, string body, string? tip = null, string? view = null,
            string? photo = null, bool great = false, int[]? places = null)
        {
            // off-map powers have no place to go to: the other side has
            int at = Def.Countries[c].Kind == PaxMind.Core.Map.CountryKind.Power && other >= 0 ? other : c;
            string link = view is not null && c == _player ? $"view:{view}" : places is { Length: > 0 } ? $"place:{places[0]}" : LinkTo(at);
            return new Story(weight, key, head, shout, body, link, tip, other >= 0 ? [c, other] : [c], places ?? [], photo, great);
        }
        string With(string tag)
        {
            other = ByTag(tag);
            return other >= 0 ? CountryName(other) : tag;
        }
        string Pair(string kind) => $"{kind}:{Math.Min(c, other)}-{Math.Max(c, other)}";
        string Rest() => e.Subject[(e.Subject.IndexOf(':') + 1)..];
        string x;

        switch (e.Kind)
        {
            case EventKind.WarDeclared:
                x = With(s[0]);
                return Make(100, Pair("w"), $"{who}, {Suffix.To(x)} savaş ilan etti", "Savaş", $"Savaş {on} ilan edildi. Gerekçe: {Unmarked(Demanded(Rest()))}.", "war", "savas", "u_armour", true);
            case EventKind.OperationStarted:
                x = With(s[0]);
                return Make(85, Pair("w"), $"{who}, {x} topraklarında askerî operasyon başlattı", $"{who} sınırı geçti", $"Operasyon {on} başladı. Hükümet bunun bir savaş ilanı olmadığını bildirdi. Gerekçe: {Unmarked(Demanded(Rest()))}.", "operation", "savas", "u_artillery", true);
            case EventKind.WarJoined:
                x = With(s[0]);
                return Make(70, $"j:{c}", $"{who}, {Suffix.Of(x)} yanında savaşa girdi", "", $"Karar {on} açıklandı.", "war", "savas");
            case EventKind.WarLeft:
                x = With(s[0]);
                return Make(48, $"j:{c}", $"{who} savaştan çekildi", "", $"Ülke, {Suffix.Of(x)} yanında savaşıyordu.", "war");
            case EventKind.WarCallRefused:
                x = With(s[0]);
                return Make(40, $"j:{c}", $"{who} savaş çağrısına uymadı", "", $"Çağrı {Suffix.From(x)} gelmişti.");
            case EventKind.WarMotionSubmitted:
                x = With(s[0]);
                return Make(48, Pair("w"), $"{who}: {(s[1] == "op" ? "Askerî operasyon" : "Savaş")} önergesi mecliste", "", $"Önerge {Suffix.To(x)} karşı, {on} sunuldu.", null, "meclis");
            case EventKind.WarMotionFailed:
                x = With(s[0]);
                return Make(50, Pair("w"), $"{Suffix.In(who)} meclis {(s[1] == "op" ? "operasyona" : "savaşa")} hayır dedi", "", $"{Suffix.To(x)} karşı önergeye evet oyu yüzde {s[^1]} oldu.", null, "meclis");
            case EventKind.ProvinceTaken:
            {
                int p = ProvinceId(e.Subject);
                x = s[1].Length > 0 ? With(s[1]) : "";
                bool capital = other >= 0 && Def.Countries[other].Playable && World.Crises.Definition.Capital(other) == p;
                return Make(capital ? 90 : 60, Pair("w"), capital ? $"{Suffix.Of(x)} başkenti {Suffix.Of(who)} elinde" : $"{ProvinceName(p)} düştü", $"{ProvinceName(p)} düştü",
                    x.Length > 0 ? $"{who} kuvvetleri {ProvinceName(p)} ilini {on} {x} kuvvetlerinden aldı." : $"{who} kuvvetleri {ProvinceName(p)} ilini {on} aldı.", null, "savas", "u_infantry", capital, [p]);
            }
            case EventKind.ProvinceCeded:
            {
                int p = ProvinceId(e.Subject);
                x = With(s[1]);
                return Make(62, $"c:{c}-{p}", $"{ProvinceName(p)} el değiştirdi", "", $"İl {Suffix.From(x)} {Suffix.To(who)} geçti.", null, null, null, false, [p]);
            }
            case EventKind.PeaceSigned:
                x = With(s[0]);
                return Make(80, Pair("w"), $"{who} ile {x} barış imzaladı", "Barış", $"Anlaşma {on} imzalandı. Şartlar: {Unmarked(TermsText(Rest()))}.", null, null, null, true);
            case EventKind.PeaceOffered:
                x = With(s[0]);
                return Make(34, Pair("w"), $"{who}, {Suffix.To(x)} barış önerdi", "", $"Önerilen şartlar: {Unmarked(TermsText(Rest()))}.", null, "baris");
            case EventKind.PeaceRefused:
                x = With(s[0]);
                return Make(30, Pair("w"), $"{who} barış önerisini reddetti", "", $"Öneri {Suffix.From(x)} gelmişti.", null, "baris");
            case EventKind.MediationOffered:
                x = With(s[0]);
                return Make(35, Pair("m"), $"{who} arabuluculuk önerdi", "", $"Taraflar: {x} ve {(ByTag(s[1]) is var d and >= 0 ? CountryName(d) : s[1])}.");
            case EventKind.MediationRefused:
                x = With(s[0]);
                return Make(28, Pair("m"), $"{who} arabulucunun şartlarını reddetti", "", $"Şartları {x} sunmuştu.");
            case EventKind.MediationSucceeded:
                x = With(s[0]);
                return Make(50, Pair("m"), $"{who} arabulucu oldu, savaş bitti", "", $"Taraflar: {x} ve {(ByTag(s[1]) is var d2 and >= 0 ? CountryName(d2) : s[1])}.");
            case EventKind.Coup:
                return Make(95, $"g:{c}", $"{Suffix.In(who)} {EliteWho(e.Subject)} yönetime el koydu", $"{Suffix.In(who)} darbe", $"Yönetim {on} değişti. {Ruler(c)}", "coup_risk", "eylemler", "u_mechanized", true);
            case EventKind.CoupFailed:
                return Make(60, $"g:{c}", $"{Suffix.In(who)} darbe girişimi bastırıldı", "", $"Girişim {on} {EliteWho(e.Subject)} içinden çıktı. {Ruler(c)}", "coup_risk", "eylemler");
            case EventKind.Revolution:
                return Make(95, $"g:{c}", $"{Suffix.In(who)} gösteriler hükümeti devirdi", $"{Suffix.In(who)} devrim",
                    $"Hükümet {on} düştü. {(e.Subject.Length > 0 ? $"Yönetimi {BlocName(c, e.Subject)} devraldı. " : "")}{Ruler(c)}", null, null, null, true);
            case EventKind.GovernmentChanged:
                return Make(55, $"g:{c}", $"{Suffix.In(who)} yeni iktidar: {BlocName(c, e.Subject)}", "İktidar değişti", $"Hükümet {on} değişti. {Ruler(c)}{ElectionNews(c, e.Day)}", null, "meclis", null, c == _player);
            case EventKind.Election:
                return Make(45, $"g:{c}", $"{Suffix.In(who)} seçimin birincisi: {BlocName(c, e.Subject)}", "", $"Sandık {on} kuruldu.{ElectionNews(c, e.Day)}", "election", "meclis");
            case EventKind.LeaderDied:
                return Make(c == _player ? 90 : 52, $"g:{c}", $"{Suffix.In(who)} {e.Subject} öldü", $"{Suffix.In(who)} lider öldü", $"Ölüm {on} duyuruldu. {Ruler(c)}", "succession", "eylemler", null, c == _player);
            case EventKind.LeaderRetired:
                return Make(43, $"g:{c}", $"{Suffix.In(who)} {e.Subject} görevi devretti", "", $"Devir {on} yapıldı. İktidar aynı partide kaldı. {Ruler(c)}", "succession", "meclis");
            case EventKind.DebtDefault:
                return Make(70, $"d:{c}", $"{who} borcunu ödeyemiyor", $"{Suffix.In(who)} temerrüt", $"Karar {on} açıklandı. Alacaklılar borcun yarısını sildi. Üç yıl boyunca yeni borç bulunamayacak.", "debt", null);
            case EventKind.ClaimOpened:
            {
                int p = ProvinceId(e.Subject);
                x = With(s[1].Split(':')[0]);
                string ground = e.Subject.EndsWith(":lost") ? "İl 2027'de o ülkenindi." : e.Subject.EndsWith(":kin") ? "Gerekçe olarak ildeki soydaşlar gösterildi." : "Bir gerekçe gösterilmedi.";
                return Make(e.Country == _player || other == _player ? 58 : 44, Pair("t"), $"{who} {ProvinceName(p)} ilini istiyor", "", $"Talep {on} açıklandı. İl {Suffix.Of(x)} elinde. {ground}", "crisis", "kriz", null, false, [p]);
            }
            case EventKind.CrisisStarted:
                x = With(s[0]);
                return Make(42, Pair("k"), $"{who} ile {x} arasında kriz", "", $"{who} hükümetinin isteği: {Levelled(Unmarked(Demanded(Rest())))}. Talep {on} iletildi.", "crisis", "kriz");
            case EventKind.CrisisEscalated:
                x = With(s[0]);
                return s[1] == "ultimatum"
                    ? Make(58, Pair("k"), $"{who}, {Suffix.To(x)} ültimatom verdi", "", $"Ültimatom {on} iletildi.", "crisis", "kriz")
                    : Make(46, Pair("k"), s[1] == "mobilised" ? $"{who}, {x} sınırına asker yığıyor" : $"{who} {Suffix.To(x)} açıkça gözdağı verdi", "", $"Kriz {on} tırmandı.", "crisis", "kriz");
            case EventKind.CrisisMobilised:
                x = With(s[0]);
                return Make(46, Pair("k"), $"{who} ordusunu alarma geçirdi", "", $"Neden, {Suffix.From(x)} gelen tehdit.", "crisis", "kriz");
            case EventKind.CrisisConceded:
                x = With(s[0]);
                return Make(52, Pair("k"), $"{who}, {Suffix.Of(x)} talebini kabul etti", "", $"Kabul edilen: {Unmarked(Demanded(Rest()))}.", "crisis", "kriz");
            case EventKind.CrisisBackedDown:
                x = With(s[0]);
                return Make(45, Pair("k"), $"{who} geri adım attı", "", $"{x} ile kriz {on} kapandı.", "crisis", "kriz");
            case EventKind.Clash:
                x = With(s[0]);
                return Make(56, Pair("k"), $"{who} ile {x} sınırında çatışma", "", s[1] == "won" ? $"{who} kuvvetleri üstün geldi." : $"{who} kuvvetleri geri püskürtüldü.", "crisis", "kriz");
            case EventKind.GuaranteeGiven:
                x = With(s[0]);
                return Make(38, $"v:{c}", $"{who}, {Suffix.To(x)} güvence verdi", "", $"Karşı taraf: {(ByTag(s[1]) is var d3 and >= 0 ? CountryName(d3) : s[1])}.");
            case EventKind.GuaranteeRefused:
                x = With(s[0]);
                return Make(28, $"v:{c}", $"{who}, {Suffix.To(x)} güvence vermedi", "", $"İstek {on} geri çevrildi.");
            case EventKind.GuaranteeBroken:
                x = With(s[0]);
                return Make(44, $"v:{c}", $"{who} güvencesinden döndü", "", $"Güvence {Suffix.To(x)} verilmişti.");
            case EventKind.TreatySigned or EventKind.TreatyBroken or EventKind.TreatyRefused or EventKind.TreatyProposed or EventKind.TreatyLapsed:
            {
                x = With(s[1]);
                string kind = s[0] == "trade" ? "ticaret" : "güvenlik", term = s[0] == "trade" ? "trade_treaty" : "security_treaty";
                return e.Kind switch
                {
                    EventKind.TreatySigned => Make(36, Pair("t" + s[0]), $"{x} ile {who} {kind} anlaşması imzaladı", "", $"İmza {on} atıldı.", term),
                    EventKind.TreatyBroken => Make(38, Pair("t" + s[0]), $"{who} {kind} anlaşmasından çekildi", "", $"Anlaşmanın öbür tarafı: {x}.", term),
                    EventKind.TreatyLapsed => Make(37, Pair("t" + s[0]), $"{who} ile {x} {kind} anlaşmasını yenilemedi", "", $"Anlaşmanın süresi {on} doldu.", term),
                    EventKind.TreatyRefused => Make(20, Pair("t" + s[0]), $"{who}, {Suffix.Of(x)} önerisini geri çevirdi", "", $"Önerilen, {kind} anlaşmasıydı.", term),
                    _ => Make(12, Pair("t" + s[0]), $"{who}, {Suffix.To(x)} {kind} anlaşması önerdi", "", "Yanıt bekleniyor.", term),
                };
            }
            case EventKind.SanctionImposed:
                x = With(s[0]);
                return Make(40, Pair("s"), $"{Suffix.From(who)} {Suffix.To(x)} yaptırım", "", $"Karar {on} açıklandı.", "sanctions");
            case EventKind.SanctionLifted:
                x = With(s[0]);
                return Make(34, Pair("s"), $"{who}, {Suffix.To(x)} yaptırımları kaldırdı", "", $"Karar {on} açıklandı.", "sanctions");
            case EventKind.AidChanged:
            {
                x = With(s[0]);
                double sum = double.Parse(s[1], CultureInfo.InvariantCulture);
                return sum > 0 ? Make(20, Pair("a"), $"{Suffix.From(who)} {Suffix.To(x)} yardım", "", $"Yıllık tutar {Billions(sum).Replace("$", "dolar")}.")
                    : Make(28, Pair("a"), $"{who}, {Suffix.To(x)} yardımı kesti", "", $"Karar {on} açıklandı.");
            }
            case EventKind.EuVeto:
                x = With(s[1]);
                return Make(32, $"e:{c}", $"{who} AB kararını veto etti", "", $"Karar {x} ile ilgiliydi.");
            case EventKind.Statement:
                x = With(s[1]);
                return s[0] switch
                {
                    "support" => Make(12, Pair("d"), $"{Suffix.From(who)} {Suffix.To(x)} destek", "", $"Hükümet {on} dayanışma açıklaması yaptı."),
                    "condemn" => Make(20, Pair("d"), $"{who}, {x} hükümetini kınadı", "", $"Açıklama {on} yapıldı."),
                    _ => Make(26, Pair("d"), $"{who} büyükelçisini geri çağırdı", "", $"Büyükelçi {Suffix.In(x)} görev yapıyordu."),
                };
            case EventKind.OperationExposed:
                x = With(s[0]);
                return Make(36, Pair("o"), $"{Suffix.In(who)} propaganda ağı ortaya çıktı", "", $"Ağ, {x} adına çalışıyordu.", "propaganda");
            case EventKind.PromiseBroken or EventKind.PromiseKept when _politics.FindPolicy(s[0]) is { } p:
                return Make(e.Kind == EventKind.PromiseBroken ? 20 : 11, $"r:{c}", $"{who}: Hükümet sözünü {(e.Kind == EventKind.PromiseBroken ? "tutmadı" : "tuttu")}", "", $"Söz: {Levelled(p.LabelTr(int.Parse(s[1], CultureInfo.InvariantCulture)))}.", $"policy:{p.Key}");
            case EventKind.ActionTaken when s[0] == "repression":
                return Make(30, $"g:{c}", $"{Suffix.In(who)} gösteriler bastırıldı", "", $"Güvenlik güçleri {on} müdahale etti.", "protest", "eylemler");
            case EventKind.PolicyEnacted or EventKind.PolicyRepealed when _politics.FindPolicy(PolicyChanges.Parse(e.Subject).Key) is { } p:
            {
                var (_, level, bloc) = PolicyChanges.Parse(e.Subject);
                bool up = e.Kind == EventKind.PolicyEnacted;
                string name = p.NameTr.ToLower(TurkishText);
                string by = bloc is null ? "" : $" Öneren: {BlocName(c, bloc)}.";
                return Make(p.Rights > 0 ? 24 : 17, $"p:{c}:{p.Key}", $"{Suffix.In(who)} {name} {(p.IsSwitch ? up ? "yürürlükte" : "kaldırıldı" : up ? "artırıldı" : "azaltıldı")}", "",
                    (!p.IsSwitch ? $"Yeni düzey: {LevelName(p, Math.Clamp(level, 0, p.Levels.Count - 1)).ToLower(TurkishText)}. " : up ? p.NoteTr[..(p.NoteTr.IndexOf('.') + 1)] + " " : "") + $"Karar {on} yürürlüğe girdi." + by, $"policy:{p.Key}", c == _player ? p.Area : null);
            }
            case EventKind.BillRejected or EventKind.BillVetoed or EventKind.BillBlocked when c == _player && _politics.FindPolicy(PolicyChanges.Parse(e.Subject).Key) is { } p:
                return Make(22, $"p:{c}:{p.Key}", $"{(e.Kind == EventKind.BillRejected ? "Meclis tasarıyı reddetti" : e.Kind == EventKind.BillVetoed ? "Tasarı veto edildi" : "Tasarı kuruldan döndü")}", "", $"Tasarı: {BillName(e.Subject)}. Karar {on} verildi.", $"policy:{p.Key}", "meclis");
            case EventKind.CourtAnnulled when _politics.FindPolicy(PolicyChanges.Parse(e.Subject).Key) is { } p:
                return Make(25, $"p:{c}:{p.Key}", $"{Suffix.In(who)} mahkeme kararı iptal etti", "", $"İptal edilen: {BillName(e.Subject)}.", $"policy:{p.Key}", "meclis");
            case EventKind.UnitDestroyed:
                return Make(44, $"u:{c}", $"{Suffix.Of(who)} bir tümeni dağıldı", "", Unmarked(Cap(ArmyEventText(e))) + ".", null, "ordu");
            case EventKind.ArmsSaleHalted when ByTag(s[0]) >= 0:
                x = With(s[0]);
                return Make(26, Pair("n"), $"{Suffix.From(x)} {Suffix.To(who)} silah satışı durdu", "", $"Karar {on} açıklandı.", null, "ordu");
            default:
                return null;
        }
    }

    /// <summary>The result of an election held about that day, or nothing.</summary>
    private string ElectionNews(int c, int day)
    {
        if (World.Politics.LastElection(c) is not { } r || Math.Abs(r.Day - day) > 1) return "";
        var shares = _politics.For(c)!.Blocs.Select((b, i) => (b.NameTr, Share: r.Announced[i])).OrderByDescending(b => b.Share);
        return $" Seçim sonucu: {string.Join(", ", shares.Select(b => $"{b.NameTr} yüzde {Percent(b.Share)}"))}. Katılım yüzde {Percent(r.Turnout)}.";
    }

    private string Ruler(int c) => World.Politics.Has(c) ? $"{_politics.For(c)!.TitleTr}: {World.Politics.LeaderOf(c)!.Name}." : "";

    /// <summary>Before anything happened: whose country this is and how it stands.</summary>
    private Story QuietLead()
    {
        int c = _player;
        if (c < 0 || !World.Politics.Has(c))
            return new Story(0, "quiet", "Bölge sakin bir hafta geçirdi", "", "Başkentlerden kayda değer bir karar bildirilmedi.", $"place:{Seat(ByTag("TUR"))}", null, [ByTag("TUR")], []);
        var rule = _politics.For(c)!.Election;
        string vote = rule is null ? "" : $" Bir sonraki seçim {FormatDate(Def.StartDate.AddDays(World.Politics.NextElectionDay(c)))} tarihinde.";
        return new Story(0, "quiet", World.Day < PaperWeek ? $"{CountryName(c)} yeni yıla girdi" : $"{Suffix.In(CountryName(c))} sakin hafta", "",
            $"{Ruler(c)}{vote}", $"place:{Seat(c)}", null, [c], []);
    }

    /// <summary>Where things stand on the lead's subject today.</summary>
    private string LeadMore(Story lead, WorldEvent? e)
    {
        var parts = new List<string>();
        int a = lead.Countries[0], b = lead.Countries.Count > 1 ? lead.Countries[1] : -1;
        if (b >= 0 && Wr.Between(a, b) is { } war)
        {
            foreach (int side in new[] { war.Attacker, war.Defender })
            {
                var allies = war.Members(side).Where(m => m != side).Select(CountryName).ToList();
                if (allies.Count > 0) parts.Add($"{Suffix.Of(CountryName(side))} yanında savaşanlar: {string.Join(", ", allies)}.");
            }
            foreach (int side in new[] { war.Attacker, war.Defender })
                if (Wars.OccupiedShare(World, side) is >= 0.01 and var lost) parts.Add($"{CountryName(side)} nüfusunun işgal altındaki payı: yüzde {Percent(lost)}.");
        }
        else if (b >= 0 && Cr.All.FirstOrDefault(k => (k.Challenger, k.Target) == (a, b) || (k.Challenger, k.Target) == (b, a)) is { } crisis)
            parts.Add($"{(e?.Kind == EventKind.CrisisStarted ? "" : $"İstenen: {Levelled(Unmarked(DemandText(crisis.Demand)))}. ")}Kriz şu an {StageName(crisis.Stage)} aşamasında.");
        if (e?.Kind is EventKind.PolicyEnacted && _politics.FindPolicy(PolicyChanges.Parse(e.Subject).Key) is { } p)
            parts.Add(p.NoteTr[(p.NoteTr.IndexOf(". ") + 2)..]);
        if (parts.Count == 0 || b < 0 && e is not null)
            foreach (int c in lead.Countries.Where(c => World.Society.Has(c) && World.Politics.Has(c)))
                parts.Add(lead.Body.Contains(World.Politics.LeaderOf(c)!.Name) ? $"Lidere onay yüzde {Percent(World.Society.MeanApproval(c))}."
                    : $"{Suffix.In(CountryName(c))} {_politics.For(c)!.TitleTr.ToLower(TurkishText)} {World.Politics.LeaderOf(c)!.Name}, onayı yüzde {Percent(World.Society.MeanApproval(c))}.");
        return string.Join(" ", parts);
    }

    /// <summary>The steps that led to the lead, oldest first.</summary>
    private List<Dated> Background(Story lead, WorldEvent? e)
    {
        if (e is null) return [];
        bool pair = lead.Countries.Count > 1;
        var steps = World.Events.Recent(EventLog.Capacity).Where(x => !ReferenceEquals(x, e) && x.Day <= e.Day)
            .Select(x => (Event: x, Story: x.Country == lead.Countries[0] || pair && x.Country == lead.Countries[1] ? Tell(x) : null))
            .Where(x => x.Story is { } s && s.Weight >= 20 && s.Head != lead.Head && (pair ? s.Countries.Count > 1 && s.Countries.All(lead.Countries.Contains) : s.Key == lead.Key || s.Weight >= 40)
                && !(x.Event.Kind == EventKind.ProvinceTaken && lead.Places.Contains(s.Places[0])))
            .GroupBy(x => (x.Event.Day, x.Story!.Key)).Select(g => g.MaxBy(x => x.Story!.Weight)).Take(4).Reverse().ToList();
        return [.. steps.Select(x => new Dated(DayMonth(x.Event.Day), x.Story!.Head + "."))];
    }

    /// <summary>The standing columns, what moved this week first; an empty one is left out.</summary>
    private List<Board> Boards(List<WorldEvent> news)
    {
        var chambers = news.Where(e => e.Kind is EventKind.BillSubmitted or EventKind.BillRejected or EventKind.BillVetoed or EventKind.BillBlocked or EventKind.BillPassed)
            .Reverse().DistinctBy(e => e.Country).OrderByDescending(e => e.Country == _player).ThenByDescending(e => e.Kind != EventKind.BillSubmitted).ThenByDescending(e => IsNeighbour(e.Country))
            .Take(4).Select(e => new Brief(CountryName(e.Country), BillName(e.Subject) + e.Kind switch
            {
                EventKind.BillSubmitted => " görüşülüyor.", EventKind.BillRejected => " reddedildi.", EventKind.BillVetoed => " veto edildi.",
                EventKind.BillBlocked => " durduruldu.", _ => " kabul edildi.",
            }));
        var works = news.Where(e => e.Kind is EventKind.BuildingStarted or EventKind.BuildingFinished)
            .OrderByDescending(e => e.Country == _player).ThenByDescending(e => e.Kind == EventKind.BuildingFinished).ThenByDescending(e => IsNeighbour(e.Country))
            .DistinctBy(e => e.Country).Take(4).Select(e =>
            {
                var s = e.Subject.Split(':');
                string what = (World.Buildings?.Definition.Find(s[1])?.NameTr ?? s[1]).ToLower(TurkishText);
                return new Brief(CountryName(e.Country), $"{Suffix.In(ProvinceName(ProvinceId(e.Subject)))} {what} {(e.Kind == EventKind.BuildingFinished ? "açıldı" : "inşaatı başladı")}.");
            });
        var conflicts = Wr.All.Select(w => new Brief($"{CountryName(w.Attacker)} – {CountryName(w.Defender)}", $"{(w.Operation ? "operasyon" : "savaş")}, {World.Day - w.Start} gündür."))
            .Concat(Cr.All.Select(c => new Brief($"{CountryName(c.Challenger)} – {CountryName(c.Target)}", $"kriz, {StageName(c.Stage)}."))).Take(5);
        var votes = Def.Countries.Where(c => World.Politics.Has(c.Index) && _politics.For(c.Index)!.Election is not null)
            .Select(c => (c.Index, Day: World.Politics.NextElectionDay(c.Index))).Where(x => x.Day >= World.Day).OrderBy(x => x.Day)
            .Take(5).Select(x => new Brief(CountryName(x.Index), FormatDate(Def.StartDate.AddDays(x.Day)) + "."));
        var actors = Def.Countries.Where(c => c.Playable && Dip.IsActor(c.Index)).Select(c => c.Index).ToList();
        var cold = actors.SelectMany(a => actors.Where(b => b > a).Select(b => (A: a, B: b, View: (Dip.Opinion(a, b) + Dip.Opinion(b, a)) / 2)))
            .Where(x => Wr.Between(x.A, x.B) is null).OrderBy(x => x.View - (x.A == _player || x.B == _player ? 0.3 : 0)).Take(5)
            .Select(x => new Brief($"{CountryName(x.A)} – {CountryName(x.B)}", OpinionWord(x.View) + "."));
        // what changes slowly fills a quiet week
        var claims = Cr.ActiveClaims.Reverse().Select(c => new Brief(CountryName(c.Claimant), Cap(ClaimName(c)) + ".")).DistinctBy(b => b.Who).Take(5);
        var next = actors.Where(c => c != _player && World.Politics.Has(c) && IsNeighbour(c)).Take(5)
            .Select(c => new Brief(CountryName(c), $"{World.Politics.LeaderOf(c)!.Name}."));
        var powers = Def.Countries.Where(c => c.Kind == PaxMind.Core.Map.CountryKind.Power && _player >= 0 && Dip.IsActor(c.Index))
            .Select(c => new Brief(CountryName(c.Index), OpinionWord(Dip.Opinion(c.Index, _player)) + "."));
        return [.. new[] { new Board("Savaş ve krizler", [.. conflicts]), new Board("Meclislerde", [.. chambers]), new Board("Şantiyelerde", [.. works]),
            new Board("Seçim takvimi", [.. votes]), new Board("En gergin ilişkiler", [.. cold]),
            new Board("Toprak talepleri", [.. claims]), new Board("Komşularda iktidar", [.. next]), new Board(_player < 0 ? "" : $"{Suffix.To(CountryName(_player))} bakışları", [.. powers]) }.Where(b => b.Briefs.Count > 0)];
    }

    /// <summary>"Savunma harcaması: Düşük" as a sentence takes it: "Savunma harcaması (düşük)".</summary>
    private static string Levelled(string text)
    {
        int at = text.LastIndexOf(": ", StringComparison.Ordinal);
        return at < 0 ? text : $"{text[..at]} ({text[(at + 2)..].ToLower(TurkishText)})";
    }

    /// <summary>"Savunma harcaması (düşük)", as a line of news names a bill.</summary>
    private string BillName(string subject)
    {
        var (key, level, _) = PolicyChanges.Parse(subject);
        if (_politics.FindPolicy(key) is not { } p) return key;
        return p.IsSwitch ? level > 0 ? p.NameTr : $"{p.NameTr} (kaldırma)" : $"{p.NameTr} ({LevelName(p, Math.Clamp(level, 0, p.Levels.Count - 1)).ToLower(TurkishText)})";
    }

    /// <summary>Wars that brought nothing new this week still go on, and so do the player's crises.</summary>
    private IEnumerable<Story> StillGoing()
    {
        foreach (var w in Wr.All)
        {
            var (a, b) = w.Involves(_player) && w.SideOf(_player) == w.Defender ? (w.Defender, w.Attacker) : (w.Attacker, w.Defender);
            bool ours = w.Involves(_player);
            yield return new Story(30, $"w:{Math.Min(a, b)}-{Math.Max(a, b)}", $"{CountryName(a)} ile {CountryName(b)} arasında {(w.Operation ? "çatışmalar" : "savaş")} sürüyor", "",
                $"{World.Day - w.Start} gün geçti. Bu hafta cephede el değiştiren il olmadı.", ours ? "view:savas" : LinkTo(b), "war", [a, b], []);
        }
        foreach (var c in Cr.Involving(_player))
            yield return new Story(20, $"k:{Math.Min(c.Challenger, c.Target)}-{Math.Max(c.Challenger, c.Target)}", $"{CountryName(c.Challenger)} ile {CountryName(c.Target)} arasındaki kriz çözülmedi", "",
                $"Kriz {World.Day - c.Day} gündür sürüyor.", "view:kriz", "crisis", [c.Challenger, c.Target], []);
    }

    private List<Quote> Quotes(List<WorldEvent> news)
        => [.. news.Where(e => e.Kind == EventKind.Address && World.Politics.Has(e.Country))
            .OrderByDescending(e => e.Country == _player).ThenByDescending(e => IsNeighbour(e.Country)).ThenByDescending(e => e.Day)
            .Select(e => (e.Country, Text: Unmarked(SpeechEventText(e)))).Where(x => x.Text.Contains('“'))
            .Select(x => new Quote(x.Text[x.Text.IndexOf('“')..], $"{World.Politics.LeaderOf(x.Country)!.Name}, {CountryName(x.Country)}")).DistinctBy(q => q.Text).Take(3)];

    private List<PaperFigure> Figures(bool special)
    {
        int c = _player;
        var result = new List<PaperFigure>();
        if (c < 0) return result;
        var now = new Dictionary<string, double>();
        void Add(string key, string name, double value, bool whole)
        {
            now[key] = value;
            double step = whole ? 1 : 0.1, was = _lastFigures.GetValueOrDefault(key, value);
            double change = Math.Round(value / step) * step - Math.Round(was / step) * step;
            string Show(double v) => whole ? Math.Round(v).ToString(CultureInfo.InvariantCulture) : Dec(v);
            result.Add(new(name, "%" + Show(value), Math.Abs(change) < step / 2 ? "" : (change > 0 ? "+" : "−") + Show(Math.Abs(change)), key));
        }
        if (World.Society.Has(c)) Add("approval", "Lidere onay", World.Society.MeanApproval(c) * 100, true);
        if (World.Economy.Has(c))
        {
            var e = World.Economy.Of(c);
            Add("growth", "Büyüme", e.Growth, false);
            Add("inflation", "Enflasyon", e.Inflation, false);
            Add("deficit", e.Deficit >= 0 ? "Bütçe açığı" : "Bütçe fazlası", Math.Abs(e.Deficit), false);
        }
        if (World.Army is { } a && a.Has(c)) Add("army_power", "Ordu gücü", Armies.Power(a, c) / Math.Max(1e-9, a.StartPower(c)) * 100, true);
        if (!special) _lastFigures = now; // changes are counted from one weekly issue to the next
        return result;
    }

    private MapMoment Moment()
    {
        int n = Def.ProvinceCount + 1;
        var m = new MapMoment(new byte[n], new byte[n], new byte[n]);
        for (int p = 1; p < n; p++)
        {
            m.Owner[p] = (byte)(World.Provinces.Owner(p) + 1);
            m.Occupier[p] = (byte)(World.Provinces.Occupier(p) + 1);
            m.Share[p] = (byte)Math.Round(Math.Clamp(World.Provinces.OccupiedShare(p), 0, 1) * 255);
        }
        return m;
    }
}
