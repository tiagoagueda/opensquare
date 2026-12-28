using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The vacuum tube (#1179): a round steel tube with smooth normals
    /// (<see cref="TubeProfile"/>), its ring stiffeners and expansion joints as
    /// collars in a paler steel, a seam along its top, and a domed cap at a
    /// dead end. The glass tube (<see cref="RailCrossSection.Glazed"/>) has its
    /// upper half in glass (<see cref="GlassSubMesh"/>) with the collars carried
    /// over it as frames, and the inside of its lower half and its floor drawn,
    /// so the pods are seen running in it.
    ///
    /// <para>Each ring's vertices are shared by the faces either side of it, and
    /// the rings stand only at the stiffeners (about 6 m apart), so a metre of
    /// twin tube costs about 16 vertices. The road meshes have no levels of
    /// detail (one mesh a 256 m chunk, #1124), so the tube has one: 16 sides,
    /// round enough from the city's distances.</para>
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>The glass tube's glass (#1179): transparent, after the calçada (12).</summary>
        public const int GlassSubMesh = 13;

        /// <summary>The tube's skin, its collars (stiffeners, joints, the glass tube's frames) and the seam along its top.</summary>
        const int TubeSkinSubMesh = RailSubMesh, TubeCollarSubMesh = ConcreteSubMesh, TubeSeamSubMesh = AsphaltSubMesh;

        /// <summary>The tube's centre over the track's line, metres.</summary>
        const float TubeCentreY = TubeProfile.RunningLevelOverLine + TubeProfile.CentreHeight;

        /// <summary>The tube runs drawn through the junction being built, by their ends, so a track used both ways gets one tube (glass seen twice would look darker).</summary>
        readonly List<float4> m_TubeRuns = new List<float4>();

        /// <summary>
        /// Where vacuum tube stations' pods dock along the segment being built (#1179,
        /// <see cref="TubeView.DockOnCurve"/>): each a stretch (from, to) in fractions of its drawn curve,
        /// where the tube is drawn with its upper half glass, even on a closed line, so the docked pods are
        /// seen. Set by RoadMeshPresenter for a segment, empty for everything else.
        /// </summary>
        public readonly List<float2> TubeDocks = new List<float2>();

        /// <summary>Whether a point <paramref name="u"/> along the segment's curve (a fraction) lies in a station's docking stretch.</summary>
        bool Docked(float u)
        {
            foreach (float2 d in TubeDocks)
            {
                if (u >= d.x && u <= d.y) return true;
            }

            return false;
        }

        /// <summary>Whether a railway section is the glass-topped vacuum tube.</summary>
        internal static bool GlazedOf(CrossSection section) =>
            section != null && section.Network == TrackNetwork.Rail && RailSections.RailOf(section) is RailCrossSection rail && rail.Glazed;

        /// <summary>One track's tube along a curve, centred <paramref name="middle"/> to the right of it.</summary>
        void AddTube(in Bezier3 centre, float length, float middle, bool glazed)
        {
            if (!(length > 0.05f)) return;
            // A track used both ways: its two lanes' turns through a junction are one tube. The ends are the tube's own, not
            // the curve's: the two tracks of a line lie either side of one curve, and the second is no repeat of the first.
            float2 start = (centre.A + centre.Right(0f) * middle).xz, end = (centre.D + centre.Right(1f) * middle).xz;
            float4 ends = new float4(start, end), back = new float4(end, start);
            foreach (float4 run in m_TubeRuns)
            {
                if (math.all(math.abs(run - ends) < 0.05f) || math.all(math.abs(run - back) < 0.05f)) return;
            }

            m_TubeRuns.Add(ends);
            PatternAlong(centre.D - centre.A);

            const int sides = TubeProfile.Sides;
            List<TubeStation> stations = TubeProfile.Stations(length);
            int previous = -1;
            float3 previousCentre = default, previousRight = default;
            for (int i = 0; i < stations.Count; i++)
            {
                TubeStation station = stations[i];
                float t = math.saturate(station.Along / length);
                TubeFrame(centre, t, middle, out float3 c, out float3 right);
                int first = m_Vertices.Count;
                for (int k = 0; k < sides; k++)
                {
                    System.Numerics.Vector2 n = TubeProfile.Normal(k, sides);
                    float3 normal = math.normalizesafe(right * n.X + new float3(0f, n.Y, 0f));
                    AddTubeVertex(c + right * (n.X * station.Radius) + Up(n.Y * station.Radius), normal);
                }

                if (previous >= 0 && !InDeckGap(stations[i - 1].Along / length, station.Along / length)) // no tube where its bridge does not stand (#1765)
                {
                    TubeStation before = stations[i - 1];
                    // Glass above where the line is glazed, and at a station between its airlocks (#1179).
                    bool glass = glazed || Docked((before.Along + station.Along) * 0.5f / length);
                    for (int k = 0; k < sides; k++)
                    {
                        int k1 = (k + 1) % sides;
                        int subMesh = before.Collar ? TubeCollarSubMesh : glass && TubeProfile.UpperFace(k, sides) ? GlassSubMesh : TubeSkinSubMesh;
                        System.Numerics.Vector2 mid = TubeProfile.Normal(k, sides) + TubeProfile.Normal(k1, sides);
                        float3 outward = (right + previousRight) * (0.5f * mid.X) + Up(mid.Y);
                        AddTubeQuad(subMesh, previous + k, first + k, first + k1, previous + k1, outward);
                    }

                    if (!glass && !before.Collar)
                    {
                        // The seam along the top: a thin strip on the crown, under the collars.
                        float lift = TubeProfile.Radius + 0.01f;
                        float3 a = previousCentre + Up(lift), b = c + Up(lift);
                        AddTubeFlat(TubeSeamSubMesh,
                            a - previousRight * TubeProfile.SeamHalfWidth, a + previousRight * TubeProfile.SeamHalfWidth,
                            b + right * TubeProfile.SeamHalfWidth, b - right * TubeProfile.SeamHalfWidth);
                    }
                }

                previous = first;
                previousCentre = c;
                previousRight = right;
            }

            if (glazed || TubeDocks.Count > 0) AddTubeInside(centre, length, middle, stations, glazed);
        }

        /// <summary>
        /// Inside the glass tube, seen through the glass: the inner face of its lower
        /// half and the flat floor the pods run over, at the running level; on a closed
        /// line, only at its stations' docks (#1179).
        /// </summary>
        void AddTubeInside(in Bezier3 centre, float length, float middle, List<TubeStation> stations, bool glazed)
        {
            const int sides = TubeProfile.Sides;
            int previous = -1;
            float3 previousCentre = default, previousRight = default;
            float previousAlong = 0f;
            float lastAlong = -1f;
            for (int i = 0; i < stations.Count; i++)
            {
                // Inside, a ring at each stiffener and at the ends is enough: none on the collars' crests.
                TubeStation station = stations[i];
                if (station.Radius > TubeProfile.Radius + 1e-4f) continue;
                if (lastAlong >= 0f && i < stations.Count - 1 && station.Along - lastAlong < 1f) continue;
                lastAlong = station.Along;
                TubeFrame(centre, math.saturate(station.Along / length), middle, out float3 c, out float3 right);
                int first = m_Vertices.Count;
                for (int k = 0; k < sides; k++)
                {
                    System.Numerics.Vector2 n = TubeProfile.Normal(k, sides);
                    float3 inward = -math.normalizesafe(right * n.X + new float3(0f, n.Y, 0f));
                    AddTubeVertex(c + right * (n.X * TubeProfile.InnerRadius) + Up(n.Y * TubeProfile.InnerRadius), inward);
                }

                if (previous >= 0 && !InDeckGap(previousAlong / length, station.Along / length) && (glazed || Docked((previousAlong + station.Along) * 0.5f / length)))
                {
                    for (int k = 0; k < sides; k++)
                    {
                        if (TubeProfile.UpperFace(k, sides)) continue;
                        int k1 = (k + 1) % sides;
                        System.Numerics.Vector2 mid = TubeProfile.Normal(k, sides) + TubeProfile.Normal(k1, sides);
                        float3 inward = -((right + previousRight) * (0.5f * mid.X) + Up(mid.Y));
                        AddTubeQuad(TubeSkinSubMesh, previous + k, first + k, first + k1, previous + k1, inward);
                    }

                    // The floor: the guideway at the running level, its top facing up.
                    float down = -TubeProfile.CentreHeight;
                    float3 a = previousCentre + Up(down), b = c + Up(down);
                    AddTubeFlat(ConcreteSubMesh,
                        a - previousRight * TubeProfile.FloorHalfWidth, a + previousRight * TubeProfile.FloorHalfWidth,
                        b + right * TubeProfile.FloorHalfWidth, b - right * TubeProfile.FloorHalfWidth);
                }

                previous = first;
                previousCentre = c;
                previousRight = right;
                previousAlong = station.Along;
            }
        }

        /// <summary>
        /// The tube's centre at <paramref name="t"/> along a curve, in the map's space (laid on
        /// the ground under its centre, so the tube stays round and level across on a slope; at
        /// its own height on a deck), and the level unit vector to its right.
        /// </summary>
        void TubeFrame(in Bezier3 curve, float t, float middle, out float3 centre, out float3 right)
        {
            float3 p = curve.Position(t);
            right = math.normalizesafe(new float3(curve.Right(t).x, 0f, curve.Right(t).z), new float3(1f, 0f, 0f));
            centre = p + right * middle;
            centre.y = m_OnDeck ? p.y : (MapSession.HasMap ? MapSession.GroundHeight(centre.x, centre.z) : 0f);
            centre.y += TubeCentreY;
        }

        /// <summary>
        /// A dead end's domed cap (#1179) on each tube of a section, instead of a buffer
        /// stop: at <paramref name="end"/>, the tube's end, bulging away from the
        /// section, which runs on in <paramref name="direction"/> (level). The section is
        /// seen from the end (its strips to the right of <paramref name="direction"/>).
        /// </summary>
        public void AddTubeEnds(float3 end, float3 direction, CrossSection section, bool deck)
        {
            if (section == null) return;
            float3 along = math.normalizesafe(new float3(direction.x, 0f, direction.z), new float3(0f, 0f, 1f));
            float3 right = Bezier3.RightOf(along);
            float3 outward = -along;
            float baseY = deck ? end.y : 0f;
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                if (section.Lanes[k].Type != LaneType.Rail) continue;
                float2 edges = section.LaneEdges(k);
                float3 c = end + right * ((edges.x + edges.y) * 0.5f);
                c.y = deck ? baseY : (MapSession.HasMap ? MapSession.GroundHeight(c.x, c.z) : 0f);
                c.y += TubeCentreY;
                AddTubeCap(c, outward, right);
            }
        }

        /// <summary>A half ellipsoid on a tube's end at <paramref name="c"/>, bulging out along <paramref name="outward"/>.</summary>
        void AddTubeCap(float3 c, float3 outward, float3 right)
        {
            const int sides = TubeProfile.Sides;
            int previous = -1;
            for (int i = 0; i < TubeProfile.CapRings; i++)
            {
                TubeProfile.CapRing(i, out float along, out float radius, out System.Numerics.Vector2 n);
                int first = m_Vertices.Count;
                for (int k = 0; k < sides; k++)
                {
                    System.Numerics.Vector2 p = TubeProfile.Normal(k, sides);
                    float3 radial = right * p.X + Up(p.Y);
                    AddTubeVertex(c + outward * along + radial * radius, math.normalizesafe(outward * n.X + radial * n.Y));
                }

                if (previous >= 0)
                {
                    for (int k = 0; k < sides; k++)
                    {
                        int k1 = (k + 1) % sides;
                        System.Numerics.Vector2 m = TubeProfile.Normal(k, sides) + TubeProfile.Normal(k1, sides);
                        AddTubeQuad(TubeSkinSubMesh, previous + k, first + k, first + k1, previous + k1, outward * 0.5f + right * (0.5f * m.X) + Up(0.5f * m.Y));
                    }
                }

                previous = first;
            }

            // The tip.
            TubeProfile.CapRing(TubeProfile.CapRings, out float tipAlong, out _, out _);
            int tip = m_Vertices.Count;
            AddTubeVertex(c + outward * tipAlong, outward);
            for (int k = 0; k < sides; k++)
            {
                int k1 = (k + 1) % sides;
                AddTubeTriangle(TubeSkinSubMesh, previous + k, previous + k1, tip, outward);
            }
        }

        /// <summary>A flat strip's quad facing up (the seam, the floor), at the heights given: not laid on the ground again.</summary>
        void AddTubeFlat(int subMesh, float3 p0, float3 p1, float3 p2, float3 p3)
        {
            var up = new float3(0f, 1f, 0f);
            int first = AddTubeVertex(p0, up);
            AddTubeVertex(p1, up);
            AddTubeVertex(p2, up);
            AddTubeVertex(p3, up);
            AddTubeQuad(subMesh, first, first + 1, first + 2, first + 3, up);
        }

        int AddTubeVertex(float3 p, float3 normal)
        {
            m_Vertices.Add(p);
            m_Normals.Add(normal);
            m_Uvs.Add(PatternUv(p));
            return m_Vertices.Count - 1;
        }

        /// <summary>A quad of shared vertices, wound to face <paramref name="outward"/>.</summary>
        void AddTubeQuad(int subMesh, int i0, int i1, int i2, int i3, float3 outward)
        {
            AddTubeTriangle(subMesh, i0, i1, i2, outward);
            AddTubeTriangle(subMesh, i0, i2, i3, outward);
        }

        void AddTubeTriangle(int subMesh, int i0, int i1, int i2, float3 outward)
        {
            float3 p0 = m_Vertices[i0], p1 = m_Vertices[i1], p2 = m_Vertices[i2];
            // Unity's front faces wind clockwise, which makes cross(p1-p0, p2-p0) the outward normal.
            if (math.dot(math.cross(p1 - p0, p2 - p0), outward) < 0f)
            {
                (i1, i2) = (i2, i1);
            }

            List<int> triangles = m_Triangles[subMesh];
            triangles.Add(i0);
            triangles.Add(i1);
            triangles.Add(i2);
        }
    }
}
