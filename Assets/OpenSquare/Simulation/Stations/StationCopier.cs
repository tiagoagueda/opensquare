using System;
using System.Collections.Generic;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// Reads drawn stations into a blueprint (#1523, <see cref="StationCopy"/>): each station whose platforms and parts all
    /// lie inside the selection, whole or not at all. What blueprints cannot hold is left out and said: a landmark's own
    /// station (X1), an old station not converted, and platforms that do not stand to one side of a track of their own (an
    /// island, a monorail's beam, a street stop). The box or cavern round an underground platform is not a piece: it comes
    /// again with the platform where the copy is put down (#1537). No track is taken, so no throat (X4).
    /// </summary>
    public static class StationCopier
    {
        // TRANSLATORS: Why a station is not in a copy, after "1 piece left out: ". The copy tool copies what lies inside a rectangle or a circle.
        public static readonly string PartlyInside = Translations.Mark("a station is copied only when all of it is inside");
        // TRANSLATORS: Why a station is not in a copy, after "1 piece left out: "
        public static readonly string OfLandmark = Translations.Mark("a landmark's station stays with its landmark");
        // TRANSLATORS: Why a station is not in a copy, after "1 piece left out: ". Converting makes an old one-piece station into platforms and parts.
        public static readonly string OldStation = Translations.Mark("convert the old station first");
        // TRANSLATORS: Why a station is not in a copy, after "1 piece left out: "
        public static readonly string NotHeld = Translations.Mark("a station with an island platform, a monorail beam or a street stop cannot be copied");
        // TRANSLATORS: Why a station is not in a copy, after "1 piece left out: "
        public static readonly string TooLarge = Translations.Mark("there are too many platforms or parts for one copy");

        /// <summary>
        /// The stations wholly <paramref name="inside"/> as a blueprint, null for none; <paramref name="leftOut"/> gets the reason,
        /// marked for translation, of each touched but not taken. <paramref name="pose"/> is where the blueprint's middle and
        /// north are on the map: the middle of the longest platform on its track, along it.
        /// </summary>
        public static Blueprint Take(EntityManager em, Func<float2, bool> inside, List<string> leftOut, out PresetPose pose)
        {
            pose = default;
            var platforms = new List<StationCopy.PlatformAt>();
            var parts = new List<StationCopy.PartAt>();
            var platformAt = new Dictionary<Entity, int>();
            var partAt = new Dictionary<Entity, int>();
            int stations = 0;
            float longest = 0f;
            foreach (Entity station in StationQueries.Stations(em))
            {
                List<Entity> its = StationQueries.PlatformsOf(em, station), with = StationQueries.PartsOf(em, station);
                if (its.Count == 0) continue;
                with.RemoveAll(e => StationPartKinds.IsEnvelope(em.GetComponentData<StationPart>(e).Kind));

                var shapes = new List<StationCopy.PlatformAt>();
                bool touched = false, whole = true;
                foreach (Entity e in its)
                {
                    StationCopy.PlatformAt shape = Shape(em, em.GetComponentData<Platform>(e), inside, ref touched, ref whole);
                    if (shape != null) shapes.Add(shape);
                }

                foreach (Entity e in with) See(inside, em.GetComponentData<StationPart>(e).Position.xz, ref touched, ref whole);
                if (!touched) continue;
                string reason = !whole || shapes.Count < its.Count ? PartlyInside : Refusal(em, its)
                    ?? (stations >= Blueprint.MaxStations || platforms.Count + its.Count > Blueprint.MaxPlatforms || parts.Count + with.Count > Blueprint.MaxParts ? TooLarge : null);
                if (reason != null)
                {
                    leftOut?.Add(reason);
                    continue;
                }

                for (int i = 0; i < its.Count; i++)
                {
                    Platform p = em.GetComponentData<Platform>(its[i]);
                    if (p.Length > longest)
                    {
                        longest = p.Length;
                        pose = PoseOf(em, p);
                    }

                    shapes[i].Station = stations;
                    platformAt[its[i]] = platforms.Count;
                    platforms.Add(shapes[i]);
                }

                foreach (Entity e in with)
                {
                    partAt[e] = parts.Count;
                    parts.Add(PartOf(em.GetComponentData<StationPart>(e), platformAt));
                }

                stations++;
            }

            if (stations == 0) return null;
            foreach (KeyValuePair<Entity, int> part in partAt)
            {
                StationCopy.PartAt p = parts[part.Value];
                foreach (Entity target in StationEditor.LinksOf(em, part.Key))
                {
                    if (p.LinkPlatforms.Count + p.LinkParts.Count >= Blueprint.MaxLinks) break;
                    if (platformAt.TryGetValue(target, out int platform)) Once(p.LinkPlatforms, platform);
                    else if (partAt.TryGetValue(target, out int other)) Once(p.LinkParts, other);
                }
            }

            return StationCopy.Of(platforms, parts, stations, pose);
        }

        static void Once(List<int> list, int index)
        {
            if (!list.Contains(index)) list.Add(index);
        }

        static void See(Func<float2, bool> inside, float2 point, ref bool touched, ref bool whole)
        {
            if (inside(point)) touched = true;
            else whole = false;
        }

        /// <summary>A platform as it stands, seen point by point along its edge and back; null when its track is gone.</summary>
        static StationCopy.PlatformAt Shape(EntityManager em, in Platform p, Func<float2, bool> inside, ref bool touched, ref bool whole)
        {
            if (!StationQueries.CurveOf(em, p.Segment, p.Side, out Bezier3 curve, out float edge)) return null;
            var arc = new ArcLength(curve);
            var shape = new StationCopy.PlatformAt
            {
                A = curve.Position(arc.TAt(p.From)), B = curve.Position(arc.TAt(p.To)), Side = p.Side,
                Width = p.Width, EndWidth = p.EndWidth, HeightMm = p.HeightMm, From = p.From,
            };
            var outline = new List<float2>();
            PlatformGeometry.Lines(curve, arc, p.From, p.To, p.Side, edge, p.Width, p.EndWidth, p.HeightMm / 1000f, null, shape.Back, outline);
            foreach (float2 point in outline) See(inside, point, ref touched, ref whole);
            return shape;
        }

        static PresetPose PoseOf(EntityManager em, in Platform p)
        {
            StationQueries.CurveOf(em, p.Segment, p.Side, out Bezier3 curve, out _);
            float t = new ArcLength(curve).TAt((p.From + p.To) * 0.5f);
            float3 middle = curve.Position(t), direction = curve.Direction(t);
            return new PresetPose(middle.x, middle.z, math.degrees(math.atan2(direction.x, direction.z)), false);
        }

        /// <summary>Why a station cannot be in a blueprint, marked for translation; null when it can.</summary>
        static string Refusal(EntityManager em, List<Entity> platforms)
        {
            foreach (Entity e in platforms)
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (p.Exempt) return OfLandmark;
                if (p.Legacy) return OldStation;
                if (p.IsIsland || MonorailStations.IsBeam(em, p.Segment) || SegmentCrossSection.Read(em, p.Segment)?.Network == TrackNetwork.Road) return NotHeld;
            }

            return null;
        }

        static StationCopy.PartAt PartOf(in StationPart part, Dictionary<Entity, int> platformAt) => new StationCopy.PartAt
        {
            Kind = part.Kind,
            Unit = part.Unit.ToString(),
            Platform = part.Platform != Entity.Null && platformAt.TryGetValue(part.Platform, out int on) ? on : -1,
            Position = part.Position,
            Ground = MapSession.HasMap ? MapSession.GroundHeight(part.Position.x, part.Position.z) : 0f,
            Yaw = part.Yaw,
            Level = part.Level,
            Length = part.Length,
            Width = part.Width,
            Rise = part.Rise,
            From = part.From,
            To = part.To,
        };
    }
}
