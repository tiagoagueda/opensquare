using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    /// <summary>What an interest group stands for (issue #756). Saved: append only.</summary>
    public enum InterestGroupKind : byte
    {
        /// <summary>A neighbourhood's residents: one association per district the players drew, or per square kilometre where none is.</summary>
        Neighbourhood,

        /// <summary>The town's business association: its better-off households, a stand-in for owners and managers.</summary>
        Business,

        /// <summary>The town's environmental group.</summary>
        Environment,
    }

    /// <summary>One thing a group asks of the mayor, in the terms a campaign promise is made in.</summary>
    public sealed class GroupDemand
    {
        public PromiseSpec Spec;

        /// <summary>The measure the day it was asked: a tax rate, the members' satisfaction or unemployment.</summary>
        public long Baseline;

        /// <summary>The day it was asked.</summary>
        public long SinceDay;

        /// <summary>For something to be built: it was.</summary>
        public bool Built;
    }

    /// <summary>
    /// An interest group (issue #756): residents who organised around their
    /// neighbourhood, their business or the environment. It asks a few things
    /// of the mayor, likes or dislikes them for what they do about it, takes
    /// sides on proposals and endorses a party before each election. Its
    /// members listen to it: see <see cref="PoliticsWorld.GroupEffect"/>,
    /// <see cref="PoliticsWorld.GroupShift"/> and <see cref="PoliticsWorld.EndorsementBonus"/>.
    /// </summary>
    public sealed class InterestGroup
    {
        /// <summary>The number of the town's business association and of its environmental group.</summary>
        public const int BusinessId = 1, EnvironmentId = 2;

        /// <summary>Its number, steady for as long as it exists: the two above, or its area's (<see cref="GroupAreas"/>) for a neighbourhood association.</summary>
        public int Id;

        public InterestGroupKind Kind;

        /// <summary>A neighbourhood association's district or main street, as the players or the map name it; empty when it has none.</summary>
        public string Place = string.Empty;

        /// <summary>A neighbourhood association's middle: the mean of its residents' homes.</summary>
        public MapPoint Centre;

        /// <summary>Its mood towards the mayor, 0 (furious) to 10 000 (delighted); 5 000 neutral.</summary>
        public int MoodBp = 5_000;

        /// <summary>The party it endorses in the campaign under way, or -1.</summary>
        public int EndorsedParty = -1;

        /// <summary>What it asks for, at most <see cref="PoliticsWorld.MaxGroupDemands"/>.</summary>
        public readonly List<GroupDemand> Demands = new List<GroupDemand>();

        /// <summary>Its members who may vote, counted each day.</summary>
        public long Members { get; internal set; }

        /// <summary>Its members' satisfaction per topic (index by <see cref="Topic"/>), 0 to 10 000, counted each day.</summary>
        public readonly int[] Satisfaction = new int[Topics.Count];

        // The members' standing in the day's count, and their sums while counting.
        internal Ideology Ideology;
        internal readonly long[] Sums = new long[Topics.Count + Ideology.AxisCount];

        // The same while PoliticsWorld.TakeSides reads one proposal: its members' stances by electors, those near it, and whether any member was read.
        internal long StanceSum, NearElectors;
        internal bool Counted;

        /// <summary>The district it is the association of, or 0.</summary>
        public int District => Kind == InterestGroupKind.Neighbourhood ? GroupAreas.DistrictOf(Id) : 0;

        /// <summary>Its name, translated when shown.</summary>
        public LocalText Name
        {
            get
            {
                switch (Kind)
                {
                    // TRANSLATORS: An interest group's name: the town's businesses together. Short text: keep the translation short too
                    case InterestGroupKind.Business: return new LocalText("Business association");
                    // TRANSLATORS: An interest group's name: residents who campaign for nature and clean air. Short text: keep the translation short too
                    case InterestGroupKind.Environment: return new LocalText("Environmental group");
                    default:
                        return string.IsNullOrEmpty(Place)
                            // TRANSLATORS: An interest group's name: a neighbourhood association whose place has no name. Short text: keep the translation short too
                            ? new LocalText("Residents' association")
                            // TRANSLATORS: The name of a neighbourhood association; {0} is its district or main street
                            : new LocalText("Residents of {0}", Place);
                }
            }
        }
    }

    /// <summary>The areas neighbourhood associations form in, as numbers: a district's, or a square kilometre's of the map.</summary>
    public static class GroupAreas
    {
        /// <summary>The side of an automatic neighbourhood, in metres.</summary>
        public const int CellM = 1_000;

        const int FirstDistrict = 100, FirstCell = 1_000, Half = 1_024, Side = 2 * Half;

        /// <summary>The area of a home: its district when it is in one, else the square kilometre it stands in.</summary>
        public static int Of(MapPoint home, int district)
        {
            if (district > 0) return FirstDistrict + district;
            int x = PMath.Clamp(FloorDiv(home.X, CellM) + Half, 0, Side - 1), z = PMath.Clamp(FloorDiv(home.Z, CellM) + Half, 0, Side - 1);
            return FirstCell + x * Side + z;
        }

        /// <summary>The district an area is, or 0 for an automatic neighbourhood.</summary>
        public static int DistrictOf(int area) => area > FirstDistrict && area < FirstCell ? area - FirstDistrict : 0;

        static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((b - 1 - a) / b);
    }
}
