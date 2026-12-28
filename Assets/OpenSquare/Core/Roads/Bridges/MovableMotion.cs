using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// A span that opens, as its pieces are placed (#1765): metres in the span's own frame, X to the right of the road, Y up from
    /// the road's surface and Z along the road from the span's start.
    /// </summary>
    public readonly struct MovableFrame
    {
        public readonly BridgeForm Form;
        public readonly float Length, HalfWidth;

        /// <summary>The deck's depth, metres.</summary>
        public readonly float Depth;

        /// <summary>For a tilting bridge: how far the middle of the road lies right (or, below zero, left) of the line between its ends.</summary>
        public readonly float Bow;

        public MovableFrame(BridgeForm form, float length, float halfWidth, float depth, float bow = 0f)
        {
            Form = form;
            Length = length;
            HalfWidth = halfWidth;
            Depth = depth;
            Bow = bow;
        }
    }

    /// <summary>Where a piece of a span that opens is now: turned about a point, then moved. Degrees; at most one of the turns is not 0.</summary>
    public readonly struct MovablePose
    {
        public readonly Vector3 Pivot, Shift;

        /// <summary>Its far end up, to the right, and its right side up.</summary>
        public readonly float Pitch, Yaw, Roll;

        public MovablePose(Vector3 pivot, Vector3 shift, float pitch = 0f, float yaw = 0f, float roll = 0f)
        {
            Pivot = pivot;
            Shift = shift;
            Pitch = pitch;
            Yaw = yaw;
            Roll = roll;
        }

        public static MovablePose Still => new MovablePose(Vector3.Zero, Vector3.Zero);

        /// <summary>A direction of the piece as it lies shut, turned as the piece is.</summary>
        public Vector3 Turn(Vector3 v)
        {
            (float s, float c) = Of(Pitch);
            v = new Vector3(v.X, v.Y * c + v.Z * s, v.Z * c - v.Y * s);
            (s, c) = Of(Yaw);
            v = new Vector3(v.X * c + v.Z * s, v.Y, v.Z * c - v.X * s);
            (s, c) = Of(Roll);
            return new Vector3(v.X * c - v.Y * s, v.Y * c + v.X * s, v.Z);
        }

        /// <summary>Where a point of the piece is now that is at <paramref name="p"/> when the span is shut.</summary>
        public Vector3 At(Vector3 p) => Pivot + Shift + Turn(p - Pivot);

        static (float, float) Of(float degrees)
        {
            double a = degrees * Math.PI / 180.0;
            return ((float)Math.Sin(a), (float)Math.Cos(a));
        }
    }

    /// <summary>
    /// How the bridges that open in a way of their own move (#1765): the pieces their deck is cut into, and where each is when the
    /// span is so far open. A single leaf tips up at its heel; a rolling one rolls back on its rounded heels; two arms turn
    /// apart; a sliding deck drops and slides back under its own fixed ends; a folding one folds up in three; a curling one
    /// rolls up; a tilting one turns about the line between its ends; a floating one lifts its ends and slides back under them. Everything
    /// that moves stays over its own span, apart from a rolling leaf and the corners of turning arms. The family's first designs
    /// (two leaves, one swing span, a lift) are not here: MovableBridgePresenter turns those as it always has. Plain arithmetic, no Unity types.
    /// </summary>
    public static class MovableMotion
    {
        /// <summary>How far a leaf that tips up or rolls back turns, degrees.</summary>
        public const float LeafTurn = 80f;

        /// <summary>How far the panels of a folding bridge lean when it is folded, degrees.</summary>
        public const float FoldTurn = 78f;

        /// <summary>How far a tilting bridge turns, degrees (Gateshead: docs/RULESETS.md).</summary>
        public const float TiltTurn = 40f;

        /// <summary>The panels of a curling bridge, which close to a ring (docs/RULESETS.md).</summary>
        public const int CurlPanels = 8;

        /// <summary>A sliding deck and its railing go this far under the fixed ends: the railing's height and a little air, metres.</summary>
        const float RailingRoom = 1.5f;

        /// <summary>A sliding deck stops this far short of the pier, metres.</summary>
        const float PierRoom = 2.2f;

        /// <summary>The part of the way in which a deck that slides under another drops, or the other lifts.</summary>
        const float DropShare = 0.3f;

        /// <summary>Whether a design opens as this class says.</summary>
        public static bool Has(BridgeForm form) => form >= BridgeForm.FloatingDraw && form <= BridgeForm.Tilt;

        /// <summary>The fixed deck over the counterweight's chamber of a single leaf, metres.</summary>
        public static float Heel(in MovableFrame f) => Math.Max(2.5f, Math.Min(6f, 0.12f * f.Length)) + 0.4f;

        /// <summary>The radius of a rolling leaf's rounded heels: large enough that the counterweight stays over what waits under it.</summary>
        public static float Radius(in MovableFrame f) => Math.Max(10f, 0.2f * f.Length);

        /// <summary>How far from its end of the span an arm of a double swing bridge turns: beside the channel, with room for its short end.</summary>
        public static float Pivot(in MovableFrame f) => Pivot(f.Length, f.HalfWidth);

        public static float Pivot(float length, float halfWidth) => Math.Min(0.25f * length, Math.Max(halfWidth + 0.5f, 0.12f * length));

        /// <summary>How far a sliding deck drops, or the ends of a floating bridge lift, so that one passes under the other.</summary>
        public static float Drop(in MovableFrame f) => f.Depth + RailingRoom;

        /// <summary>How far a sliding deck goes back.</summary>
        public static float Slide(in MovableFrame f) => Math.Max(0f, 0.25f * f.Length - PierRoom);

        /// <summary>The pieces the deck is cut into, from and to metres from the span's start, in order; some do not move.</summary>
        public static void Pieces(in MovableFrame f, List<(float From, float To)> into)
        {
            into.Clear();
            float l = f.Length;
            switch (f.Form)
            {
                case BridgeForm.SingleBascule:
                    into.Add((0f, Heel(f)));
                    into.Add((Heel(f), l));
                    break;
                case BridgeForm.DoubleSwing:
                    Even(2);
                    break;
                case BridgeForm.Retractable:
                case BridgeForm.FloatingDraw:
                    Even(4);
                    break;
                case BridgeForm.Folding:
                    Even(3);
                    break;
                case BridgeForm.Curling:
                    Even(CurlPanels);
                    break;
                default:
                    into.Add((0f, l));
                    break;
            }

            void Even(int n)
            {
                for (int i = 0; i < n; i++) into.Add((l * i / n, l * (i + 1) / n));
            }
        }

        /// <summary>Where a piece is when the span is <paramref name="open"/> (0 shut, 1 fully open).</summary>
        public static MovablePose Pose(in MovableFrame f, int piece, float open)
        {
            float l = f.Length;
            open = Math.Max(0f, Math.Min(1f, open));
            switch (f.Form)
            {
                case BridgeForm.SingleBascule:
                    return piece == 0 ? MovablePose.Still : new MovablePose(new Vector3(0f, 0f, Heel(f)), Vector3.Zero, pitch: LeafTurn * open);
                case BridgeForm.RollingBascule:
                {
                    // The heel's middle goes back as far as its rim rolls.
                    float turn = LeafTurn * open, r = Radius(f);
                    return new MovablePose(new Vector3(0f, r, 0f), new Vector3(0f, 0f, -r * turn * (float)(Math.PI / 180.0)), pitch: turn);
                }
                case BridgeForm.DoubleSwing:
                    return new MovablePose(new Vector3(0f, 0f, piece == 0 ? Pivot(f) : l - Pivot(f)), Vector3.Zero, yaw: 90f * open);
                case BridgeForm.Retractable:
                    if (piece == 0 || piece == 3) return MovablePose.Still;
                    return new MovablePose(Vector3.Zero, new Vector3(0f, -Drop(f) * First(open), (piece == 1 ? -1f : 1f) * Slide(f) * Second(open)));
                case BridgeForm.FloatingDraw:
                    return piece == 0 || piece == 3
                        ? new MovablePose(Vector3.Zero, new Vector3(0f, Drop(f) * First(open), 0f))
                        : new MovablePose(Vector3.Zero, new Vector3(0f, 0f, (piece == 1 ? -1f : 1f) * Slide(f) * Second(open)));
                case BridgeForm.Folding:
                case BridgeForm.Curling:
                {
                    // A chain: each piece starts where the one before it ends.
                    (float y, float z) = Joint(f, piece, open);
                    float start = l * piece / PanelsOf(f.Form);
                    return new MovablePose(new Vector3(0f, 0f, start), new Vector3(0f, y, z - start), pitch: Lean(f.Form, piece, open));
                }
                case BridgeForm.Tilt:
                    return new MovablePose(Vector3.Zero, Vector3.Zero, roll: (f.Bow < 0f ? -TiltTurn : TiltTurn) * open);
                default:
                    return MovablePose.Still;
            }
        }

        static int PanelsOf(BridgeForm form) => form == BridgeForm.Curling ? CurlPanels : 3;

        /// <summary>How far a panel of a folding or curling bridge leans, degrees: up, down and up again; or each an eighth of a turn further than the one before.</summary>
        static float Lean(BridgeForm form, int piece, float open) => form == BridgeForm.Curling ? 360f / CurlPanels * piece * open : (piece == 1 ? -FoldTurn : FoldTurn) * open;

        /// <summary>Where a panel of a folding or curling bridge begins now: its height over the road and its distance from the span's start.</summary>
        public static (float Y, float Z) Joint(in MovableFrame f, int piece, float open)
        {
            float y = 0f, z = 0f, panel = f.Length / PanelsOf(f.Form);
            for (int i = 0; i < piece; i++)
            {
                double a = Lean(f.Form, i, open) * Math.PI / 180.0;
                y += panel * (float)Math.Sin(a);
                z += panel * (float)Math.Cos(a);
            }

            return (y, z);
        }

        static float First(float open) => Smooth(open / DropShare);

        static float Second(float open) => Smooth((open - DropShare) / (1f - DropShare));

        static float Smooth(float v)
        {
            v = Math.Max(0f, Math.Min(1f, v));
            return v * v * (3f - 2f * v);
        }

        // ------------------------------------------------------------------ parts over the road

        /// <summary>The middle of a rolling leaf's counterweight, which hangs over the road behind the heels' middle, and half its height and length. It stays clear of what waits under it.</summary>
        public static (float Y, float Z, float HalfHeight, float HalfLength) Counterweight(in MovableFrame f)
        {
            float r = Radius(f);
            return (1.95f * r, -0.35f * r, 0.22f * r, 0.16f * r);
        }

        /// <summary>The masts of a folding bridge, over the road.</summary>
        public static float MastHeight(in MovableFrame f) => f.Length / 3f + 2.5f;

        /// <summary>
        /// The cables of a folding bridge as it is so far open: from the top of a mast to the first joint and to the last panel's
        /// tip, on one side (<paramref name="side"/> -1 left, 1 right). None for another design.
        /// </summary>
        public static void Cables(in MovableFrame f, float open, float side, List<(Vector3 From, Vector3 To)> into)
        {
            into.Clear();
            if (f.Form != BridgeForm.Folding) return;
            float across = side * (f.HalfWidth + 0.2f);
            var top = new Vector3(side * MastOffset(f), MastHeight(f), MastAlong);
            (float y1, float z1) = Joint(f, 1, open);
            (float y3, float z3) = Joint(f, 3, open);
            into.Add((top, new Vector3(across, y1, z1)));
            into.Add((top, new Vector3(across, y3, z3)));
        }

        /// <summary>How far from the span's start, and from the road's middle, the masts of a folding bridge stand.</summary>
        public const float MastAlong = 0.6f;

        public static float MastOffset(in MovableFrame f) => f.HalfWidth + 0.55f;

        /// <summary>The rise of a tilting bridge's arch along its own plane, as a share of its span (docs/RULESETS.md), and how far that plane leans away from the deck, degrees from upright.</summary>
        public const float TiltArchShare = 0.48f, TiltArchLean = 10f;

        /// <summary>
        /// The highest a span reaches over its road, shut or at any moment of its opening, metres: what height limits go by. Its trusses, arch and masts, and
        /// the deck itself when it stands up.
        /// </summary>
        public static float Highest(in MovableFrame f)
        {
            float l = f.Length;
            switch (f.Form)
            {
                case BridgeForm.SingleBascule:
                    return l - Heel(f);
                case BridgeForm.RollingBascule:
                    return Math.Max(2.2f * Radius(f), l + 0.85f * Radius(f));
                case BridgeForm.Folding:
                    return MastHeight(f);
                case BridgeForm.Curling:
                    // Highest half-way, when the far panels already lean back but the near ones do not yet: 0.68 of its length.
                    return 0.7f * l;
                case BridgeForm.Tilt:
                    return TiltArchShare * l + 1f;
                case BridgeForm.FloatingDraw:
                    return Drop(f) + 1.4f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// How much higher the deck of a tilting bridge is over the middle half of the span when it is open, metres: where the
        /// boats go. Infinite for the designs that leave the water free; 0 for a design that does not open as this class says.
        /// </summary>
        public static float Gain(in MovableFrame f)
        {
            if (f.Form != BridgeForm.Tilt) return Has(f.Form) ? float.PositiveInfinity : 0f;

            // At a quarter and three quarters of the span an even bow is three quarters of its middle; the inner edge decides.
            double turn = TiltTurn * Math.PI / 180.0;
            return Math.Max(0f, (0.75f * Math.Abs(f.Bow) - f.HalfWidth) * (float)Math.Sin(turn));
        }

        /// <summary>Whether a road bows enough over a span for a tilting bridge: its deck lies wholly beside the line it turns about, so all of it goes up.</summary>
        public static bool Bows(float bow, float halfWidth) => 0.75f * Math.Abs(bow) > halfWidth;
    }
}
