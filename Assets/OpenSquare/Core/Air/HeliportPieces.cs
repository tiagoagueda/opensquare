using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>One model of a heliport as it is drawn: its asset, its place (<see cref="Y"/> an absolute height), its heading and how much it is stretched along its own axes.</summary>
    public readonly struct HeliportPiece
    {
        public readonly string AssetId;
        public readonly int PartId;
        public readonly float X, Y, Z, YawDeg, ScaleX, ScaleY, ScaleZ;

        public HeliportPiece(string assetId, int partId, float x, float y, float z, float yawDeg, float scaleX = 1f, float scaleY = 1f, float scaleZ = 1f)
        {
            AssetId = assetId;
            PartId = partId;
            X = x;
            Y = y;
            Z = z;
            YawDeg = yawDeg;
            ScaleX = scaleX;
            ScaleY = scaleY;
            ScaleZ = scaleZ;
        }
    }

    /// <summary>
    /// The models a heliport or vertiport is drawn with (issue #1444; the models are #1443's,
    /// core.europe-airports), worked out from its parts and the ground, for
    /// <c>HeliportView</c>. A pad is one model made for a 13 m helicopter, scaled to its own;
    /// its stands, chargers and fire cover stand at its level. A pad on a roof has a deck under it and
    /// its stands, on columns that stand on whatever is below them (a roof or the ground), its
    /// lift or stair core beside it and foam monitors at its corners. A pad on a slope is
    /// level with the ground's highest corner, on a deck too. Pure, no state.
    /// </summary>
    public static class HeliportPieces
    {
        /// <summary>The models (#1443).</summary>
        public const string Pad = AirportPartCatalog.Pack + "heli-pad", Vertipad = AirportPartCatalog.Pack + "vertipad", Stand = AirportPartCatalog.Pack + "heli-stand",
            Charger = AirportPartCatalog.Pack + "heli-charger", FireStation = AirportPartCatalog.Pack + "heli-fire-station", FirePost = AirportPartCatalog.Pack + "heli-fire-post",
            Deck = AirportPartCatalog.Pack + "heli-deck", Column = AirportPartCatalog.Pack + "heli-column", Core = AirportPartCatalog.Pack + "heli-core";

        /// <summary>What the models are made for: a design helicopter's length, its site (across a pad and a deck), a deck's thickness, a column's and a core's height, metres.</summary>
        public const float ModelDM = 13f, ModelSiteM = 26f, DeckM = 0.6f, ColumnM = 10f, CoreM = 10f;

        /// <summary>The ground under a pad may differ this much, metres, before a deck levels it; decks at one height nearer than this many metres are one; the columns stand at most this far apart.</summary>
        public const float LevelM = 0.35f, JoinM = 20f, ColumnPitchM = 9f;

        /// <summary>How far a column's middle is in from the deck's edge, and a core's out from it, metres.</summary>
        public const float ColumnInsetM = 1.2f, CoreOutM = 4f;

        sealed class DeckArea
        {
            public int PartId;
            public float Yaw, Level;
            public double Fx, Fz;
            public double A0 = double.MaxValue, A1 = double.MinValue, C0 = double.MaxValue, C1 = double.MinValue;

            /// <summary>Takes in a square of half <paramref name="half"/> round a point, square to the deck.</summary>
            public void Take(float x, float z, double half)
            {
                double along = x * Fx + z * Fz, across = x * Fz - z * Fx;
                A0 = Math.Min(A0, along - half);
                A1 = Math.Max(A1, along + half);
                C0 = Math.Min(C0, across - half);
                C1 = Math.Max(C1, across + half);
            }

            public (float x, float z) Point(double along, double across) => ((float)(Fx * along + Fz * across), (float)(Fz * along - Fx * across));

            public void Take(DeckArea o)
            {
                foreach ((double a, double c) in new[] { (o.A0, o.C0), (o.A0, o.C1), (o.A1, o.C0), (o.A1, o.C1) })
                {
                    (float x, float z) = o.Point(a, c);
                    Take(x, z, 0);
                }
            }

            public double GapTo(DeckArea o)
            {
                var other = new DeckArea { Fx = Fx, Fz = Fz };
                other.Take(o);
                double a = Math.Max(0, Math.Max(other.A0 - A1, A0 - other.A1)), c = Math.Max(0, Math.Max(other.C0 - C1, C0 - other.C1));
                return Math.Max(a, c);
            }
        }

        /// <summary>
        /// The level a pad's surface is drawn at, metres (absolute): on the ground the highest of its
        /// middle and corners, on a roof its height above the ground under its middle.
        /// </summary>
        public static float LevelOf(AirportPart pad, Func<float, float, float> groundAt, HeliportRules rules = null)
        {
            (float x, float z) = pad.At;
            float ground = groundAt(x, z);
            if (HeliportDesign.IsElevated(pad)) return ground + HeliportDesign.HeightOf(pad);
            Corners(pad, rules, groundAt, out float _, out float highest);
            return Math.Max(ground, highest);
        }

        static void Corners(AirportPart pad, HeliportRules rules, Func<float, float, float> groundAt, out float lowest, out float highest)
        {
            double half = HeliportDesign.Size(pad, rules).Site * 0.5, yaw = pad.HeadingDeg * Math.PI / 180.0, fx = Math.Sin(yaw), fz = Math.Cos(yaw);
            lowest = float.MaxValue;
            highest = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                double a = (i & 1) == 0 ? -half : half, c = (i & 2) == 0 ? -half : half;
                float y = groundAt((float)(pad.At.x + fx * a + fz * c), (float)(pad.At.z + fz * a - fx * c));
                lowest = Math.Min(lowest, y);
                highest = Math.Max(highest, y);
            }
        }

        /// <summary>
        /// The models of a plan's heliport parts, in the parts' order (an airport's plan too: its other
        /// parts are left out). <paramref name="groundAt"/> gives the ground's height;
        /// <paramref name="topAt"/> the height of what stands there (a building's roof, else the ground;
        /// null: the ground everywhere), for the columns and the core. Parts for which
        /// <paramref name="shown"/> is false are left out.
        /// </summary>
        public static List<HeliportPiece> Of(AirportPlan plan, Func<float, float, float> groundAt, Func<float, float, float> topAt = null, Func<AirportPart, bool> shown = null, HeliportRules rules = null)
        {
            var pieces = new List<HeliportPiece>();
            if (plan == null) return pieces;
            if (groundAt == null) throw new ArgumentNullException(nameof(groundAt));
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            topAt = topAt ?? groundAt;
            var decks = new List<DeckArea>();
            var decked = new Dictionary<int, float>();   // pad id: the level of its deck's top

            foreach (AirportPart pad in plan.Of(AirportPartKind.HeliPad))
            {
                if (shown != null && !shown(pad)) continue;
                float level = LevelOf(pad, groundAt, r), d = (float)HeliportDesign.DOf(pad, r);
                HeliPadSize size = HeliportDesign.Size(pad, r);
                bool elevated = HeliportDesign.IsElevated(pad);
                Corners(pad, r, groundAt, out float lowest, out float _);
                if (elevated || level - lowest > LevelM)
                {
                    double yaw = pad.HeadingDeg * Math.PI / 180.0;
                    var deck = new DeckArea { PartId = pad.Id, Yaw = pad.HeadingDeg, Level = level, Fx = Math.Sin(yaw), Fz = Math.Cos(yaw) };
                    deck.Take(pad.At.x, pad.At.z, size.Site * 0.5);
                    if (elevated)
                    {
                        // Its stands and their chargers are up there with it.
                        foreach (AirportPart p in plan.Parts)
                        {
                            if (p.Kind != AirportPartKind.HeliStand && p.Kind != AirportPartKind.HeliCharger) continue;
                            if (HeliportParts.PadOf(plan, p) != pad || (shown != null && !shown(p))) continue;
                            (float w, float l) = HeliportCatalog.Size(p);
                            deck.Take(p.At.x, p.At.z, Math.Max(w, l) * 0.5);
                        }

                        decked[pad.Id] = level;
                    }

                    decks.Add(deck);
                }

                float s = (float)(size.Site / ModelSiteM);
                pieces.Add(new HeliportPiece(HeliportDesign.IsVertiport(pad) ? Vertipad : Pad, pad.Id, pad.At.x, level, pad.At.z, pad.HeadingDeg, s, 1f, s));
                if (elevated && (HeliportDesign.HasLift(pad) || HeliportDesign.HasStair(pad)) && d > 0f) AddCore(pieces, pad, size, level, topAt);
            }

            foreach (AirportPart p in plan.Parts)
            {
                if (p.Kind != AirportPartKind.HeliStand && p.Kind != AirportPartKind.HeliCharger && p.Kind != AirportPartKind.HeliFireCover) continue;
                if (shown != null && !shown(p)) continue;
                AirportPart pad = HeliportParts.PadOf(plan, p);
                bool up = pad != null && decked.TryGetValue(pad.Id, out float _);
                float y = up ? decked[pad.Id] : groundAt(p.At.x, p.At.z);
                switch (p.Kind)
                {
                    case AirportPartKind.HeliStand:
                    {
                        float s = (float)(HeliportDesign.DOf(p, r) * r.StandFactor / (ModelDM * 1.2));
                        pieces.Add(new HeliportPiece(Stand, p.Id, p.At.x, y, p.At.z, p.HeadingDeg, s, 1f, s));
                        break;
                    }

                    case AirportPartKind.HeliCharger:
                        pieces.Add(new HeliportPiece(Charger, p.Id, p.At.x, y, p.At.z, AirportRunway.NormaliseDegrees(ChargerYaw(plan, p))));
                        break;
                    default:
                        if (up) AddMonitors(pieces, p, pad, HeliportDesign.Size(pad, r), y);
                        else pieces.Add(new HeliportPiece(p.Value <= 0 ? FirePost : FireStation, p.Id, p.At.x, y, p.At.z, FaceYaw(p, pad)));
                        break;
                }
            }

            // One deck for pads side by side at one height.
            for (bool joined = true; joined;)
            {
                joined = false;
                for (int i = 0; i < decks.Count && !joined; i++)
                {
                    for (int j = i + 1; j < decks.Count && !joined; j++)
                    {
                        if (Math.Abs(decks[i].Level - decks[j].Level) > 0.05f || decks[i].GapTo(decks[j]) > JoinM) continue;
                        decks[i].Take(decks[j]);
                        decks.RemoveAt(j);
                        joined = true;
                    }
                }
            }

            foreach (DeckArea deck in decks) AddDeck(pieces, deck, topAt);
            return pieces;
        }

        /// <summary>A charger faces its stand.</summary>
        static float ChargerYaw(AirportPlan plan, AirportPart charger)
        {
            AirportPart stand = charger.Count > 0 ? plan.Find(charger.Count) : null;
            return stand == null ? charger.HeadingDeg : FaceYaw(charger, stand);
        }

        static float FaceYaw(AirportPart from, AirportPart to)
        {
            if (to == null) return from.HeadingDeg;
            double dx = to.At.x - from.At.x, dz = to.At.z - from.At.z;
            return Math.Abs(dx) + Math.Abs(dz) < 0.1 ? from.HeadingDeg : AirportRunway.NormaliseDegrees((float)(Math.Atan2(dx, dz) * 180.0 / Math.PI));
        }

        /// <summary>The lift or stair core at the deck's back left corner, from what is below it up to the deck's top.</summary>
        static void AddCore(List<HeliportPiece> pieces, AirportPart pad, HeliPadSize size, float level, Func<float, float, float> topAt)
        {
            double yaw = pad.HeadingDeg * Math.PI / 180.0, fx = Math.Sin(yaw), fz = Math.Cos(yaw), out_ = size.Site * 0.5 + CoreOutM, back = -size.Site * 0.25;
            float x = (float)(pad.At.x + fx * back - fz * out_), z = (float)(pad.At.z + fz * back + fx * out_);
            float height = level - topAt(x, z);
            if (height < 1f) return;   // the roof is at the deck's level: its own stair comes up inside the building
            pieces.Add(new HeliportPiece(Core, pad.Id, x, level - height, z, AirportRunway.NormaliseDegrees(pad.HeadingDeg - 90f), 1f, height / CoreM));
        }

        /// <summary>Two foam monitors at opposite corners of the pad, turned to its middle.</summary>
        static void AddMonitors(List<HeliportPiece> pieces, AirportPart cover, AirportPart pad, HeliPadSize size, float level)
        {
            double yaw = pad.HeadingDeg * Math.PI / 180.0, fx = Math.Sin(yaw), fz = Math.Cos(yaw), off = size.Site * 0.5 - 1.0;
            for (int k = -1; k <= 1; k += 2)
            {
                float x = (float)(pad.At.x + (fx + fz) * off * k), z = (float)(pad.At.z + (fz - fx) * off * k);
                pieces.Add(new HeliportPiece(FirePost, cover.Id, x, level, z, AirportRunway.NormaliseDegrees(pad.HeadingDeg + (k > 0 ? 225f : 45f))));
            }
        }

        static void AddDeck(List<HeliportPiece> pieces, DeckArea deck, Func<float, float, float> topAt)
        {
            double length = deck.A1 - deck.A0, width = deck.C1 - deck.C0;
            (float mx, float mz) = deck.Point((deck.A0 + deck.A1) * 0.5, (deck.C0 + deck.C1) * 0.5);
            // A hair under the pad's own slab, so the two never share a surface.
            float top = deck.Level - 0.01f, under = top - DeckM;
            pieces.Add(new HeliportPiece(Deck, deck.PartId, mx, under, mz, deck.Yaw, (float)(width / ModelSiteM), 1f, (float)(length / ModelSiteM)));
            int na = Math.Max(1, (int)Math.Ceiling((length - 2 * ColumnInsetM) / ColumnPitchM)), nc = Math.Max(1, (int)Math.Ceiling((width - 2 * ColumnInsetM) / ColumnPitchM));
            for (int i = 0; i <= na; i++)
            {
                for (int j = 0; j <= nc; j++)
                {
                    double a = deck.A0 + ColumnInsetM + (length - 2 * ColumnInsetM) * i / na, c = deck.C0 + ColumnInsetM + (width - 2 * ColumnInsetM) * j / nc;
                    (float x, float z) = deck.Point(a, c);
                    float foot = topAt(x, z), height = under - foot;
                    if (height < 0.2f) continue;   // the deck lies on the roof or the ground there
                    pieces.Add(new HeliportPiece(Column, deck.PartId, x, foot, z, deck.Yaw, 1f, height / ColumnM));
                }
            }
        }
    }
}
