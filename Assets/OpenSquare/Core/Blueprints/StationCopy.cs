using System.Collections.Generic;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>
    /// Drawn stations as the pieces of a blueprint (#1523), the other way round from putting a preset down: their
    /// platforms and parts as they stand on the map, turned into the file's frame, whose middle is a point on a track and
    /// whose north runs along it, so what is put down again fits onto track as a preset does. Never a throat (X4): it
    /// takes no track. Unity-free, tested in .NET (<c>StationPresetTests</c>); <c>StationCopier</c> reads the city for it.
    /// </summary>
    public static class StationCopy
    {
        /// <summary>How far a part may end up from where it stands when its place is kept relative to its platform, metres; one further off keeps its own place.</summary>
        public const float SamePlace = 0.25f;

        /// <summary>A platform as it stands: its ends on its track's centre line, its side looking from <see cref="A"/> to <see cref="B"/>, and its back edge from A to B at its top.</summary>
        public sealed class PlatformAt
        {
            public float3 A, B;
            public int Side = 1;
            public float Width, EndWidth;
            public int HeightMm;

            /// <summary>Where it starts, metres along its segment: what the stretch of a part along it is counted from.</summary>
            public float From;

            /// <summary>Its station: 0, 1, 2… in the copy.</summary>
            public int Station;

            public readonly List<float3> Back = new List<float3>();
        }

        /// <summary>A part as it stands: its yaw in radians, the ground's height under it, its platform and what it links as indices in the copy (platform −1: none).</summary>
        public sealed class PartAt
        {
            public StationPartKind Kind;
            public string Unit = string.Empty;
            public int Platform = -1;
            public float3 Position;
            public float Ground;
            public float Yaw;
            public sbyte Level;
            public float Length, Width, Rise;
            public float From, To;
            public readonly List<int> LinkPlatforms = new List<int>();
            public readonly List<int> LinkParts = new List<int>();
        }

        /// <summary>The stations as a blueprint that fits onto track, its middle and north at <paramref name="pose"/>. Their names are left blank: each time they are put down they are new stations.</summary>
        public static Blueprint Of(IReadOnlyList<PlatformAt> platforms, IReadOnlyList<PartAt> parts, int stations, in PresetPose pose)
        {
            var b = new Blueprint { Preset = new PresetInfo() };
            for (int i = 0; i < stations; i++) b.StationNames.Add(string.Empty);
            foreach (PlatformAt p in platforms)
            {
                float2 a = pose.Local(p.A.xz), e = pose.Local(p.B.xz);
                b.Platforms.Add(new Blueprint.Platform
                {
                    Ax = a.x, Az = a.y, Bx = e.x, Bz = e.y, Side = (sbyte)pose.Side(p.Side),
                    Width = p.Width, EndWidth = p.EndWidth, HeightMm = p.HeightMm, Station = p.Station,
                });
            }

            foreach (PartAt p in parts)
            {
                var part = new Blueprint.Part
                {
                    Kind = p.Kind, Asset = p.Unit ?? string.Empty, Platform = p.Platform, Level = p.Level,
                    Length = p.Length, Width = p.Width, Rise = p.Rise,
                };
                PlatformAt on = p.Platform >= 0 && p.Platform < platforms.Count ? platforms[p.Platform] : null;
                if (on != null && StationPartKinds.IsAlongPlatform(p.Kind))
                {
                    part.From = math.max(0f, p.From - on.From);
                    part.To = p.To - on.From;
                }
                else if (on != null && Relative(on, p, out float along, out float outward, out float away))
                {
                    part.Relative = true;
                    part.Along = along;
                    part.Out = outward;
                    part.Yaw = PresetPose.Wrap((pose.Mirrored ? -1f : 1f) * math.degrees(p.Yaw - away));
                }
                else
                {
                    float2 at = pose.Local(p.Position.xz);
                    part.X = at.x;
                    part.Y = p.Position.y - p.Ground;
                    part.Z = at.y;
                    part.Yaw = pose.LocalYaw(math.degrees(p.Yaw));
                }

                part.LinkPlatforms.AddRange(p.LinkPlatforms);
                part.LinkParts.AddRange(p.LinkParts);
                b.Parts.Add(part);
            }

            foreach (string package in b.PackagesUsed()) b.Packages[package] = string.Empty;
            Measure(b);
            return b;
        }

        /// <summary>The place of a part relative to its platform, and the heading (radians) away from the track there; false when put down from it the part would stand elsewhere (beyond the platform's end, at a height of its own).</summary>
        static bool Relative(PlatformAt on, PartAt p, out float along, out float outward, out float away)
        {
            away = 0f;
            if (!PresetFit.Project(on.Back, on.Side, p.Position, out along, out outward) || !PresetFit.OnLine(on.Back, along, out float3 point, out float2 dir)) return false;
            float2 out2 = PresetFit.Right(dir) * (on.Side < 0 ? -1 : 1);
            away = PresetFit.Yaw(out2);
            (float3 at, _) = PresetFit.Beside(point, out2, outward, 0f);
            if (PresetFit.StandsOnGround(p.Kind)) at.y = p.Ground;
            return math.distance(at, p.Position) <= SamePlace;
        }

        /// <summary>Adds the other pieces of a copy (props, roads, lines, facilities, service buildings) to a station's blueprint, their middle at <paramref name="x"/>, <paramref name="z"/> of it.</summary>
        public static void Add(Blueprint to, Blueprint pieces, float x, float z)
        {
            foreach (Blueprint.Prop piece in pieces.Props)
            {
                Blueprint.Prop p = piece;
                p.X += x;
                p.Z += z;
                to.Props.Add(p);
            }

            foreach (Blueprint.Road r in pieces.Roads)
            {
                var points = (float[])r.Points.Clone();
                for (int k = 0; k + 2 < points.Length; k += 3)
                {
                    points[k] += x;
                    points[k + 2] += z;
                }

                to.Roads.Add(new Blueprint.Road { Points = points, Vertical = r.Vertical, Preset = r.Preset, Section = r.Section });
            }

            foreach (Blueprint.Line piece in pieces.Lines)
            {
                Blueprint.Line l = piece;
                l.Ax += x;
                l.Bx += x;
                l.Az += z;
                l.Bz += z;
                to.Lines.Add(l);
            }

            foreach (Blueprint.Facility piece in pieces.Facilities)
            {
                Blueprint.Facility f = piece;
                f.X += x;
                f.Z += z;
                to.Facilities.Add(f);
            }

            foreach (Blueprint.Service piece in pieces.Services)
            {
                Blueprint.Service s = piece;
                s.X += x;
                s.Z += z;
                to.Services.Add(s);
            }

            foreach (KeyValuePair<string, string> package in pieces.Packages) to.Packages[package.Key] = package.Value;
            Measure(to);
        }

        /// <summary>Works out the blueprint's width and depth from all its pieces; returns the middle of their bounds, metres east and north of the file's middle.</summary>
        public static float2 Measure(Blueprint b)
        {
            float2 min = float.MaxValue, max = float.MinValue;
            void Grow(float x, float z)
            {
                min = math.min(min, new float2(x, z));
                max = math.max(max, new float2(x, z));
            }

            foreach (Blueprint.Platform p in b.Platforms)
            {
                float2 dir = math.normalizesafe(new float2(p.Bx - p.Ax, p.Bz - p.Az));
                float2 back = PresetFit.Right(dir) * (p.Side * (PlatformGeometry.TrackToEdge + p.Width));
                Grow(p.Ax, p.Az);
                Grow(p.Bx, p.Bz);
                Grow(p.Ax + back.x, p.Az + back.y);
                Grow(p.Bx + back.x, p.Bz + back.y);
            }

            foreach (Blueprint.Part p in b.Parts)
            {
                if (!p.Relative && !StationPartKinds.IsAlongPlatform(p.Kind)) Grow(p.X, p.Z);
            }

            foreach (Blueprint.Prop p in b.Props) Grow(p.X, p.Z);
            foreach (Blueprint.Road r in b.Roads)
            {
                Grow(r.Points[0], r.Points[2]);
                Grow(r.Points[9], r.Points[11]);
            }

            foreach (Blueprint.Line l in b.Lines)
            {
                Grow(l.Ax, l.Az);
                Grow(l.Bx, l.Bz);
            }

            foreach (Blueprint.Facility f in b.Facilities) Grow(f.X, f.Z);
            foreach (Blueprint.Service s in b.Services) Grow(s.X, s.Z);
            if (min.x > max.x) return float2.zero;
            b.Width = max.x - min.x;
            b.Depth = max.y - min.y;
            return (min + max) * 0.5f;
        }

        /// <summary>
        /// A blueprint that holds a station as a file of the player's own named <paramref name="name"/>: the same pieces, but
        /// it stands for no real thing, rebuilds no old station and has no former ids, which stay with the one it came from.
        /// </summary>
        public static Blueprint Renamed(Blueprint from, string name)
        {
            Blueprint b = Blueprint.Parse(from.ToJson(), new List<string>());
            if (b == null) return null;
            b.Name = string.IsNullOrEmpty(name) ? b.Name : name;
            b.Picture = string.Empty;
            b.Landmark = null;
            b.FormerIds.Clear();
            b.Preset?.Replaces.Clear();
            return b;
        }
    }
}
