using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenSquare.Core.Setup
{
    /// <summary>What sets each starting town apart (#652), beyond its grid of streets and zones.</summary>
    public enum TownTwist : byte
    {
        /// <summary>Only the town.</summary>
        None,

        /// <summary>The town on both banks of a river, joined by one bridge, and nothing but cars (Congested town).</summary>
        OneBridge,

        /// <summary>The low town flooded by the river the week before the save (After the flood).</summary>
        Flood,

        /// <summary>A double-track main line across the whole map, both ends leaving it, with a halt by the town (Rail town).</summary>
        MainLine,

        /// <summary>The road to the outside without its bridge over the strait: the town on the island, the road on the headland (The island).</summary>
        Island,

        /// <summary>The big works by the town, pulled down the month before the save (Mill town).</summary>
        ClosedWorks,
    }

    /// <summary>
    /// One starting town of the shipped scenarios (#652), as the scripted
    /// builder lays it (<c>-osscenariotown</c>, docs/RULESETS.md "The shipped
    /// scenarios' towns"): the map it is made on, the ruleset, the streets and
    /// zones, and its twist. The builder only reads this; it is data so that
    /// the towns can be tuned in one place, and tested without Unity.
    /// </summary>
    public sealed class ScenarioTownPlan
    {
        /// <summary>The scenario's id in <c>core.scenarios</c>, which names its map, city and picture.</summary>
        public string Id;

        /// <summary>The map's name, as the map list and the save show it.</summary>
        public string MapName;

        /// <summary>Full id of the ruleset the town is built under, the scenario's.</summary>
        public string RulesetId;

        /// <summary>The generated map: its size, metres, and seed.</summary>
        public float Width = 8000f, Length = 8000f;
        public uint Seed;

        /// <summary>The map's layout as <c>-osnewmap</c> takes it after the seed: <c>sides,middle,water,hills,mountains</c> (MAPS.md).</summary>
        public string Layout;

        /// <summary>The residents the town should have when it is saved (the scenario's start).</summary>
        public int Residents;

        /// <summary>Blocks of the main grid, along and across, and their size, metres.</summary>
        public int Columns, Rows;
        public float BlockSize = 110f;

        /// <summary>A second grid of the same size across the river (<see cref="TownTwist.OneBridge"/>), or across the works (<see cref="TownTwist.ClosedWorks"/>): blocks along and across, and their size.</summary>
        public int SecondColumns, SecondRows;
        public float SecondBlockSize = 110f;

        /// <summary>Share of the main grid zoned for dense homes rather than houses, 0 to 1.</summary>
        public double DenseShare = 0.5;

        /// <summary>Whether the town has a secondary school and a fire station as well as the basics (a primary school, a clinic, police).</summary>
        public bool FullServices = true;

        public TownTwist Twist;

        /// <summary>Money the municipality has when the scenario starts, cents.</summary>
        public long MoneyCents;

        /// <summary>The day the builder starts on (the town is built then) and the day it saves on: the scenario's start.</summary>
        public int BuildYear = 2025, BuildMonth = 11, SaveYear = 2026, SaveMonth = 1;

        /// <summary>Days before the save that the twist happens (the flood, the works closing): 0 for none.</summary>
        public int TwistDaysBefore;

        /// <summary>The scenario package's paths for this town.</summary>
        public string MapPath => "maps/" + Id;
        public string CityPath => "cities/" + Id + ".ossave";
        public string PicturePath => "pictures/" + Id + ".png";

        /// <summary>The layout's parts, as <c>MapLayoutSpec.TryParse</c> reads them from the first.</summary>
        public string[] LayoutParts => (Layout ?? string.Empty).Split(',');
    }

    /// <summary>The five starting towns of #652's scenarios, in the order the issue lists them.</summary>
    public static class ScenarioTowns
    {
        /// <summary>The package the towns are written for.</summary>
        public const string PackageId = "core.scenarios";

        public static readonly IReadOnlyList<ScenarioTownPlan> All = new[]
        {
            // 6 000 residents on a car-only grid, on both banks of a river with one bridge between them.
            new ScenarioTownPlan
            {
                Id = "congested-town", MapName = "Congested town", RulesetId = "core.rules/default", Seed = 652_101,
                Layout = "rlsl,land,0.35,40,0", Residents = 6000, Columns = 5, Rows = 5, SecondColumns = 4, SecondRows = 4,
                DenseShare = 0.6, Twist = TownTwist.OneBridge, MoneyCents = 400_000_000,
            },
            // A river valley between two ranges; 4 000 residents, the low town flooded the week before.
            new ScenarioTownPlan
            {
                Id = "after-the-flood", MapName = "After the flood", RulesetId = "core.rules-france/france", Seed = 652_201,
                Layout = "mrmr,land,0.5,30,350", Residents = 4000, Columns = 6, Rows = 5, BlockSize = 100f,
                DenseShare = 0.4, Twist = TownTwist.Flood, TwistDaysBefore = 7, MoneyCents = 250_000_000,
            },
            // A flat plain crossed by a main line; a halt and 300 residents.
            new ScenarioTownPlan
            {
                Id = "rail-town", MapName = "Rail town", RulesetId = "core.rules/default", Seed = 652_301,
                Layout = "llll,land,0.2,6,0", Residents = 300, Columns = 2, Rows = 2, BlockSize = 90f,
                DenseShare = 0, FullServices = false, Twist = TownTwist.MainLine, MoneyCents = 150_000_000,
            },
            // An island; 1 500 residents on it, the road to the outside on the mainland's headland across the strait.
            new ScenarioTownPlan
            {
                Id = "the-island", MapName = "The island", RulesetId = "core.rules-portugal/portugal", Seed = 652_401,
                Layout = "ssss,land,0.35,25,0", Residents = 1500, Columns = 3, Rows = 3, BlockSize = 100f,
                DenseShare = 0.3, FullServices = false, Twist = TownTwist.Island, MoneyCents = 120_000_000,
            },
            // A river town of 8 000 whose big works closed last month.
            new ScenarioTownPlan
            {
                Id = "mill-town", MapName = "Mill town", RulesetId = "core.rules/default", Seed = 652_501,
                Layout = "lrls,land,0.3,50,0", Residents = 8000, Columns = 6, Rows = 6, SecondColumns = 3, SecondRows = 2, SecondBlockSize = 150f,
                DenseShare = 0.6, Twist = TownTwist.ClosedWorks, TwistDaysBefore = 31, MoneyCents = 200_000_000,
            },
        };

        /// <summary>The plan with this id, or null.</summary>
        public static ScenarioTownPlan Find(string id)
        {
            foreach (ScenarioTownPlan p in All)
            {
                if (string.Equals(p.Id, id, StringComparison.Ordinal)) return p;
            }

            return null;
        }

        /// <summary>
        /// A save's <c>core.map</c> chunk with the folder its map was opened
        /// from left out, and everything else (the map's name and
        /// <c>map.json</c> text, its fingerprint, the terraforming and the
        /// changed layers) kept. The builder's folder is a path on the machine
        /// that ran it, which has no place in a shipped package: the scenario
        /// opens the map from its own package, and the save recognises it by
        /// its <c>map.json</c>. A chunk without a map is returned as it is.
        /// </summary>
        public static byte[] WithoutFolder(byte[] mapChunk)
        {
            if (mapChunk == null) throw new ArgumentNullException(nameof(mapChunk));
            using var r = new BinaryReader(new MemoryStream(mapChunk), Encoding.UTF8);
            if (!r.ReadBoolean()) return mapChunk;
            string name = r.ReadString();
            if (r.ReadBoolean()) r.ReadString();
            string description = r.ReadString();
            ulong fingerprint = r.ReadUInt64();
            using var output = new MemoryStream();
            using (var w = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(true);
                w.Write(name);
                w.Write(false);
                w.Write(description);
                w.Write(fingerprint);
                w.Write(r.ReadBytes((int)(r.BaseStream.Length - r.BaseStream.Position)));
            }

            return output.ToArray();
        }
    }
}
