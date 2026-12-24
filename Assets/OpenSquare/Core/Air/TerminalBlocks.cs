using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>What a block of the inside view stands for: its colour.</summary>
    public enum TerminalBlockKind : byte
    {
        Floor,
        Wall,

        /// <summary>The floor of a gate lounge or bus gate.</summary>
        Gate,
        CheckIn,
        BagDrop,
        Security,
        Passport,
        Reclaim,
        Shops,

        /// <summary>A people mover's track.</summary>
        Track,
    }

    /// <summary>One plain block of the inside of a terminal (<see cref="TerminalBlocks"/>): the middle of its underside, over the ground at <see cref="BaseX"/> and <see cref="BaseZ"/>.</summary>
    public struct TerminalBlock
    {
        public TerminalBlockKind Kind;
        public float X, Z, HeightM, YawDeg;

        /// <summary>Its size, metres: across its yaw, high, and along it.</summary>
        public float Width, High, Depth;

        /// <summary>Where the ground it stands on is measured: a building stands level.</summary>
        public float BaseX, BaseZ;
    }

    /// <summary>
    /// The inside view of an airport's terminal as plain blocks (issue #1450;
    /// docs/AVIATION.md "Inside the terminal"): the floors of the halls and
    /// satellites up to the one shown, low walls round the top one, the
    /// processors (<see cref="TerminalInterior"/>), the piers', walkways' and
    /// people movers' floors with their gates. In the parts' order.
    /// </summary>
    public static class TerminalBlocks
    {
        /// <summary>The most floors there are to show.</summary>
        public const int MaxFloors = 3;

        /// <summary>The height of the walls left standing, metres, and a floor's thickness.</summary>
        public const float WallM = 1.2f, SlabM = 0.25f;

        /// <summary>The length of a pier's or connector's floor pieces, metres: each lies on its own ground.</summary>
        const float PieceM = 20f;

        /// <summary>Whether something on a floor so many metres up is seen with <paramref name="floors"/> floors shown.</summary>
        public static bool Shown(float heightM, int floors) => heightM < floors * TerminalInterior.LevelM - 0.5f;

        /// <summary>Whether the inside view draws an open part itself, in place of its model: the halls, satellites, piers, and connectors above the ground.</summary>
        public static bool Replaces(AirportPart part) =>
            part != null && (AirportTerminals.IsTerminalBuilding(part.Kind) || part.Kind == AirportPartKind.Pier ||
                             (part.Kind == AirportPartKind.Connector && !part.Has(AirportPart.Tunnel)));

        /// <summary>Whether the inside view draws an open part of <paramref name="airport"/> in place of its model: not where the airport has no inside to show, or a pier with no open hall would vanish.</summary>
        public static bool Replaces(Airport airport, AirportPart part) => Replaces(part) && TerminalScene.Exists(airport);

        /// <summary>The blocks of an airport's terminal with its floors shown up to <paramref name="floors"/> (1: the ground floor).</summary>
        public static List<TerminalBlock> Of(TerminalScene scene, int floors)
        {
            var list = new List<TerminalBlock>();
            if (scene == null || floors <= 0) return list;
            foreach (TerminalInterior inside in scene.Interiors) Building(inside, floors, list);
            AirportPlan plan = scene.Airport.Layout.Plan;
            long day = scene.Airport.Today;
            foreach (AirportPart p in plan.Parts)
            {
                if (day != long.MinValue && !p.IsOpenOn(day)) continue;
                if ((p.Kind == AirportPartKind.Pier || p.Kind == AirportPartKind.Connector) && p.Points.Count >= 2 && Replaces(p) && Shown(scene.LineFloorM, floors))
                {
                    Along(p, scene.LineFloorM, list);
                }
                else if (AirportTerminals.IsGate(p.Kind) && scene.Paths.TryGetValue(p.Id, out GatePath path))
                {
                    float h = scene.GateFloorOf(path);
                    if (!Shown(h, floors)) continue;
                    (float w, float d) = p.Kind == AirportPartKind.BusGate ? (24f, 12f) : (12f, 8f);
                    AirportPart in_ = path.Points[path.Points.Count - 1].Area;
                    bool level = in_ != null && AirportTerminals.IsTerminalBuilding(in_.Kind);
                    list.Add(new TerminalBlock
                    {
                        Kind = TerminalBlockKind.Gate, X = p.At.x, Z = p.At.z, HeightM = h, YawDeg = p.HeadingDeg, Width = w, High = 0.08f, Depth = d,
                        BaseX = level ? in_.At.x : p.At.x, BaseZ = level ? in_.At.z : p.At.z,
                    });
                }
            }

            return list;
        }

        static void Building(TerminalInterior inside, int floors, List<TerminalBlock> into)
        {
            AirportPart b = inside.Building;
            int top = Math.Min(inside.Levels, floors) - 1;
            void Block(TerminalBlockKind kind, int level, float across, float ahead, float up, float w, float h, float d)
            {
                (float x, float z) = AirportTerminals.World(b, across, ahead);
                into.Add(new TerminalBlock
                {
                    Kind = kind, X = x, Z = z, HeightM = level * TerminalInterior.LevelM + up, YawDeg = b.HeadingDeg, Width = w, High = h, Depth = d,
                    BaseX = b.At.x, BaseZ = b.At.z,
                });
            }

            float half = inside.Width * 0.5f, deep = inside.Depth * 0.5f;

            // Only the top floor shown can be seen from above; the ones under it need no more than their slab.
            for (int l = 0; l <= top; l++) Block(TerminalBlockKind.Floor, l, 0f, 0f, -SlabM, inside.Width, SlabM, inside.Depth);
            // The door: a gap in the landside wall as wide as the aisle.
            float side = half - TerminalInterior.AisleM * 0.5f;
            foreach (float s in new[] { -1f, 1f })
            {
                Block(TerminalBlockKind.Wall, top, s * half, 0f, 0f, 0.3f, WallM, inside.Depth);
                Block(TerminalBlockKind.Wall, top, s * (half - side * 0.5f), -deep, 0f, side, WallM, 0.3f);
            }

            Block(TerminalBlockKind.Wall, top, 0f, deep, 0f, inside.Width, WallM, 0.3f);
            foreach (InteriorUnit u in inside.Units)
            {
                if (u.Level != top) continue;
                float near = u.Ahead - u.Depth * 0.5f;
                switch (u.Kind)
                {
                    // Desks and drops at the far end of their queue.
                    case AirportPartKind.CheckIn:
                        Block(TerminalBlockKind.CheckIn, top, u.Across, near + u.Depth * 0.85f, 0f, u.Width * 0.8f, u.Height, u.Depth * 0.18f);
                        break;
                    case AirportPartKind.BagDrop:
                        Block(TerminalBlockKind.BagDrop, top, u.Across, near + u.Depth * 0.85f, 0f, u.Width * 0.6f, u.Height, u.Depth * 0.25f);
                        break;
                    // A lane's machine and a booth stand beside the way through.
                    case AirportPartKind.Security:
                        Block(TerminalBlockKind.Security, top, u.Across + u.Width * 0.3f, near + u.Depth * 0.65f, 0f, u.Width * 0.3f, u.Height, u.Depth * 0.6f);
                        break;
                    case AirportPartKind.Passport:
                        Block(TerminalBlockKind.Passport, top, u.Across + u.Width * 0.32f, near + u.Depth * 0.8f, 0f, u.Width * 0.3f, u.Height, u.Depth * 0.25f);
                        break;
                    case AirportPartKind.Reclaim:
                        Block(TerminalBlockKind.Reclaim, top, u.Across, u.Ahead, 0f, u.Width * 0.4f, u.Height, u.Depth * 0.8f);
                        break;
                    default:
                        Block(TerminalBlockKind.Shops, top, u.Across, u.Ahead, 0f, u.Width * 0.95f, u.Height, u.Depth * 0.95f);
                        break;
                }
            }
        }

        /// <summary>A pier's or connector's floor and low sides, piece after piece along its line.</summary>
        static void Along(AirportPart p, float height, List<TerminalBlock> into)
        {
            bool mover = p.Has(AirportPart.PeopleMover);
            float width = p.Kind == AirportPartKind.Pier ? AirportTerminals.PierWidth(p) : 5f;
            for (int i = 0; i + 1 < p.Points.Count; i++)
            {
                (float x0, float z0) = p.Points[i];
                (float x1, float z1) = p.Points[i + 1];
                float dx = x1 - x0, dz = z1 - z0, length = (float)Math.Sqrt(dx * dx + dz * dz);
                if (length < 0.5f) continue;
                dx /= length;
                dz /= length;
                float yaw = (float)(Math.Atan2(dx, dz) * 180 / Math.PI);
                int n = Math.Max(1, (int)Math.Ceiling(length / PieceM));
                float piece = length / n;
                for (int k = 0; k < n; k++)
                {
                    float at = (k + 0.5f) * piece, x = x0 + dx * at, z = z0 + dz * at;
                    void Block(TerminalBlockKind kind, float right, float up, float w, float h) => into.Add(new TerminalBlock
                    {
                        Kind = kind, X = x + dz * right, Z = z - dx * right, HeightM = height + up, YawDeg = yaw, Width = w, High = h, Depth = piece, BaseX = x, BaseZ = z,
                    });

                    Block(mover ? TerminalBlockKind.Track : TerminalBlockKind.Floor, 0f, -SlabM, width, SlabM);
                    foreach (float s in new[] { -0.5f, 0.5f }) Block(TerminalBlockKind.Wall, s * width, 0f, 0.3f, mover ? 0.4f : WallM);
                }
            }
        }

        /// <summary>
        /// Where the car of a people mover above the ground is after so many seconds of the
        /// game's clock: to and fro between its ends at <see cref="TerminalWalkers.RideMps"/>, half a
        /// minute at each. False for a line with no length.
        /// </summary>
        public static bool CarAt(AirportPart line, double seconds, out float x, out float z, out float yawDeg)
        {
            x = z = yawDeg = 0f;
            double length = 0;
            for (int i = 0; i + 1 < line.Points.Count; i++) length += Span(line, i);
            if (length < 1) return false;
            const double stop = 30;
            double ride = length / TerminalWalkers.RideMps, t = seconds % (2 * (ride + stop));
            if (t < 0) t += 2 * (ride + stop);
            double along = t < stop ? 0 : t < stop + ride ? (t - stop) * TerminalWalkers.RideMps : t < 2 * stop + ride ? length : length - (t - 2 * stop - ride) * TerminalWalkers.RideMps;
            for (int i = 0; i + 1 < line.Points.Count; i++)
            {
                double span = Span(line, i);
                if (along > span && i + 2 < line.Points.Count)
                {
                    along -= span;
                    continue;
                }

                (float x0, float z0) = line.Points[i];
                (float x1, float z1) = line.Points[i + 1];
                float s = span > 0 ? (float)Math.Min(1, along / span) : 0f;
                x = x0 + (x1 - x0) * s;
                z = z0 + (z1 - z0) * s;
                yawDeg = (float)(Math.Atan2(x1 - x0, z1 - z0) * 180 / Math.PI);
                return true;
            }

            return false;
        }

        static double Span(AirportPart line, int i)
        {
            double dx = line.Points[i + 1].x - line.Points[i].x, dz = line.Points[i + 1].z - line.Points[i].z;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
