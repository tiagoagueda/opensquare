using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>One processor drawn in a terminal building (<see cref="TerminalInterior"/>): a desk, a lane, a belt or a block of shops.</summary>
    public readonly struct InteriorUnit
    {
        /// <summary>The module's part it is one of, and its place in it (0 first).</summary>
        public readonly int PartId, Index;
        public readonly AirportPartKind Kind;

        /// <summary>Its middle in the building's frame (<see cref="AirportTerminals.World"/>), metres: across its front, towards its airside front; and its level, 0 the ground.</summary>
        public readonly float Across, Ahead;
        public readonly int Level;

        /// <summary>Its size, metres: across, ahead and high.</summary>
        public readonly float Width, Depth, Height;

        public InteriorUnit(int partId, int index, AirportPartKind kind, float across, float ahead, int level, float width, float depth, float height)
        {
            PartId = partId;
            Index = index;
            Kind = kind;
            Across = across;
            Ahead = ahead;
            Level = level;
            Width = width;
            Depth = depth;
            Height = height;
        }

        public override string ToString() => $"{Kind} {PartId}.{Index} ({Across:0.#}, {Ahead:0.#}) level {Level}";
    }

    /// <summary>
    /// The inside of a terminal building (issue #1450, decision AT1; docs/AVIATION.md
    /// "Inside the terminal"): its processors are counts, so where each stands is
    /// worked out, not placed. Each takes the floor the counts take
    /// (<see cref="AirportTerminals.UnitAreaM2"/>), in rows from the landside
    /// face to the airside one in the order a departing passenger meets them:
    /// check-in and bag drops, security, passport desks, shops, on the top
    /// level, on to the level below when it is full; the reclaim belts on the
    /// ground level from the airside face. A clear aisle runs from face to face
    /// through the middle of every row; in a small hall on one level the belts may
    /// stand left of it and the rest right of it. When the rows do not fit, all of them
    /// are drawn smaller by the same factor, so no processor is left out. Not
    /// saved: the same from the same parts, on every machine.
    /// </summary>
    public sealed class TerminalInterior
    {
        /// <summary>From one level's floor to the next, metres.</summary>
        public const float LevelM = 5f;

        /// <summary>The aisle through the middle of the rows, the gap between two rows, and the clear floor along the faces and ends, metres.</summary>
        public const float AisleM = 6f, RowGapM = 4f, MarginM = 6f;

        /// <summary>The most blocks shops are drawn as; bigger ones past it.</summary>
        public const int MaxShopBlocks = 40;

        /// <summary>The building, its levels, and its footprint, metres.</summary>
        public AirportPart Building { get; private set; }
        public int Levels { get; private set; }
        public float Width { get; private set; }
        public float Depth { get; private set; }

        /// <summary>What the processors' sizes are multiplied by so all of them fit (1: their true size).</summary>
        public float Scale { get; private set; } = 1f;

        /// <summary>The processors, in the order they were laid out: by kind, part and place.</summary>
        public readonly List<InteriorUnit> Units = new List<InteriorUnit>();

        /// <summary>The level departing passengers enter on and leave to the gates from: the top one.</summary>
        public int TopLevel => Levels - 1;

        /// <summary>The kinds in the order a departing passenger meets them.</summary>
        static readonly AirportPartKind[] s_Departing =
        {
            AirportPartKind.CheckIn, AirportPartKind.BagDrop, AirportPartKind.Security, AirportPartKind.Passport, AirportPartKind.Retail,
        };

        /// <summary>The open processors standing in <paramref name="building"/> laid out; null when it is no terminal building.</summary>
        public static TerminalInterior Of(AirportPlan plan, AirportPart building, long day = long.MinValue)
        {
            if (plan == null || building == null || !AirportTerminals.IsTerminalBuilding(building.Kind)) return null;
            (float w, float d) = AirportPartCatalog.Size(building);
            var inside = new TerminalInterior { Building = building, Levels = AirportTerminals.Levels(building), Width = w, Depth = d };
            var modules = new List<AirportPart>();
            foreach (AirportPart p in plan.Parts)
            {
                if (!AirportTerminals.IsModule(p.Kind) || p.Count <= 0 || (day != long.MinValue && !p.IsOpenOn(day))) continue;
                if (AirportTerminals.BuildingOf(plan, p, day) == building) modules.Add(p);
            }

            // Smaller until everything fits: ends, as the rows shrink towards nothing.
            for (int i = 0; i < 60 && !inside.TryLayOut(modules, false) && !(inside.Levels == 1 && inside.TryLayOut(modules, true)); i++) inside.Scale *= 0.92f;
            return inside;
        }

        /// <summary>One unit's footprint of a module, metres (across, ahead), and its height.</summary>
        public static (float w, float d, float h) UnitSize(AirportPart module)
        {
            switch (module.Kind)
            {
                case AirportPartKind.CheckIn:
                case AirportPartKind.BagDrop:
                    return (4f, 8.5f, 1.3f);
                case AirportPartKind.Security: return (12.5f, 16f, 1.6f);
                case AirportPartKind.Passport: return (2.5f, 10f, 2.2f);
                case AirportPartKind.Reclaim: return AirportTerminals.WideBelt(module) ? (20f, 35f, 0.6f) : (16f, 25f, 0.6f);
                case AirportPartKind.Retail:
                {
                    float side = (float)Math.Sqrt(Math.Max(1, module.Count) / (double)UnitsOf(module));
                    return (side, side, 3f);
                }

                default: return (0f, 0f, 0f);
            }
        }

        /// <summary>How many units a module is drawn as: its count; shops a block a 100 m², at most <see cref="MaxShopBlocks"/>.</summary>
        public static int UnitsOf(AirportPart module) =>
            module.Kind == AirportPartKind.Retail ? Math.Max(1, Math.Min(MaxShopBlocks, (module.Count + 99) / 100)) : Math.Max(0, module.Count);

        /// <summary>Lays the rows out at the scale; false when they do not fit. <paramref name="apart"/>: the belts left of the aisle and the departing passengers' rows right of it, as small halls on one level have them.</summary>
        bool TryLayOut(List<AirportPart> modules, bool apart)
        {
            Units.Clear();
            float margin = Math.Min(MarginM, Math.Min(Width, Depth) * 0.15f), gap = RowGapM * Scale;
            // How far each level is filled, from the landside face and from the airside one.
            var landside = new float[Levels];
            var airside = new float[Levels];
            for (int l = 0; l < Levels; l++)
            {
                landside[l] = -Depth * 0.5f + margin;
                airside[l] = Depth * 0.5f - margin;
            }

            int level = TopLevel;   // where the departing passengers' next row goes

            // The belts first: on the ground level, from the airside face inwards; on the next level when it is full.
            if (!Rows(AirportPartKind.Reclaim, modules, 0, 1, true)) return false;
            if (apart) airside[0] = Depth * 0.5f - margin;
            foreach (AirportPartKind kind in s_Departing)
            {
                if (!Rows(kind, modules, level, -1, false)) return false;
            }

            return true;

            bool Rows(AirportPartKind kind, List<AirportPart> from, int start, int step, bool fromAirside)
            {
                int l = start;
                float half = Width * 0.5f - margin, aisle = Math.Min(AisleM, Width * 0.2f) * 0.5f;
                // A side the rows keep off counts as full.
                float right0 = apart && fromAirside ? float.PositiveInfinity : aisle, left0 = apart && !fromAirside ? float.PositiveInfinity : aisle;
                float right = right0, left = left0, rowAt = 0f, rowDepth = 0f;
                foreach (AirportPart m in from)
                {
                    if (m.Kind != kind) continue;
                    (float w, float d, float h) = UnitSize(m);
                    w *= Scale;
                    d *= Scale;
                    if (w > half - aisle) return false;
                    int n = UnitsOf(m);
                    for (int i = 0; i < n; i++)
                    {
                        // Out from the aisle, the shorter side first (the right one when even).
                        bool toRight = right <= left;
                        if (rowDepth < d - 1e-3f || Math.Min(right, left) + w > half + 1e-3f)
                        {
                            // A new row, on the next level when this one is full.
                            while (airside[l] - landside[l] < d + gap)
                            {
                                l += step;
                                if (l < 0 || l >= Levels) return false;
                            }

                            if (!fromAirside) level = l;
                            rowDepth = d;
                            rowAt = fromAirside ? airside[l] - gap - d * 0.5f : landside[l] + gap + d * 0.5f;
                            if (fromAirside) airside[l] -= d + gap;
                            else landside[l] += d + gap;
                            right = right0;
                            left = left0;
                            toRight = right <= left;
                        }

                        float across = toRight ? right + w * 0.5f : -(left + w * 0.5f);
                        if (toRight) right += w;
                        else left += w;
                        Units.Add(new InteriorUnit(m.Id, i, kind, across, rowAt, l, w * 0.94f, d, h));
                    }
                }

                return true;
            }
        }
    }
}
