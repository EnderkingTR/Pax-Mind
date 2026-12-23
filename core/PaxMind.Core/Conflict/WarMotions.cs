using PaxMind.Core.Modifiers;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Conflict;

/// <summary>
/// How a country goes to war (§6.16.2): by the route its constitution sets. Where the chamber
/// decides, the government puts a motion to it and the blocs vote by their views, the people's
/// view of the target and the stakes; where the chamber is heard, it takes its time but cannot
/// stop it; where the executive decides, it starts at once. A military operation is the gap in
/// this: many constitutions let the executive use force without a declaration of war. An
/// operation calls no partners and cannot take land in the peace. The same for the player and
/// the AI (rule 7).
/// </summary>
public static class WarMotions
{
    private static WarSettings S(WorldState world) => world.Crises.Definition.War!;

    /// <summary>The route a war or an operation takes in the country.</summary>
    public static Route RouteOf(WorldState world, int country, bool operation)
    {
        if (!world.Politics.Has(country)) return Route.Decree;
        var w = world.Politics.Definition.For(country)!.Institutions.War;
        return operation ? w.Operation : w.Declare;
    }

    /// <summary>Share of the seats a war or an operation needs where it is a law.</summary>
    public static double Majority(WorldState world, int country)
        => world.Politics.Has(country) ? world.Politics.Definition.For(country)!.Institutions.War.Majority : 0.5;

    /// <summary>
    /// Why the country may not go to war (or start an operation) against the target over this
    /// demand today, or null. From a crisis, the challenger's ultimatum must have run out;
    /// without one, any demand it could make will do. Either way the two need a land border.
    /// </summary>
    public static string? Check(WorldState world, int country, int target, Demand d, int crisis, bool pending = true, bool operation = false)
    {
        if (operation && Claims.LandOf(world, d) > 0) return "an operation takes no land";
        if (Wars.Settings(world) is null) return "no war in the data";
        if (country == target || !world.Politics.Has(country) || !world.Politics.Has(target)) return "only between countries on the map";
        if (world.Wars.Between(country, target) is not null) return "at war with them";
        if (world.Wars.AtWar(country)) return "at war";
        if (world.Day < world.Wars.TruceUntil(country, target)) return "the peace still binds us";
        if (pending && world.Wars.MotionOf(country) is not null) return "a motion is already on its way";
        if (crisis > 0)
        {
            if (world.Crises.Find(crisis) is not { } c) return "no such crisis";
            if (Crises.CheckStrike(world, c, country, world.Day) is { } why) return why;
        }
        else if (Crises.CheckDemandKind(world, country, target, d) is { } why) return why;
        return null;
    }

    /// <summary>
    /// How a bloc with these views weighs a war against the target: reluctant to start with,
    /// less so to an operation; the more authoritarian and traditional the more willing; more
    /// willing the worse its people see the target, for a claim of ours, and if the target
    /// pressed us first.
    /// </summary>
    public static double Stance(WorldState world, int country, int target, Demand d, bool operation, IReadOnlyList<double> ideology)
    {
        var s = S(world);
        double v = -(operation ? s.MotionOperation : s.MotionReluctance);
        v += s.MotionHawk * (-ideology[2] - 0.5 * ideology[1]) / 1.5;
        v -= s.MotionView * world.Diplomacy.PublicView(country, target);
        if (d.Kind == DemandKind.Recognise && world.Crises.Claim(d.Claim).Kind != ClaimKind.Conquest) v += s.MotionClaim;
        if (world.Crises.Between(target, country) is { } c && c.Challenger == target) v += s.MotionAttacked;
        return v;
    }

    /// <summary>
    /// Share of the seats that would vote for it: most of the government's bloc follows the
    /// leader, fewer the less it likes the war; the others vote by their stance.
    /// </summary>
    public static double YesShare(WorldState world, int country, int target, Demand d, bool operation)
    {
        var pol = world.Politics;
        var def = pol.Definition.For(country)!;
        var seats = pol.Seats(country);
        int government = pol.GovernmentBloc(country);
        double yes = 0, total = 0;
        for (int b = 0; b < seats.Count; b++)
        {
            total += seats[b];
            if (seats[b] == 0) continue;
            double stance = Stance(world, country, target, d, operation, pol.BlocViews(country, b));
            if (b == government) yes += seats[b] * Math.Clamp(S(world).MotionLoyalty + stance, 0.5, 1);
            else if (stance > 0) yes += seats[b];
        }
        return total > 0 ? yes / total : 1;
    }

    /// <summary>True if the route lets it through: by decree or consultation always, as a law if enough seats would vote for it.</summary>
    public static bool WouldPass(WorldState world, int country, int target, Demand d, bool operation)
        => RouteOf(world, country, operation) != Route.Law || YesShare(world, country, target, d, operation) >= Majority(world, country);

    /// <summary>
    /// The country's government asks for a war or an operation. By decree it begins at once;
    /// otherwise the motion waits for the chamber.
    /// </summary>
    internal static void Propose(WorldState world, int country, int target, Demand d, bool operation, int crisis, int day, Motive motive)
    {
        var route = RouteOf(world, country, operation);
        if (route == Route.Decree)
        {
            Begin(world, country, target, d, operation, crisis, day, motive);
            return;
        }
        world.Wars.AddMotion(country, target, d, operation, crisis, route, day, day + S(world).MotionDays, motive);
        world.Events.Add(new WorldEvent(day, country, EventKind.WarMotionSubmitted,
            $"{world.Map.Countries[target].Tag}:{(operation ? "op" : "war")}:{(route == Route.Law ? "law" : "consultation")}", motive));
    }

    /// <summary>Motions that are due: the chamber votes (or has been heard), and the war begins or the leader pays for the defeat.</summary>
    internal static void Step(WorldState world, int country, int day)
    {
        if (world.Wars.MotionOf(country) is not { } m || day < m.Due) return;
        world.Wars.RemoveMotion(m);
        if (Check(world, country, m.Target, m.Demand, m.Crisis, pending: false, m.Operation) is not null) return; // overtaken by events
        if (m.Route == Route.Law)
        {
            double yes = YesShare(world, country, m.Target, m.Demand, m.Operation);
            if (yes < Majority(world, country))
            {
                Fail(world, m, yes, day);
                return;
            }
        }
        Begin(world, country, m.Target, m.Demand, m.Operation, m.Crisis, day, m.Motive);
    }

    private static void Begin(WorldState world, int country, int target, Demand d, bool operation, int crisis, int day, Motive motive)
    {
        // a crisis between the two, if any, ends in the war and brings its guarantors in
        var c = crisis > 0 ? world.Crises.Find(crisis) : world.Crises.Between(country, target);
        bool direct = c is null || c.Challenger != country || Crises.CheckStrike(world, c, country, day) is not null;
        c = c is not null && c.Challenger == country
            ? c with { Demand = d }
            : new Crisis(0, country, target, d, Stage.Ultimatum, day, day, false, []);
        if (world.Crises.Between(country, target) is { } other && other.Id != c.Id) Crises.End(world, other, day);
        Wars.Declare(world, c, day, motive, operation, direct);
    }

    /// <summary>The chamber said no: the leader looks weaker at home and abroad, and the army trusts it less.</summary>
    private static void Fail(WorldState world, WarMotion m, double yes, int day)
    {
        var s = S(world);
        int x = m.Country;
        world.Crises.ChangeResolve(x, s.FailedResolve);
        string src = $"war-motion:{m.Id}";
        string label = m.Operation ? "Meclis operasyonu reddetti" : "Meclis savaşı reddetti";
        if (world.Society.Has(x))
            world.Modifiers.Add(x, new Modifier(src, label, Stat.Approval, s.FailedApproval, Modifier.NoLean, -1, CellSelector.All, day, 180, 0));
        if (world.Politics.HasElite(x, EliteKind.Army))
            world.Modifiers.Add(x, Modifier.OnElite(src, label, (int)EliteKind.Army, s.FailedArmy, day, 365, 0));
        world.Events.Add(new WorldEvent(day, x, EventKind.WarMotionFailed,
            $"{world.Map.Countries[m.Target].Tag}:{(m.Operation ? "op" : "war")}:{(int)Math.Round(yes * 100)}", m.Motive));
    }
}
