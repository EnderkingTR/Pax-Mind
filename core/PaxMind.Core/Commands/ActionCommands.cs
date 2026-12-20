using PaxMind.Core.Modifiers;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Commands;

/// <summary>
/// Takes one of the issuer's actions (§6.11): a concession to an elite, a crackdown. Its effects
/// become modifiers; its power changes are permanent; its cost is paid for a year. The same
/// action on the same elite cannot be taken again before its cool-down is over.
/// </summary>
/// <param name="Elite">The elite an action that targets one is aimed at; null for the others.</param>
/// <param name="Misjudged">How the issuing leader misjudged the action; it learns the truth later (§6.12). NaN = not judged (the player).</param>
public sealed record TakeAction(string Action, EliteKind? Elite = null, Motive Motive = Motive.None, double Misjudged = double.NaN) : Command
{
    private static readonly EliteKind[] EliteKinds = Enum.GetValues<EliteKind>();

    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int country = ctx.Issuer;
        var pol = world.Politics;
        if ((uint)country >= (uint)world.Map.CountryCount || !pol.Has(country) || !world.Society.Has(country))
            return CommandResult.Rejected("the issuer has no government");
        var action = pol.Definition.FindAction(Action);
        if (action is null) return CommandResult.Rejected("no such action");
        if (action.TargetsElite != Elite.HasValue)
            return CommandResult.Rejected(action.TargetsElite ? "needs an elite" : "takes no elite");
        if (Elite is { } k && !pol.HasElite(country, k)) return CommandResult.Rejected("no such elite there");
        int elite = Elite is { } e ? (int)e : -1;
        if (!pol.CanTakeAction(country, action.Index, elite, ctx.Day)) return CommandResult.Rejected("taken too recently");

        if (!double.IsNaN(Misjudged))
            world.Memory.AddPending(country, new PendingDecision(Decisions.Action(action.Key, elite),
                elite >= 0 ? $"{action.NameTr} ({PoliticsDefinition.EliteNameTr((EliteKind)elite)})" : action.NameTr,
                ctx.Day, action.Source(elite), Misjudged, elite >= 0 ? pol.EliteLoyalty(country, (EliteKind)elite) : double.NaN));
        world.Modifiers.Replace(country, ModifiersAfter(world, country, action, elite, ctx.Day));
        foreach (var kind in EliteKinds)
        {
            double change = action.Power[(int)kind] + ((int)kind == elite ? action.Power[PoliticsDefinition.EliteKinds] : 0);
            if (change != 0 && pol.HasElite(country, kind))
                pol.SetElite(country, kind, pol.ElitePower(country, kind) + change, pol.EliteLoyalty(country, kind), pol.EliteBaseLoyalty(country, kind));
        }
        pol.RecordAction(country, action.Index, elite, ctx.Day);
        string subject = elite >= 0 ? $"{action.Key}:{PoliticsDefinition.EliteKey((EliteKind)elite)}" : action.Key;
        world.Events.Add(new WorldEvent(ctx.Day, country, EventKind.ActionTaken, subject, Motive));
        return CommandResult.Ok;
    }

    /// <summary>The modifiers an action would add, for the command and for leaders weighing it.</summary>
    public static List<Modifier> AddedModifiers(WorldState world, int country, ActionDef action, int elite, int day)
    {
        var society = world.Society.Definition.For(country)!;
        int issue = -1;
        if (action.Issue is not null)
        {
            var issues = society.Opinion.Issues;
            for (int i = 0; i < issues.Count; i++)
                if (issues[i].Key == action.Issue) { issue = i; break; }
        }
        var added = new List<Modifier>(action.Effects.Count);
        string source = action.Source(elite);
        foreach (var e in action.Effects)
            added.Add(Modifier.From(e, source, action.NameTr, issue, society.Identities, day, elite));
        return added;
    }

    /// <summary>The country's modifiers as they would be after the action: for the command and for leaders weighing it.</summary>
    public static List<Modifier> ModifiersAfter(WorldState world, int country, ActionDef action, int elite, int day)
    {
        var mods = new List<Modifier>(world.Modifiers.Of(country));
        mods.AddRange(AddedModifiers(world, country, action, elite, day));
        return mods;
    }
}
