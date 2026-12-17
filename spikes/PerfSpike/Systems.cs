namespace PaxMind.PerfSpike;

/// <summary>
/// Country-local systems. Each method reads and writes only the given country's rows,
/// so different countries can run on different threads at the same time.
/// The formulas are placeholders: the spike measures cost, not game balance.
/// </summary>
public static class LocalSystems
{
    /// <summary>Weekly: modifiers, ideology drift (social contact + media), approval, anger.</summary>
    public static void Opinion(World w, int c)
    {
        int s0 = w.SegStart[c], n = w.SegCount[c];

        // policy satisfaction per demand
        Span<float> sat = stackalloc float[K.Demands];
        for (int k = 0; k < K.Demands; k++)
        {
            float v = 0;
            for (int p = 0; p < K.Policies; p++) v += w.PolicyDemand[p * K.Demands + k] * w.Policy[c * K.Policies + p];
            sat[k] = v;
        }

        // modifiers: drop expired ones, sum the rest per segment
        for (int s = s0; s < s0 + n; s++) { w.ModApproval[s] = 0; w.ModTrust[s] = 0; }
        var mods = w.Mods[c];
        for (int i = mods.Count - 1; i >= 0; i--)
        {
            if (mods[i].ExpiryDay <= w.Day) { mods[i] = mods[^1]; mods.RemoveAt(mods.Count - 1); }
        }
        for (int i = 0; i < mods.Count; i++)
        {
            var m = mods[i];
            w.ModApproval[m.Segment] += m.Approval;
            w.ModTrust[m.Segment] += m.Trust;
        }

        // ideology: pulled toward the people a segment talks to, and toward the media it consumes
        Span<float> acc = stackalloc float[K.Ideo];
        int cs = w.ContactStart[c];
        for (int i = 0; i < n; i++)
        {
            int s = s0 + i;
            acc.Clear();
            float wsum = 0;
            for (int j = 0; j < n; j++)
            {
                int o = s0 + j;
                float wt = w.Contact[cs + i * n + j] * w.Size[o];
                wsum += wt;
                for (int d = 0; d < K.Ideo; d++) acc[d] += wt * w.Ideology[o * K.Ideo + d];
            }
            for (int d = 0; d < K.Ideo; d++)
            {
                float x = w.Ideology[s * K.Ideo + d];
                float social = 0.02f * (acc[d] / wsum - x);
                float media = 0;
                for (int ch = 0; ch < K.Channels; ch++)
                {
                    float reach = w.Media[s * K.Channels + ch];
                    float credibility = ch == 0 ? 1f - w.PressFreedom[c] * 0.5f : 1f;
                    media += 0.01f * reach * credibility * (w.Narrative[(c * K.Channels + ch) * K.Ideo + d] - x);
                }
                w.IdeologyNext[s * K.Ideo + d] = Math.Clamp(x + social + media, -1f, 1f);
            }
        }
        Array.Copy(w.IdeologyNext, s0 * K.Ideo, w.Ideology, s0 * K.Ideo, n * K.Ideo);

        // approval, trust, anger
        float legitNum = 0, legitDen = 0, stabNum = 0, stabDen = 0;
        for (int s = s0; s < s0 + n; s++)
        {
            float welfare = 0;
            for (int k = 0; k < K.Demands; k++) welfare += w.Demand[s * K.Demands + k] * sat[k];
            welfare += 0.3f * (w.Income[s] - 1f) - w.Unemployment[s];

            float dist2 = 0;
            for (int d = 0; d < K.Ideo; d++)
            {
                float diff = w.Ideology[s * K.Ideo + d] - w.GovIdeo[c * K.Ideo + d];
                dist2 += diff * diff;
            }
            float raw = 1.2f * welfare - 0.8f * MathF.Sqrt(dist2) + w.ModApproval[s] + 0.5f * (w.Trust[s] - 0.5f);
            float target = 1f / (1f + MathF.Exp(-3f * raw));
            w.Approval[s] += 0.25f * (target - w.Approval[s]);
            w.Trust[s] = Math.Clamp(w.Trust[s] + 0.05f * (w.Approval[s] - w.Trust[s]) + w.ModTrust[s], 0f, 1f);
            w.Anger[s] = Math.Clamp((1f - w.Approval[s]) * (0.5f + w.Unemployment[s]) * (1f - 0.5f * w.Repression[c]), 0f, 1f);
            w.Activism[s] = Math.Clamp(w.Activism[s] + 0.02f * (w.Anger[s] - 0.3f), 0.05f, 1f);

            legitNum += w.CoalitionWeight[s] * w.Approval[s];
            legitDen += w.CoalitionWeight[s];
            stabNum += w.Size[s] * (1f - w.Anger[s]);
            stabDen += w.Size[s];
        }
        w.Legitimacy[c] = legitNum / legitDen;
        w.Stability[c] = stabNum / stabDen;
    }

    /// <summary>Monthly: growth, inflation, budget, military, incomes, promises.</summary>
    public static void Economy(World w, int c)
    {
        float growth = 0.002f + 0.03f * (w.Stability[c] - 0.5f) - 0.3f * MathF.Max(0f, w.Inflation[c] - 0.05f);
        float spending = 0;
        for (int p = 0; p < K.Policies; p++)
        {
            float v = w.Policy[c * K.Policies + p];
            growth += w.PolicyGrowth[p] * v;
            spending += w.PolicyCost[p] * v;
        }
        growth = Math.Clamp(growth, -0.15f, 0.12f);
        w.Growth[c] = growth;
        w.Gdp[c] *= 1f + growth / 12f;
        w.Inflation[c] = Math.Clamp(w.Inflation[c] + 0.05f * (spending * 2f - w.Inflation[c]), -0.02f, 2f);
        w.Budget[c] = Math.Clamp(w.Budget[c] + w.Gdp[c] * (0.02f - spending * 0.1f) / 12f, -w.Gdp[c], w.Gdp[c]);
        w.Military[c] = MathF.Max(0.01f, w.Military[c] * 0.995f + w.Gdp[c] * 0.0015f * w.Policy[c * K.Policies + 0]);

        int s0 = w.SegStart[c], n = w.SegCount[c];
        for (int s = s0; s < s0 + n; s++)
        {
            w.Income[s] = Math.Clamp(w.Income[s] * (1f + growth / 12f * (0.5f + 0.5f * w.Education[s]) - w.Inflation[c] / 60f), 0.05f, 20f);
            w.Unemployment[s] = Math.Clamp(w.Unemployment[s] + 0.05f * (0.08f - growth * 2f - w.Unemployment[s]), 0.01f, 0.6f);
        }

        // promises: a broken promise costs credibility
        var promises = w.Promises[c];
        for (int i = promises.Count - 1; i >= 0; i--)
        {
            var pr = promises[i];
            if (w.Policy[c * K.Policies + pr.Policy] >= pr.Target) { promises.RemoveAt(i); w.Credibility[c] = MathF.Min(1f, w.Credibility[c] + 0.03f); }
            else if (pr.DeadlineDay <= w.Day) { promises.RemoveAt(i); w.Credibility[c] = MathF.Max(0f, w.Credibility[c] - 0.08f); }
        }
    }

    /// <summary>Monthly: regional unrest from where angry segments live.</summary>
    public static void Unrest(World w, int c)
    {
        int p0 = w.ProvStart[c], pn = w.ProvCount[c];
        Array.Clear(w.Unrest, p0, pn);
        int s0 = w.SegStart[c], n = w.SegCount[c];
        for (int s = s0; s < s0 + n; s++)
        {
            float pressure = w.Anger[s] * w.Activism[s] * w.Size[s];
            int d0 = w.DistStart[s], dn = w.DistCount[s];
            for (int i = 0; i < dn; i++) w.Unrest[w.DistProv[d0 + i]] += w.DistShare[d0 + i] * pressure;
        }
    }

    /// <summary>Yearly: births, deaths, ageing, education.</summary>
    public static void Demography(World w, int c)
    {
        int s0 = w.SegStart[c], n = w.SegCount[c];
        // segments are laid out so that the next age group is the next index (see World.Generate)
        for (int i = n - 1; i >= 0; i--)
        {
            int s = s0 + i;
            int age = w.SegAge[s];
            if (age < K.AgeGroups - 1)
            {
                float moving = w.Size[s] / 15f;
                w.Size[s] -= moving;
                w.Size[s + 1] += moving;
            }
            else w.Size[s] *= 0.95f;
            if (age == 0) w.Size[s] *= 1.02f;
            w.Education[s] = MathF.Min(1f, w.Education[s] + 0.002f * w.Policy[c * K.Policies + 1]);
        }
    }

    /// <summary>Daily: armies move toward their targets; supply wears down away from home.</summary>
    public static void Military(World w, ulong seed, int c)
    {
        int a0 = c * w.Cfg.ArmiesPerCountry;
        for (int a = a0; a < a0 + w.Cfg.ArmiesPerCountry; a++)
        {
            int t = w.ArmyTarget[a];
            float dx = w.ProvX[t] - w.ArmyX[a], dy = w.ProvY[t] - w.ArmyY[a];
            float dist = MathF.Sqrt(dx * dx + dy * dy);
            const float speed = 4f;
            if (dist <= speed)
            {
                w.ArmyX[a] = w.ProvX[t]; w.ArmyY[a] = w.ProvY[t];
                w.ArmyProv[a] = t;
                var rng = new Rng(Rng.Mix(seed, (ulong)w.Day, (ulong)a, 77));
                w.ArmyTarget[a] = w.ProvStart[c] + rng.Next(w.ProvCount[c]);
            }
            else
            {
                w.ArmyX[a] += dx / dist * speed;
                w.ArmyY[a] += dy / dist * speed;
            }
            bool home = w.ProvCountry[w.ArmyProv[a]] == c;
            w.ArmySupply[a] = Math.Clamp(w.ArmySupply[a] + (home ? 0.01f : -0.02f), 0f, 1f);
        }
    }
}

/// <summary>
/// Monthly relation update. Writes only the country's own relation rows but reads other
/// countries' state, so it runs in its own phase after the local systems have finished.
/// </summary>
public static class RelationSystem
{
    public static void Update(World w, ulong seed, int c)
    {
        int r0 = w.RelStart[c], rn = w.RelCount[c];
        for (int r = r0; r < r0 + rn; r++)
        {
            int t = w.RelTarget[r];
            // intelligence: perceived power is the truth plus noise the target's counter-intelligence adds
            var rng = new Rng(Rng.Mix(seed, (ulong)w.Day, (ulong)r, 3));
            float noise = (rng.NextFloat() - 0.5f) * 0.4f * (0.3f + w.CounterIntel[t]);
            w.PerceivedPower[r] += 0.3f * (w.Military[t] * (1f + noise) - w.PerceivedPower[r]);

            float ideoDist = 0;
            for (int d = 0; d < K.Ideo; d++)
            {
                float diff = w.GovIdeo[c * K.Ideo + d] - w.GovIdeo[t * K.Ideo + d];
                ideoDist += diff * diff;
            }
            ideoDist = MathF.Sqrt(ideoDist);

            float memory = 0;
            int m0 = r * K.MemorySlots;
            for (int i = 0; i < K.MemorySlots; i++)
            {
                w.MemWeight[m0 + i] *= 0.97f;
                memory += w.MemWeight[m0 + i];
            }

            w.Tension[r] = Math.Clamp(w.Tension[r] * 0.97f + (w.AtWar[r] == 1 ? 0.05f : 0f), 0f, 1f);
            w.Opinion[r] = Math.Clamp(w.Opinion[r] + 0.05f * (memory * 0.5f + w.Trade[r] * 0.2f - ideoDist * 0.2f - w.Tension[r] * 0.3f - w.Opinion[r]), -1f, 1f);
            w.RelTrust[r] = Math.Clamp(w.RelTrust[r] + 0.02f * (w.Credibility[t] - w.RelTrust[r]), 0f, 1f);
            w.PerceivedHostility[r] = Math.Clamp(0.5f * w.Tension[r] + 0.3f * ideoDist - 0.3f * w.Opinion[r], 0f, 1f);
            w.Trade[r] = Math.Clamp(w.Trade[r] * 0.995f + 0.001f * MathF.Log(1f + w.Gdp[t]), 0f, 2f);
        }
    }
}
