using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Pictures;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Zoning;
using UnityEngine;

namespace OpenSquare.Presentation.Thumbnails
{
    /// <summary>
    /// Pictures of the road, track and zone tools (issue #467), asked for as
    /// <c>tool:&lt;tool id&gt;</c> (<see cref="PictureIds.Tool"/>):
    /// <list type="bullet">
    /// <item><c>tool:road.preset.&lt;preset id&gt;</c> and <c>tool:track.preset.&lt;preset id&gt;</c>: a short piece of that road or track.</item>
    /// <item><c>tool:road.straight</c>, <c>tool:road.curved</c>, <c>tool:track.straight</c>, <c>tool:track.curved</c>: a street, or tram track, straight or bending.</item>
    /// <item><c>tool:zoning.zone.&lt;zone id&gt;</c>: a patch of that zone with a few blocks on it, in the zone's map colour.</item>
    /// </list>
    /// A package's own <c>pictures/tool/&lt;id&gt;.png</c> comes first. Every
    /// other tool has none, and keeps its glyph. The pictures are made
    /// from the same lanes, surfaces and colours the road has, so a changed
    /// preset gives a changed picture (the hash below covers them).
    /// </summary>
    public sealed class ToolThumbnails : IThumbnailSource
    {
        public static readonly ToolThumbnails Instance = new ToolThumbnails();

        const string RoadPreset = "road.preset.", TrackPreset = "track.preset.", ZonePrefix = "zoning.zone.";
        const float Length = 12f;
        const int ArcSegments = 10;

        static Mesh s_Cube;
        static readonly Dictionary<uint, Material> s_Materials = new Dictionary<uint, Material>();
        readonly List<ThumbnailPart> m_Parts = new List<ThumbnailPart>();

        public bool Handles(string id)
        {
            if (!PictureIds.TryParse(id, out string kind, out string key) || kind != PictureIds.ToolKind) return false;
            return ShippedPictures.Has(id) || Describe(key, out _, out _, out _);
        }

        public byte[] Shipped(string id) => ShippedPictures.Read(id);

        public string ContentHash(string id)
        {
            if (!PictureIds.TryParse(id, out _, out string key) || !Describe(key, out CrossSection section, out ZoneRules zone, out _)) return null;
            var text = new StringBuilder("tool1;");
            if (section != null)
            {
                foreach (LaneSpec lane in section.Lanes) text.Append((int)lane.Type).Append(',').Append(lane.Width.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append((int)lane.Surface).Append(';');
            }
            else if (zone != null)
            {
                text.Append(zone.Colour);
            }

            return text.ToString();
        }

        public ThumbnailResult Make(string id, int size, ThumbnailRenderer renderer, out Texture2D picture)
        {
            picture = null;
            if (!PictureIds.TryParse(id, out _, out string key) || !Describe(key, out CrossSection section, out ZoneRules zone, out bool curved)) return ThumbnailResult.Failed;
            m_Parts.Clear();
            if (section != null) AddRoad(section, curved);
            else AddZone(zone);
            picture = renderer.Render(m_Parts, size);
            m_Parts.Clear();
            return picture != null ? ThumbnailResult.Ready : ThumbnailResult.Failed;
        }

        /// <summary>What a tool key stands for: a cross-section (and whether it bends), or a zone; false for a tool with no picture of this kind.</summary>
        static bool Describe(string key, out CrossSection section, out ZoneRules zone, out bool curved)
        {
            section = null;
            zone = null;
            curved = false;
            if (key.StartsWith(RoadPreset, StringComparison.Ordinal)) section = RoadPresets.Get(key.Substring(RoadPreset.Length));
            else if (key.StartsWith(TrackPreset, StringComparison.Ordinal)) section = RoadPresets.Get(key.Substring(TrackPreset.Length));
            else if (key.StartsWith(ZonePrefix, StringComparison.Ordinal))
            {
                zone = ZoneCatalog.Find(key.Substring(ZonePrefix.Length));
                return zone != null && zone.AllowsBuildings;
            }
            else
            {
                switch (key)
                {
                    case "road.straight": section = RoadPresets.Get(RoadPresets.LocalStreet); break;
                    case "road.curved": section = RoadPresets.Get(RoadPresets.LocalStreet); curved = true; break;
                    case "track.straight": section = RoadPresets.Get(RoadPresets.TramTrack); break;
                    case "track.curved": section = RoadPresets.Get(RoadPresets.TramTrack); curved = true; break;
                }
            }

            return section != null && section.Lanes.Count > 0;
        }

        void AddRoad(CrossSection section, bool curved)
        {
            var lanes = new List<(LaneType, float, Surface)>(section.Lanes.Count);
            foreach (LaneSpec lane in section.Lanes) lanes.Add((lane.Type, lane.Width, lane.Surface));
            List<RoadStrip> strips = RoadStrips.Of(lanes);
            float total = RoadStrips.TotalWidth(lanes);

            // Steel on the track lanes: two rails a standard gauge apart.
            float gauge = OpenSquare.Core.Rail.TrackGauges.OrStandard(section.TrackGaugeMm) / 1000f;
            float laneLeft = 0f;
            var rails = new List<RoadStrip>();
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.LightRail || lane.Type == LaneType.Rail)
                {
                    float centre = laneLeft + lane.Width * 0.5f;
                    float top = RoadStrips.HeightOf(lane.Type) + 0.05f;
                    rails.Add(new RoadStrip(centre - gauge * 0.5f - 0.04f, 0.08f, top, 0xB4B8BC));
                    rails.Add(new RoadStrip(centre + gauge * 0.5f - 0.04f, 0.08f, top, 0xB4B8BC));
                }

                laneLeft += lane.Width;
            }

            strips.AddRange(rails);
            float radius = Mathf.Max(total * 2.2f, 14f);
            foreach (RoadStrip strip in strips)
            {
                float x = strip.Left + strip.Width * 0.5f - total * 0.5f;
                float thickness = strip.Height + 0.1f, mid = (strip.Height - 0.1f) * 0.5f;
                if (!curved)
                {
                    AddBox(new Vector3(x, mid, Length * 0.5f), Quaternion.identity, new Vector3(strip.Width, thickness, Length), strip.Colour);
                    continue;
                }

                // A bend to the right round a centre radius metres to the right of the centre line.
                float sweep = Length * 1.4f / radius;
                float step = sweep / ArcSegments;
                float strRadius = radius - x;
                for (int k = 0; k < ArcSegments; k++)
                {
                    float a = (k + 0.5f) * step;
                    Vector3 tangent = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Vector3 right = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
                    Vector3 centre = new Vector3(radius - radius * Mathf.Cos(a), 0f, radius * Mathf.Sin(a)) + right * x;
                    centre.y = mid;
                    AddBox(centre, Quaternion.LookRotation(tangent, Vector3.up), new Vector3(strip.Width, thickness, strRadius * step * 1.06f), strip.Colour);
                }
            }
        }

        void AddZone(ZoneRules zone)
        {
            uint colour = zone.Colour;
            AddBox(new Vector3(0f, -0.15f, 0f), Quaternion.identity, new Vector3(16f, 0.3f, 16f), RoadStrips.SurfaceColour(Surface.Grass));
            AddBox(new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(13f, 0.1f, 13f), colour);
            uint light = Lighter(colour, 0.45f), mid = Lighter(colour, 0.2f);
            AddBox(new Vector3(-3.2f, 1.5f, -2.8f), Quaternion.identity, new Vector3(4.2f, 3f, 4.6f), light);
            AddBox(new Vector3(3.0f, 2.6f, -2.2f), Quaternion.identity, new Vector3(4.4f, 5.2f, 4f), mid);
            AddBox(new Vector3(-0.8f, 1f, 3.4f), Quaternion.identity, new Vector3(6.4f, 2f, 3.6f), light);
        }

        void AddBox(Vector3 position, Quaternion rotation, Vector3 scale, uint colour) =>
            m_Parts.Add(new ThumbnailPart(Cube(), 0, MaterialOf(colour), Matrix4x4.TRS(position, rotation, scale)));

        static uint Lighter(uint rgb, float f)
        {
            uint Channel(int shift) => (uint)Mathf.Round(((rgb >> shift) & 0xFF) * (1f - f) + 255f * f);
            return (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
        }

        /// <summary>A shared unit cube centred on the origin.</summary>
        static Mesh Cube()
        {
            if (s_Cube != null) return s_Cube;
            var vertices = new List<Vector3>(24);
            var normals = new List<Vector3>(24);
            var triangles = new List<int>(36);
            foreach (Vector3 n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                Vector3 u = n == Vector3.up || n == Vector3.down ? Vector3.right : Vector3.up;
                Vector3 v = Vector3.Cross(n, u);
                int start = vertices.Count;
                foreach ((float a, float b) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    vertices.Add(n * 0.5f + u * (a * 0.5f) + v * (b * 0.5f));
                    normals.Add(n);
                }

                // Cross(u, v) is n, which seen from outside runs clockwise in this order: Unity's front face.
                foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) triangles.Add(start + i);
            }

            s_Cube = new Mesh { name = "Thumbnail cube" };
            s_Cube.SetVertices(vertices);
            s_Cube.SetNormals(normals);
            s_Cube.SetTriangles(triangles, 0);
            s_Cube.RecalculateBounds();
            return s_Cube;
        }

        static Material MaterialOf(uint rgb)
        {
            if (s_Materials.TryGetValue(rgb, out Material material) && material != null) return material;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(lit) { name = "Thumbnail " + rgb.ToString("X6"), hideFlags = HideFlags.HideAndDontSave };
            var colour = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", 0.1f);
            material.SetFloat("_Metallic", 0f);
            s_Materials[rgb] = material;
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Cube = null;
            s_Materials.Clear();
        }
    }
}
