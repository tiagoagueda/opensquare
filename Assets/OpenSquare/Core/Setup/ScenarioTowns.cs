using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;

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

        /// <summary>The town on one bank, its streets facing the river (River town).</summary>
        Riverside,
    }

    /// <summary>What one block of a starting town's grid is for (<see cref="ScenarioTowns.Blocks"/>).</summary>
    public enum TownBlock : byte
    {
        /// <summary>Houses: the ruleset's least dense homes.</summary>
        Houses,

        /// <summary>Dense homes: the ruleset's densest homes.</summary>
        Dense,

        /// <summary>A service building (a school, the clinic, police, fire), kept free of zones.</summary>
        Service,

        /// <summary>The town centre: the mixed zone, else shops.</summary>
        Centre,

        /// <summary>Shops and offices beside the centre.</summary>
        Shops,

        /// <summary>Workshops in a far corner: the cleanest industry.</summary>
        Workshops,

        /// <summary>The big works (<see cref="TownTwist.ClosedWorks"/>): the dirtiest industry.</summary>
        Works,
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

        /// <summary>
        /// Share of each grid's home blocks (those not taken by services, the
        /// centre, shops or workshops) zoned for dense homes rather than
        /// houses, 0 to 1: the blocks nearest the grid's middle
        /// (<see cref="ScenarioTowns.Blocks"/>).
        /// </summary>
        public double DenseShare = 0.5;

        /// <summary>Whether the town has a secondary school and a fire station as well as the basics (a primary school, a clinic, police).</summary>
        public bool FullServices = true;

        /// <summary>Whether the town has a police station: not one whose scenario opens the police later (River town).</summary>
        public bool Police = true;

        /// <summary>The service buildings the town gets, each on a block of its own by the main grid's middle.</summary>
        public int ServiceCount => (FullServices ? 5 : 3) - (Police ? 0 : 1);

        public TownTwist Twist;

        /// <summary>Money the municipality has when the scenario starts, cents.</summary>
        public long MoneyCents;

        /// <summary>
        /// The day the builder starts on (the town is built then) and the day
        /// it saves on: the scenario's start. A month between them lets the
        /// town settle (people find work, some move away) at a cost of 37 200
        /// ticks at the scenarios' pace (<see cref="ScenarioTowns.Pace"/>).
        /// </summary>
        public int BuildYear = 2025, BuildMonth = 12, SaveYear = 2026, SaveMonth = 1;

        /// <summary>Days before the save that the twist happens (the flood, the works closing): 0 for none.</summary>
        public int TwistDaysBefore;

        /// <summary>The scenario package's paths for this town.</summary>
        public string MapPath => "maps/" + Id;
        public string CityPath => "cities/" + Id + ".ossave";
        public string PicturePath => "pictures/" + Id + ".png";

        /// <summary>The layout's parts, as <c>MapLayoutSpec.TryParse</c> reads them from the first.</summary>
        public string[] LayoutParts => (Layout ?? string.Empty).Split(',');
    }

    /// <summary>The starting towns of the shipped scenarios: the five of #652, in the order the issue lists them, and River town's village (#1793).</summary>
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
                Layout = "rlsl,land,0.35,40,0", Residents = 6000, Columns = 7, Rows = 6, SecondColumns = 6, SecondRows = 5,
                DenseShare = 0.9, Twist = TownTwist.OneBridge, MoneyCents = 400_000_000,
            },
            // A river valley between two ranges; 4 000 residents, the low town flooded the week before. Built in April 2026,
            // after France's municipal elections of March: the player has a whole term to rebuild it (#1793).
            new ScenarioTownPlan
            {
                Id = "after-the-flood", MapName = "After the flood", RulesetId = "core.rules-france/france", Seed = 652_201,
                Layout = "mrmr,land,0.5,30,350", Residents = 4000, Columns = 11, Rows = 9, BlockSize = 100f,
                DenseShare = 0.9, Twist = TownTwist.Flood, TwistDaysBefore = 7, MoneyCents = 250_000_000,
                BuildYear = 2026, BuildMonth = 4, SaveYear = 2026, SaveMonth = 5,
            },
            // A flat plain crossed by a main line; a halt and 300 residents.
            new ScenarioTownPlan
            {
                Id = "rail-town", MapName = "Rail town", RulesetId = "core.rules/default", Seed = 652_301,
                Layout = "llll,land,0.2,6,0", Residents = 300, Columns = 5, Rows = 4, BlockSize = 90f,
                DenseShare = 0, FullServices = false, Twist = TownTwist.MainLine, MoneyCents = 150_000_000,
            },
            // An island; 1 500 residents on it, the road to the outside on the mainland's headland across the strait.
            new ScenarioTownPlan
            {
                Id = "the-island", MapName = "The island", RulesetId = "core.rules-portugal/portugal", Seed = 652_401,
                Layout = "ssss,land,0.35,25,0", Residents = 1500, Columns = 8, Rows = 7, BlockSize = 100f,
                DenseShare = 0.9, FullServices = false, Twist = TownTwist.Island, MoneyCents = 120_000_000,
            },
            // A river town of 8 000 whose big works closed last month. Its valley held 5 000 on 16 December 2026, when steep
            // plots stayed empty; with split-level homes on hillsides up to 60 % (#1170) the plan is 8 000 again. If a rebuild
            // falls more than 15 % short, the plan (and mill-town.lua's "eight thousand") is cut to what it reached. On 21
            // December 2026 it held 8 035, once its grid was kept off the river's bend (ClearOfWater).
            new ScenarioTownPlan
            {
                Id = "mill-town", MapName = "Mill town", RulesetId = "core.rules/default", Seed = 652_501,
                Layout = "lrls,land,0.3,50,0", Residents = 8000, Columns = 10, Rows = 9, SecondColumns = 3, SecondRows = 2, SecondBlockSize = 150f,
                DenseShare = 0.9, Twist = TownTwist.ClosedWorks, TwistDaysBefore = 31, MoneyCents = 200_000_000,
            },
            // A village of 300 on the bank of a river that crosses the map. No police station: the scenario opens the police at 2 500 residents.
            new ScenarioTownPlan
            {
                Id = "river-town", MapName = "River town", RulesetId = "core.rules-portugal/portugal", Seed = 652_601,
                Layout = "rlrl,land,0.35,30,0", Residents = 300, Columns = 5, Rows = 4, BlockSize = 90f,
                DenseShare = 0, FullServices = false, Police = false, Twist = TownTwist.Riverside, MoneyCents = 200_000_000,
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

        /// <summary>The pace the towns are built and run at: the scenarios' own ("quarter" in every one), three times fewer ticks a day than a new game's month an hour.</summary>
        public const CalendarPace Pace = CalendarPace.QuarterPerHour;

        /// <summary>Where the service blocks go, from the main grid's middle block, in the order the services take them.</summary>
        static readonly (int dc, int dr)[] ServiceSpots = { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1) };

        /// <summary>
        /// What each block of a grid is for, indexed [column, row]: on the main
        /// grid a block for each service by the middle, the middle itself the
        /// centre, shops beside it, workshops in a far corner; the home blocks
        /// left are dense nearest the middle (<see cref="ScenarioTownPlan.DenseShare"/>
        /// of them) and houses round the edge. The works' grid
        /// (<see cref="TownTwist.ClosedWorks"/>) is all works. Empty when the
        /// plan has no such grid.
        /// </summary>
        public static TownBlock[,] Blocks(ScenarioTownPlan plan, bool main)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            int columns = main ? plan.Columns : plan.SecondColumns, rows = main ? plan.Rows : plan.SecondRows;
            var blocks = new TownBlock[Math.Max(0, columns), Math.Max(0, rows)];
            if (columns <= 0 || rows <= 0) return blocks;
            if (!main && plan.Twist == TownTwist.ClosedWorks)
            {
                for (int c = 0; c < columns; c++)
                for (int r = 0; r < rows; r++) blocks[c, r] = TownBlock.Works;
                return blocks;
            }

            int mc = columns / 2, mr = rows / 2;
            bool Free(int c, int r) => c >= 0 && r >= 0 && c < columns && r < rows && blocks[c, r] == TownBlock.Houses;
            if (main)
            {
                int services = 0;
                foreach ((int dc, int dr) in ServiceSpots)
                {
                    if (services == plan.ServiceCount) break;
                    if (!Free(mc + dc, mr + dr)) continue;
                    blocks[mc + dc, mr + dr] = TownBlock.Service;
                    services++;
                }
            }

            if (Free(mc, mr)) blocks[mc, mr] = TownBlock.Centre;
            if (Free(mc + 1, mr + 1)) blocks[mc + 1, mr + 1] = TownBlock.Shops;
            if (columns >= 3 && Free(columns - 1, 0)) blocks[columns - 1, 0] = TownBlock.Workshops;

            // The home blocks, nearest the middle first: the first DenseShare of them dense.
            var homes = new List<(double ring, double distance, int c, int r)>();
            for (int c = 0; c < columns; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    if (blocks[c, r] != TownBlock.Houses) continue;
                    double u = Math.Abs(c - mc) / Math.Max(1.0, columns / 2.0), v = Math.Abs(r - mr) / Math.Max(1.0, rows / 2.0);
                    homes.Add((Math.Max(u, v), u * u + v * v, c, r));
                }
            }

            homes.Sort((a, b) => a.ring != b.ring ? a.ring.CompareTo(b.ring)
                : a.distance != b.distance ? a.distance.CompareTo(b.distance)
                : a.c != b.c ? a.c.CompareTo(b.c) : a.r.CompareTo(b.r));
            int dense = (int)Math.Round(Math.Clamp(plan.DenseShare, 0.0, 1.0) * homes.Count, MidpointRounding.AwayFromZero);
            for (int i = 0; i < dense; i++) blocks[homes[i].c, homes[i].r] = TownBlock.Dense;
            return blocks;
        }

        /// <summary>How many blocks of a kind the town has, both grids.</summary>
        public static int Count(ScenarioTownPlan plan, TownBlock kind)
        {
            int n = 0;
            foreach (bool main in new[] { true, false })
            {
                foreach (TownBlock b in Blocks(plan, main))
                {
                    if (b == kind) n++;
                }
            }

            return n;
        }

        /// <summary>
        /// Residents a 100 m block of each kind holds once every building on
        /// it is finished and filled, under a ruleset: a low estimate, for it
        /// only has to show that the zoned town can hold its plan (the builder
        /// puts buildings up from the middle out and stops when the plan is
        /// reached, <see cref="NextBatch"/>). Measured on the towns built on 16
        /// December 2026 with every plot built (about 2.1 residents a home):
        /// the default ruleset's apartment blocks held 110 to 150 a block
        /// (Mill town 3 467 in 26 dense blocks of 110 m, some lost to the
        /// ground; Congested town 3 809 in 21); France's UB and Portugal's
        /// habitacional grow mostly one-home terraces and houses, 55 to 60
        /// and 35 to 40 a block (After the flood 1 950 in 27 UB blocks and
        /// 7 of houses; The island 555 in 11 and 3); houses 25 to 40. Since
        /// then (issue #1170) dense zones grow denser buildings (a 100 m row:
        /// default apartments about 69 homes from 45, France's UB 31 from 16,
        /// Portugal's habitacional 28 from 16) and hillside homes their
        /// lower-ground floors, so these stay well under what the towns hold;
        /// they are raised only from a rebuild's own counts.
        /// </summary>
        public static int BlockResidents(string rulesetId, TownBlock kind)
        {
            bool france = rulesetId != null && rulesetId.StartsWith("core.rules-france/", StringComparison.Ordinal);
            bool portugal = rulesetId != null && rulesetId.StartsWith("core.rules-portugal/", StringComparison.Ordinal);
            return kind switch
            {
                TownBlock.Houses => france ? 35 : portugal ? 30 : 25,
                TownBlock.Dense => france ? 55 : portugal ? 35 : 110,
                TownBlock.Centre => 50,
                TownBlock.Shops => france ? 0 : 10,
                _ => 0,
            };
        }

        /// <summary>The residents the zoned town holds with every plot built and filled, by <see cref="BlockResidents"/>, blocks scaled by their size.</summary>
        public static double Capacity(ScenarioTownPlan plan)
        {
            double total = 0;
            foreach (bool main in new[] { true, false })
            {
                double scale = (main ? plan.BlockSize : plan.SecondBlockSize) / 100.0;
                foreach (TownBlock b in Blocks(plan, main)) total += BlockResidents(plan.RulesetId, b) * scale;
            }

            return total;
        }

        /// <summary>The share over the plan the builder fills to: a settling town loses a few residents in its first month (7 % over two in the first runs).</summary>
        public const double FillHeadroom = 1.04;

        /// <summary>The residents the builder fills the town to before it runs the month to the save.</summary>
        public static int FillTarget(ScenarioTownPlan plan) => (int)Math.Ceiling(plan.Residents * FillHeadroom);

        /// <summary>Plots the builder puts up before it first counts people, and the fewest and most it puts up at once after that.</summary>
        public const int FirstBatch = 24, MinBatch = 4, MaxBatch = 80;

        /// <summary>Metres between the points <see cref="ClearOfWater"/> tries on a grid, and between its moves.</summary>
        public const float ClearStep = 20f;

        /// <summary>
        /// How far to move a town's grids, metres along x and z, so that no
        /// ground within <paramref name="margin"/> of them is wet
        /// (<paramref name="wet"/>: water, or off the map). A street that
        /// crosses water is refused whole, so a grid that reaches into a bend
        /// of a river loses every street through it and the blocks they close
        /// (issue #1170: Mill town's corner did, and half its grid stayed
        /// empty). The grids are tried every <see cref="ClearStep"/> metres
        /// over their rectangles grown by the margin; while some point is wet
        /// they move a step away from the wet points (each pulls towards its
        /// grid's middle), together.
        /// (0, 0) when they are dry where they are; null when they are not
        /// within <paramref name="most"/> metres.
        /// </summary>
        public static (float dx, float dz)? ClearOfWater(IReadOnlyList<StreetGrid> grids, Func<float, float, bool> wet, float margin, float most)
        {
            if (grids == null || grids.Count == 0 || wet == null) return (0f, 0f);
            float dx = 0f, dz = 0f;
            int steps = (int)Math.Ceiling(Math.Max(0f, most) / ClearStep) * 2 + 1;
            for (int step = 0; step < steps; step++)
            {
                // Away: from each wet point towards the middle of its grid, summed.
                double awayX = 0, awayZ = 0;
                int n = 0;
                foreach (StreetGrid g in grids)
                {
                    float ux = (float)Math.Cos(g.Angle), uz = (float)Math.Sin(g.Angle);
                    float halfW = g.Width * 0.5f + margin, halfD = g.Depth * 0.5f + margin;
                    for (float u = -halfW; u <= halfW + 0.01f; u += ClearStep)
                    {
                        for (float v = -halfD; v <= halfD + 0.01f; v += ClearStep)
                        {
                            float ou = ux * u - uz * v, ov = uz * u + ux * v;
                            if (!wet(g.CentreX + dx + ou, g.CentreZ + dz + ov)) continue;
                            awayX -= ou;
                            awayZ -= ov;
                            n++;
                        }
                    }
                }

                if (n == 0) return (dx, dz);
                double length = Math.Sqrt(awayX * awayX + awayZ * awayZ);
                if (length < 1e-3) return null;
                dx += (float)(awayX / length * ClearStep);
                dz += (float)(awayZ / length * ClearStep);
                if (Math.Sqrt(dx * dx + dz * dz) > most) return null;
            }

            return null;
        }

        /// <summary>
        /// How many more plots to build and fill, nearest the middle first,
        /// for a town that has <paramref name="residents"/> in the
        /// <paramref name="placed"/> plots built so far: none once it reaches
        /// <paramref name="target"/> or no plot is left, else what the people
        /// a plot has held so far say is three quarters of the way there
        /// (so the last batch overshoots little), within
        /// <see cref="MinBatch"/> and <see cref="MaxBatch"/>.
        /// </summary>
        public static int NextBatch(int target, int residents, int placed, int left)
        {
            if (left <= 0 || residents >= target) return 0;
            if (placed <= 0 || residents <= 0) return Math.Min(left, FirstBatch);
            double perPlot = residents / (double)placed;
            double wanted = Math.Ceiling((target - residents) / perPlot * 0.75);
            return Math.Min(left, (int)Math.Clamp(wanted, MinBatch, MaxBatch));
        }

        /// <summary>Whether a town's residents are more than 15 % off its plan.</summary>
        public static bool OffPlan(int residents, int planned) => residents * 100L < planned * 85L || residents * 100L > planned * 115L;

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

    /// <summary>
    /// The builder's clocks (#652): a run of <c>-osscenariotown</c> gives up
    /// after <see cref="LimitSeconds"/> of real time, and a run to a day
    /// gives up when the calendar has not moved for <see cref="StallSeconds"/>
    /// of real time while the game was meant to run. Both end the run with
    /// exit code 2 and a line in the log instead of a player left waiting.
    /// </summary>
    public sealed class ScenarioTownWatch
    {
        /// <summary>Most minutes a town may take, unless <c>-osscenariotownminutes</c> says otherwise: about three times what the biggest town should take.</summary>
        public const double DefaultLimitMinutes = 90;

        /// <summary>Real seconds without the calendar moving, while running, that count as stuck.</summary>
        public const double DefaultStallSeconds = 180;

        public readonly double StartedSeconds, LimitSeconds, StallSeconds;

        double m_LastMove = double.NaN;
        long m_LastCalendar;

        public ScenarioTownWatch(double startedSeconds, double limitMinutes = DefaultLimitMinutes, double stallSeconds = DefaultStallSeconds)
        {
            StartedSeconds = startedSeconds;
            LimitSeconds = (limitMinutes > 0 ? limitMinutes : DefaultLimitMinutes) * 60.0;
            StallSeconds = stallSeconds;
        }

        /// <summary>The limit in minutes from the switch's value: a positive number, else the default.</summary>
        public static double LimitMinutes(string value) =>
            double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double m) && m > 0
                ? m : DefaultLimitMinutes;

        /// <summary>Real minutes since the run began.</summary>
        public double Minutes(double nowSeconds) => (nowSeconds - StartedSeconds) / 60.0;

        /// <summary>Whether the run has had all its time.</summary>
        public bool OverTime(double nowSeconds) => nowSeconds - StartedSeconds > LimitSeconds;

        /// <summary>Starts watching the calendar afresh (a new run to a day).</summary>
        public void Restart() => m_LastMove = double.NaN;

        /// <summary>
        /// Whether the calendar, now at <paramref name="calendarMs"/>, has not
        /// moved for <see cref="StallSeconds"/> of real time. Time while the
        /// game is <paramref name="paused"/> does not count.
        /// </summary>
        public bool Stalled(double nowSeconds, long calendarMs, bool paused)
        {
            if (double.IsNaN(m_LastMove) || calendarMs != m_LastCalendar || paused)
            {
                m_LastMove = nowSeconds;
                m_LastCalendar = calendarMs;
                return false;
            }

            return nowSeconds - m_LastMove > StallSeconds;
        }
    }
}
