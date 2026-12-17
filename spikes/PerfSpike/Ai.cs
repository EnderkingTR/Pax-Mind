namespace PaxMind.PerfSpike;

/// <summary>
/// AI decision loop. Reads the world (never writes it) and emits commands into the
/// country's own buffer, so all countries can think in parallel.
/// The decision logic is a stand-in shaped like the real design (selectorate-weighted
/// domestic search with lookahead, speech choice, Fearon-style bargaining with coalition
/// estimates, propaganda targeting) so that its cost is realistic.
/// </summary>
public static class AiSystem
{
    public static bool InAudience(World w, int s, int audience) => audience switch
    {
        0 => w.SegAge[s] == 0,      // youth
        1 => w.SegAge[s] >= 2,      // older people
        2 => w.SegUrban[s] == 1,    // cities
        _ => w.SegUrban[s] == 0,    // countryside
    };

    /// <summary>Daily, cheap: react to crises without a full deliberation.</summary>
    public static void React(World w, int c, List<Command> cmds, ref int seq)
    {
        int r0 = w.RelStart[c], rn = w.RelCount[c];
        for (int r = r0; r < r0 + rn; r++)
        {
            if ((w.Day + r) % 7 != 0 || w.AtWar[r] == 1 || w.Tension[r] < 0.85f) continue;
            float ratio = w.Military[c] / (w.PerceivedPower[r] + 1e-3f);
            if (ratio < 0.5f)
                cmds.Add(new Command { Type = CommandType.Concede, Issuer = c, Seq = seq++, Target = w.RelTarget[r] });
        }
    }

    /// <summary>Monthly, expensive: the leader's full deliberation.</summary>
    public static void Think(World w, ulong seed, int c, int horizonMonths, List<Command> cmds, ref int seq)
    {
        int s0 = w.SegStart[c], n = w.SegCount[c];
        var rng = new Rng(Rng.Mix(seed, (ulong)w.Day, (ulong)c, 9));

        // ---------- shared per-segment inputs
        Span<float> sat = stackalloc float[K.Demands];
        for (int k = 0; k < K.Demands; k++)
        {
            float v = 0;
            for (int p = 0; p < K.Policies; p++) v += w.PolicyDemand[p * K.Demands + k] * w.Policy[c * K.Policies + p];
            sat[k] = v;
        }
        Span<float> slope = stackalloc float[n];     // how sensitive each segment's approval is right now
        Span<float> welfare = stackalloc float[n];
        Span<float> ideoDist = stackalloc float[n];
        float cwTotal = 0;
        for (int i = 0; i < n; i++)
        {
            int s = s0 + i;
            float a = w.Approval[s];
            slope[i] = 3f * a * (1f - a);
            float wf = 0;
            for (int k = 0; k < K.Demands; k++) wf += w.Demand[s * K.Demands + k] * sat[k];
            welfare[i] = wf + 0.3f * (w.Income[s] - 1f) - w.Unemployment[s];
            float d2 = 0;
            for (int d = 0; d < K.Ideo; d++)
            {
                float diff = w.Ideology[s * K.Ideo + d] - w.GovIdeo[c * K.Ideo + d];
                d2 += diff * diff;
            }
            ideoDist[i] = MathF.Sqrt(d2);
            cwTotal += w.CoalitionWeight[s];
        }

        // ---------- 1. domestic policy: who in my coalition gains or loses from each change?
        const int Top = 3;
        Span<float> topGain = stackalloc float[Top];
        Span<int> topLever = stackalloc int[Top];
        Span<float> topDelta = stackalloc float[Top];
        topGain.Fill(float.NegativeInfinity);
        for (int p = 0; p < K.Policies; p++)
        {
            for (int dir = -1; dir <= 1; dir += 2)
            {
                float delta = dir * 0.1f;
                float nv = w.Policy[c * K.Policies + p] + delta;
                if (nv < 0f || nv > 1f) continue;
                float gain = 0;
                for (int i = 0; i < n; i++)
                {
                    int s = s0 + i;
                    float dw = 0;
                    for (int k = 0; k < K.Demands; k++) dw += w.Demand[s * K.Demands + k] * w.PolicyDemand[p * K.Demands + k];
                    gain += w.CoalitionWeight[s] * slope[i] * 1.2f * dw * delta;
                }
                gain = gain / cwTotal + w.PolicyGrowth[p] * delta * 2f - w.PolicyCost[p] * delta * (w.Budget[c] < 0 ? 3f : 1f);
                // keep the best three
                for (int t = 0; t < Top; t++)
                {
                    if (gain <= topGain[t]) continue;
                    for (int u = Top - 1; u > t; u--) { topGain[u] = topGain[u - 1]; topLever[u] = topLever[u - 1]; topDelta[u] = topDelta[u - 1]; }
                    topGain[t] = gain; topLever[t] = p; topDelta[t] = delta;
                    break;
                }
            }
        }

        // lookahead: project coalition approval month by month for the baseline and each candidate
        Span<float> proj = stackalloc float[n];
        float baseline = Project(w, c, s0, n, welfare, ideoDist, proj, -1, 0f, horizonMonths, cwTotal);
        int bestLever = -1;
        float bestDelta = 0, bestScore = baseline + 0.002f;
        for (int t = 0; t < Top; t++)
        {
            if (float.IsNegativeInfinity(topGain[t])) break;
            float score = Project(w, c, s0, n, welfare, ideoDist, proj, topLever[t], topDelta[t], horizonMonths, cwTotal);
            if (score > bestScore) { bestScore = score; bestLever = topLever[t]; bestDelta = topDelta[t]; }
        }
        if (bestLever >= 0)
            cmds.Add(new Command { Type = CommandType.SetPolicy, Issuer = c, Seq = seq++, Target = bestLever, Value = w.Policy[c * K.Policies + bestLever] + bestDelta });

        // ---------- 2. address to the nation: topic x tone x audience
        Span<float> affinity = stackalloc float[K.Topics * n];
        for (int t = 0; t < K.Topics; t++)
            for (int i = 0; i < n; i++)
            {
                float a = 0;
                for (int d = 0; d < K.Ideo; d++) a += w.Ideology[(s0 + i) * K.Ideo + d] * w.TopicVec[t * K.Ideo + d];
                affinity[t * n + i] = a;
            }
        float bestSpeech = 0.002f;
        int bestTopic = -1, bestTone = 0, bestAudience = 0;
        for (int topic = 0; topic < K.Topics; topic++)
            for (int tone = 0; tone < K.Tones; tone++)
                for (int aud = 0; aud < K.Audiences; aud++)
                {
                    float polar = tone == 2 ? 1.6f : tone == 1 ? 1f : 0.5f;
                    float score = 0;
                    for (int i = 0; i < n; i++)
                    {
                        int s = s0 + i;
                        float eff = InAudience(w, s, aud) ? 0.05f * polar * (0.5f + affinity[topic * n + i]) : -0.03f * (polar - 0.5f);
                        score += w.CoalitionWeight[s] * slope[i] * eff;
                    }
                    score = score / cwTotal * w.Credibility[c];
                    if (score > bestSpeech) { bestSpeech = score; bestTopic = topic; bestTone = tone; bestAudience = aud; }
                }
        if (bestTopic >= 0)
        {
            float promise = w.Credibility[c] > 0.5f && rng.NextFloat() < 0.3f ? w.Policy[c * K.Policies + bestTopic % K.Policies] + 0.1f : 0f;
            cmds.Add(new Command { Type = CommandType.Speech, Issuer = c, Seq = seq++, Target = bestTopic, Arg = bestTone, Arg2 = bestAudience, Value = promise });
        }

        // ---------- 3. foreign policy: bargaining, coalitions, influence operations
        int r0 = w.RelStart[c], rn = w.RelCount[c];
        float myPow = w.Military[c];
        float costMe = 0.1f + 0.3f * (1f - w.Legitimacy[c]);
        int bestOpRel = -1, bestOpSeg = 0, bestOpCh = 0;
        float bestOpValue = 0.02f;
        for (int r = r0; r < r0 + rn; r++)
        {
            int t = w.RelTarget[r];
            float theirPow = w.PerceivedPower[r] + 1e-3f;

            // who would join me, and what share would they demand? (theory of mind: read the ally's view of t)
            float allyPow = 0;
            for (int ra = r0; ra < r0 + rn; ra++)
            {
                if (w.Ally[ra] == 0 || ra == r) continue;
                int a = w.RelTarget[ra];
                int view = w.FindRelation(a, t);
                if (view < 0) continue;
                float joinUtility = -0.5f * w.Opinion[view] + 0.3f * w.Tension[view] + 0.2f * w.Opinion[ra] - 0.15f;
                if (joinUtility > 0) allyPow += w.Military[a] * MathF.Min(1f, joinUtility * 2f);
            }
            float pWin = (myPow + allyPow) / (myPow + allyPow + theirPow);
            float myShare = myPow / (myPow + allyPow + 1e-3f); // spoils follow contribution: the AoH3 fix
            float warValue = pWin * myShare - costMe;
            float statusQuo = 0.5f - 0.3f * w.Tension[r];

            if (w.AtWar[r] == 0)
            {
                if (warValue > statusQuo + 0.25f && w.Tension[r] > 0.6f && w.Legitimacy[c] > 0.4f)
                    cmds.Add(new Command { Type = CommandType.DeclareWar, Issuer = c, Seq = seq++, Target = t });
                else if (warValue > statusQuo + 0.1f && w.PerceivedHostility[r] > 0.4f)
                    cmds.Add(new Command { Type = CommandType.Threaten, Issuer = c, Seq = seq++, Target = t });
                else if (w.Tension[r] > 0.7f && warValue < statusQuo - 0.2f)
                    cmds.Add(new Command { Type = CommandType.Concede, Issuer = c, Seq = seq++, Target = t });
            }

            if (w.Opinion[r] > 0.3f && w.Trade[r] < 1f)
                cmds.Add(new Command { Type = CommandType.TradeDeal, Issuer = c, Seq = seq++, Target = t });

            // influence operation: which segment of the rival, through which channel?
            if (w.Opinion[r] < -0.3f)
            {
                int ts0 = w.SegStart[t], tn = w.SegCount[t];
                float detectBase = 0.1f + 0.5f * w.CounterIntel[t];
                for (int s = ts0; s < ts0 + tn; s++)
                {
                    float susceptibility = (1f - 0.5f * w.Education[s]) * (1f - w.Trust[s]);
                    float weight = w.CoalitionWeight[s] * (1f - w.Approval[s]);
                    for (int ch = 0; ch < K.Channels; ch++)
                    {
                        float reach = w.Media[s * K.Channels + ch];
                        float detect = detectBase * (ch == K.SocialMedia ? 0.7f : 1f);
                        float value = reach * susceptibility * weight / (w.Size[s] + 1f) - detect * 0.05f;
                        if (value > bestOpValue) { bestOpValue = value; bestOpRel = r; bestOpSeg = s; bestOpCh = ch; }
                    }
                }
            }
        }
        if (bestOpRel >= 0)
            cmds.Add(new Command { Type = CommandType.Propaganda, Issuer = c, Seq = seq++, Target = w.RelTarget[bestOpRel], Arg = bestOpSeg, Arg2 = bestOpCh, Value = 1f });
    }

    /// <summary>Projects coalition-weighted approval over the horizon if lever p moves by delta.</summary>
    private static float Project(World w, int c, int s0, int n, ReadOnlySpan<float> welfare, ReadOnlySpan<float> ideoDist,
        Span<float> proj, int lever, float delta, int months, float cwTotal)
    {
        float growthChange = lever >= 0 ? w.PolicyGrowth[lever] * delta : 0f;
        for (int i = 0; i < n; i++) proj[i] = w.Approval[s0 + i];
        for (int m = 1; m <= months; m++)
        {
            for (int i = 0; i < n; i++)
            {
                int s = s0 + i;
                float dw = 0;
                if (lever >= 0)
                    for (int k = 0; k < K.Demands; k++) dw += w.Demand[s * K.Demands + k] * w.PolicyDemand[lever * K.Demands + k] * delta;
                float incomeEffect = 0.3f * w.Income[s] * growthChange * m / 12f;
                float raw = 1.2f * (welfare[i] + dw + incomeEffect) - 0.8f * ideoDist[i] + 0.5f * (w.Trust[s] - 0.5f);
                float target = 1f / (1f + MathF.Exp(-3f * raw));
                proj[i] += 0.25f * (target - proj[i]);
            }
        }
        float score = 0;
        for (int i = 0; i < n; i++) score += w.CoalitionWeight[s0 + i] * proj[i];
        return score / cwTotal;
    }
}
