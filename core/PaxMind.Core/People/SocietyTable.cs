namespace PaxMind.Core.People;

/// <summary>
/// The people of every country as they are during play (TASARIM.md §6.1). Kept in flat arrays:
/// each country owns a block of cells in <see cref="CellPeople"/>; countries without a society
/// (off-map) have an empty block.
///
/// Province populations are the regional spread vector of §6.1: urban cells live where the
/// province urban populations are, rural cells where the rural ones are. They start from the data
/// and will move with demography later.
/// </summary>
public sealed class SocietyTable
{
    internal readonly int[] Offset;      // per country: first cell index in CellPeople
    internal readonly int[] CellCount;   // per country: number of cells (0 = no society)
    internal readonly double[] CellPeople;
    internal readonly double[] ChildrenArr;
    internal readonly double[] ProvinceUrbanArr;   // per province id
    internal readonly double[] ProvinceRuralArr;

    internal SocietyTable(SocietyDefinition def)
    {
        var map = def.Map;
        Offset = new int[map.CountryCount];
        CellCount = new int[map.CountryCount];
        ChildrenArr = new double[map.CountryCount];
        int total = 0;
        foreach (var c in map.Countries)
        {
            Offset[c.Index] = total;
            if (def.For(c.Index) is not null)
            {
                CellCount[c.Index] = Cells.Count;
                total += Cells.Count;
            }
        }
        CellPeople = new double[total];
        ProvinceUrbanArr = new double[map.ProvinceCount + 1];
        ProvinceRuralArr = new double[map.ProvinceCount + 1];

        foreach (var s in def.Countries)
        {
            double adults = s.Adults;
            int o = Offset[s.Country];
            for (int i = 0; i < Cells.Count; i++) CellPeople[o + i] = s.CellShares[i] * adults;
            ChildrenArr[s.Country] = s.Children;
            foreach (var p in s.Provinces)
            {
                ProvinceUrbanArr[p.Province] = p.Urban;
                ProvinceRuralArr[p.Province] = p.Rural;
            }
        }
    }

    /// <summary>True if the country has a modelled society (every playable country does).</summary>
    public bool Has(int country) => CellCount[country] > 0;

    public int CellsOf(int country) => CellCount[country];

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
    /// instead of single cells. <paramref name="into"/> needs <see cref="Cells.Size"/> slots.
    /// </summary>
    public void Aggregate(int country, SocietyAxis axis, Span<double> into)
    {
        if (into.Length < Cells.Size(axis)) throw new ArgumentException("span too small", nameof(into));
        into[..Cells.Size(axis)].Clear();
        int o = Offset[country];
        for (int i = 0; i < CellCount[country]; i++) into[Cells.On(i % Cells.Count, axis)] += CellPeople[o + i];
    }

    /// <summary>Share of the country's adults at one position of an axis (0..1).</summary>
    public double Share(int country, SocietyAxis axis, int value)
    {
        Span<double> sums = stackalloc double[Cells.Size(axis)];
        Aggregate(country, axis, sums);
        double total = 0;
        foreach (double v in sums) total += v;
        return total > 0 ? sums[value] / total : 0;
    }

    /// <summary>People living in a province (all ages).</summary>
    public double ProvincePopulation(int province) => ProvinceUrbanArr[province] + ProvinceRuralArr[province];

    public double ProvinceUrban(int province) => ProvinceUrbanArr[province];

    public double ProvinceRural(int province) => ProvinceRuralArr[province];

    internal void HashInto(ref StateHasher h)
    {
        foreach (double v in CellPeople) h.Add(v);
        foreach (double v in ChildrenArr) h.Add(v);
        for (int i = 1; i < ProvinceUrbanArr.Length; i++)
        {
            h.Add(ProvinceUrbanArr[i]);
            h.Add(ProvinceRuralArr[i]);
        }
    }
}
