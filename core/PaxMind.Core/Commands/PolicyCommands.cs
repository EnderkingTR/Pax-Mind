using PaxMind.Core.Modifiers;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Commands;

/// <summary>
/// The government proposes a new level for one of its policies (§6.7, §6.13). The change does
/// not take effect at once: it goes the way the country's institutions say (a decree, a hearing in
/// an advisory chamber, or a bill and a vote) and may be blocked on the way. A policy that changed
/// less than <see cref="PoliticsTable.PolicyCooldownDays"/> ago, or has a bill on its way, cannot
/// be proposed again.
/// </summary>
/// <param name="Motive">The issuer's stated reason, shown in the news; the rules ignore it.</param>
/// <param name="Misjudged">How the issuing leader misjudged the change; it learns the truth later (§6.12). NaN = not judged (the player).</param>
public sealed record SetPolicy(string Policy, int Level, Motive Motive = Motive.None, double Misjudged = double.NaN) : Command
{
    /// <summary>A switch: on is level 1, off level 0.</summary>
    public SetPolicy(string Policy, bool Active, Motive Motive = Motive.None, double Misjudged = double.NaN)
        : this(Policy, Active ? 1 : 0, Motive, Misjudged) { }

    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int country = ctx.Issuer;
        var pol = world.Politics;
        if ((uint)country >= (uint)world.Map.CountryCount || !pol.Has(country) || !world.Society.Has(country))
            return CommandResult.Rejected("the issuer has no government");
        var policy = pol.Definition.FindPolicy(Policy);
        if (policy is null) return CommandResult.Rejected("no such policy");
        if (Level < 0 || Level >= policy.Levels.Count) return CommandResult.Rejected("no such level");
        if (pol.PolicyLevel(country, policy.Index) == Level) return CommandResult.Rejected("already at that level");
        if (pol.PendingBill(country, policy.Index) is not null) return CommandResult.Rejected("a bill on it is on its way");
        if (!pol.CanChangePolicy(country, policy.Index, ctx.Day)) return CommandResult.Rejected("changed too recently");

        PolicyChanges.Submit(world, country, policy, Level, -1, ctx.Day, Motive, Misjudged, post: false);
        return CommandResult.Ok;
    }

    /// <summary>
    /// Habit (§6.7): people get used to what they have, and only this share of a policy's lasting
    /// effect on approval stays. Gratitude passes, and so does anger, so a government cannot live on
    /// what it gave years ago.
    /// </summary>
    public const double Habit = 0.3;

    /// <summary>Days of getting used to an effect whose data gives no fade.</summary>
    public const int HabitDays = 365;

    /// <summary>Share of an effect left once people are used to it.</summary>
    public static double Lasting(EffectSpec e) => (e.Fade > 0 ? e.Lasting : 1) * (e.Stat == Stat.Approval ? Habit : 1);

    /// <summary>
    /// The modifiers moving a policy to a level would add (after removing <see cref="Policy.Source"/>
    /// and <see cref="Policy.RemovedSource"/>). Shared by <see cref="ModifiersAfter"/> and the
    /// delta forecast in <see cref="Ai.LeaderBrain"/>. The lasting part compares with the start
    /// level, the passing part with the level until now: switching a policy off and on again
    /// takes back as much as it gives.
    /// </summary>
    public static List<Modifier> AddedModifiers(WorldState world, int country, Policy policy, int level, int day)
    {
        var society = world.Society.Definition.For(country)!;
        var issues = society.Opinion.Issues;
        int issue = -1;
        for (int i = 0; i < issues.Count; i++)
            if (issues[i].Key == policy.Issue) { issue = i; break; }
        int from = world.Politics.PolicyLevel(country, policy.Index), start = policy.StartLevel(country);
        var added = new List<Modifier>();
        string now = policy.LabelTr(level);
        // where taking the policy away has its own effects, those are the shock
        bool Told(Stat stat) => level < from && policy.OnRemove.Any(r => r.Stat == stat);

        // the news of earlier changes is still wearing off
        foreach (var m in world.Modifiers.Of(country))
            if (m.Source == policy.Source && m.Fade > 0 && !Told(m.Stat)) added.Add(m);

        void Part(IReadOnlyList<EffectSpec> effects, double sign, bool lasting)
        {
            foreach (var e in effects)
            {
                double left = Lasting(e), share = sign * (lasting ? left : 1 - left);
                if (share == 0 || !lasting && Told(e.Stat)) continue;
                added.Add(Modifier.From(e with
                {
                    Value = share * e.Value, Lean = [share * e.Lean[0], share * e.Lean[1], share * e.Lean[2]],
                    Fade = lasting ? 0 : e.Fade > 0 ? e.Fade : HabitDays, Lasting = lasting ? 1 : 0,
                }, policy.Source, now, issue, society.Identities, day));
            }
        }
        if (level != start) // what stays: the level against the status quo
        {
            Part(policy.Levels[level].Effects, 1, lasting: true);
            Part(policy.Levels[start].Effects, -1, lasting: true);
        }
        if (level != from) // what passes: the change itself, against what people had until now
        {
            Part(policy.Levels[level].Effects, 1, lasting: false);
            Part(policy.Levels[from].Effects, -1, lasting: false);
        }
        if (level <= from)
        {
            string label = policy.IsSwitch ? policy.NameTr + " kaldırıldı" : policy.NameTr + " düşürüldü";
            foreach (var e in policy.OnRemove)
                added.Add(Modifier.From(e, policy.RemovedSource, label, issue, society.Identities, day));
        }
        return added;
    }

    /// <summary>
    /// The country's modifiers as they would be after a policy moved to a level on a day. Used when
    /// a change takes effect and by leaders weighing it, so both see the same consequences.
    /// Effects work relative to the country's start level, the status quo (§6.13).
    /// </summary>
    public static List<Modifier> ModifiersAfter(WorldState world, int country, Policy policy, int level, int day)
    {
        var mods = new List<Modifier>(world.Modifiers.Of(country));
        mods.RemoveAll(m => m.Source == policy.Source || m.Source == policy.RemovedSource);
        mods.AddRange(AddedModifiers(world, country, policy, level, day));
        return mods;
    }

    public static List<Modifier> ModifiersAfter(WorldState world, int country, Policy policy, bool active, int day)
        => ModifiersAfter(world, country, policy, active ? 1 : 0, day);
}

/// <summary>
/// The executive refuses a bill the legislature passed without it (§6.13). It must be waiting for
/// signature. Vetoing the chamber costs some trust; a bill passed by a large enough majority never
/// reaches this point.
/// </summary>
public sealed record VetoBill(int Bill, Motive Motive = Motive.None) : Command
{
    public const string Source = "veto";

    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int country = ctx.Issuer;
        var pol = world.Politics;
        if ((uint)country >= (uint)world.Map.CountryCount || !pol.Has(country)) return CommandResult.Rejected("the issuer has no government");
        int id = Bill;
        var bill = pol.Bills(country).FirstOrDefault(b => b.Id == id);
        if (bill is null || bill.Stage != BillStage.Assent) return CommandResult.Rejected("no bill waiting for signature");
        pol.RemoveBill(country, bill.Id);
        var policy = pol.Definition.Policies[bill.Policy];
        world.Modifiers.Add(country, new Modifier($"{Source}:{policy.Key}", "Meclis kararının veto edilmesi", Stat.Trust, -0.02,
            [0, 0, 0.03], -1, CellSelector.All, ctx.Day, 180, 0));
        world.Events.Add(new WorldEvent(ctx.Day, country, EventKind.BillVetoed, PolicyChanges.Subject(world, country, bill), Motive));
        return CommandResult.Ok;
    }
}

/// <summary>
/// How policy changes move from proposal to force (§6.13). The legislature system calls these
/// for every country on its own, and the government's command for its proposals.
/// </summary>
public static class PolicyChanges
{
    /// <summary>"key:level", then ":bloc" for a bill a bloc proposed: the subject of the news about it.</summary>
    public static string Subject(WorldState world, int country, Bill bill)
    {
        string key = world.Politics.Definition.Policies[bill.Policy].Key;
        return bill.Proposer >= 0
            ? $"{key}:{bill.Level}:{world.Politics.Definition.For(country)!.Blocs[bill.Proposer].Key}"
            : $"{key}:{bill.Level}";
    }

    /// <summary>The policy key, level and proposing bloc key (or null) of a news subject.</summary>
    public static (string Key, int Level, string? Bloc) Parse(string subject)
    {
        var parts = subject.Split(':');
        return (parts[0], parts.Length > 1 && int.TryParse(parts[1], out int l) ? l : 1, parts.Length > 2 ? parts[2] : null);
    }

    /// <summary>
    /// Puts a change on its way. A bill or a hearing is in the news when it is submitted; a decree
    /// only when it takes effect. From a system, <paramref name="post"/> keeps the country's news in order.
    /// </summary>
    internal static Bill Submit(WorldState world, int country, Policy policy, int level, int proposer, int day, Motive motive, double misjudged, bool post)
    {
        var def = world.Politics.Definition.For(country)!;
        var route = Legislatures.RouteOf(def, policy);
        var bill = world.Politics.AddBill(country, policy.Index, level, proposer, route, day, day + Legislatures.Delay(def, route), motive, misjudged);
        if (route != Route.Decree)
            News(world, country, new WorldEvent(day, country, EventKind.BillSubmitted, Subject(world, country, bill), motive), post);
        return bill;
    }

    /// <summary>The next step of every bill that is due today. Only the country's own state changes.</summary>
    internal static void Step(WorldState world, int country, in Systems.SystemContext ctx)
    {
        var pol = world.Politics;
        var bills = pol.Bills(country);
        for (int i = 0; i < bills.Count; i++)
        {
            var bill = bills[i];
            if (bill.Due > world.Day) continue;
            int count = bills.Count;
            Advance(world, country, bill, ctx);
            if (bills.Count < count) i--; // it left the list
        }
    }

    private static void Advance(WorldState world, int country, Bill bill, in Systems.SystemContext ctx)
    {
        var pol = world.Politics;
        var def = pol.Definition.For(country)!;
        var policy = pol.Definition.Policies[bill.Policy];
        int from = pol.PolicyLevel(country, policy.Index);
        int day = world.Day;
        string subject = Subject(world, country, bill);
        if (from == bill.Level) { pol.RemoveBill(country, bill.Id); return; }

        if (bill.Route == Route.Law && bill.Stage == BillStage.Pending)
        {
            double yes = Legislatures.YesShare(world, country, policy, from, bill.Level, bill.Proposer);
            if (yes <= 0.5)
            {
                pol.RemoveBill(country, bill.Id);
                world.Events.Post(country, new WorldEvent(day, country, EventKind.BillRejected, subject, bill.Motive));
                return;
            }
            if (bill.Proposer >= 0 && def.Institutions.VetoOverride is { } over && yes < over)
            {
                pol.ReplaceBill(country, bill with { Stage = BillStage.Assent, Due = day + Legislatures.AssentDays });
                world.Events.Post(country, new WorldEvent(day, country, EventKind.BillPassed, subject, bill.Motive));
                return;
            }
        }
        pol.RemoveBill(country, bill.Id);

        var groups = world.Society.Definition.For(country)!.Identities;
        if (bill.Route != Route.Decree && def.Institutions.Council is { } council && Legislatures.CouncilBlocks(council, policy, from, bill.Level, groups))
        {
            world.Events.Post(country, new WorldEvent(day, country, EventKind.BillBlocked, subject, bill.Motive));
            return;
        }
        var rng = ctx.Random(country, Rng.Mix(Rng.HashName("court"), (ulong)bill.Id));
        if (rng.NextFloat() < Legislatures.CourtChance(pol.Settings(country), policy, from, bill.Level))
        {
            world.Events.Post(country, new WorldEvent(day, country, EventKind.CourtAnnulled, subject, bill.Motive));
            return;
        }
        Enact(world, country, policy, bill.Level, day, bill.Motive, bill.Misjudged, subject, post: true);
    }

    /// <summary>The change takes effect.</summary>
    internal static void Enact(WorldState world, int country, Policy policy, int level, int day, Motive motive, double misjudged, string subject, bool post)
    {
        var pol = world.Politics;
        int from = pol.PolicyLevel(country, policy.Index);
        world.Modifiers.Replace(country, SetPolicy.ModifiersAfter(world, country, policy, level, day));
        pol.SetPolicy(country, policy.Index, level, day);
        News(world, country, new WorldEvent(day, country, level > from ? EventKind.PolicyEnacted : EventKind.PolicyRepealed, subject, motive), post);
        if (!double.IsNaN(misjudged))
            world.Memory.AddPending(country, new PendingDecision(Decisions.Policy(policy.Key),
                level > from ? policy.LabelTr(level) : policy.LabelTr(level) + " (indirme)", day,
                level > from || level != policy.StartLevel(country) ? policy.Source : policy.RemovedSource, misjudged, double.NaN));
    }

    private static void News(WorldState world, int country, WorldEvent e, bool post)
    {
        if (post) world.Events.Post(country, e);
        else world.Events.Add(e);
    }
}
