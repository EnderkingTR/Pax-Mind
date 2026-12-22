using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Information;
using PaxMind.Core.Modifiers;
using PaxMind.Core.Systems;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>Addresses to the nation, promises and propaganda in the panels (TASARIM.md §7, §8).</summary>
public partial class Main
{
    // the address the player is putting together: indices into the speech data
    private int _spTopic, _spStance, _spTone, _spChannel, _spPromise = -1, _spPromiseLevel = -1;
    private string _spAudience = Speeches.All;
    private bool _spPromiseOpen; // the list of promises is long: shown on request

    private SpeechDefinition Speech => World.Information.Definition;

    private Address CurrentAddress() => new(_spTopic, _spStance, _spTone, _spAudience, _spChannel, _spPromise, _spPromiseLevel);

    /// <summary>
    /// The player's address view: pick a topic, a stance, a tone, an audience, a channel and,
    /// if wanted, a promise on a policy of the topic; see the text and the expected effect; speak.
    /// </summary>
    private void DescribeSpeech(Sheet sb, int country)
    {
        var info = World.Information;
        var def = Speech;
        string faint = InkFaint.ToHtml(false);
        if (def.Topics.Count == 0) return;
        _spTopic = Math.Clamp(_spTopic, 0, def.Topics.Count - 1);
        var topic = def.Topics[_spTopic];
        _spStance = Math.Clamp(_spStance, 0, topic.Stances.Count - 1);
        _spTone = Math.Clamp(_spTone, 0, def.Tones.Count - 1);
        _spChannel = Math.Clamp(_spChannel, 0, def.Channels.Count - 1);
        var audiences = Speeches.Audiences(World, country).ToList();
        if (!audiences.Any(a => a.Key == _spAudience)) _spAudience = Speeches.All;

        int wait = info.LastAddress(country) + def.Cooldown - World.Day;
        // at the left what is chosen, at the right what comes of it: always in view
        var whole = sb;
        var result = new Sheet();
        sb = new Sheet();
        result.Head("Sesleniş metni", Tip("address"));
        result.Stats(2, new("trust", "Güvenilirlik", $"%{Percent(info.Credibility(country))}", Tip("credibility")),
            new("time", "Sesleniş", wait > 0 ? $"{wait} gün sonra" : "hazır", Tip("address"), Mood: wait > 0 ? 0 : 1));
        void Pick(string label, string term, IEnumerable<(string Meta, string Name, bool On)> items)
            => sb.Head(label, Tip(term)).Buttons(items.Select(i => new Btn(i.Name, $"sp:{i.Meta}", On: i.On)));
        Pick("Konu", "address", def.Topics.Select((t, i) => ($"topic:{i}", t.NameTr, i == _spTopic)));
        Pick("Tutum", "address", topic.Stances.Select((s, i) => ($"stance:{i}", s.NameTr, i == _spStance)));
        Pick("Ton", "tone", def.Tones.Select((t, i) => ($"tone:{i}", t.NameTr, i == _spTone)));
        Pick("Kitle", "audience", audiences.Select(a => ($"aud:{a.Key}", a.NameTr, a.Key == _spAudience)));
        Pick("Kanal", "channel", def.Channels.Select((c, i) => ($"ch:{i}",
            $"{c.NameTr} %{Percent(info.Availability(country, i) * (0.8 + 0.4 * info.Control(country, i)))}", i == _spChannel)));

        // a promise: a level of one of the topic's policies, within the promise period
        var promises = new List<(string Meta, string Name, bool On)> { ("promise:-1:-1", "yok", _spPromise < 0) };
        foreach (var p in _politics.Policies.Where(p => p.Issue == topic.Key))
        {
            int now = World.Politics.PolicyLevel(country, p.Index);
            for (int l = 0; l < p.Levels.Count; l++)
                if (l != now && Math.Abs(l - now) == 1)
                    promises.Add(($"promise:{p.Index}:{l}", p.LabelTr(l), _spPromise == p.Index && _spPromiseLevel == l));
        }
        if (_spPromise >= 0 && !promises.Any(x => x.On)) (_spPromise, _spPromiseLevel) = (-1, -1);
        sb.Head("Söz", Tip("promise"));
        if (_spPromiseOpen)
            sb.Buttons(promises.Select(x => new Btn(x.Name, $"sp:{x.Meta}", On: x.On)).Append(new Btn("Kapat", "sp:promises")));
        else
            sb.Buttons(new Btn(promises.First(x => x.On).Name, null, On: true), new Btn("Seç…", "sp:promises"));

        var address = CurrentAddress();
        var plan = Speeches.Plan(World, country, address, World.Day);
        var effects = new List<Effect>();
        if (plan.Rejected is null)
        {
            // what it would do to approval now, among everyone and among the audience
            double Delta(CellSelector who)
                => PublicOpinion.Target(World, country, Stat.Approval, who, plan.People) - PublicOpinion.Target(World, country, Stat.Approval, who);
            Effect Expect(string who, double d) => new($"Beklenen onay, {who}", Points(d), Math.Sign(Math.Round(d, 2)));
            effects.Add(Expect("herkes", Delta(CellSelector.All)));
            if (_spAudience != Speeches.All) effects.Add(Expect("kitle", Delta(Speeches.Selector(World, country, _spAudience)!.Value)));
        }
        result.Add(new LetterBlock($"“{AddressText(country, address)}”", $"{World.Politics.LeaderOf(country)!.Name}, {_politics.For(country)!.TitleTr}"));
        if (effects.Count > 0) result.Add(new EffectsBlock(effects));
        result.Steps(new StepRow(Do("sp:give", "Seslen", plan.Rejected is { } why ? SpeechReject(why) : null, main: true), $"{def.Channels[_spChannel].NameTr} üzerinden"));
        var open = info.Promises(country);
        if (open.Count > 0)
            result.Head("Açık sözler", Tip("promise")).Append(string.Join("\n", open.Select(p => $"{Esc(_politics.Policies[p.Policy].LabelTr(p.Level))} [color=#{faint}]{p.Deadline - World.Day} gün kaldı[/color]")));
        whole.Add(new SplitBlock(sb, result, HalfText + 60, HalfText - 60));
    }

    /// <summary>The words of an address: the stance's sentence and, if made, the promise.</summary>
    private string AddressText(int country, Address a)
    {
        var stance = Speech.Topics[a.Topic].Stances[a.Stance];
        string text = stance.TextTr;
        if (a.PromisePolicy >= 0)
        {
            var p = _politics.Policies[a.PromisePolicy];
            text += p.IsSwitch
                ? $" {p.NameTr} bir yıl içinde {(a.PromiseLevel > 0 ? "yürürlüğe girecek" : "kaldırılacak")}."
                : $" {p.NameTr} bir yıl içinde {p.Levels[a.PromiseLevel].NameTr.ToLowerInvariant()} olacak.";
        }
        return text;
    }

    private static string SpeechReject(string why) => why switch
    {
        "spoke too recently" => "yakında seslenildi",
        "too many open promises" => "açık söz sayısı dolu",
        "already promised" => "bu politika için söz zaten verildi",
        "nothing to promise" => "söz verilecek bir değişiklik yok",
        _ => why,
    };

    /// <summary>Clicks in the address view.</summary>
    private bool SpeechClick(string meta)
    {
        if (!meta.StartsWith("sp:")) return false;
        var p = meta.Split(':');
        int Int(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        switch (p[1])
        {
            case "topic": _spTopic = Int(2); _spStance = 0; _spPromise = _spPromiseLevel = -1; break;
            case "stance": _spStance = Int(2); break;
            case "tone": _spTone = Int(2); break;
            case "aud": _spAudience = string.Join(":", p.Skip(2)); break;
            case "ch": _spChannel = Int(2); break;
            case "promise": _spPromise = Int(2); _spPromiseLevel = Int(3); _spPromiseOpen = false; break;
            case "promises": _spPromiseOpen = !_spPromiseOpen; break;
            case "give":
                if (_player < 0 || _pendingPolicies.Contains(meta)) break;
                var a = CurrentAddress();
                if (Speeches.Plan(World, _player, a, World.Day).Rejected is not null) break;
                _sim.Commands.Submit(_player, GiveAddress.From(World, a));
                _pendingPolicies.Add(meta);
                _spPromise = _spPromiseLevel = -1;
                break;
        }
        _tip.Visible = false;
        ShowPolicies();
        return true;
    }

    /// <summary>The player's operations against the selected country in the diplomacy view (§7.2).</summary>
    private void DescribeOperations(Sheet sb, int country, int target)
    {
        if (!World.Society.Has(target) || !World.Politics.Has(target)) return;
        var info = World.Information;
        string faint = InkFaint.ToHtml(false);
        sb.Head("Gizli operasyon", Tip("propaganda"), $"ifşa ihtimali ayda %{Percent(info.ExposureChance(target))}");
        if (info.OperationsIn(target).FirstOrDefault(o => o.Issuer == country) is { } running)
        {
            string what = running.Narrative == Narrative.Against ? "hükümet aleyhine" : "lehimize";
            sb.Append($"Propaganda sürüyor: {what}, {Speech.Channels[running.Channel].NameTr}, {World.Day - running.Day} gündür.");
            sb.Buttons(Do($"op:stop:{running.Id}", "Durdur"));
            return;
        }
        int channel = LeaderBrain.BestChannel(World, target, null, foreign: true);
        StepRow Launch(Narrative n, string text, string hint)
        {
            var plan = Speeches.PlanOperation(World, country, target, channel, Speeches.All, n, World.Day);
            return new(Do($"op:launch:{Tag(target)}:{channel}:{n}", text, plan.Rejected is { } why ? OpReject(why) : null,
                hint: $"{hint}\nKanal: {Speech.Channels[channel].NameTr}. Etki gücü %{Percent(plan.Strength)}."), $"etki gücü %{Percent(plan.Strength)}");
        }
        sb.Steps(Launch(Narrative.Against, "Hükümet aleyhine propaganda", "Halkın kendi hükümetine desteğini aşındırır."),
            Launch(Narrative.For, "Lehimize propaganda", "Halkın bize bakışını iyileştirir."));
    }

    private static string OpReject(string why) => why switch
    {
        "too many operations" => "operasyon sayısı dolu",
        "exposed there too recently" => "yakında ifşa oldu",
        _ => why,
    };

    private bool OperationClick(string meta)
    {
        if (!meta.StartsWith("op:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        var p = meta.Split(':');
        if (p[1] == "stop")
            _sim.Commands.Submit(_player, new StopOperation(int.Parse(p[2], CultureInfo.InvariantCulture)));
        else if (Enum.TryParse<Narrative>(p[4], out var n))
            _sim.Commands.Submit(_player, new LaunchOperation(p[2], Speech.Channels[int.Parse(p[3], CultureInfo.InvariantCulture)].Key, Speeches.All, n));
        _pendingPolicies.Add(meta);
        ShowPolicies();
        return true;
    }

    /// <summary>Credibility and open promises, under the leader in the government tab.</summary>
    private string CredibilityLine(int country)
    {
        var info = World.Information;
        string line = $"{T("credibility", "Güvenilirlik")}\u00A0%{Percent(info.Credibility(country))}";
        var open = info.Promises(country);
        return open.Count == 0 ? line : line + " · sözler: " + string.Join(", ", open.Select(p => Esc(_politics.Policies[p.Policy].LabelTr(p.Level))));
    }

    /// <summary>The state's grip on each channel, after the news habits in the people tab.</summary>
    private void DescribeInformationSpace(Sheet sb, int country)
    {
        if (!World.Politics.Has(country)) return;
        var info = World.Information;
        sb.Head("Devlet denetimi", Tip("channel_control"));
        sb.Bars(Speech.Channels.Select((c, i) => new Bar(c.NameTr, info.Control(country, i), $"%{Percent(info.Control(country, i))}")));
    }

    private string SpeechEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':');
        switch (e.Kind)
        {
            case EventKind.Address:
            {
                int topic = Speech.TopicIndex(s[0]);
                if (topic < 0) return Esc(e.Subject);
                int stance = Speech.Topics[topic].Stances.ToList().FindIndex(x => x.Key == s[1]);
                int policy = s.Length > 6 ? _politics.FindPolicy(s[5])?.Index ?? -1 : -1;
                int level = s.Length > 6 ? int.Parse(s[6], CultureInfo.InvariantCulture) : -1;
                var a = new Address(topic, Math.Max(0, stance), 0, s[3], 0, policy, level);
                return $"ulusa seslendi: “{Esc(AddressText(e.Country, a))}”";
            }
            case EventKind.PromiseKept:
            case EventKind.PromiseBroken:
            {
                string what = _politics.FindPolicy(s[0]) is { } p ? p.LabelTr(int.Parse(s[1], CultureInfo.InvariantCulture)) : s[0];
                return e.Kind == EventKind.PromiseKept ? $"söz tutuldu: {Esc(what)}" : $"söz tutulmadı: {Esc(what)}";
            }
            default:
            {
                string who = ByTag(s[0]) is var c and >= 0 ? CountryName(c) : s[0];
                return $"{Esc(who)} adına yürütülen propaganda operasyonu ortaya çıktı";
            }
        }
    }
}
