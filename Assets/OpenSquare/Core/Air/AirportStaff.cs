using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>An airport's posts by who employs them (issue #1452, decision AC4), as the console and the HUD list them.</summary>
    public static class AirportStaff
    {
        /// <summary>How many employers there are (<see cref="AirportEmployer"/>, from 0).</summary>
        public static readonly int EmployerCount = Enum.GetValues(typeof(AirportEmployer)).Length;

        /// <summary>The posts of an airport's open parts, by employer (the index is the <see cref="AirportEmployer"/>); all 0 at an old airport, whose staff are its type's.</summary>
        public static int[] Posts(Airport airport)
        {
            var posts = new int[EmployerCount];
            if (airport?.Plan == null) return posts;
            var by = new Dictionary<AirportEmployer, int>();
            foreach (AirportPart p in airport.Plan.Parts)
            {
                if (p.IsOpenOn(airport.Today)) AirportPartCatalog.AddPosts(p, by);
            }

            for (int i = 0; i < posts.Length; i++)
            {
                if (by.TryGetValue((AirportEmployer)i, out int n)) posts[i] = n;
            }

            posts[(int)AirportEmployer.Cargo] = Math.Max(0, posts[(int)AirportEmployer.Cargo] - AirportCargo.IdlePosts(airport));   // as AirportCharges.Jobs (#1421)

            return posts;
        }

        /// <summary>The processors a console word names (<c>check-in</c>, <c>bag-drop</c>, <c>security</c>, <c>passport</c>, <c>reclaim</c>, <c>wide-reclaim</c>, <c>shops</c>), in the order passengers meet them.</summary>
        public static readonly (string word, AirportPartKind kind, CodeLetter letter)[] Processors =
        {
            ("check-in", AirportPartKind.CheckIn, CodeLetter.C), ("bag-drop", AirportPartKind.BagDrop, CodeLetter.C), ("security", AirportPartKind.Security, CodeLetter.C),
            ("passport", AirportPartKind.Passport, CodeLetter.C), ("reclaim", AirportPartKind.Reclaim, CodeLetter.C), ("wide-reclaim", AirportPartKind.Reclaim, CodeLetter.E),
            ("shops", AirportPartKind.Retail, CodeLetter.C),
        };

        /// <summary>The place of a processor's word in <see cref="Processors"/>, or -1.</summary>
        public static int ProcessorOf(string word)
        {
            for (int i = 0; i < Processors.Length; i++)
            {
                if (string.Equals(Processors[i].word, word, StringComparison.OrdinalIgnoreCase)) return i;
            }

            return -1;
        }

        /// <summary>How many of a processor a terminal building holds: belts of the word's width only, shops in m²; built or being built.</summary>
        public static int CountOf(AirportPlan plan, AirportPart building, int processor)
        {
            (string _, AirportPartKind kind, CodeLetter letter) = Processors[processor];
            int n = 0;
            foreach (AirportPart p in plan.Of(kind))
            {
                if (AirportTerminals.BuildingOf(plan, p) != building) continue;
                if (kind == AirportPartKind.Reclaim && AirportTerminals.WideBelt(p) != (letter >= CodeLetter.D)) continue;
                n += p.Count;
            }

            return n;
        }
    }
}
