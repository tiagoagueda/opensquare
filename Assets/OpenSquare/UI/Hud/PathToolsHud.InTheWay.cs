using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>What stands in the way of a wall or canal being drawn (issue #1808): a ring round each thing, beside the reason.</summary>
    static partial class PathToolsHud
    {
        static readonly List<StandingThing> s_InTheWay = new List<StandingThing>();

        /// <summary>What relaying the roads and poles that go along with the works last asked about costs the city, cents.</summary>
        static long s_RelayCents;

        /// <summary>Keeps what is in the way to be drawn, and gives the reason; null (and nothing drawn) when nothing is. <see cref="s_RelayCents"/> is set too.</summary>
        /// <param name="state">Whether the state pays.</param>
        static string InTheWay(EntityManager em, StandingOnGround.Asked asked, bool state = false)
        {
            s_InTheWay.Clear();
            s_RelayCents = asked == null || state || Editor ? 0 : asked.RelayCents(em);
            if (asked == null) s_AskedOf = null;
            if (asked == null || asked.Verdict.Allowed) return null;
            s_InTheWay.AddRange(asked.Verdict.Things);
            return asked.Verdict.Reason;
        }

        static string s_AskedOf;
        static float s_AskedTime;

        /// <summary>
        /// The same for a tool that points at one work (reshaping a canal, taking a
        /// wall away): it asks every frame, so the city is only looked at again for
        /// another <paramref name="work"/> or after half a second.
        /// </summary>
        static string InTheWay(EntityManager em, string work, bool state, Func<StandingOnGround.Asked> ask)
        {
            if (work != s_AskedOf || UnityEngine.Time.unscaledTime > s_AskedTime + 0.5f || UnityEngine.Time.unscaledTime < s_AskedTime)
            {
                s_AskedOf = work;
                s_AskedTime = UnityEngine.Time.unscaledTime;
                return InTheWay(em, ask(), state);
            }

            return s_InTheWay.Count > 0 ? s_InTheWay[0].Reason : null;
        }

        /// <summary>That the price has the relaying in it, or nothing.</summary>
        static string RelayNote() => s_RelayCents <= 0 ? string.Empty
            // TRANSLATORS: After the price of works that move the ground. {0} is an amount of money
            : " " + Translations.T("{0} of it relays roads, tracks and poles.", Money(s_RelayCents));

        /// <summary>Points at none: nothing is in the way.</summary>
        static (string, ISimCommand) NoWork()
        {
            s_AskedOf = null;
            s_RelayCents = 0;
            s_InTheWay.Clear();
            return (null, null);
        }

        static IReadOnlyList<(float2 a, float2 b)> InTheWayOutlines()
        {
            const int sides = 16;
            var lines = new List<(float2 a, float2 b)>(s_InTheWay.Count * sides);
            foreach (StandingThing thing in s_InTheWay)
            {
                float2 At(int k)
                {
                    float a = 2f * math.PI * k / sides;
                    return new float2(thing.X, thing.Z) + new float2(math.sin(a), math.cos(a)) * (thing.RadiusM + 4f);
                }

                for (int k = 0; k < sides; k++) lines.Add((At(k), At(k + 1)));
            }

            return lines;
        }
    }
}
