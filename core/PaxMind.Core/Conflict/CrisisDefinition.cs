using System.Text.Json;
using PaxMind.Core.Map;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Conflict;

/// <summary>What one country demands of another in a crisis (§6.15).</summary>
public enum DemandKind
{
    /// <summary>Set a policy to a level.</summary>
    Policy,
    /// <summary>Leave the security treaty with a third country.</summary>
    Treaty,
    /// <summary>Lift the sanctions on the challenger.</summary>
    Sanction,
    /// <summary>Recognise the challenger's territorial claim.</summary>
    Recognise,
    /// <summary>Give up a territorial claim on the challenger.</summary>
    Renounce,
}

/// <summary>
/// The first three are written in the data. The others are the grounds of a claim opened in play
/// (§6.15.1): land that was ours in 2027, land where our kin live, or no ground at all.
/// </summary>
public enum ClaimKind { Core, Historic, Symbolic, Lost, Kin, Conquest }

/// <summary>Where a claim stands: asserted, accepted by the other side, or given up.</summary>
public enum ClaimStatus { Active, Recognised, Renounced }

/// <summary>A territorial claim (TARTISMALI_BOLGELER.md K2). The map's owner never changes through it.</summary>
/// <param name="Against">The country the claim is against: the owner of its provinces.</param>
/// <param name="Whole">The claim covers the whole of the other country.</param>
/// <param name="Provinces">Province ids; empty for a claim with no line on the map (sea, airspace).</param>
/// <param name="Cede">Its provinces may change hands in a peace (§6.16); false where the province is far more than the claim.</param>
public sealed record ClaimDef(int Index, string Key, string NameTr, int Claimant, int Against, ClaimKind Kind, bool Sacred, bool Whole,
    IReadOnlyList<int> Provinces, bool Cede = true);

/// <summary>The numbers of claims opened in play (§6.15.1).</summary>
public sealed record OpeningSettings(int Cooldown, int WarCooldown, double KinShare, double TargetOpinion, double TargetTrust,
    double WorldOpinion, double WorldTrust, double AnnexFactor, double Cession, double Home, double Resist, double ResistLost, int ResistYears);

/// <summary>How a posture fights on a front (§6.16).</summary>
/// <param name="Attack">Weight of the push into the enemy's province; 0 never advances.</param>
/// <param name="Defence">Weight of the hold against the enemy's push.</param>
/// <param name="Weight">How much of the country's forces the front draws, against its other fronts.</param>
/// <param name="Wear">Share of full-offensive losses and weariness.</param>
public sealed record PostureDef(double Attack, double Defence, double Weight, double Wear);

/// <summary>The numbers of war (tools/diplomacy/crisis_2027.toml [war], §6.16).</summary>
public sealed record WarSettings
{
    /// <summary>Days the chamber takes to vote on a war or an operation (§6.16.2).</summary>
    public int MotionDays { get; init; }
    /// <summary>How a bloc weighs a war: reluctance to a war and to an operation, the hawkish views, the people's view of the target, a claim of ours, a crisis the target opened against us.</summary>
    public double MotionReluctance { get; init; }
    public double MotionOperation { get; init; }
    public double MotionHawk { get; init; }
    public double MotionView { get; init; }
    public double MotionClaim { get; init; }
    public double MotionAttacked { get; init; }
    /// <summary>Share of the government's bloc that follows the leader whatever it thinks; its own stance moves the rest (at least half follow).</summary>
    public double MotionLoyalty { get; init; }
    /// <summary>What a turned-down motion costs the leader: resolve, approval, the army's loyalty.</summary>
    public double FailedResolve { get; init; }
    public double FailedApproval { get; init; }
    public double FailedArmy { get; init; }
    /// <summary>The world's reaction to a war without a crisis, and to an operation, against a war after an ultimatum.</summary>
    public double DirectReact { get; init; }
    public double OperationReact { get; init; }
    /// <summary>An operation's cost to the budget and growth against a war's.</summary>
    public double OperationCost { get; init; }

    public double Speed { get; init; }
    public double Strength { get; init; }
    public double OwnGround { get; init; }
    public double UrbanDensity { get; init; }
    public double UrbanSlowdown { get; init; }
    public double OutOfSupply { get; init; }
    public double Noise { get; init; }
    public IReadOnlyList<double> Conscription { get; init; } = [1];
    /// <summary>By <see cref="Posture"/>.</summary>
    public IReadOnlyList<PostureDef> Postures { get; init; } = [];
    public double Cost { get; init; }
    public double AllyCost { get; init; }
    public double Growth { get; init; }
    public double OccupiedGrowth { get; init; }
    public double RallyDefender { get; init; }
    public double RallyAttacker { get; init; }
    public int RallyDays { get; init; }
    public double ExhaustionWeek { get; init; }
    public double ExhaustionFight { get; init; }
    public double ExhaustionOccupied { get; init; }
    public double ExhaustionCapital { get; init; }
    public double ExhaustionDecay { get; init; }
    public double Weariness { get; init; }
    public double WearinessYoung { get; init; }
    public double WearinessRural { get; init; }
    public double Weakness { get; init; }
    public double ArmyTaken { get; init; }
    public double ArmyLost { get; init; }
    public double React { get; init; }
    public int OfferDays { get; init; }
    /// <summary>Days after a peace in which the two sides may not go to war again (§6.16.4).</summary>
    public int TruceDays { get; init; }
    /// <summary>Mediation (§6.16.5): days of war before one may step in, and between two tries of the same country.</summary>
    public int MediateStart { get; init; }
    public int MediateCooldown { get; init; }
    /// <summary>The least opinion and trust each side must have of a mediator.</summary>
    public double MediateOpinion { get; init; }
    public double MediateTrustMin { get; init; }
    /// <summary>How far a side comes down for a mediator it trusts fully.</summary>
    public double MediatePull { get; init; }
    /// <summary>What a peace brings the mediator: both sides' opinion and trust, its people's approval; and its opinion of who refused.</summary>
    public double MediateThanks { get; init; }
    public double MediateApproval { get; init; }
    public double MediateRefused { get; init; }
    /// <summary>Further demands each side may be asked for in a peace.</summary>
    public int PeaceExtra { get; init; }
    /// <summary>Worth of a peace that counts as a full victory; less counts in proportion.</summary>
    public double PeaceFull { get; init; }
    public int CallDays { get; init; }
    public double ReparationStep { get; init; }
    /// <summary>The most a country can take in from one payer a year, % of its own GDP.</summary>
    public double ReparationMost { get; init; }
    public int ReparationYears { get; init; }
    public double WinnerApproval { get; init; }
    public double LoserApproval { get; init; }
    public double ArmyWinner { get; init; }
    public double ArmyLoser { get; init; }
    public double PeaceResolve { get; init; }
}

/// <summary>A rung of the escalation ladder.</summary>
/// <param name="BackDownApproval">What backing down from this rung costs the challenger's leader at home.</param>
/// <param name="BackDownResolve">And its reputation for resolve.</param>
/// <param name="Rally">The challenger's people rally behind it when it climbs to this rung.</param>
public sealed record StageDef(string Key, string NameTr, double BackDownApproval, double BackDownResolve, double Rally);

/// <summary>A policy others may demand: <paramref name="Up"/> is the direction they want; <paramref name="Kin"/> or for a rival.</summary>
public sealed record DemandPolicy(int Policy, bool Up, bool Kin);

public sealed record ClashSettings(double Defender, double GuarantorShare, double PowerShare, double WinnerApproval, double LoserApproval, double Casualties,
    double Growth, double LoserGrowth, double ArmyWinner, double ArmyLoser, double Opinion, double Trust, double Public, double GuarantorOpinion);

public sealed record GuaranteeSettings(int RequestDays, double GivenOpinion, double OpposingOpinion, double BrokenTrust, double BrokenOthers,
    double BrokenResolve, double TreatyExpect, double RefusedTreaty);

/// <summary>
/// The rules of crises and the territorial claims (tools/diplomacy/crisis_2027.toml, §6.15).
/// Read-only; what changes in play lives in <see cref="CrisisTable"/>.
/// </summary>
public sealed class CrisisDefinition
{
    public int MaxAsChallenger { get; private init; }
    public int MaxAsTarget { get; private init; }
    public int PairCooldown { get; private init; }
    public int StartCooldown { get; private init; }
    public int StageDays { get; private init; }
    public int UltimatumDays { get; private init; }
    public int GraceDays { get; private init; }
    public int ExpireDays { get; private init; }

    /// <summary>Days a policy changed under pressure stays where it is.</summary>
    public int CommitmentDays { get; private init; }

    /// <summary>How long a promise made in a peace treaty holds.</summary>
    public int CommitmentPeaceDays { get; private init; }

    public double ResolveStart { get; private init; }
    public double ResolveFought { get; private init; }
    public double ResolveConceded { get; private init; }
    public int ResolveDriftDays { get; private init; }

    public IReadOnlyList<StageDef> Stages { get; private init; } = [];

    /// <summary>Yearly cost of a mobilisation, % of GDP; its multiplier of strength; the army's loyalty.</summary>
    public double MobilisationCost { get; private init; }
    public double MobilisationStrength { get; private init; }
    public double MobilisationArmy { get; private init; }

    public double ConcedeApproval { get; private init; }
    public double ConcedeWinnerApproval { get; private init; }
    public double ConcedeOpinion { get; private init; }

    public ClashSettings Clash { get; private init; } = null!;
    public GuaranteeSettings Guarantee { get; private init; } = null!;
    public double BeliefNoise { get; private init; }

    /// <summary>How a demand and each rung cool on the challenger those who like the target.</summary>
    public double CoercionOpinion { get; private init; }

    public double PolicyStake { get; private init; }
    public double TreatyStake { get; private init; }
    public double SanctionStake { get; private init; }
    public double SacredFactor { get; private init; }
    private double _core, _historic, _symbolic, _lost, _kin, _conquest;

    /// <summary>Claims opened in play; null when the data has none, and then none can be opened.</summary>
    public OpeningSettings? Opening { get; private init; }

    public IReadOnlyList<DemandPolicy> Policies { get; private init; } = [];
    /// <summary>The claims of 2027; those opened in play are in <see cref="CrisisTable.Claims"/>.</summary>
    public IReadOnlyList<ClaimDef> Claims { get; private init; } = [];

    /// <summary>War (§6.16); null when the data has none, and then no war can be declared.</summary>
    public WarSettings? War { get; private init; }

    /// <summary>Capital province per country, -1 for none.</summary>
    public IReadOnlyList<int> Capitals { get; private init; } = [];

    public int Capital(int country) => country < Capitals.Count ? Capitals[country] : -1;

    /// <summary>No crises at all: for tests and data without the section.</summary>
    public static readonly CrisisDefinition None = new()
    {
        Stages = [new("warning", "uyarı", 0, 0, 0), new("threat", "açık tehdit", 0, 0, 0), new("mobilised", "askerî yığınak", 0, 0, 0), new("ultimatum", "ültimatom", 0, 0, 0)],
        Clash = new(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        Guarantee = new(30, 0, 0, 0, 0, 0, 0, 0),
        MaxAsChallenger = 0,
    };

    public double ClaimStake(ClaimDef c) => (c.Kind switch { ClaimKind.Core => _core, ClaimKind.Historic => _historic,
            ClaimKind.Lost => _lost, ClaimKind.Kin => _kin, ClaimKind.Conquest => _conquest, _ => _symbolic })
        * (c.Sacred ? SacredFactor : 1);

    public DemandPolicy? DemandPolicy(int policy) => Policies.FirstOrDefault(p => p.Policy == policy);

    public static CrisisDefinition Parse(JsonElement e, MapDefinition map, PoliticsDefinition politics)
    {
        var f = e.Deserialize<FileJson>(Json) ?? throw new InvalidDataException("crisis: empty");
        int Country(string tag) => map.TryGetCountry(tag, out var c) ? c.Index : throw new InvalidDataException($"crisis: unknown country '{tag}'");
        var provinces = map.Provinces.ToDictionary(p => p.Key, p => p.Id);
        int I(Dictionary<string, double> d, string key) => (int)d[key];
        double D(Dictionary<string, double> d, string key) => d.TryGetValue(key, out double v) ? v : throw new InvalidDataException($"crisis: missing '{key}'");
        var s = f.Settings;
        var c = f.Clash;
        var g = f.Guarantee;
        return new CrisisDefinition
        {
            MaxAsChallenger = I(s, "max_as_challenger"), MaxAsTarget = I(s, "max_as_target"), PairCooldown = I(s, "pair_cooldown"),
            StartCooldown = I(s, "start_cooldown"), StageDays = I(s, "stage_days"), UltimatumDays = I(s, "ultimatum_days"),
            GraceDays = I(s, "grace_days"), ExpireDays = I(s, "expire_days"), CommitmentDays = I(s, "commitment_days"), CommitmentPeaceDays = I(s, "commitment_peace_days"),
            ResolveStart = D(f.Resolve, "start"), ResolveFought = D(f.Resolve, "fought"), ResolveConceded = D(f.Resolve, "conceded"),
            ResolveDriftDays = I(f.Resolve, "drift_days"),
            Stages = f.Stages.Select(x => new StageDef(x.Key, x.NameTr, x.BackDownApproval, x.BackDownResolve, x.Rally)).ToArray(),
            MobilisationCost = D(f.Mobilisation, "cost"), MobilisationStrength = D(f.Mobilisation, "strength"), MobilisationArmy = D(f.Mobilisation, "army_loyalty"),
            ConcedeApproval = D(f.Concession, "approval"), ConcedeWinnerApproval = D(f.Concession, "winner_approval"), ConcedeOpinion = D(f.Concession, "opinion"),
            Clash = new ClashSettings(D(c, "defender"), D(c, "guarantor_share"), D(c, "power_share"), D(c, "winner_approval"), D(c, "loser_approval"), D(c, "casualties"),
                D(c, "growth"), D(c, "loser_growth"), D(c, "army_winner"), D(c, "army_loser"), D(c, "opinion"), D(c, "trust"), D(c, "public"), D(c, "guarantor_opinion")),
            Guarantee = new GuaranteeSettings(I(g, "request_days"), D(g, "given_opinion"), D(g, "opposing_opinion"), D(g, "broken_trust"), D(g, "broken_others"),
                D(g, "broken_resolve"), D(g, "treaty_expect"), D(g, "refused_treaty")),
            BeliefNoise = D(f.Belief, "noise"), CoercionOpinion = f.Coercion is { } co ? D(co, "opinion") : 0,
            PolicyStake = f.Demands.Policy.Stake, TreatyStake = f.Demands.Treaty.Stake, SanctionStake = f.Demands.Sanction.Stake,
            _core = D(f.Demands.Claim, "core"), _historic = D(f.Demands.Claim, "historic"), _symbolic = D(f.Demands.Claim, "symbolic"),
            _lost = f.Demands.Claim.GetValueOrDefault("lost", 1), _kin = f.Demands.Claim.GetValueOrDefault("kin", 0.8), _conquest = f.Demands.Claim.GetValueOrDefault("conquest", 0.5),
            Opening = f.Opening is { } n ? new OpeningSettings(I(n, "cooldown"), I(n, "war_cooldown"), D(n, "kin_share"), D(n, "target_opinion"), D(n, "target_trust"),
                D(n, "world_opinion"), D(n, "world_trust"), D(n, "annex_factor"), D(n, "cession"), D(n, "home"), D(n, "resist"), D(n, "resist_lost"), I(n, "resist_years")) : null,
            SacredFactor = D(f.Demands.Claim, "sacred"),
            Policies = f.Demands.Policy.Policies.Select(p => new DemandPolicy(
                politics.FindPolicy(p.Key)?.Index ?? throw new InvalidDataException($"crisis: unknown policy '{p.Key}'"),
                p.Direction == "up", p.Reason == "kin")).ToArray(),
            Claims = f.Claims.Select((x, i) => new ClaimDef(i, x.Key, x.NameTr, Country(x.Claimant), Country(x.Against), x.Kind switch
            {
                "core" => ClaimKind.Core,
                "historic" => ClaimKind.Historic,
                _ => ClaimKind.Symbolic,
            }, x.Sacred, x.Whole, x.Provinces.Select(p => provinces.TryGetValue(p, out int id) ? id : throw new InvalidDataException($"crisis: no province '{p}'")).ToArray(),
                x.Cede ?? true)).ToArray(),
            War = f.War is { } w ? ParseWar(w) : null,
            Capitals = Enumerable.Range(0, map.CountryCount).Select(c =>
                f.War is { } w2 && w2.TryGetProperty("capitals", out var caps) && caps.TryGetProperty(map.Countries[c].Tag, out var key)
                    ? provinces.TryGetValue(key.GetString()!, out int id) ? id : throw new InvalidDataException($"crisis: no capital '{key}'")
                    : -1).ToArray(),
        };
    }

    private static WarSettings ParseWar(JsonElement w)
    {
        double D(string k) => w.TryGetProperty(k, out var v) ? v.GetDouble() : throw new InvalidDataException($"crisis: missing war.{k}");
        int I(string k) => (int)D(k);
        double[] A(string k) => w.GetProperty(k).EnumerateArray().Select(x => x.GetDouble()).ToArray();
        PostureDef P(string k) { var a = A(k); return new PostureDef(a[0], a[1], a[2], a[3]); }
        return new WarSettings
        {
            Speed = D("speed"), Strength = D("strength"), OwnGround = D("own_ground"), UrbanDensity = D("urban_density"),
            UrbanSlowdown = D("urban_slowdown"), OutOfSupply = D("out_of_supply"), Noise = D("noise"), Conscription = A("conscription"),
            Postures = [P("defend"), P("press"), P("attack")],
            Cost = D("cost"), AllyCost = D("ally_cost"), Growth = D("growth"), OccupiedGrowth = D("occupied_growth"),
            RallyDefender = D("rally_defender"), RallyAttacker = D("rally_attacker"), RallyDays = I("rally_days"),
            ExhaustionWeek = D("exhaustion_week"), ExhaustionFight = D("exhaustion_fight"), ExhaustionOccupied = D("exhaustion_occupied"),
            ExhaustionCapital = D("exhaustion_capital"), ExhaustionDecay = D("exhaustion_decay"),
            Weariness = D("weariness"), WearinessYoung = D("weariness_young"), WearinessRural = D("weariness_rural"), Weakness = D("weakness"),
            ArmyTaken = D("army_taken"), ArmyLost = D("army_lost"), React = D("react"),
            OfferDays = I("offer_days"), TruceDays = I("truce_days"), PeaceExtra = I("peace_extra"),
            MediateStart = I("mediate_start"), MediateCooldown = I("mediate_cooldown"), MediateOpinion = D("mediate_opinion"), MediateTrustMin = D("mediate_trust_min"),
            MediatePull = D("mediate_pull"), MediateThanks = D("mediate_thanks"), MediateApproval = D("mediate_approval"), MediateRefused = D("mediate_refused"),
            PeaceFull = D("peace_full"), CallDays = I("call_days"), ReparationStep = D("reparation_step"), ReparationMost = D("reparation_most"), ReparationYears = I("reparation_years"),
            WinnerApproval = D("winner_approval"), LoserApproval = D("loser_approval"), ArmyWinner = D("army_winner"), ArmyLoser = D("army_loser"),
            PeaceResolve = D("peace_resolve"),
            MotionDays = I("motion_days"), MotionReluctance = D("motion_reluctance"), MotionOperation = D("motion_operation"),
            MotionHawk = D("motion_hawk"), MotionView = D("motion_view"), MotionClaim = D("motion_claim"), MotionAttacked = D("motion_attacked"), MotionLoyalty = D("motion_loyalty"),
            FailedResolve = D("failed_resolve"), FailedApproval = D("failed_approval"), FailedArmy = D("failed_army"),
            DirectReact = D("direct_react"), OperationReact = D("operation_react"), OperationCost = D("operation_cost"),
        };
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private sealed record StageJson(string Key, string NameTr, double BackDownApproval, double BackDownResolve, double Rally);
    private sealed record PolicyJson(string Key, string Direction, string Reason);
    private sealed record PolicyDemandJson(double Stake, List<PolicyJson> Policies);
    private sealed record StakeJson(double Stake);
    private sealed record DemandsJson(PolicyDemandJson Policy, StakeJson Treaty, StakeJson Sanction, Dictionary<string, double> Claim);
    private sealed record ClaimJson(string Key, string NameTr, string Claimant, string Against, string Kind, bool Sacred, bool Whole, List<string> Provinces,
        bool? Cede = null);
    private sealed record FileJson(Dictionary<string, double> Settings, Dictionary<string, double> Resolve, List<StageJson> Stages,
        Dictionary<string, double> Mobilisation, Dictionary<string, double> Concession, Dictionary<string, double> Clash,
        Dictionary<string, double> Guarantee, Dictionary<string, double> Belief, DemandsJson Demands, List<ClaimJson> Claims,
        Dictionary<string, double>? Coercion = null, Dictionary<string, double>? Opening = null, JsonElement? War = null);
}
