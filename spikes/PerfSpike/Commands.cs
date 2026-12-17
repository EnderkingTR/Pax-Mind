namespace PaxMind.PerfSpike;

public enum CommandType : byte
{
    SetPolicy,
    Speech,
    Propaganda,
    TradeDeal,
    Threaten,
    Concede,
    DeclareWar,
}

/// <summary>
/// Every action of the player or an AI enters the simulation as a command.
/// AIs write commands into their own buffer in parallel; the simulation applies
/// them later in a fixed order (issuer, then sequence), so the result does not
/// depend on which thread finished first.
/// </summary>
public struct Command
{
    public CommandType Type;
    public int Issuer;
    public int Seq;
    public int Target;   // country, policy lever or topic depending on Type
    public int Arg;      // segment, tone/audience, channel...
    public int Arg2;
    public float Value;
}

public static class CommandApplier
{
    public const int SourceSpeech = -1;
    public const int SourceRally = -2;
    public const int MemHostileOp = 1, MemThreat = 2, MemTrade = 3, MemConcession = 4, MemWar = 5;

    public static void Apply(World w, ulong seed, in Command cmd)
    {
        int c = cmd.Issuer;
        switch (cmd.Type)
        {
            case CommandType.SetPolicy:
                w.Policy[c * K.Policies + cmd.Target] = Math.Clamp(cmd.Value, 0f, 1f);
                break;

            case CommandType.Speech:
            {
                int topic = cmd.Target, tone = cmd.Arg, audience = cmd.Arg2;
                int s0 = w.SegStart[c], n = w.SegCount[c];
                for (int s = s0; s < s0 + n; s++)
                {
                    float affinity = 0;
                    for (int d = 0; d < K.Ideo; d++) affinity += w.Ideology[s * K.Ideo + d] * w.TopicVec[topic * K.Ideo + d];
                    bool targeted = AiSystem.InAudience(w, s, audience);
                    float polar = tone == 2 ? 1.6f : tone == 1 ? 1f : 0.5f;
                    float effect = targeted ? 0.05f * polar * (0.5f + affinity) : -0.03f * (polar - 0.5f);
                    w.Mods[c].Add(new Modifier { Segment = s, Approval = effect * w.Credibility[c], Trust = 0f, Source = SourceSpeech, ExpiryDay = w.Day + 45 });
                }
                if (cmd.Value > 0) // the speech contained a promise
                    w.Promises[c].Add(new Promise { Policy = topic % K.Policies, Target = cmd.Value, DeadlineDay = w.Day + 365 });
                break;
            }

            case CommandType.Propaganda:
            {
                int t = cmd.Target, seg = cmd.Arg, channel = cmd.Arg2;
                float strength = cmd.Value;
                w.Mods[t].Add(new Modifier { Segment = seg, Approval = -0.08f * strength, Trust = -0.01f * strength, Source = c, ExpiryDay = w.Day + 60 });
                // detection: the target's counter-intelligence may expose the operation
                var rng = new Rng(Rng.Mix(seed, (ulong)w.Day, (ulong)c, (ulong)cmd.Seq + 1000));
                float detect = 0.1f + 0.5f * w.CounterIntel[t] * (channel == K.SocialMedia ? 0.7f : 1f);
                if (rng.NextFloat() < detect)
                {
                    int back = w.FindRelation(t, c);
                    if (back >= 0)
                    {
                        w.Remember(back, MemHostileOp, -0.6f);
                        w.Tension[back] = MathF.Min(1f, w.Tension[back] + 0.2f);
                        w.Opinion[back] = MathF.Max(-1f, w.Opinion[back] - 0.2f);
                    }
                    // blowback: exposure rallies the target society around its government
                    int s0 = w.SegStart[t];
                    for (int s = s0; s < s0 + w.SegCount[t]; s += 3)
                        w.Mods[t].Add(new Modifier { Segment = s, Approval = 0.03f, Trust = 0.005f, Source = SourceRally, ExpiryDay = w.Day + 30 });
                    w.Credibility[c] = MathF.Max(0f, w.Credibility[c] - 0.02f);
                }
                break;
            }

            case CommandType.TradeDeal:
            {
                int t = cmd.Target;
                int r = w.FindRelation(c, t);
                if (r >= 0) { w.Trade[r] = MathF.Min(2f, w.Trade[r] + 0.2f); w.Remember(r, MemTrade, 0.3f); }
                int back = w.FindRelation(t, c);
                if (back >= 0) { w.Trade[back] = MathF.Min(2f, w.Trade[back] + 0.2f); w.Remember(back, MemTrade, 0.3f); }
                break;
            }

            case CommandType.Threaten:
            {
                int back = w.FindRelation(cmd.Target, c);
                if (back >= 0) { w.Tension[back] = MathF.Min(1f, w.Tension[back] + 0.15f); w.Remember(back, MemThreat, -0.4f); }
                break;
            }

            case CommandType.Concede:
            {
                int r = w.FindRelation(c, cmd.Target);
                if (r >= 0) w.Tension[r] *= 0.6f;
                int back = w.FindRelation(cmd.Target, c);
                if (back >= 0) { w.Tension[back] *= 0.7f; w.Remember(back, MemConcession, 0.2f); }
                w.Legitimacy[c] = MathF.Max(0f, w.Legitimacy[c] - 0.02f);
                break;
            }

            case CommandType.DeclareWar:
            {
                int r = w.FindRelation(c, cmd.Target);
                if (r >= 0) w.AtWar[r] = 1;
                int back = w.FindRelation(cmd.Target, c);
                if (back >= 0) { w.AtWar[back] = 1; w.Remember(back, MemWar, -1f); }
                break;
            }
        }
    }
}
