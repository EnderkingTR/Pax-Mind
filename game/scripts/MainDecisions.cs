using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Politics;

namespace PaxMind;

/// <summary>
/// The agenda (TASARIM.md §12.5): what waits for the player's answer: offers, demands, calls to arms,
/// bills to sign. Something new pauses the game and opens a window with the answers as buttons;
/// "Sonra" leaves it on the agenda. Large events at home and abroad that concern the player get a
/// window too, with only an "Anlaşıldı". Everything is read from the world's state and the event log;
/// the answers go through the same commands as the panels.
/// </summary>
public partial class Main
{
    private sealed record Choice(string Text, Action? Do, string? Refused = null, bool Nav = false);

    private sealed record AgendaItem(string Key, string Title, string Body, List<Choice> Choices, bool Note = false);

    private PanelContainer _dialog = null!;
    private Label _dialogTitle = null!;
    private RichTextLabel _dialogBody = null!;
    private HFlowContainer _dialogChoices = null!;
    private Label _dialogCount = null!;
    private Button _dialogNext = null!;
    private Button _agendaButton = null!;
    private readonly HashSet<string> _agendaSeen = [];
    private readonly HashSet<string> _agendaAnswered = [];
    private readonly List<AgendaItem> _notes = []; // one-time windows, gone once read
    private long _agendaEvents = -1;
    private int _agendaShown; // index of the item in the window
    private string _agendaKey = "";

    private void BuildDialog(CanvasLayer layer)
    {
        _dialog = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(520, 0) };
        var style = PanelStyle();
        style.SetBorderWidthAll(2);
        style.ContentMarginLeft = style.ContentMarginRight = 22;
        style.ContentMarginTop = style.ContentMarginBottom = 18;
        _dialog.AddThemeStyleboxOverride("panel", style);
        _dialog.AnchorLeft = _dialog.AnchorRight = 0.5f;
        _dialog.AnchorTop = _dialog.AnchorBottom = 0.38f;
        _dialog.GrowHorizontal = _dialog.GrowVertical = Control.GrowDirection.Both;
        layer.AddChild(_dialog);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        _dialog.AddChild(column);
        _dialogTitle = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(476, 0) };
        _dialogTitle.AddThemeColorOverride("font_color", Ink);
        _dialogTitle.AddThemeFontSizeOverride("font_size", 21);
        column.AddChild(_dialogTitle);
        _dialogBody = InfoLabel();
        _dialogBody.CustomMinimumSize = new Vector2(476, 0);
        column.AddChild(_dialogBody);
        _dialogChoices = new HFlowContainer();
        _dialogChoices.AddThemeConstantOverride("h_separation", 8);
        _dialogChoices.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(_dialogChoices);
        column.AddChild(new HSeparator());
        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 8);
        column.AddChild(foot);
        _dialogCount = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _dialogCount.AddThemeColorOverride("font_color", InkFaint);
        foot.AddChild(_dialogCount);
        _dialogNext = ClockButton("Sonraki", () => ShowAgendaItem(_agendaShown + 1));
        _dialogNext.AddThemeColorOverride("font_color", Ink);
        foot.AddChild(_dialogNext);
        var later = ClockButton("Sonra", CloseDialog);
        later.TooltipText = "Pencereyi kapatır; karar gündemde kalır.";
        later.AddThemeColorOverride("font_color", Ink);
        foot.AddChild(later);
    }

    private Button BuildAgendaButton()
    {
        _agendaButton = ClockButton("Gündem", () =>
        {
            if (_dialog.Visible) CloseDialog();
            else ShowAgendaItem(0);
        });
        _agendaButton.TooltipText = "Senden yanıt bekleyenler";
        return _agendaButton;
    }

    /// <summary>The notes first, then what waits for an answer.</summary>
    private List<AgendaItem> Agenda() => _notes.Concat(Decisions().Where(d => !_agendaAnswered.Contains(d.Key))).ToList();

    /// <summary>Called as days pass: new notes from the log, and a window when something new arrives.</summary>
    private void UpdateAgenda()
    {
        if (_player < 0)
        {
            _agendaButton.Visible = false;
            return;
        }
        CollectNotes();
        var agenda = Agenda();
        var fresh = agenda.FindIndex(a => !_agendaSeen.Contains(a.Key));
        foreach (var a in agenda) _agendaSeen.Add(a.Key);
        int waiting = agenda.Count(a => !a.Note);
        _agendaButton.Visible = true;
        _agendaButton.Text = waiting > 0 ? $"Gündem ({waiting})" : "Gündem";
        _agendaButton.AddThemeColorOverride("font_color", waiting > 0 ? new Color("#9c3b28") : InkFaint);
        if (fresh >= 0 && !_dialog.Visible)
        {
            _clock.SetPaused(true);
            ShowAgendaItem(fresh);
        }
        else if (_dialog.Visible)
        {
            // keep the open item if it is still there; it may have been answered or run out
            int at = agenda.FindIndex(a => a.Key == _agendaKey);
            if (at < 0) ShowAgendaItem(Math.Min(_agendaShown, agenda.Count - 1));
            else ShowAgendaItem(at, rebuild: false);
        }
    }

    private void ShowAgendaItem(int index, bool rebuild = true)
    {
        var agenda = Agenda();
        if (agenda.Count == 0)
        {
            _dialogTitle.Text = "Gündem boş";
            _dialogBody.Text = "Şu an yanıt bekleyen bir şey yok.";
            foreach (var child in _dialogChoices.GetChildren()) child.QueueFree();
            _dialogCount.Text = "";
            _dialogNext.Visible = false;
            _agendaKey = "";
            _dialog.Visible = true;
            return;
        }
        index = ((index % agenda.Count) + agenda.Count) % agenda.Count;
        var item = agenda[index];
        bool same = item.Key == _agendaKey;
        _agendaShown = index;
        _agendaKey = item.Key;
        _dialogTitle.Text = item.Title;
        _dialogBody.Text = item.Body;
        _dialogCount.Text = agenda.Count > 1 ? $"{index + 1} / {agenda.Count}" : "";
        _dialogNext.Visible = agenda.Count > 1;
        _dialog.Visible = true;
        if (same && !rebuild) return;
        foreach (var child in _dialogChoices.GetChildren()) child.QueueFree();
        foreach (var c in item.Choices)
        {
            Button b;
            if (c.Refused is not null) b = SmallButton($"{c.Text} — {c.Refused}", false);
            else if (c.Nav) { b = SmallButton(c.Text, true); b.Pressed += () => Answer(item, c); }
            else b = ActionButton(c.Text, () => Answer(item, c));
            _dialogChoices.AddChild(b);
        }
    }

    private void Answer(AgendaItem item, Choice c)
    {
        if (c.Do is null) return;
        c.Do();
        if (item.Note) _notes.RemoveAll(n => n.Key == item.Key);
        else if (c.Do is not null) _agendaAnswered.Add(item.Key);
        ShowSelection();
        var agenda = Agenda();
        if (agenda.Count == 0) CloseDialog();
        else ShowAgendaItem(Math.Min(_agendaShown, agenda.Count - 1));
        UpdateAgendaButton(agenda);
    }

    private void UpdateAgendaButton(List<AgendaItem> agenda)
    {
        int waiting = agenda.Count(a => !a.Note);
        _agendaButton.Text = waiting > 0 ? $"Gündem ({waiting})" : "Gündem";
        _agendaButton.AddThemeColorOverride("font_color", waiting > 0 ? new Color("#9c3b28") : InkFaint);
    }

    private void CloseDialog()
    {
        _dialog.Visible = false;
        _agendaKey = "";
    }

    /// <summary>A command link's meta run as if clicked in a panel: the same rules and the same queue.</summary>
    private Action Run(string meta) => () => TogglePolicy(meta);

    private Action Open(string view) => () =>
    {
        CloseDialog();
        _area = view;
        _policyScroll.ScrollVertical = 0;
        SetPanel("policies", true);
    };


    /// <summary>What waits for the player's answer, read from the state of the world.</summary>
    private List<AgendaItem> Decisions()
    {
        int me = _player;
        var list = new List<AgendaItem>();
        string faint = InkFaint.ToHtml(false);

        foreach (var p in Dip.ProposalsTo(me))
        {
            int left = DiplomacyTable.ProposalDays - (World.Day - p.Day);
            string kind = p.Kind == TreatyKind.Trade ? "ticaret" : "güvenlik";
            string what = p.Kind == TreatyKind.Trade ? "Ticaret iki ekonomiyi de büyütür." : "Güvenlik anlaşmasında taraflar savaşta birbirini yardıma çağırır.";
            list.Add(new AgendaItem($"treaty:{p.Id}", $"{CountryName(p.From)} {kind} anlaşması öneriyor",
                $"{what}\nOnların bize bakışı {Signed(Dip.Opinion(p.From, me))}, bizim onlara {Signed(Dip.Opinion(me, p.From))}.\n[color=#{faint}]{left} gün içinde yanıt verilmezse teklif düşer.[/color]",
                [new("Kabul et", Run(MoveMeta(new Move(MoveKind.Accept, p.From, Id: p.Id)))),
                 new("Reddet", Run(MoveMeta(new Move(MoveKind.Decline, p.From, Id: p.Id))))]));
        }

        foreach (var c in Cr.Against(me))
        {
            string stage = c.Stage == Stage.Ultimatum
                ? $"Ültimatom: {Math.Max(0, Crises.Deadline(World, c) - World.Day)} gün içinde boyun eğmezsek çatışma ya da savaş çıkabilir."
                : $"Aşama: {StageName(c.Stage)}.";
            double odds = 1 - Crises.Odds(World, c, me);
            string concede = Points(Cr.Definition.ConcedeApproval * Crises.Stake(World, c.Demand));
            list.Add(new AgendaItem($"crisis:{c.Id}:{(int)c.Stage}", $"{CountryName(c.Challenger)} talepte bulunuyor",
                $"İstenen: {Esc(DemandText(c.Demand))}.\n{stage}\n{T("clash_odds", "Çatışmada tahmini şansımız")} %{Percent(odds)}. Boyun eğmek onayı {concede} değiştirir.",
                [new("Boyun eğ", Run($"cr:concede:{c.Id}")),
                 Crises.CheckMobilise(c, me) is { } no ? new("Yığınak yap", null, CrisisReject(no)) : new("Yığınak yap", Run($"cr:mobilise:{c.Id}")),
                 new("Krize bak", Open("kriz"), Nav: true)]));
        }
        foreach (var c in Cr.All.Where(c => c.Challenger == me && c.Stage == Stage.Ultimatum && Crises.Deadline(World, c) <= World.Day))
            list.Add(new AgendaItem($"due:{c.Id}", $"{CountryName(c.Target)} ültimatomun süresini doldurdu",
                $"Talebimiz ({Esc(DemandText(c.Demand))}) karşılanmadı. Şimdi sınır çatışması başlatabilir, savaş ilan edebilir ya da geri adım atabiliriz. Geri adımın bedeli onay ve kararlılık itibarıdır.",
                [new("Krize bak", Open("kriz"), Nav: true)]));

        foreach (var r in Cr.RequestsTo(me))
        {
            if (Cr.Find(r.Crisis) is not { } c) continue;
            list.Add(new AgendaItem($"guarantee:{r.Id}", $"{CountryName(r.From)} güvence istiyor",
                $"{CountryName(c.Challenger)} → {CountryName(c.Target)} krizinde ({Esc(DemandText(c.Demand))}) yanında durmamızı istiyor. Güvence verirsek kriz savaşa dönerse taraf oluruz; sonra geri çekmek güvenimizi düşürür.",
                [new("Güvence ver", Run($"cr:answer:{r.Id}:1")), new("Reddet", Run($"cr:answer:{r.Id}:0"))]));
        }

        if (Wars.Settings(World) is { } ws)
        {
            foreach (var w in World.Wars.Of(me))
                if (w.IsMain(me) && w.Offer is { } o && o.From != me)
                {
                    int left = ws.OfferDays - (World.Day - o.Day);
                    list.Add(new AgendaItem($"peace:{w.Id}:{o.Day}", $"{CountryName(o.From)} barış öneriyor",
                        $"Şartlar: {Esc(TermsText(w, o.Terms, me))}.\n[color=#{faint}]{left} gün içinde yanıt verilmezse teklif düşer.[/color]",
                        [Peace.Check(World, w, o.From, o.Terms) is { } no ? new("Kabul et", null, WarReject(no)) : new("Kabul et", Run($"wr:answer:{w.Id}:1")),
                         new("Reddet", Run($"wr:answer:{w.Id}:0")), new("Karşı teklif hazırla", () => { SetDraft(w, o.Terms); Open("baris")(); }, Nav: true)]));
                }
            foreach (var w in World.Wars.Of(me))
                if (w.IsMain(me) && w.Mediation is { } m && m.AnswerOf(w, me) is null)
                {
                    int left = ws.OfferDays - (World.Day - m.Day), enemy = w.Enemy(me);
                    list.Add(new AgendaItem($"mediation:{w.Id}:{m.By}:{m.Day}", $"{CountryName(m.By)} arabuluculuk öneriyor",
                        $"{CountryName(enemy)} ile savaş için şartlar: {Esc(TermsText(w, m.Terms, me))}.\n{T("peace_value", "Bize değeri")} {Points(Peace.ValueFor(World, w, m.Terms, me))}. {CountryName(enemy)} {(m.AnswerOf(w, enemy) == true ? "kabul etti" : "henüz yanıt vermedi")}.\n[color=#{faint}]İki taraf da kabul ederse barış olur. {left} gün içinde yanıt verilmezse öneri düşer.[/color]",
                        [Peace.Check(World, w, me, m.Terms) is { } no ? new("Kabul et", null, WarReject(no)) : new("Kabul et", Run($"wr:manswer:{w.Id}:1")),
                         new("Reddet", Run($"wr:manswer:{w.Id}:0")), new("Barış masasına bak", Open("baris"), Nav: true)]));
                }
            foreach (var (w, call) in World.Wars.CallsTo(me))
            {
                int left = ws.CallDays - (World.Day - call.Day);
                list.Add(new AgendaItem($"call:{w.Id}", $"{CountryName(call.Side)} bizi savaşa çağırıyor",
                    $"{CountryName(w.Enemy(call.Side))} karşısında yanında savaşmamızı istiyor. Reddetmek ortağımızın güvenini sarsar.\n[color=#{faint}]{left} gün içinde yanıt verilmezse reddedilmiş sayılır.[/color]",
                    [new("Savaşa katıl", Run($"wr:call:{w.Id}:1")), new("Reddet", Run($"wr:call:{w.Id}:0"))]));
            }
        }

        if (World.Politics.Has(me) && _politics.For(me) is { } def && def.Institutions.VetoOverride is not null)
            foreach (var bill in World.Politics.Bills(me).Where(b => b.Stage == BillStage.Assent))
            {
                var p = _politics.Policies[bill.Policy];
                string by = bill.Proposer >= 0 ? $"{def.Blocs[bill.Proposer].NameTr} önerisi" : "hükümetin önerisi";
                list.Add(new AgendaItem($"assent:{bill.Id}", "Meclis bir kanun kabul etti",
                    $"{Esc(p.NameTr)}: {Esc(LevelName(p, bill.Level))} ({Esc(by)}).\nİmzalarsan ya da {Math.Max(0, bill.Due - World.Day)} gün içinde veto etmezsen yürürlüğe girer.",
                    [new("İmzala", () => { }), new("Veto et", Run($"veto:{bill.Id}"))]));
            }
        return list;
    }

    /// <summary>Large events that concern the player, as one-time notes: new wars, and the log's events at home and toward us.</summary>
    private void CollectNotes()
    {
        int me = _player;
        foreach (var w in World.Wars.Of(me))
        {
            string key = $"war:{w.Id}";
            if (_agendaSeen.Contains(key) || _notes.Any(n => n.Key == key)) continue;
            int enemy = w.Enemy(w.SideOf(me));
            string how = w.IsMain(me) ? "" : $" ({CountryName(w.SideOf(me))} yanında)";
            _notes.Add(new AgendaItem(key, $"Savaş: {CountryName(enemy)}{how}",
                "Tümenler haritada kutu olarak görünür. Genelkurmay onları kendiliğinden sınıra ve hedefe yollar; Savaşlar sekmesinde tutumu ve hedefi seçersin. Kendin yönetmek istersen haritada kendi kutuna sol tıkla, sonra gitmesini istediğin ile sağ tıkla.",
                [new("Savaşa bak", Open("savas"), Nav: true), new("Anlaşıldı", () => { })], Note: true));
        }
        if (_agendaEvents < 0) _agendaEvents = World.Events.Total; // only what happens after the player took over
        long fresh = World.Events.Total - _agendaEvents;
        _agendaEvents = World.Events.Total;
        if (fresh <= 0) return;
        string tag = Tag(me);
        foreach (var e in World.Events.Recent((int)Math.Min(fresh, 200)).Reverse())
        {
            var s = e.Subject.Split(':');
            bool aboutUs = e.Country != me && s.Length > 1 && s[1] == tag || e.Subject == tag;
            string? title = e.Kind switch
            {
                EventKind.Election when e.Country == me => "Seçim yapıldı",
                EventKind.GovernmentChanged when e.Country == me => "Hükümet değişti",
                EventKind.CoupFailed when e.Country == me => "Darbe girişimi bastırıldı",
                EventKind.Coup when e.Country == me => "Darbe",
                EventKind.Revolution when e.Country == me => "Devrim",
                EventKind.CourtAnnulled when e.Country == me => "Mahkeme iptal etti",
                EventKind.TreatySigned when aboutUs => $"{CountryName(e.Country)} ile anlaşma imzalandı",
                EventKind.TreatyRefused when aboutUs => $"{CountryName(e.Country)} teklifimizi reddetti",
                EventKind.TreatyBroken when aboutUs => $"{CountryName(e.Country)} anlaşmadan çekildi",
                EventKind.SanctionImposed when aboutUs => $"{CountryName(e.Country)} yaptırım uyguladı",
                EventKind.OperationExposed when e.Country == me || aboutUs => "Gizli operasyon ifşa oldu",
                EventKind.MediationRefused when s[0] == tag => $"{CountryName(e.Country)} arabuluculuğumuzu reddetti",
                EventKind.MediationRefused when aboutUs => $"{CountryName(e.Country)} arabulucunun şartlarını reddetti",
                EventKind.MediationSucceeded when e.Country == me => "Arabuluculuğumuz barış getirdi",
                EventKind.PeaceSigned when e.Country == me || aboutUs => "Barış imzalandı",
                _ => null,
            };
            if (title is null) continue;
            _notes.Add(new AgendaItem($"ev:{e.Day}:{e.Country}:{(int)e.Kind}:{e.Subject}", title,
                $"{Esc(CountryName(e.Country))}: {EventText(e)}", [new("Anlaşıldı", () => { })], Note: true));
        }
    }
}
