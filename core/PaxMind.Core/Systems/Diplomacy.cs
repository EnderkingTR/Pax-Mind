namespace PaxMind.Core.Systems;

/// <summary>
/// Daily upkeep of a country's relations (§6.14): offers to it that waited too long lapse, as
/// a silent refusal; once a month spent causes are dropped. It changes only the country's own lists.
/// </summary>
public sealed class DiplomacySystem : ISystem
{
    public string Name => "diplomacy";

    public Schedule Schedule { get; } = Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        var dip = world.Diplomacy;
        if (!dip.IsActor(country)) return;
        var offers = dip.ProposalsTo(country);
        for (int i = offers.Count - 1; i >= 0; i--)
        {
            var p = offers[i];
            if (ctx.Day - p.Day < Diplomacy.DiplomacyTable.ProposalDays) continue;
            dip.RemoveProposal(p);
            dip.RecordRefusal(p.From, p.To, ctx.Day);
        }
        foreach (var t in dip.TreatiesOf(country))
        {
            // each treaty is looked at once, by its first side; both sides' data change, so after the phase
            if (t.A != country || !dip.RunsOut(t, ctx.Day)) continue;
            int id = t.Id;
            world.Defer(country, w => Diplomacy.Foreign.Renew(w, id));
        }
        if ((ctx.Day + country) % 30 == 0) dip.Prune(country, ctx.Day);
    }
}
