using PaxMind.Core.Diplomacy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;

namespace PaxMind.Core.Conflict;

/// <summary>
/// Claims opened in play (§6.15.1). A country may claim a province next to its own, one it holds
/// in a war, or one that was its own in 2027. What it costs abroad depends on the ground: land
/// that was ours or where our kin live is understood, plain conquest is not. The claim itself
/// moves no border; it goes the way of every claim, through a crisis, a war and the peace table.
/// Land taken resists its new owner for years. The same for the player and the AI (rule 7).
/// </summary>
public static class Claims
{
    /// <summary>Why the country may not claim this province today, or null.</summary>
    public static string? Check(WorldState world, int me, int province, int day)
    {
        var cr = world.Crises;
        if (cr.Definition.Opening is not { } s) return "no claims can be opened";
        if (province < 1 || province > world.Map.ProvinceCount || !world.Map.Province(province).Playable) return "no such province";
        int owner = world.Provinces.Owner(province);
        if (owner == me) return "already ours";
        if (owner < 0 || !world.Politics.Has(me) || !world.Politics.Has(owner)) return "only between countries on the map";
        foreach (var c in cr.Claims)
            if (c.Claimant == me && c.Against == owner && (c.Whole || c.Provinces.Contains(province)))
                return cr.Status(c.Index) == ClaimStatus.Renounced ? "we gave this claim up" : "already claimed";
        if (province == cr.Definition.Capital(owner)) return "their capital";
        if (world.Diplomacy.TreatyBetween(TreatyKind.Security, me, owner) is not null) return "a security partner";
        bool held = Held(world, me, province);
        if (!held && !Adjacent(world, me, province) && world.Map.Province(province).StartOwner != me) return "not next to our land";
        if (day - cr.LastClaim(me) < (held ? s.WarCooldown : s.Cooldown)) return "claimed land too recently";
        return null;
    }

    /// <summary>True if the country holds the province in a war with its owner.</summary>
    public static bool Held(WorldState world, int me, int province)
        => world.Provinces.Controller(province) == me && world.Wars.Between(me, world.Provinces.Owner(province)) is not null;

    private static bool Adjacent(WorldState world, int me, int province)
    {
        foreach (int q in world.Map.Province(province).Neighbors)
            if (world.Provinces.Owner(q) == me) return true;
        return false;
    }

    /// <summary>
    /// The province that changes hands if the demand is met, or 0: recognising a claim opened in
    /// play means handing the land over. The claims of 2027 are about recognition alone.
    /// </summary>
    public static int LandOf(WorldState world, Demand d)
    {
        if (d.Kind != DemandKind.Recognise || d.Claim < 0 || d.Claim >= world.Crises.ClaimCount) return 0;
        var c = world.Crises.Claim(d.Claim);
        return world.Crises.IsOpened(c) && world.Provinces.Owner(c.Provinces[0]) == c.Against ? c.Provinces[0] : 0;
    }

    /// <summary>What giving in costs the target, against its stake alone: handing over land costs more.</summary>
    public static double GivingFactor(WorldState world, Demand d) => LandOf(world, d) > 0 ? world.Crises.Definition.Opening!.Cession : 1;

    /// <summary>A claimed province is handed over, by a country that gave in or in a peace.</summary>
    internal static void HandOver(WorldState world, int province, int from, int to, int day)
    {
        Wars.Cede(world, province, from, to, day);
        world.Wars.ForgetEverywhere(province);
    }

    /// <summary>
    /// Share of the province's people who look to the country as their own: the groups that see
    /// it as kin while their country does not (the public views of §6.14).
    /// </summary>
    public static double KinShare(WorldState world, int me, int province)
    {
        int owner = world.Provinces.Owner(province);
        if (owner < 0 || !world.Society.Has(owner)) return 0;
        var dip = world.Diplomacy;
        if (dip.PublicView(owner, me) >= 0.3) return 0;
        double share = 0;
        int groups = world.Society.Definition.For(owner)!.IdentityCount;
        for (int g = 0; g < groups; g++)
            if (dip.PublicView(owner, g, me) >= 0.5) share += world.Society.ProvinceIdentityShare(province, g);
        return Math.Min(1, share);
    }

    /// <summary>The best ground the country has for claiming the province.</summary>
    public static ClaimKind Ground(WorldState world, int me, int province)
        => world.Map.Province(province).StartOwner == me ? ClaimKind.Lost
            : KinShare(world, me, province) >= world.Crises.Definition.Opening!.KinShare ? ClaimKind.Kin : ClaimKind.Conquest;

    /// <summary>How far the world is offended, 0..1: not at all by a claim on lost land, less the more kin live there.</summary>
    public static double Offence(WorldState world, int me, int province)
        => Ground(world, me, province) == ClaimKind.Lost ? 0 : 1 - KinShare(world, me, province);

    internal static void Open(WorldState world, int me, int province, int day, Motive motive)
    {
        var s = world.Crises.Definition.Opening!;
        int owner = world.Provinces.Owner(province);
        var kind = Ground(world, me, province);
        double offence = Offence(world, me, province);
        var c = world.Crises.OpenClaim(me, owner, province, world.Map.Province(province).Name, kind, day);
        string src = $"claim:{c.Key}", label = $"Toprak talebi: {world.Map.Countries[me].DisplayName}";
        var plan = new ForeignPlan();
        Foreign.Rel(plan, owner, me, RelationStat.Opinion, -1, src, label, s.TargetOpinion, day, 1825, 0.3);
        Foreign.Rel(plan, owner, me, RelationStat.Trust, -1, src, label, s.TargetTrust, day, 1825, 0.3);
        Foreign.Rel(plan, owner, me, RelationStat.Public, -1, src, label, s.TargetOpinion, day, 1825, 0.3);
        Shock(world, plan, me, owner, offence, src, label, day);
        if (world.Society.Has(me)) // the traditional and the authoritarian cheer, the others do not
            plan.People.Add((me, new Modifier(src, $"Toprak talebi: {world.Map.Countries[owner].DisplayName}", Stat.Approval, s.Home * (0.5 - offence),
                [0, -s.Home, -s.Home], -1, CellSelector.All, day, 365, 0)));
        Foreign.Apply(world, plan);
        world.Events.Add(new WorldEvent(day, me, EventKind.ClaimOpened,
            $"{province}:{world.Map.Countries[owner].Tag}:{kind.ToString().ToLowerInvariant()}", motive));
    }

    /// <summary>Everyone but the two thinks less of a country that wants land it has no ground for.</summary>
    private static void Shock(WorldState world, ForeignPlan plan, int me, int owner, double weight, string src, string label, int day)
    {
        if (weight <= 0) return;
        var s = world.Crises.Definition.Opening!;
        foreach (int x in world.Diplomacy.Definition.Actors)
        {
            if (x == me || x == owner) continue;
            Foreign.Rel(plan, x, me, RelationStat.Opinion, -1, src, label, weight * s.WorldOpinion, day, 1825, 0);
            Foreign.Rel(plan, x, me, RelationStat.Trust, -1, src, label, weight * s.WorldTrust, day, 1825, 0);
        }
    }

    /// <summary>
    /// A province is about to change owner in a peace: its claim is settled, the world reacts to
    /// a conquest, and its people resist the new owner, the less the more of them are its kin.
    /// </summary>
    internal static void Annexed(WorldState world, int province, int from, int to, int day)
    {
        var cr = world.Crises;
        if (cr.Definition.Opening is not { } s) return;
        bool ours = world.Map.Province(province).StartOwner == to;
        double kin = KinShare(world, to, province);
        world.Society.SetResistance(province, ours ? s.ResistLost : s.Resist * (1 - kin));
        if (Wars.ClaimOn(world, to, province) is not { } c || !cr.IsOpened(c)) return;
        cr.SetStatus(c.Index, ClaimStatus.Recognised);
        var plan = new ForeignPlan();
        Shock(world, plan, to, from, s.AnnexFactor * Offence(world, to, province), $"annexed:{province}", $"İlhak: {world.Map.Countries[to].DisplayName}", day);
        Foreign.Apply(world, plan);
    }

    public const string ResistSource = "annexed";

    /// <summary>
    /// One week of resistance in the land a country took: it wears off over the years, and until
    /// then weighs on the leader's approval and brings people out, by the share of the country
    /// that lives there. Changes only this country's data.
    /// </summary>
    internal static void Resist(WorldState world, int country)
    {
        if (world.Crises.Definition.Opening is not { } s || !world.Society.Has(country) || !world.Politics.Has(country)) return;
        world.Modifiers.RemoveSource(country, ResistSource);
        double sum = 0;
        foreach (int p in world.Contacts.Owned(country))
        {
            double r = world.Society.Resistance(p);
            if (r <= 0) continue;
            world.Society.SetResistance(p, Math.Max(0, r - s.Resist * 7 / (365.0 * s.ResistYears)));
            sum += r * world.Society.ProvincePopulation(p);
        }
        double share = sum / Math.Max(1, world.Society.Population(country));
        if (share < 1e-4) return;
        world.Modifiers.Add(country, new Modifier(ResistSource, "Alınan illerde direniş", Stat.Approval, -share, Modifier.NoLean, -1, CellSelector.All, world.Day, 0, 1));
        world.Modifiers.Add(country, new Modifier(ResistSource, "Alınan illerde direniş", Stat.Unrest, SocietyTable.ResistProtest * share, Modifier.NoLean, -1, CellSelector.All, world.Day, 0, 1));
    }
}
