using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// A road the player built or drew, as a road preset file (#585): the
    /// format packages list under <c>roads</c> (<see cref="RoadPresetFile"/>,
    /// docs/MODDING.md "Road and rail presets"). The file is written for
    /// right-hand traffic as every preset is, so a road built for left-hand
    /// traffic is mirrored first. Its strips, markings, each lane's own limit and
    /// road users (issues #923, #926), gauntlet track (#1280), kerb layouts (each
    /// side's), class, speed, tram gauge and overhead wires are kept; its
    /// utility lines become the supplements that lay them, and noise walls on
    /// both edges the <c>noise-walls</c> supplement. Not kept: lane-change
    /// bans, noise walls on one edge only and lamps turned off, which the
    /// format has no key for.
    /// </summary>
    public static class RoadPresetExport
    {
        /// <summary>Package part of the id an exported road gets: "player.&lt;name&gt;".</summary>
        public const string IdPrefix = "player.";

        /// <summary>The supplement words that lay each utility line, in the order the file lists them.</summary>
        static readonly (RoadSupplement supplement, string word)[] LineWords =
        {
            (RoadSupplement.WaterMain, "water"),
            (RoadSupplement.Sewer, "sewer"),
            (RoadSupplement.StormDrain, "storm"),
            (RoadSupplement.LowVoltage, "low-voltage"),
            (RoadSupplement.MediumVoltage, "medium-voltage"),
            (RoadSupplement.GasMain, "gas"),
            (RoadSupplement.Fibre, "fibre"),
            (RoadSupplement.Telephone, "telephone"),
            (RoadSupplement.CableTv, "cable-tv"),
            (RoadSupplement.DistrictHeating, "heating"),
        };

        /// <summary>
        /// An id for a preset named <paramref name="name"/>: "player." and the name
        /// in lower case, letters and digits kept and the rest made hyphens
        /// ("Rua Augusta 2" becomes "player.rua-augusta-2"); "player.road" when
        /// nothing is left.
        /// </summary>
        public static string IdFor(string name)
        {
            var slug = new StringBuilder();
            string folded = (name ?? string.Empty).Normalize(NormalizationForm.FormD);
            foreach (char c in folded)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    continue; // accents off: an accented letter keeps its letter
                }

                char lower = char.ToLowerInvariant(c);
                if ((lower >= 'a' && lower <= 'z') || (lower >= '0' && lower <= '9'))
                {
                    slug.Append(lower);
                }
                else if (slug.Length > 0 && slug[slug.Length - 1] != '-')
                {
                    slug.Append('-');
                }
            }

            string text = slug.ToString().Trim('-');
            if (text.Length > 64) text = text.Substring(0, 64).Trim('-');
            return IdPrefix + (text.Length == 0 ? "road" : text);
        }

        /// <summary>
        /// The preset data for a cross-section laid out for <paramref name="roadSide"/>
        /// (the game's road traffic side), named <paramref name="name"/> with the id
        /// <paramref name="id"/> (<see cref="IdFor"/> of the name when null).
        /// </summary>
        public static RoadPresetData ToData(CrossSection section, string name, TrafficSide roadSide, string id = null)
        {
            if (section == null) throw new ArgumentNullException(nameof(section));
            CrossSection right = roadSide == TrafficSide.Left ? section.Mirrored() : section;
            var data = new RoadPresetData
            {
                Id = id ?? IdFor(name),
                Name = string.IsNullOrWhiteSpace(name) ? right.Name ?? right.Id : name.Trim(),
                Class = right.Class,
                SpeedLimit = right.SpeedLimit,
                TrackGaugeMm = right.TrackGaugeMm,
                BusStops = right.BusStops,
                Steps = right.IsStairs, // #701
                Link = right.Link, // #1763
                Kerb = Tidy(right.Kerb),
            };

            for (int i = 0; i < right.Lanes.Count; i++)
            {
                LaneSpec lane = right.Lanes[i];
                data.Lanes.Add(new PresetLane(lane.Type, lane.Direction, lane.Width, lane.Surface, lane.Turns,
                    lane.SpeedLimit > 0f ? (int)Math.Round(lane.SpeedLimit * 3.6f) : 0, lane.Vehicles, right.TramForm(i) == TramTrackForm.Gauntlet)); // issues #923, #926, #1280
            }

            if (right.KerbPerSide)
            {
                KerbParking left = Tidy(right.LeftKerb, data.Kerb);
                if (!KerbParking.Alike(left, data.Kerb))
                {
                    data.KerbPerSide = true;
                    data.LeftKerb = left;
                }
            }

            foreach ((RoadSupplement supplement, string word) in LineWords)
            {
                if (RoadSupplements.Has(right, supplement)) data.Supplements.Add(word);
            }

            if (right.NoiseWalls == NoiseWallSides.Both) data.Supplements.Add("noise-walls");
            if ((right.Overhead & OverheadWires.Trolleybus) != 0) data.Overhead.Add("trolleybus");
            if ((right.Overhead & OverheadWires.TramCatenary) != 0) data.Overhead.Add("tram");
            if ((right.Overhead & OverheadWires.RailCatenary) != 0) data.Overhead.Add("rail");
            if ((right.Overhead & OverheadWires.ThirdRail) != 0) data.Overhead.Add("third-rail");
            return data;
        }

        /// <summary>
        /// The preset file for the road: one preset, read back and checked as a
        /// package's would be. Null, with the problems, when the game would refuse it.
        /// </summary>
        public static string ToFile(CrossSection section, string name, TrafficSide roadSide, List<string> problems, string id = null)
        {
            RoadPresetData data = ToData(section, name, roadSide, id);
            string text = RoadPresetFile.Write(new[] { data });
            var roads = new List<RoadPresetData>();
            int before = problems.Count;
            RoadPresetFile.Parse(data.Id, text, roads, new List<RailCrossSection>(), problems);
            if (problems.Count == before && roads.Count == 1)
            {
                RoadPresetLoader.ToCrossSection(roads[0], problems);
            }

            return problems.Count == before ? text : null;
        }

        /// <summary>A charger with no charging bays to serve is not written: the right kerb's (or none) stands for it.</summary>
        static KerbParking Tidy(KerbParking kerb, KerbParking like = default)
        {
            if (kerb.EvCharging == 0) kerb.Charger = like.Charger;
            return kerb;
        }
    }
}
