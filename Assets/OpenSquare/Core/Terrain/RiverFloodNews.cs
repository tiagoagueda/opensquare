using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>What a stretch's flood reaches, or could: what decides how loud it is told (#1780).</summary>
    public enum FloodStake : byte
    {
        /// <summary>No building and no road on its plain.</summary>
        None = 0,

        /// <summary>A road on its plain, no building.</summary>
        Roads = 1,

        /// <summary>A building on its plain, the water not at it.</summary>
        Buildings = 2,

        /// <summary>Flood water stands at a building.</summary>
        Reached = 3,
    }

    /// <summary>How a river flood's event is told.</summary>
    public enum RiverFloodSay : byte
    {
        /// <summary>As it is: the gates, a flood coming down from upstream.</summary>
        Plain = 0,

        /// <summary>The flood warning.</summary>
        Warning = 1,

        /// <summary>The river is over its banks and nothing stands there: a line in the news, only for water that is a danger to walk in.</summary>
        Note = 2,

        /// <summary>The river is over its banks where a road lies on its plain: a warning.</summary>
        Road = 3,

        /// <summary>The river is over its banks near buildings: a warning.</summary>
        Near = 4,

        /// <summary>The water is at buildings: the city-wide alarm.</summary>
        Alarm = 5,

        /// <summary>The flood that was told of is over.</summary>
        Over = 6,
    }

    /// <summary>
    /// What the city is told of its river floods (#1780). The measure is what the water reaches, not that a river is over
    /// its banks: a brook a hand's breadth over them in empty land is nothing to anybody. The plain is the ground the
    /// evacuation is planned for (<see cref="Disasters.FloodPlain"/>, the level of twice the bankfull flow and half a metre).
    /// Each is told once a flood, and again only when it gets worse: houses in danger are warned of though a road's flood was told of before. A warning is never given with the flood it warns of,
    /// and the end is told only of what was. Pure; what was told is saved (<see cref="Told"/>).
    /// </summary>
    public sealed class RiverFloodNews
    {
        /// <summary>Water this far over the banks is told of where nothing stands, metres: from here it is a danger to people in it (<see cref="Disasters.FloodHazard.DangerFromDepthM"/>).</summary>
        public const float NoteFromM = Disasters.FloodHazard.DangerFromDepthM;

        /// <summary>The most at stake warned of in this flood: roads or buildings; None: no warning given.</summary>
        public FloodStake Warned { get; set; }

        /// <summary>The worst told of this flood: <see cref="RiverFloodSay.Note"/>, <see cref="RiverFloodSay.Road"/>, <see cref="RiverFloodSay.Near"/>, <see cref="RiverFloodSay.Alarm"/>, or Plain for nothing.</summary>
        public RiverFloodSay Told { get; set; }

        public void Clear()
        {
            Warned = FloodStake.None;
            Told = RiverFloodSay.Plain;
        }

        static FloodStake StakeOf(RiverFloodSay told) => told switch
        {
            RiverFloodSay.Road => FloodStake.Roads,
            RiverFloodSay.Near => FloodStake.Buildings,
            RiverFloodSay.Alarm => FloodStake.Reached,
            _ => FloodStake.None,
        };

        /// <summary>
        /// What to say of a step's <paramref name="events"/>. <paramref name="look"/>: look at the stretches in flood too
        /// though nothing new happened (the water rises on, once an hour or so). <paramref name="stake"/> is asked only as needed.
        /// </summary>
        public List<(RiverFloodEvent e, RiverFloodSay say)> Sort(IReadOnlyList<RiverFloodEvent> events, IReadOnlyList<RiverFloodReach> reaches, bool look,
            Func<int, FloodStake> stake)
        {
            var say = new List<(RiverFloodEvent e, RiverFloodSay say)>();
            foreach (RiverFloodEvent e in events) look |= e.Kind == RiverFloodEventKind.Flooding;

            // The worst place in flood now.
            RiverFloodSay worst = RiverFloodSay.Plain;
            RiverFloodEvent at = default;
            for (int r = 0; look && Told != RiverFloodSay.Alarm && r < reaches.Count; r++)
            {
                RiverFloodReach s = reaches[r];
                if (s.Stage != RiverFloodStage.Flooding) continue;
                FloodStake reached = stake(s.Reach);
                RiverFloodSay level = reached == FloodStake.Reached ? RiverFloodSay.Alarm : reached == FloodStake.Buildings ? RiverFloodSay.Near : reached == FloodStake.Roads ? RiverFloodSay.Road
                    : s.RiseM >= NoteFromM ? RiverFloodSay.Note : RiverFloodSay.Plain;
                if (level < worst || level == RiverFloodSay.Plain || (level == worst && s.RiseM <= at.RiseM)) continue;
                worst = level;
                RiverFloodStation mid = s.Stations.Count > 0 ? s.Stations[s.Stations.Count / 2] : null;
                at = new RiverFloodEvent
                {
                    Kind = RiverFloodEventKind.Flooding, Reach = s.Reach, X = mid?.X ?? 0f, Z = mid?.Z ?? 0f, RiseM = s.RiseM, FlowM3s = s.FlowM3s,
                    BankfullM3s = s.BankfullM3s, Dry = s.Dry,
                };
            }

            foreach (RiverFloodEvent e in events)
            {
                switch (e.Kind)
                {
                    case RiverFloodEventKind.Warning:
                        // Not when as much was warned of already, or its flood told of.
                        FloodStake known = StakeOf(worst > Told ? worst : Told);
                        if (Warned > known) known = Warned;
                        if (known >= FloodStake.Buildings) break;
                        FloodStake there = stake(e.Reach);
                        if (there == FloodStake.Reached) there = FloodStake.Buildings;
                        if (there <= known) break;
                        Warned = there;
                        say.Add((e, RiverFloodSay.Warning));
                        break;
                    case RiverFloodEventKind.Over:
                        if (Warned != FloodStake.None || Told != RiverFloodSay.Plain) say.Add((e, RiverFloodSay.Over));
                        Clear();
                        worst = RiverFloodSay.Plain;
                        break;
                    case RiverFloodEventKind.Flooding:
                    case RiverFloodEventKind.Receded:
                        break;
                    default:
                        say.Add((e, RiverFloodSay.Plain));
                        break;
                }
            }

            if (worst > Told)
            {
                Told = worst;
                say.Add((at, worst));
            }

            return say;
        }
    }
}
