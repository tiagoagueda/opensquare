using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Core.Rail
{
    /// <summary>What stands along a vacuum tube besides its pylons (#1179).</summary>
    public enum TubePartKind : byte
    {
        /// <summary>A small building beside the line, joined to the tube by a pipe: it keeps the tube's low pressure.</summary>
        PumpStation,

        /// <summary>An airlock door in the tube with a stair (on pylons) or a ladder (on the plinth) down to the ground.</summary>
        EmergencyExit,
    }

    /// <summary>One part along a stretch of tube: what it is, how far along, and on which side.</summary>
    public struct TubePart
    {
        public TubePartKind Kind;

        /// <summary>Metres along the stretch from its start, on the ground plane.</summary>
        public float Along;

        /// <summary>+1 to the right of the line, -1 to its left.</summary>
        public int Side;
    }

    /// <summary>What carries a tube at a point: pylons in the air, a low plinth near the ground, nothing below it (a tunnel).</summary>
    public enum TubeBed : byte
    {
        Pylon,
        Plinth,
        Below,
    }

    /// <summary>One pylon: its foot (below the ground, on its footing) and the underside of its cross-head, absolute heights.</summary>
    public struct TubePylon
    {
        public float Bottom;
        public float Top;

        /// <summary>True when there is room under the cross-head for a column; false where the tube is too low and lies on its plinth.</summary>
        public bool Stands;

        /// <summary>The column's height, footing to cross-head.</summary>
        public float Height => Top - Bottom;
    }

    /// <summary>
    /// Where the parts of a vacuum-tube line stand (#1179), Unity-free: the
    /// road mesh only draws what this lays out. The tube is built elevated by
    /// default (the track tool starts at <see cref="ToolElevation"/>): twin
    /// tubes on shared pylons about every <see cref="PylonSpacing"/> metres,
    /// each pylon as tall as the ground under it asks while the tube keeps its
    /// grade. Near the ground the tubes lie on a low plinth; below it (a
    /// tunnel) nothing is drawn under them. Along the line, vacuum pump
    /// stations about every <see cref="PumpEvery"/> metres and emergency
    /// exits about every <see cref="ExitEvery"/>, never within
    /// <see cref="EndClearance"/> of a stretch's ends, where its junctions
    /// and stations are. Nothing here is placed by the player or saved: the
    /// parts are paid for in the tube's price a metre.
    /// </summary>
    public static class TubeLineParts
    {
        /// <summary>Pylons about this far apart along a stretch with no bridge spans, metres (between 25 and 30 m on long stretches).</summary>
        public const float PylonSpacing = 27.5f;

        /// <summary>A pump station about this far apart along the line, metres.</summary>
        public const float PumpEvery = 4000f;

        /// <summary>An emergency exit about this far apart along the line, metres.</summary>
        public const float ExitEvery = 1000f;

        /// <summary>No pump or exit within this many metres of a stretch's ends: its junctions and stations.</summary>
        public const float EndClearance = 40f;

        /// <summary>The cross-head's depth under the tubes' saddles, metres.</summary>
        public const float CrossHeadDepth = 1.2f;

        /// <summary>The least clear height under a cross-head for a column, metres; lower, the tube lies on its plinth.</summary>
        public const float MinColumn = 1.0f;

        /// <summary>A column's footing, this far below the ground, metres.</summary>
        public const float Footing = 0.5f;

        /// <summary>How far the tube's formation may sit below the ground and still lie on a plinth (a shallow cutting), metres.</summary>
        public const float PlinthBelow = 0.5f;

        /// <summary>Where the track tool starts a vacuum tube, metres above the ground: above the 6 m from which track is carried on a viaduct.</summary>
        public const float ToolElevation = 7f;

        /// <summary>Where the exits' lines lie between the pumps' (half an exit apart), so the two never meet.</summary>
        const float ExitOffset = ExitEvery * 0.5f;

        // ------------------------------------------------------------------ pylons

        /// <summary>How many pylons stand along a stretch of this length with no bridge spans: evenly, about <see cref="PylonSpacing"/> apart.</summary>
        public static int PylonCount(float length) => length <= 0f ? 0 : Math.Max(1, (int)Math.Round(length / PylonSpacing));

        /// <summary>
        /// The <paramref name="i"/>th of <paramref name="count"/> pylons, metres
        /// along: half a step in from each end, so where two stretches meet their
        /// last and first pylons stand about a step apart, never side by side.
        /// </summary>
        public static float PylonAlong(int i, int count, float length) => count <= 0 ? 0f : length * (i + 0.5f) / count;

        /// <summary>Every pylon along a stretch with no bridge spans, metres along.</summary>
        public static List<float> Pylons(float length)
        {
            int count = PylonCount(length);
            var list = new List<float>(count);
            for (int i = 0; i < count; i++) list.Add(PylonAlong(i, count, length));
            return list;
        }

        /// <summary>
        /// The pylons of a stretch on bridge spans: one where each plain span
        /// (<see cref="BridgeType.Viaduct"/>) starts or ends, where the bridge
        /// designer leaves room for a pier (it keeps them off the roads and water
        /// below), except where it meets a span of another type, whose own pier
        /// stands there. Metres along, in order, each once.
        /// </summary>
        public static List<float> SpanPylons(IReadOnlyList<BridgeSpan> spans)
        {
            var list = new List<float>();
            if (spans == null) return list;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i].Type != BridgeType.Viaduct) continue;
                foreach (float end in new[] { spans[i].From, spans[i].To })
                {
                    if (TouchesCarried(spans, end)) continue;
                    if (list.Count > 0 && Math.Abs(list[list.Count - 1] - end) < 0.01f) continue;
                    list.Add(end);
                }
            }

            list.Sort();
            return list;
        }

        static bool TouchesCarried(IReadOnlyList<BridgeSpan> spans, float at)
        {
            foreach (BridgeSpan s in spans)
            {
                if (s.Type != BridgeType.Viaduct && (Math.Abs(s.From - at) < 0.01f || Math.Abs(s.To - at) < 0.01f)) return true;
            }

            return false;
        }

        /// <summary>
        /// What carries the tube where its formation (the level its saddles
        /// stand on) is <paramref name="formation"/> over ground at
        /// <paramref name="ground"/>: pylons where there is room for a cross-head
        /// and a column, a plinth near the ground, nothing below it.
        /// </summary>
        public static TubeBed BedAt(float formation, float ground)
        {
            float clear = formation - ground;
            if (clear >= CrossHeadDepth + MinColumn) return TubeBed.Pylon;
            return clear >= -PlinthBelow ? TubeBed.Plinth : TubeBed.Below;
        }

        /// <summary>
        /// A pylon under a tube whose formation is at <paramref name="formation"/>,
        /// standing on ground at <paramref name="ground"/>: from its footing to
        /// the cross-head's underside. On tilted ground each pylon reaches its own
        /// ground, so they grow and shrink while the tube keeps its grade.
        /// </summary>
        public static TubePylon Pylon(float formation, float ground)
        {
            float top = formation - CrossHeadDepth;
            return new TubePylon { Bottom = ground - Footing, Top = top, Stands = top - ground >= MinColumn };
        }

        // ------------------------------------------------------------------ pumps and exits

        /// <summary>
        /// The pump stations and emergency exits along a stretch of tube
        /// <paramref name="path"/> (points in order; x and z on the ground, y
        /// the height), in order along it. They stand where the stretch crosses
        /// fixed lines across the map, <see cref="PumpEvery"/> and
        /// <see cref="ExitEvery"/> apart (the exits' half-way between), across
        /// whichever map axis the stretch runs more along: so their spacing goes
        /// on from one stretch to the next with no counting along the line, and
        /// every redraw puts them in the same place. A straight line gets them
        /// between once and 1.4 times those distances apart. None within
        /// <paramref name="clearOfEnds"/> of either end (its junctions and stations).
        /// </summary>
        public static List<TubePart> Parts(IReadOnlyList<Vector3> path, float clearOfEnds = EndClearance)
        {
            var parts = new List<TubePart>();
            if (path == null || path.Count < 2) return parts;
            Vector3 span = path[path.Count - 1] - path[0];
            bool acrossX = Math.Abs(span.X) >= Math.Abs(span.Z);
            float total = 0f;
            for (int k = 1; k < path.Count; k++) total += Flat(path[k] - path[k - 1]);

            Collect(path, acrossX, PumpEvery, 0f, TubePartKind.PumpStation, parts);
            Collect(path, acrossX, ExitEvery, ExitOffset, TubePartKind.EmergencyExit, parts);
            parts.RemoveAll(p => p.Along < clearOfEnds || p.Along > total - clearOfEnds);
            parts.Sort((a, b) => a.Along != b.Along ? a.Along.CompareTo(b.Along) : a.Kind.CompareTo(b.Kind));
            return parts;
        }

        static void Collect(IReadOnlyList<Vector3> path, bool acrossX, float every, float offset, TubePartKind kind, List<TubePart> into)
        {
            float along = 0f;
            for (int k = 1; k < path.Count; k++)
            {
                Vector3 a = path[k - 1], b = path[k];
                float run = Flat(b - a);
                double ca = acrossX ? a.X : a.Z, cb = acrossX ? b.X : b.Z;
                long ka = (long)Math.Floor((ca - offset) / every), kb = (long)Math.Floor((cb - offset) / every);
                if (ka != kb && run > 0f)
                {
                    // Every line between the two ends (sorted along the stretch afterwards).
                    for (long line = Math.Min(ka, kb) + 1; line <= Math.Max(ka, kb); line++)
                    {
                        double at = line * (double)every + offset;
                        float f = (float)((at - ca) / (cb - ca));
                        into.Add(new TubePart { Kind = kind, Along = along + run * f, Side = (line & 1) == 0 ? 1 : -1 });
                    }
                }

                along += run;
            }
        }

        static float Flat(Vector3 d) => (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);

        // ------------------------------------------------------------------ the track tool

        /// <summary>
        /// What the track tool's slope mode and height become when the player
        /// takes up another preset. Taking up a vacuum tube from other track
        /// starts it elevated, <see cref="ToolElevation"/> up (a viaduct: roads
        /// pass under and the ground stays free), keeping a slope mode that
        /// already elevates; the player can still lower it to the ground or into
        /// a tunnel. In tunnel mode it keeps the height too (#1763), or the first
        /// tunnel drawn would be a viaduct. Leaving the tube for other track gives back
        /// the mode and height from before it (<paramref name="before"/>). Any
        /// other change keeps them.
        /// </summary>
        public static (RoadVerticalMode mode, float elevation) ToolOnPick(bool wasTube, bool isTube, RoadVerticalMode mode, float elevation,
            (RoadVerticalMode mode, float elevation) before)
        {
            if (isTube && !wasTube && mode.Tunnels()) return (mode, elevation);
            if (isTube && !wasTube) return (mode.Elevates() ? mode : RoadVerticalMode.ConstantSlopeElevated, ToolElevation);
            if (wasTube && !isTube) return before;
            return (mode, elevation);
        }
    }
}
