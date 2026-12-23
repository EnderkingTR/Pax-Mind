using PaxMind.Core.Commands;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Systems;

/// <summary>
/// The legislature (§6.13). Daily: bills and decrees that are due take their next step. Monthly:
/// each bloc outside the government may submit a bill of its own, if it can win the vote.
/// </summary>
public sealed class LegislatureSystem(bool blocBills = true) : ISystem
{
    public string Name => "legislature";

    public Schedule Schedule => Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (!world.Politics.Has(country)) return;
        PolicyChanges.Step(world, country, ctx);
        if (blocBills && (world.Day + country) % 30 == 0) BlocBills.Propose(world, country);
    }
}

/// <summary>
/// Bills from the blocs in the legislature (§6.13). A bloc looks at a few policies a month (its
/// agenda) and submits the change it gains most from, if a majority would vote for it. So the
/// opposition passes laws only where the government has lost its majority, as in real
/// parliaments; the executive may then veto them where the constitution allows.
/// </summary>
public static class BlocBills
{
    /// <summary>Policies a bloc considers in a month.</summary>
    public const int Agenda = 6;

    /// <summary>Smallest gain worth a bill.</summary>
    public const double Worth = 0.02;

    /// <summary>Most bills of the blocs on their way at once in a country.</summary>
    public const int MaxPending = 2;

    internal static void Propose(WorldState world, int country)
    {
        var pol = world.Politics;
        var def = pol.Definition.For(country)!;
        if (def.Institutions.Legislature.Role != LegislatureRole.Full) return;
        var seats = pol.Seats(country);
        var groups = world.Society.Definition.For(country)!.Identities;
        var policies = pol.Definition.Policies;
        int government = pol.GovernmentBloc(country);
        int month = world.Day / 30;
        for (int b = 0; b < seats.Count; b++)
        {
            if (b == government || seats[b] == 0) continue;
            if (pol.Bills(country).Count(x => x.Proposer >= 0) >= MaxPending) return;
            if (pol.Bills(country).Any(x => x.Proposer == b)) continue;
            var bloc = def.Blocs[b];
            Policy? best = null;
            int bestLevel = -1;
            double bestGain = Worth;
            for (int i = 0; i < Agenda; i++)
            {
                var p = policies[(month * Agenda + b * 17 + i) % policies.Count];
                if (!pol.CanChangePolicy(country, p.Index, world.Day) || pol.PendingBill(country, p.Index) is not null) continue;
                if (Legislatures.RouteOf(def, p) != Route.Law) continue;
                var council = def.Institutions.Council;
                int from = pol.PolicyLevel(country, p.Index);
                foreach (int to in (int[])[from - 1, from + 1])
                {
                    if (to < 0 || to >= p.Levels.Count) continue;
                    double gain = Legislatures.Stance(p, from, to, pol.BlocViews(country, b), bloc.AppealMask, groups);
                    if (council is not null && Legislatures.CouncilBlocks(council, p, from, to, groups)) continue;
                    if (gain > bestGain && Legislatures.YesShare(world, country, p, from, to, b) > 0.5)
                        (best, bestLevel, bestGain) = (p, to, gain);
                }
            }
            if (best is not null)
                PolicyChanges.Submit(world, country, best, bestLevel, b, world.Day, Motive.None, double.NaN, post: true);
        }
    }

    /// <summary>Seats from the announced result of an election (or, at the start, from vote intention).</summary>
    internal static void Elect(WorldState world, int country, IReadOnlyList<double> announced)
    {
        var leg = world.Politics.Definition.For(country)!.Institutions.Legislature;
        world.Politics.SetSeats(country, Legislatures.Allocate(announced, leg.Seats, leg.System, leg.Threshold));
    }

    /// <summary>
    /// Seats at the start: the real ones where the data has them, and a government may be in the
    /// minority there. Elsewhere the announced result an election held today would give, except that
    /// the government keeps the majority it holds in 2027. The blocs are drafts and vote intention
    /// is not the last election's result, so without this many governments would start without
    /// the majority they really have (§6.13). After the first election seats follow the votes.
    /// </summary>
    internal static void Seat(WorldState world)
    {
        var pol = world.Politics;
        foreach (var def in pol.Definition.Countries)
        {
            int c = def.Country;
            if (def.Blocs.Count == 0 || !world.Society.Has(c)) continue;
            if (def.Blocs[0].StartSeats >= 0)
            {
                pol.SetSeats(c, def.Blocs.Select(b => b.StartSeats).ToArray());
                continue;
            }
            var (votes, _) = Elections.Votes(world, c);
            int government = pol.GovernmentBloc(c);
            Elect(world, c, Elections.Announced(votes, government, pol.Settings(c).Elections));
            var seats = pol.Seats(c).ToArray();
            int total = seats.Sum(), need = total / 2 + 1;
            if (government < 0 || def.Institutions.Legislature.Role != LegislatureRole.Full || seats[government] >= need) continue;
            // the others give up seats in proportion to what they hold
            int give = need - seats[government], others = total - seats[government];
            var cut = new double[seats.Length];
            for (int b = 0; b < seats.Length; b++) cut[b] = b == government ? 0 : (double)seats[b] * give / others;
            var whole = cut.Select(x => (int)Math.Floor(x)).ToArray();
            foreach (int b in Enumerable.Range(0, seats.Length).Where(b => b != government)
                .OrderByDescending(b => cut[b] - whole[b]).ThenBy(b => b).Take(give - whole.Sum()))
                whole[b]++;
            for (int b = 0; b < seats.Length; b++) seats[b] -= whole[b];
            seats[government] = need;
            pol.SetSeats(c, seats);
        }
    }
}
