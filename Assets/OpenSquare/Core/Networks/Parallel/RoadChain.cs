using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Networks.Parallel
{
    /// <summary>
    /// The road a drag follows (issues #696, #704): from the stretch first
    /// clicked, the stretches the cursor passes along, carried on through
    /// junctions while the cursor stays with a road that joins the chain,
    /// shortened again when it goes back, and left where the cursor leaves.
    /// Pure and deterministic.
    /// </summary>
    public sealed class RoadChain
    {
        /// <summary>Stretch ends nearer than this are the same junction, metres.</summary>
        const double Joined = 0.5;

        /// <summary>Another road must be this much nearer than the one being followed to be taken, metres.</summary>
        const double Switch = 1.0;

        /// <summary>The cursor this close to the centre line does not change sides, metres.</summary>
        const double SideDeadZone = 1.0;

        /// <summary>Most stretches followed in one go.</summary>
        public const int MaxStretches = 128;

        // Each oriented in the direction of travel, but a single one, which may be travelled either way.
        readonly List<RoadStretch> m_Links = new List<RoadStretch>();
        double m_From, m_To;
        bool m_Right;

        /// <summary>
        /// How far beyond a road's edge a click or the cursor still means it: <see cref="RoadVerge.Reach"/>,
        /// more for what stands further out (a deep service building, #704).
        /// </summary>
        public double Reach = RoadVerge.Reach;

        public bool Active => m_Links.Count > 0;

        public int Count => m_Links.Count;

        /// <summary>Whether the cursor has left the road.</summary>
        public bool OffRoad { get; private set; }

        /// <summary>Where the cursor was last.</summary>
        public PlanarPoint Cursor { get; private set; }

        public void Clear() => m_Links.Clear();

        bool Near(in RoadStretch s, PlanarPoint p) => s.Curve.DistanceTo(p) <= s.HalfWidth + Reach;

        /// <summary>Starts following at a click; false when it is too far from the road.</summary>
        public bool Start(in RoadStretch stretch, PlanarPoint at)
        {
            Clear();
            if (!Near(stretch, at)) return false;
            m_Links.Add(stretch);
            m_From = m_To = stretch.Curve.ClosestT(at);
            m_Right = PlanarPoint.Dot(at - stretch.Curve.Position(m_From), stretch.Curve.Right(m_From)) >= 0.0;
            OffRoad = false;
            Cursor = at;
            return true;
        }

        /// <summary>Follows the cursor; <paramref name="nearest"/> is the road nearest it, if any is near.</summary>
        public void Move(PlanarPoint cursor, RoadStretch? nearest)
        {
            if (!Active) return;
            Cursor = cursor;
            RoadStretch last = m_Links[m_Links.Count - 1];
            if (nearest is RoadStretch n && n.Id != last.Id && Near(n, cursor) &&
                (!Near(last, cursor) || n.Curve.DistanceTo(cursor) + Switch < last.Curve.DistanceTo(cursor)))
            {
                Take(n);
                last = m_Links[m_Links.Count - 1];
            }

            OffRoad = !Near(last, cursor);
            if (OffRoad) return;
            m_To = last.Curve.ClosestT(cursor);
            double side = PlanarPoint.Dot(cursor - last.Curve.Position(m_To), last.Curve.Right(m_To));
            if (Math.Abs(side) >= SideDeadZone) m_Right = side >= 0.0;
        }

        static bool Meets(PlanarPoint a, PlanarPoint b) => PlanarPoint.Distance(a, b) <= Joined;

        void Take(in RoadStretch next)
        {
            // Back onto a stretch already followed: the chain ends there again.
            for (int i = 0; i < m_Links.Count; i++)
            {
                if (m_Links[i].Id != next.Id) continue;
                m_Links.RemoveRange(i + 1, m_Links.Count - i - 1);
                return;
            }

            // Onto one that joins: from the last stretch, or from an earlier junction.
            for (int i = m_Links.Count - 1; i >= 0; i--)
            {
                RoadStretch link = m_Links[i];
                bool forwards = Meets(link.Curve.D, next.Curve.A), backwards = Meets(link.Curve.D, next.Curve.D);
                if (!forwards && !backwards && i == 0 && (Meets(link.Curve.A, next.Curve.A) || Meets(link.Curve.A, next.Curve.D)))
                {
                    // The other way from the first click: turn the first stretch round.
                    link = link.Reversed();
                    m_Links[0] = link;
                    m_From = 1.0 - m_From;
                    m_Right = !m_Right;
                    forwards = Meets(link.Curve.D, next.Curve.A);
                    backwards = !forwards;
                }

                if (!forwards && !backwards) continue;
                if (i + 1 >= MaxStretches) return;
                m_Links.RemoveRange(i + 1, m_Links.Count - i - 1);
                m_Links.Add(forwards ? next : next.Reversed());
                return;
            }
        }

        /// <summary>
        /// The path beside the chain, from the first click to the cursor, each
        /// stretch at the distance <paramref name="distance"/> gives for it and its
        /// side (true for the right of travel). Where the cursor has left the road,
        /// it goes straight on to the cursor when <paramref name="tail"/>. Null where
        /// a bend is too tight to run beside; empty before the cursor has moved.
        /// </summary>
        public List<PlanarCubic> Beside(Func<RoadStretch, bool, double> distance, bool tail = true)
        {
            var path = new List<PlanarCubic>();
            if (!Active) return path;
            for (int i = 0; i < m_Links.Count; i++)
            {
                RoadStretch link = m_Links[i];
                double from = i == 0 ? m_From : 0.0;
                double to = i == m_Links.Count - 1 ? m_To : 1.0;
                bool right = m_Right;
                if (m_Links.Count == 1 && to < from)
                {
                    link = link.Reversed();
                    from = 1.0 - from;
                    to = 1.0 - to;
                    right = !right;
                }

                if (to - from <= 1e-6) continue;
                PlanarCubic piece = link.Curve.Sub(from, to);
                if (piece.Length() < 0.5) continue;
                double offset = distance(link, right);
                List<PlanarCubic> beside = ParallelOffset.Offset(new[] { piece }, right ? offset : -offset);
                if (beside == null) return null;
                RoadVerge.Join(path, beside);
            }

            if (tail && OffRoad && path.Count > 0 && PlanarPoint.Distance(path[path.Count - 1].D, Cursor) > 1.0)
            {
                path.Add(PlanarCubic.Line(path[path.Count - 1].D, Cursor));
            }

            return path;
        }
    }
}
