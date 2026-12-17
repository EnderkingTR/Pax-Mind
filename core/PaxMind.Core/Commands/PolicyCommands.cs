using PaxMind.Core.Modifiers;

namespace PaxMind.Core.Commands;

/// <summary>
/// Switches one of the issuer's own policies on or off (§6.7). Switching on adds the policy's
/// effects as modifiers; switching off removes them and adds the effects of taking it away.
/// </summary>
public sealed record SetPolicy(string Policy, bool Active) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int country = ctx.Issuer;
        if ((uint)country >= (uint)world.Map.CountryCount || !world.Politics.Has(country) || !world.Society.Has(country))
            return CommandResult.Rejected("the issuer has no government");
        var policy = world.Politics.Definition.FindPolicy(Policy);
        if (policy is null) return CommandResult.Rejected("no such policy");
        if (world.Politics.PolicyActive(country, policy.Index) == Active)
            return CommandResult.Rejected(Active ? "already in force" : "not in force");

        world.Politics.SetPolicy(country, policy.Index, Active);
        var society = world.Society.Definition.For(country)!;
        int issue = society.Opinion.Issues.ToList().FindIndex(i => i.Key == policy.Issue);
        var mods = world.Modifiers;
        if (Active)
        {
            mods.RemoveSource(country, policy.RemovedSource); // switching back on calms the anger
            foreach (var e in policy.Effects)
                mods.Add(country, Modifier.From(e, policy.Source, policy.NameTr, issue, society.Identities, ctx.Day));
        }
        else
        {
            mods.RemoveSource(country, policy.Source);
            foreach (var e in policy.OnRemove)
                mods.Add(country, Modifier.From(e, policy.RemovedSource, policy.NameTr + " kaldırıldı", issue, society.Identities, ctx.Day));
        }
        return CommandResult.Ok;
    }
}
