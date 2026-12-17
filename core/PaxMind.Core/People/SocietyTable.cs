using PaxMind.Core.Map;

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
    internal readonly int[] ProvinceIdentityOffset; // per province id: first slot in ProvinceIdentityArr, -1 = none
    internal readonly double[] ProvinceIdentityArr;
    internal readonly int[] ProvinceCountry;        // per province id: the country whose people live there
    // opinions (§6.2), per cell in the same order as CellPeople
    internal readonly double[] ValueArr;            // cell * Opinion count + opinion
    internal readonly double[] MediaArr;            // cell * channel count + channel
    internal readonly double[] DemandArr;           // DemandOffset[country] + local cell * IssueCount + issue
    internal readonly int[] DemandOffset;
    internal readonly int[] IssueCountArr;

    internal SocietyTable(SocietyDefinition def)
    {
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
        ProvinceCountry = new int[map.ProvinceCount + 1];
        Array.Fill(ProvinceCountry, MapDefinition.None);
        ProvinceUrbanArr = new double[map.ProvinceCount + 1];
        ProvinceRuralArr = new double[map.ProvinceCount + 1];
        ProvinceIdentityOffset = new int[map.ProvinceCount + 1];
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
    public double Mean(int country, Opinion opinion)
    {
        double sum = 0, people = 0;
        int o = Offset[country];
        for (int i = 0; i < CellCount[country]; i++)
        {
            double n = CellPeople[o + i];
            sum += n * ValueArr[(o + i) * CountryOpinion.ValueCount + (int)opinion];
            people += n;
        }
        return people > 0 ? sum / people : 0;
    }

    /// <summary>
    /// Average of one opinion at each position of an axis, e.g. trust per age band.
    /// <paramref name="into"/> needs <see cref="AxisSize"/> slots.
    /// </summary>
    public void MeanBy(int country, SocietyAxis axis, Opinion opinion, Span<double> into)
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
            into[at] += n * ValueArr[(o + i) * CountryOpinion.ValueCount + (int)opinion];
            people[at] += n;
        }
        for (int k = 0; k < size; k++) into[k] = people[k] > 0 ? into[k] / people[k] : 0;
    }

    /// <summary>
    /// Average of one opinion among a province's people. Cells are not kept per province, so this
    /// mixes the country's cells by the province's urban/rural people and identity shares
    /// (the regional spread of §6.1); age and education follow the country.
    /// </summary>
    public double ProvinceMean(int province, Opinion opinion)
    {
        int country = ProvinceCountry[province];
        if (country == MapDefinition.None) return 0;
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
                    groupSum += n * ValueArr[(o + i) * CountryOpinion.ValueCount + (int)opinion];
                    groupPeople += n;
                }
                if (groupPeople <= 0) continue;
                sum += w * groupSum / groupPeople;
                weight += w;
            }
        }
        return weight > 0 ? sum / weight : 0;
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
    }
}
