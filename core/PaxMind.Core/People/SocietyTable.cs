using PaxMind.Core.Map;
using PaxMind.Core.Politics;

namespace PaxMind.Core.People;

/// <summary>
/// The people of every country as they are during play (TASARIM.md §6.1). Kept in flat arrays:
/// each country owns a block of cells in <see cref="CellPeople"/> (24 per identity group);
/// countries without a society (off-map) have an empty block.
///
/// Province populations and identity shares are the regional spread vector of §6.1: urban cells
/// live where the province urban populations are, rural cells where the rural ones are, and each
/// identity group where its province shares put it. They start from the data and will move with
/// demography later.
/// </summary>
public sealed class SocietyTable
{
    internal readonly int[] Offset;          // per country: first cell index in CellPeople
    internal readonly int[] CellCount;       // per country: number of cells (0 = no society)
    internal readonly int[] IdentityCountArr;
    internal readonly double[] CellPeople;
    internal readonly double[] ChildrenArr;
    internal readonly double[] ProvinceUrbanArr;   // per province id
    internal readonly double[] ProvinceRuralArr;
    private readonly double[] _resistance; // per province id
    internal readonly int[] ProvinceIdentityOffset; // per province id: first slot in ProvinceIdentityArr, -1 = none
    internal readonly double[] ProvinceIdentityArr;
    internal readonly int[] ProvinceCountry;        // per province id: the country whose people live there
    // opinions (§6.2), per cell in the same order as CellPeople
    internal readonly double[] ValueArr;            // cell * Opinion count + opinion
    internal readonly double[] MediaArr;            // cell * channel count + channel
    internal readonly double[] DemandArr;           // DemandOffset[country] + local cell * IssueCount + issue
    internal readonly int[] DemandOffset;
    internal readonly int[] IssueCountArr;
    // public opinion (§6.7), moved weekly by the public opinion system
    internal readonly double[] ApprovalArr;         // per cell: approval of the leader
    internal readonly double[] BaseTrustArr;        // per cell: trust at the start, where trust returns to
    internal readonly double[] SupportArr;          // SupportOffset[country] + local cell * BlocCount + bloc
    internal readonly double[] ProtestArr;          // per cell: share of the people in the streets (§6.11)
    internal readonly int[] SupportOffset;
    internal readonly int[] BlocCountArr;

    /// <summary>The starting data: identity groups, issues and other names.</summary>
    public SocietyDefinition Definition { get; }

    internal SocietyTable(SocietyDefinition def, PoliticsDefinition politics)
    {
        Definition = def;
        var map = def.Map;
        Offset = new int[map.CountryCount];
        CellCount = new int[map.CountryCount];
        IdentityCountArr = new int[map.CountryCount];
        ChildrenArr = new double[map.CountryCount];
        int total = 0;
        foreach (var c in map.Countries)
        {
            Offset[c.Index] = total;
            if (def.For(c.Index) is { } s)
            {
                IdentityCountArr[c.Index] = s.IdentityCount;
                CellCount[c.Index] = s.IdentityCount * Cells.PerIdentity;
                total += CellCount[c.Index];
            }
        }
        CellPeople = new double[total];
        ValueArr = new double[total * CountryOpinion.ValueCount];
        MediaArr = new double[total * CountryOpinion.ChannelCount];
        DemandOffset = new int[map.CountryCount];
        IssueCountArr = new int[map.CountryCount];
        int demands = 0;
        foreach (var c in map.Countries)
        {
            DemandOffset[c.Index] = demands;
            if (def.For(c.Index) is { } s)
            {
                IssueCountArr[c.Index] = s.Opinion.Issues.Count;
                demands += CellCount[c.Index] * IssueCountArr[c.Index];
            }
        }
        DemandArr = new double[demands];
        ApprovalArr = new double[total];
        ProtestArr = new double[total];
        BaseTrustArr = new double[total];
        SupportOffset = new int[map.CountryCount];
        BlocCountArr = new int[map.CountryCount];
        int support = 0;
        foreach (var c in map.Countries)
        {
            SupportOffset[c.Index] = support;
            BlocCountArr[c.Index] = CellCount[c.Index] > 0 ? politics.For(c.Index)?.Blocs.Count ?? 0 : 0;
            support += CellCount[c.Index] * BlocCountArr[c.Index];
        }
        SupportArr = new double[support];
        ProvinceCountry = new int[map.ProvinceCount + 1];
        Array.Fill(ProvinceCountry, MapDefinition.None);
        ProvinceUrbanArr = new double[map.ProvinceCount + 1];
        ProvinceRuralArr = new double[map.ProvinceCount + 1];
        ProvinceIdentityOffset = new int[map.ProvinceCount + 1];
        _resistance = new double[map.ProvinceCount + 1];
        Array.Fill(ProvinceIdentityOffset, -1);
        var shares = new List<double>();

        foreach (var s in def.Countries)
        {
            double adults = s.Adults;
            int o = Offset[s.Country];
            for (int i = 0; i < CellCount[s.Country]; i++) CellPeople[o + i] = s.CellShares[i] * adults;
            for (int i = 0; i < s.Opinion.Values.Count; i++) ValueArr[o * CountryOpinion.ValueCount + i] = s.Opinion.Values[i];
            for (int i = 0; i < s.Opinion.Media.Count; i++) MediaArr[o * CountryOpinion.ChannelCount + i] = s.Opinion.Media[i];
            for (int i = 0; i < s.Opinion.Demands.Count; i++) DemandArr[DemandOffset[s.Country] + i] = s.Opinion.Demands[i];
            ChildrenArr[s.Country] = s.Children;
            foreach (var p in s.Provinces)
            {
                ProvinceCountry[p.Province] = s.Country;
                ProvinceUrbanArr[p.Province] = p.Urban;
                ProvinceRuralArr[p.Province] = p.Rural;
                if (p.IdentityShares.Count > 0)
                {
                    ProvinceIdentityOffset[p.Province] = shares.Count;
                    shares.AddRange(p.IdentityShares);
                }
            }
        }
        ProvinceIdentityArr = shares.ToArray();
        for (int i = 0; i < total; i++) BaseTrustArr[i] = ValueArr[i * CountryOpinion.ValueCount + (int)Opinion.Trust];
    }

    // A column is one number per cell of a country: value of local cell i = Arr[Base + i * Stride].
    private readonly record struct Column(double[] Arr, int Base, int Stride);

    private Column ValueColumn(int country, Opinion opinion)
        => new(ValueArr, Offset[country] * CountryOpinion.ValueCount + (int)opinion, CountryOpinion.ValueCount);

    private Column ApprovalColumn(int country) => new(ApprovalArr, Offset[country], 1);

    private Column ProtestColumn(int country) => new(ProtestArr, Offset[country], 1);

    private Column SupportColumn(int country, int bloc)
    {
        if ((uint)bloc >= (uint)BlocCountArr[country]) throw new ArgumentOutOfRangeException(nameof(bloc));
        return new(SupportArr, SupportOffset[country] + bloc, BlocCountArr[country]);
    }

    private double MeanOf(int country, Column col)
    {
        double sum = 0, people = 0;
        int o = Offset[country];
        for (int i = 0; i < CellCount[country]; i++)
        {
            double n = CellPeople[o + i];
            sum += n * col.Arr[col.Base + i * col.Stride];
            people += n;
        }
        return people > 0 ? sum / people : 0;
    }

    private void MeanByOf(int country, SocietyAxis axis, Column col, Span<double> into)
    {
        int size = AxisSize(country, axis);
        if (into.Length < size) throw new ArgumentException("span too small", nameof(into));
        Span<double> people = stackalloc double[Cells.MaxIdentities > Cells.AgeBands ? Cells.MaxIdentities : Cells.AgeBands];
        into[..size].Clear();
        int o = Offset[country];
        for (int i = 0; i < CellCount[country]; i++)
        {
            int at = Cells.On(i, axis);
            double n = CellPeople[o + i];
            into[at] += n * col.Arr[col.Base + i * col.Stride];
            people[at] += n;
        }
        for (int k = 0; k < size; k++) into[k] = people[k] > 0 ? into[k] / people[k] : 0;
    }

    private double ProvinceMeanOf(int province, int country, Column col)
    {
        int o = Offset[country];
        double sum = 0, weight = 0;
        for (int g = 0; g < IdentityCountArr[country]; g++)
        {
            double share = ProvinceIdentityShare(province, g);
            if (share <= 0) continue;
            for (int st = 0; st < Cells.Settlements; st++)
            {
                double w = share * (st == (int)Settlement.Urban ? ProvinceUrbanArr[province] : ProvinceRuralArr[province]);
                if (w <= 0) continue;
                double groupSum = 0, groupPeople = 0;
                for (int i = g * Cells.PerIdentity + st; i < (g + 1) * Cells.PerIdentity; i += Cells.Settlements)
                {
                    double n = CellPeople[o + i];
                    groupSum += n * col.Arr[col.Base + i * col.Stride];
                    groupPeople += n;
                }
                if (groupPeople <= 0) continue;
                sum += w * groupSum / groupPeople;
                weight += w;
            }
        }
        return weight > 0 ? sum / weight : 0;
    }

    /// <summary>True if the country has a modelled society (every playable country does).</summary>
    public bool Has(int country) => CellCount[country] > 0;

    public int CellsOf(int country) => CellCount[country];

    /// <summary>Identity groups of the country; 1 when it has none (one implicit group).</summary>
    public int IdentityCount(int country) => IdentityCountArr[country];

    /// <summary>Number of positions on an axis for this country.</summary>
    public int AxisSize(int country, SocietyAxis axis)
        => axis == SocietyAxis.Identity ? IdentityCountArr[country] : Cells.Size(axis);

    /// <summary>People aged 18 and over in one cell (see <see cref="Cells"/> for the index).</summary>
    public double People(int country, int cell)
    {
        if ((uint)cell >= (uint)CellCount[country]) throw new ArgumentOutOfRangeException(nameof(cell));
        return CellPeople[Offset[country] + cell];
    }

    public double Adults(int country)
    {
        double sum = 0;
        int o = Offset[country];
        for (int i = 0; i < CellCount[country]; i++) sum += CellPeople[o + i];
        return sum;
    }

    public double Children(int country) => ChildrenArr[country];

    public double Population(int country) => Adults(country) + Children(country);

    /// <summary>
    /// Adults summed along one axis, e.g. people per age band: the "view" the interface shows
    /// instead of single cells. <paramref name="into"/> needs <see cref="AxisSize"/> slots.
    /// </summary>
    public void Aggregate(int country, SocietyAxis axis, Span<double> into)
    {
        int size = AxisSize(country, axis);
        if (into.Length < size) throw new ArgumentException("span too small", nameof(into));
        into[..size].Clear();
        int o = Offset[country];
        for (int i = 0; i < CellCount[country]; i++) into[Cells.On(i, axis)] += CellPeople[o + i];
    }

    /// <summary>Share of the country's adults at one position of an axis (0..1).</summary>
    public double Share(int country, SocietyAxis axis, int value)
    {
        Span<double> sums = stackalloc double[Cells.MaxIdentities > Cells.AgeBands ? Cells.MaxIdentities : Cells.AgeBands];
        Aggregate(country, axis, sums);
        double total = 0;
        for (int i = 0; i < AxisSize(country, axis); i++) total += sums[i];
        return total > 0 ? sums[value] / total : 0;
    }

    /// <summary>
    /// A province changes country (§6.16). Its people leave the old country's cells and join the
    /// new one's, each in proportion; they take on the new country's mix of views and count as
    /// its first identity group, until provinces keep their own cells.
    /// </summary>
    internal void MoveProvince(int province, int from, int to)
    {
        double pop = ProvincePopulation(province);
        if (Has(from))
        {
            double f = Math.Clamp(1 - pop / Math.Max(1, Population(from)), 0, 1);
            for (int i = 0; i < CellCount[from]; i++) CellPeople[Offset[from] + i] *= f;
            ChildrenArr[from] *= f;
        }
        if (Has(to))
        {
            double f = 1 + pop / Math.Max(1, Population(to));
            for (int i = 0; i < CellCount[to]; i++) CellPeople[Offset[to] + i] *= f;
            ChildrenArr[to] *= f;
        }
        ProvinceCountry[province] = to;
        ProvinceIdentityOffset[province] = -1;
    }

    /// <summary>
    /// Soldiers killed in war leave the people (§6.17): seven in ten from the 18-29 cells, the
    /// rest from the 30-44 cells, in proportion within each band.
    /// </summary>
    internal void Bury(int country, double dead)
    {
        if (!Has(country) || dead <= 0) return;
        int o = Offset[country];
        double young = 0, mid = 0;
        for (int i = 0; i < CellCount[country]; i++)
        {
            var age = Cells.Age(i);
            if (age == AgeBand.From18To29) young += CellPeople[o + i];
            else if (age == AgeBand.From30To44) mid += CellPeople[o + i];
        }
        double fy = young > 0 ? Math.Max(0, 1 - 0.7 * dead / young) : 1;
        double fm = mid > 0 ? Math.Max(0, 1 - 0.3 * dead / mid) : 1;
        for (int i = 0; i < CellCount[country]; i++)
        {
            var age = Cells.Age(i);
            if (age == AgeBand.From18To29) CellPeople[o + i] *= fy;
            else if (age == AgeBand.From30To44) CellPeople[o + i] *= fm;
        }
    }

    /// <summary>Protest that full resistance to a new owner adds in a province.</summary>
    public const double ResistProtest = 0.2;

    /// <summary>Approval lost in a province because it was taken from another country (§6.15.1); wears off over years.</summary>
    public double Resistance(int province) => _resistance[province];

    internal void SetResistance(int province, double value) => _resistance[province] = value;

    /// <summary>People living in a province (all ages).</summary>
    public double ProvincePopulation(int province) => ProvinceUrbanArr[province] + ProvinceRuralArr[province];

    public double ProvinceUrban(int province) => ProvinceUrbanArr[province];

    public double ProvinceRural(int province) => ProvinceRuralArr[province];

    /// <summary>Share of an identity group among the province's people (1 for a country without groups).</summary>
    public double ProvinceIdentityShare(int province, int identity)
    {
        int o = ProvinceIdentityOffset[province];
        return o < 0 ? (identity == 0 ? 1 : 0) : ProvinceIdentityArr[o + identity];
    }

    // ---- opinions (§6.2) -------------------------------------------------------------------

    /// <summary>One opinion of one cell.</summary>
    public double Value(int country, int cell, Opinion opinion)
    {
        if ((uint)cell >= (uint)CellCount[country]) throw new ArgumentOutOfRangeException(nameof(cell));
        return ValueArr[(Offset[country] + cell) * CountryOpinion.ValueCount + (int)opinion];
    }

    /// <summary>The country's adults' average of one opinion, weighted by people.</summary>
    public double Mean(int country, Opinion opinion) => MeanOf(country, ValueColumn(country, opinion));

    /// <summary>
    /// Average of one opinion at each position of an axis, e.g. trust per age band.
    /// <paramref name="into"/> needs <see cref="AxisSize"/> slots.
    /// </summary>
    public void MeanBy(int country, SocietyAxis axis, Opinion opinion, Span<double> into)
        => MeanByOf(country, axis, ValueColumn(country, opinion), into);

    /// <summary>
    /// Average of one opinion among a province's people. Cells are not kept per province, so this
    /// mixes the country's cells by the province's urban/rural people and identity shares
    /// (the regional spread of §6.1); age and education follow the country.
    /// </summary>
    public double ProvinceMean(int province, Opinion opinion)
    {
        int country = ProvinceCountry[province];
        return country == MapDefinition.None ? 0 : ProvinceMeanOf(province, country, ValueColumn(country, opinion));
    }

    // ---- public opinion (§6.7) -------------------------------------------------------------

    /// <summary>Approval of the leader in one cell (0..1).</summary>
    public double Approval(int country, int cell)
    {
        if ((uint)cell >= (uint)CellCount[country]) throw new ArgumentOutOfRangeException(nameof(cell));
        return ApprovalArr[Offset[country] + cell];
    }

    /// <summary>Approval of the leader among all adults.</summary>
    public double MeanApproval(int country) => MeanOf(country, ApprovalColumn(country));

    /// <summary>Approval at each position of an axis. <paramref name="into"/> needs <see cref="AxisSize"/> slots.</summary>
    public void MeanApprovalBy(int country, SocietyAxis axis, Span<double> into) => MeanByOf(country, axis, ApprovalColumn(country), into);

    /// <summary>Approval of the leader among a province's people (see <see cref="ProvinceMean"/>).</summary>
    public double ProvinceApproval(int province)
    {
        int country = ProvinceCountry[province];
        return country == MapDefinition.None ? 0 : Math.Max(0, ProvinceMeanOf(province, country, ApprovalColumn(country)) - _resistance[province]);
    }

    /// <summary>Share of a cell that protests (0..1).</summary>
    public double Protest(int country, int cell)
    {
        if ((uint)cell >= (uint)CellCount[country]) throw new ArgumentOutOfRangeException(nameof(cell));
        return ProtestArr[Offset[country] + cell];
    }

    /// <summary>Share of the country's adults that protests (§6.11).</summary>
    public double MeanProtest(int country) => MeanOf(country, ProtestColumn(country));

    /// <summary>Protest at each position of an axis.</summary>
    public void MeanProtestBy(int country, SocietyAxis axis, Span<double> into) => MeanByOf(country, axis, ProtestColumn(country), into);

    /// <summary>Share of a province's people that protests (see <see cref="ProvinceMean"/>).</summary>
    public double ProvinceProtest(int province)
    {
        int country = ProvinceCountry[province];
        return country == MapDefinition.None ? 0 : Math.Min(1, ProvinceMeanOf(province, country, ProtestColumn(country)) + ResistProtest * _resistance[province]);
    }

    /// <summary>Political blocs people choose between; 0 where blocs are not modelled yet.</summary>
    public int BlocCount(int country) => BlocCountArr[country];

    /// <summary>Share of a cell that supports a bloc (a cell's shares add up to 1).</summary>
    public double Support(int country, int cell, int bloc)
    {
        if ((uint)cell >= (uint)CellCount[country]) throw new ArgumentOutOfRangeException(nameof(cell));
        var col = SupportColumn(country, bloc);
        return col.Arr[col.Base + cell * col.Stride];
    }

    /// <summary>Share of the country's adults that supports a bloc (vote intention).</summary>
    public double MeanSupport(int country, int bloc) => MeanOf(country, SupportColumn(country, bloc));

    /// <summary>Support for a bloc at each position of an axis.</summary>
    public void MeanSupportBy(int country, SocietyAxis axis, int bloc, Span<double> into)
        => MeanByOf(country, axis, SupportColumn(country, bloc), into);

    /// <summary>The mean views (economy, values, authority) of those who would vote for a bloc.</summary>
    internal double[] VotersOf(int country, int bloc)
    {
        var mean = new double[3];
        double people = 0;
        int o = Offset[country], s = SupportOffset[country] + bloc, nb = BlocCountArr[country];
        for (int i = 0; i < CellCount[country]; i++)
        {
            double n = CellPeople[o + i] * SupportArr[s + i * nb];
            people += n;
            for (int a = 0; a < 3; a++) mean[a] += n * ValueArr[(o + i) * CountryOpinion.ValueCount + a];
        }
        for (int a = 0; a < 3; a++) mean[a] = people > 0 ? mean[a] / people : 0;
        return mean;
    }

    public int IssueCount(int country) => IssueCountArr[country];

    /// <summary>Weight of one issue for one cell (a cell's weights add up to 1).</summary>
    public double Demand(int country, int cell, int issue)
    {
        if ((uint)cell >= (uint)CellCount[country]) throw new ArgumentOutOfRangeException(nameof(cell));
        if ((uint)issue >= (uint)IssueCountArr[country]) throw new ArgumentOutOfRangeException(nameof(issue));
        return DemandArr[DemandOffset[country] + cell * IssueCountArr[country] + issue];
    }

    /// <summary>The country's issue weights, averaged over its adults. <paramref name="into"/> needs <see cref="IssueCount"/> slots.</summary>
    public void Demands(int country, Span<double> into)
    {
        int k = IssueCountArr[country];
        if (into.Length < k) throw new ArgumentException("span too small", nameof(into));
        into[..k].Clear();
        double people = 0;
        int o = Offset[country], d = DemandOffset[country];
        for (int i = 0; i < CellCount[country]; i++)
        {
            double n = CellPeople[o + i];
            for (int j = 0; j < k; j++) into[j] += n * DemandArr[d + i * k + j];
            people += n;
        }
        if (people > 0) for (int j = 0; j < k; j++) into[j] /= people;
    }

    /// <summary>Weight of one news channel for one cell.</summary>
    public double Media(int country, int cell, MediaChannel channel)
    {
        if ((uint)cell >= (uint)CellCount[country]) throw new ArgumentOutOfRangeException(nameof(cell));
        return MediaArr[(Offset[country] + cell) * CountryOpinion.ChannelCount + (int)channel];
    }

    /// <summary>The country's news channel weights, averaged over its adults (4 slots).</summary>
    public void MediaMix(int country, Span<double> into)
    {
        const int k = CountryOpinion.ChannelCount;
        if (into.Length < k) throw new ArgumentException("span too small", nameof(into));
        into[..k].Clear();
        double people = 0;
        int o = Offset[country];
        for (int i = 0; i < CellCount[country]; i++)
        {
            double n = CellPeople[o + i];
            for (int j = 0; j < k; j++) into[j] += n * MediaArr[(o + i) * k + j];
            people += n;
        }
        if (people > 0) for (int j = 0; j < k; j++) into[j] /= people;
    }

    internal void HashInto(ref StateHasher h)
    {
        foreach (double v in CellPeople) h.Add(v);
        foreach (double v in ChildrenArr) h.Add(v);
        for (int i = 1; i < ProvinceUrbanArr.Length; i++)
        {
            h.Add(ProvinceUrbanArr[i]);
            h.Add(ProvinceRuralArr[i]);
        }
        foreach (double v in ProvinceIdentityArr) h.Add(v);
        foreach (double v in ValueArr) h.Add(v);
        foreach (double v in MediaArr) h.Add(v);
        foreach (double v in DemandArr) h.Add(v);
        foreach (double v in BaseTrustArr) h.Add(v);
        foreach (double v in ApprovalArr) h.Add(v);
        foreach (double v in SupportArr) h.Add(v);
        foreach (double v in ProtestArr) h.Add(v);
    }
}
