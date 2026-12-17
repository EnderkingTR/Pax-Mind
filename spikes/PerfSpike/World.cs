namespace PaxMind.PerfSpike;

public static class K
{
    public const int Ideo = 4;          // ideology axes
    public const int Channels = 4;      // 0 state TV, 1 independent media, 2 social media, 3 word of mouth
    public const int Demands = 6;       // what a segment cares about
    public const int Policies = 16;     // policy levers per country
    public const int AgeGroups = 4, EduLevels = 3, Settlements = 2;
    public const int BaseSegments = AgeGroups * EduLevels * Settlements; // 24
    public const int MemorySlots = 8;   // remembered events per relation
    public const int Topics = 8, Tones = 3, Audiences = 4;
    public const int SocialMedia = 2;
}

public sealed class WorldConfig
{
    public int Countries = 200;
    public int Provinces = 4500;
    public int IdentityMin = 1, IdentityMax = 4; // segments per country = 24 x identity groups
    public int MinRelations = 10, MaxRelations = 20;
    public int ArmiesPerCountry = 6;
    public ulong Seed = 12345;
}

public struct Modifier
{
    public int Segment;      // global segment index
    public float Approval;
    public float Trust;
    public int Source;       // who caused it (country id, or a negative code for domestic sources)
    public int ExpiryDay;
}

public struct Promise
{
    public int Policy;
    public float Target;
    public int DeadlineDay;
}

/// <summary>
/// All simulation state as flat arrays (structure of arrays). Per-country rows are contiguous,
/// so one country's systems touch one memory region and countries can be processed in parallel.
/// </summary>
public sealed class World
{
    public readonly WorldConfig Cfg;
    public int Day;
    public int CountryCount, SegmentCount, ProvinceCount, RelationCount, ArmyCount;

    // ---- countries
    public int[] SegStart = [], SegCount = [], ProvStart = [], ProvCount = [], RelStart = [], RelCount = [], ContactStart = [];
    public float[] Gdp = [], Growth = [], Inflation = [], Budget = [], Stability = [], Legitimacy = [], Military = [];
    public float[] Repression = [], CoalitionSize = [], CounterIntel = [], PressFreedom = [], Credibility = [];
    public float[] Policy = [];      // [c * Policies + p]
    public float[] GovIdeo = [];     // [c * Ideo + d]
    public float[] Narrative = [];   // [(c * Channels + ch) * Ideo + d]
    public float[] Contact = [];     // per-country n x n social contact weights
    public List<Modifier>[] Mods = [];
    public List<Promise>[] Promises = [];

    // ---- segments
    public int[] SegCountry = [];
    public byte[] SegAge = [], SegEdu = [], SegUrban = [], SegIdent = [];
    public float[] Size = [], Income = [], Unemployment = [], Education = [], Trust = [], Approval = [];
    public float[] Activism = [], Anger = [], CoalitionWeight = [], ModApproval = [], ModTrust = [];
    public float[] Ideology = [], IdeologyNext = [];   // [s * Ideo + d]
    public float[] Media = [];                          // [s * Channels + ch]
    public float[] Demand = [];                         // [s * Demands + k]
    public int[] DistStart = [], DistCount = [], DistProv = [];
    public float[] DistShare = [];

    // ---- provinces
    public int[] ProvCountry = [];
    public float[] ProvX = [], ProvY = [], Unrest = [];

    // ---- armies
    public int[] ArmyProv = [], ArmyTarget = [];
    public float[] ArmyX = [], ArmyY = [], ArmyStrength = [], ArmySupply = [];

    // ---- relations (directed: what country c thinks about RelTarget)
    public int[] RelTarget = [];
    public float[] Opinion = [], RelTrust = [], Tension = [], Trade = [], PerceivedPower = [], PerceivedHostility = [];
    public byte[] Ally = [], AtWar = [];
    public int[] MemType = [], MemDay = [], MemHead = [];
    public float[] MemWeight = [];

    // ---- global constants of the fake economy
    public float[] PolicyDemand = [];  // [p * Demands + k]: how lever p satisfies demand k
    public float[] PolicyGrowth = [];  // [p]
    public float[] PolicyCost = [];    // [p]
    public float[] TopicVec = [];      // [t * Ideo + d]

    public World(WorldConfig cfg) => Cfg = cfg;

    public int FindRelation(int from, int to)
    {
        int end = RelStart[from] + RelCount[from];
        for (int r = RelStart[from]; r < end; r++)
            if (RelTarget[r] == to) return r;
        return -1;
    }

    public void Remember(int rel, int type, float weight)
    {
        int slot = rel * K.MemorySlots + MemHead[rel];
        MemType[slot] = type;
        MemWeight[slot] = weight;
        MemDay[slot] = Day;
        MemHead[rel] = (MemHead[rel] + 1) % K.MemorySlots;
    }

    public static World Generate(WorldConfig cfg)
    {
        var w = new World(cfg);
        var rng = new Rng(Rng.Mix(cfg.Seed, 1));
        int C = w.CountryCount = cfg.Countries;

        w.SegStart = new int[C]; w.SegCount = new int[C];
        w.ProvStart = new int[C]; w.ProvCount = new int[C];
        w.RelStart = new int[C]; w.RelCount = new int[C];
        w.ContactStart = new int[C];
        w.Gdp = new float[C]; w.Growth = new float[C]; w.Inflation = new float[C]; w.Budget = new float[C];
        w.Stability = new float[C]; w.Legitimacy = new float[C]; w.Military = new float[C];
        w.Repression = new float[C]; w.CoalitionSize = new float[C]; w.CounterIntel = new float[C];
        w.PressFreedom = new float[C]; w.Credibility = new float[C];
        w.Policy = new float[C * K.Policies]; w.GovIdeo = new float[C * K.Ideo];
        w.Narrative = new float[C * K.Channels * K.Ideo];
        w.Mods = new List<Modifier>[C]; w.Promises = new List<Promise>[C];

        // global constants
        w.PolicyDemand = new float[K.Policies * K.Demands];
        for (int i = 0; i < w.PolicyDemand.Length; i++) w.PolicyDemand[i] = rng.Range(-0.3f, 0.3f);
        w.PolicyGrowth = new float[K.Policies];
        w.PolicyCost = new float[K.Policies];
        for (int p = 0; p < K.Policies; p++) { w.PolicyGrowth[p] = rng.Range(-0.01f, 0.012f); w.PolicyCost[p] = rng.Range(0f, 0.02f); }
        w.TopicVec = new float[K.Topics * K.Ideo];
        for (int i = 0; i < w.TopicVec.Length; i++) w.TopicVec[i] = rng.Range(-1f, 1f);

        // segments and provinces per country
        int segTotal = 0, contactTotal = 0, provTotal = 0;
        var provWeight = new float[C];
        float provWeightSum = 0;
        for (int c = 0; c < C; c++)
        {
            float u = rng.NextFloat();
            int groups = u < 0.5f ? 1 : u < 0.75f ? 2 : u < 0.9f ? 3 : 4;
            groups = Math.Clamp(groups, cfg.IdentityMin, cfg.IdentityMax);
            w.SegStart[c] = segTotal;
            w.SegCount[c] = groups * K.BaseSegments;
            segTotal += w.SegCount[c];
            w.ContactStart[c] = contactTotal;
            contactTotal += w.SegCount[c] * w.SegCount[c];
            provWeight[c] = rng.Range(0.2f, 3f);
            provWeightSum += provWeight[c];
        }
        for (int c = 0; c < C; c++)
        {
            w.ProvStart[c] = provTotal;
            w.ProvCount[c] = Math.Max(1, (int)MathF.Round(cfg.Provinces * provWeight[c] / provWeightSum));
            provTotal += w.ProvCount[c];
        }
        int S = w.SegmentCount = segTotal;
        int P = w.ProvinceCount = provTotal;

        w.SegCountry = new int[S];
        w.SegAge = new byte[S]; w.SegEdu = new byte[S]; w.SegUrban = new byte[S]; w.SegIdent = new byte[S];
        w.Size = new float[S]; w.Income = new float[S]; w.Unemployment = new float[S]; w.Education = new float[S];
        w.Trust = new float[S]; w.Approval = new float[S]; w.Activism = new float[S]; w.Anger = new float[S];
        w.CoalitionWeight = new float[S]; w.ModApproval = new float[S]; w.ModTrust = new float[S];
        w.Ideology = new float[S * K.Ideo]; w.IdeologyNext = new float[S * K.Ideo];
        w.Media = new float[S * K.Channels]; w.Demand = new float[S * K.Demands];
        w.DistStart = new int[S]; w.DistCount = new int[S];
        w.Contact = new float[contactTotal];

        w.ProvCountry = new int[P]; w.ProvX = new float[P]; w.ProvY = new float[P]; w.Unrest = new float[P];

        int distTotal = 0;
        for (int c = 0; c < C; c++)
            distTotal += w.SegCount[c] * w.ProvCount[c];
        w.DistProv = new int[distTotal];
        w.DistShare = new float[distTotal];

        float[] ageShare = [0.28f, 0.27f, 0.28f, 0.17f];
        float[] eduShare = [0.4f, 0.4f, 0.2f];
        float[] urbanShare = [0.35f, 0.65f];
        Span<float> culture = stackalloc float[K.Ideo];
        Span<float> identOffset = stackalloc float[K.Ideo * 4];
        int distCursor = 0;

        for (int c = 0; c < C; c++)
        {
            float population = rng.Range(1f, 200f); // millions
            float gdpPerCapita = rng.Range(0.5f, 60f); // thousand USD
            float w0 = rng.Range(0.05f, 0.6f);
            w.CoalitionSize[c] = w0;
            w.Repression[c] = 1f - w0 * 1.4f;
            w.PressFreedom[c] = Math.Clamp(w0 * 1.5f, 0.05f, 0.95f);
            w.CounterIntel[c] = rng.Range(0.1f, 0.9f);
            w.Gdp[c] = population * gdpPerCapita;
            w.Military[c] = w.Gdp[c] * rng.Range(0.01f, 0.04f);
            w.Inflation[c] = rng.Range(0.01f, 0.3f);
            w.Credibility[c] = 0.6f;
            w.Stability[c] = 0.6f;
            w.Legitimacy[c] = 0.6f;
            w.Mods[c] = new List<Modifier>(64);
            w.Promises[c] = new List<Promise>(8);
            for (int p = 0; p < K.Policies; p++) w.Policy[c * K.Policies + p] = rng.NextFloat();
            for (int d = 0; d < K.Ideo; d++) culture[d] = rng.Range(-0.6f, 0.6f);
            for (int i = 0; i < identOffset.Length; i++) identOffset[i] = rng.Range(-0.5f, 0.5f);
            for (int d = 0; d < K.Ideo; d++)
            {
                w.GovIdeo[c * K.Ideo + d] = Math.Clamp(culture[d] + rng.Range(-0.3f, 0.3f), -1f, 1f);
                w.Narrative[(c * K.Channels + 0) * K.Ideo + d] = w.GovIdeo[c * K.Ideo + d];
                w.Narrative[(c * K.Channels + 1) * K.Ideo + d] = culture[d];
                w.Narrative[(c * K.Channels + 2) * K.Ideo + d] = rng.Range(-1f, 1f);
                w.Narrative[(c * K.Channels + 3) * K.Ideo + d] = culture[d] * 0.8f;
            }

            // provinces clustered around a country center
            float cx = rng.Range(0f, 4000f), cy = rng.Range(0f, 2000f);
            for (int i = 0; i < w.ProvCount[c]; i++)
            {
                int p = w.ProvStart[c] + i;
                w.ProvCountry[p] = c;
                w.ProvX[p] = cx + rng.Range(-60f, 60f);
                w.ProvY[p] = cy + rng.Range(-60f, 60f);
            }

            int groups = w.SegCount[c] / K.BaseSegments;
            for (int i = 0; i < w.SegCount[c]; i++)
            {
                int s = w.SegStart[c] + i;
                int age = i % K.AgeGroups;
                int edu = (i / K.AgeGroups) % K.EduLevels;
                int urban = (i / (K.AgeGroups * K.EduLevels)) % K.Settlements;
                int ident = i / K.BaseSegments;
                w.SegCountry[s] = c;
                w.SegAge[s] = (byte)age; w.SegEdu[s] = (byte)edu; w.SegUrban[s] = (byte)urban; w.SegIdent[s] = (byte)ident;

                float identShare = groups == 1 ? 1f : ident == 0 ? 0.7f : 0.3f / (groups - 1);
                w.Size[s] = population * ageShare[age] * eduShare[edu] * urbanShare[urban] * identShare;
                w.Income[s] = gdpPerCapita / 30f * (0.6f + 0.4f * edu) * (urban == 1 ? 1.2f : 0.8f);
                w.Unemployment[s] = rng.Range(0.03f, 0.12f) + (age == 0 ? 0.08f : 0f);
                w.Education[s] = edu / 2f;
                w.Trust[s] = rng.Range(0.3f, 0.7f);
                w.Approval[s] = 0.5f;
                w.Activism[s] = 0.2f + (age == 0 ? 0.2f : 0f) + edu * 0.05f;
                w.CoalitionWeight[s] = w.Size[s] * (rng.NextFloat() < w0 ? 1f : 0.05f);

                for (int d = 0; d < K.Ideo; d++)
                {
                    float v = culture[d] + identOffset[ident * K.Ideo + d] + rng.Range(-0.15f, 0.15f);
                    if (d == 1) v += (1.5f - age) * 0.2f + edu * 0.1f + urban * 0.1f; // the generational/educational divide
                    w.Ideology[s * K.Ideo + d] = Math.Clamp(v, -1f, 1f);
                }

                float social = MathF.Max(0.05f, 0.7f - 0.18f * age + 0.1f * urban);
                float tv = 0.3f + 0.15f * age;
                float print = 0.1f + 0.1f * edu;
                float word = 0.2f + 0.1f * (1 - urban);
                float sum = social + tv + print + word;
                w.Media[s * K.Channels + 0] = tv / sum;
                w.Media[s * K.Channels + 1] = print / sum;
                w.Media[s * K.Channels + 2] = social / sum;
                w.Media[s * K.Channels + 3] = word / sum;

                for (int k = 0; k < K.Demands; k++) w.Demand[s * K.Demands + k] = rng.NextFloat();

                // where this segment lives
                w.DistStart[s] = distCursor;
                w.DistCount[s] = w.ProvCount[c];
                float shareSum = 0;
                for (int j = 0; j < w.ProvCount[c]; j++)
                {
                    w.DistProv[distCursor + j] = w.ProvStart[c] + j;
                    float share = rng.Range(0.1f, 1f) * (urban == 1 && j % 5 == 0 ? 4f : 1f);
                    w.DistShare[distCursor + j] = share;
                    shareSum += share;
                }
                for (int j = 0; j < w.ProvCount[c]; j++) w.DistShare[distCursor + j] /= shareSum;
                distCursor += w.ProvCount[c];
            }

            // who talks to whom inside the country
            int n = w.SegCount[c];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    int a = w.SegStart[c] + i, b = w.SegStart[c] + j;
                    float dist = MathF.Abs(w.SegAge[a] - w.SegAge[b]) * 0.7f
                               + MathF.Abs(w.SegEdu[a] - w.SegEdu[b]) * 0.5f
                               + (w.SegUrban[a] != w.SegUrban[b] ? 0.4f : 0f)
                               + (w.SegIdent[a] != w.SegIdent[b] ? 1.2f : 0f);
                    w.Contact[w.ContactStart[c] + i * n + j] = MathF.Exp(-dist);
                }
        }

        // relations: each country tracks only the countries relevant to it
        int relTotal = 0;
        var relTargets = new List<int>[C];
        for (int c = 0; c < C; c++)
        {
            int k = Math.Min(C - 1, cfg.MinRelations + rng.Next(cfg.MaxRelations - cfg.MinRelations + 1));
            var list = relTargets[c] = new List<int>(k);
            while (list.Count < k)
            {
                int t = rng.Next(C);
                if (t != c && !list.Contains(t)) list.Add(t);
            }
            w.RelStart[c] = relTotal;
            w.RelCount[c] = k;
            relTotal += k;
        }
        int R = w.RelationCount = relTotal;
        w.RelTarget = new int[R];
        w.Opinion = new float[R]; w.RelTrust = new float[R]; w.Tension = new float[R]; w.Trade = new float[R];
        w.PerceivedPower = new float[R]; w.PerceivedHostility = new float[R];
        w.Ally = new byte[R]; w.AtWar = new byte[R];
        w.MemType = new int[R * K.MemorySlots]; w.MemDay = new int[R * K.MemorySlots];
        w.MemWeight = new float[R * K.MemorySlots]; w.MemHead = new int[R];
        for (int c = 0; c < C; c++)
            for (int i = 0; i < w.RelCount[c]; i++)
            {
                int r = w.RelStart[c] + i;
                int t = relTargets[c][i];
                w.RelTarget[r] = t;
                w.Opinion[r] = rng.Range(-0.5f, 0.5f);
                w.RelTrust[r] = rng.Range(0.2f, 0.8f);
                w.Tension[r] = rng.Range(0f, 0.4f);
                w.Trade[r] = rng.Range(0f, 1f);
                w.PerceivedPower[r] = w.Military[t] * rng.Range(0.7f, 1.3f);
                w.Ally[r] = (byte)(rng.NextFloat() < 0.2f ? 1 : 0);
            }

        // armies
        int A = w.ArmyCount = C * cfg.ArmiesPerCountry;
        w.ArmyProv = new int[A]; w.ArmyTarget = new int[A];
        w.ArmyX = new float[A]; w.ArmyY = new float[A]; w.ArmyStrength = new float[A]; w.ArmySupply = new float[A];
        for (int c = 0; c < C; c++)
            for (int i = 0; i < cfg.ArmiesPerCountry; i++)
            {
                int a = c * cfg.ArmiesPerCountry + i;
                int p = w.ProvStart[c] + rng.Next(w.ProvCount[c]);
                w.ArmyProv[a] = p;
                w.ArmyTarget[a] = w.ProvStart[c] + rng.Next(w.ProvCount[c]);
                w.ArmyX[a] = w.ProvX[p]; w.ArmyY[a] = w.ProvY[p];
                w.ArmyStrength[a] = w.Military[c] / cfg.ArmiesPerCountry;
                w.ArmySupply[a] = 1f;
            }

        return w;
    }

    /// <summary>FNV-1a over the bits of the whole mutable state. Equal hashes mean identical runs.</summary>
    public ulong StateHash()
    {
        ulong h = 14695981039346656037UL;
        void Add(float[] a) { foreach (float f in a) { h ^= (uint)BitConverter.SingleToInt32Bits(f); h *= 1099511628211UL; } }
        void AddI(int[] a) { foreach (int v in a) { h ^= (uint)v; h *= 1099511628211UL; } }
        Add(Gdp); Add(Growth); Add(Inflation); Add(Budget); Add(Stability); Add(Legitimacy); Add(Military);
        Add(Credibility); Add(Policy); Add(GovIdeo);
        Add(Size); Add(Income); Add(Unemployment); Add(Education); Add(Trust); Add(Approval); Add(Activism); Add(Anger);
        Add(Ideology); Add(Unrest);
        Add(ArmyX); Add(ArmyY); Add(ArmySupply); AddI(ArmyProv);
        Add(Opinion); Add(RelTrust); Add(Tension); Add(Trade); Add(PerceivedPower); Add(PerceivedHostility);
        Add(MemWeight); AddI(MemType);
        foreach (var list in Mods) { h ^= (uint)list.Count; h *= 1099511628211UL; }
        return h;
    }

    public int CountNonFinite()
    {
        int bad = 0;
        foreach (var a in new[] { Gdp, Stability, Legitimacy, Military, Approval, Trust, Anger, Ideology, Unrest, Opinion, Tension, PerceivedPower })
            foreach (float f in a) if (!float.IsFinite(f)) bad++;
        return bad;
    }
}
