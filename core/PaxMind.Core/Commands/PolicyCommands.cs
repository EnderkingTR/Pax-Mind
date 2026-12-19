using PaxMind.Core.Modifiers;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Commands;

/// <summary>
/// Switches one of the issuer's own policies on or off (§6.7). Switching on adds the policy's
/// effects as modifiers; switching off removes them and adds the effects of taking it away.
/// A policy that changed less than <see cref="PoliticsTable.PolicyCooldownDays"/> ago cannot change again.
/// </summary>
/// <param name="Motive">The issuer's stated reason, shown in the news; the rules ignore it.</param>
/// <param name="Misjudged">How the issuing leader misjudged the change; it learns the truth later (§6.12). NaN = not judged (the player).</param>
public sealed record SetPolicy(string Policy, bool Active, Motive Motive = Motive.None, double Misjudged = double.NaN) : Command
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
        if (!world.Politics.CanChangePolicy(country, policy.Index, ctx.Day))
            return CommandResult.Rejected("changed too recently");

        world.Politics.SetPolicy(country, policy.Index, Active, ctx.Day);
        world.Modifiers.Replace(country, ModifiersAfter(world, country, policy, Active, ctx.Day));
        world.Events.Add(new WorldEvent(ctx.Day, country, Active ? EventKind.PolicyEnacted : EventKind.PolicyRepealed, policy.Key, Motive));
        if (!double.IsNaN(Misjudged))
            world.Memory.AddPending(country, new PendingDecision(Decisions.Policy(policy.Key),
                Active ? policy.NameTr : policy.NameTr + " (kaldırma)", ctx.Day, Active ? policy.Source : policy.RemovedSource, Misjudged, double.NaN));
        return CommandResult.Ok;
    }

    /// <summary>
    /// The country's modifiers as they would be after switching a policy on a day. Used by the
    /// command and by leaders weighing the decision, so both see the same consequences.
    /// </summary>
    public static List<Modifier> ModifiersAfter(WorldState world, int country, Policy policy, bool active, int day)
    {
        var society = world.Society.Definition.For(country)!;
        int issue = society.Opinion.Issues.ToList().FindIndex(i => i.Key == policy.Issue);
        var mods = new List<Modifier>(world.Modifiers.Of(country));
        if (active)
        {
            mods.RemoveAll(m => m.Source == policy.RemovedSource); // switching back on calms the anger
            foreach (var e in policy.Effects)
                mods.Add(Modifier.From(e, policy.Source, policy.NameTr, issue, society.Identities, day));
        }
        else
        {
            mods.RemoveAll(m => m.Source == policy.Source);
            foreach (var e in policy.OnRemove)
                mods.Add(Modifier.From(e, policy.RemovedSource, policy.NameTr + " kaldırıldı", issue, society.Identities, day));
        }
        return mods;
    }
}
