using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rendering;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// The traffic signals (issue #1124): where each approach's posts, mast arm and heads stand is
    /// worked out once per network, signal settings and ground, sorted into map chunks; each frame
    /// only the chunks in a camera's view, within <see cref="SignalReach"/>, are drawn, with the lamp
    /// of their phase lit. Before, every signalled junction of the map was laid out again every
    /// frame, each looking through every lane of the network twice: seconds a frame on a 78 km map
    /// whose motorway junctions count as signalled.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        // The traffic signal model (core.europe-city/traffic-signal, Tools/assets/europe_city.py):
        // a post, its head facing +Z, lamps 0.1 m across at these heights, 0.37 m in front of the post.
        const float RedLamp = 3.25f, AmberLamp = 2.95f, GreenLamp = 2.65f, LampForward = 0.42f, LampSize = 0.2f;

        /// <summary>Height of a mast arm over the road, and the thickness of its tube and head, metres (#1132).</summary>
        const float ArmHeight = 5.6f, ArmThickness = 0.18f;

        /// <summary>Signals farther than this from every camera are not drawn, metres (a 3 m post is under a pixel there).</summary>
        const float SignalReach = 2000f;

        /// <summary>One approach to a signalled junction: its turns (for the phase), its posts and its arm's heads.</summary>
        struct SignalApproach
        {
            public int Node;
            public int TurnStart, TurnCount;
            public int PostStart, PostCount;
            public int HeadStart, HeadCount;
        }

        readonly List<SignalApproach> m_SignalApproaches = new();
        readonly List<int> m_SignalTurns = new();
        readonly List<(Vector3 at, float yaw, Quaternion turn)> m_SignalPosts = new();
        readonly List<(Vector3 at, Quaternion turn)> m_SignalHeads = new();

        /// <summary>The approaches in map chunks, and each chunk's bounds.</summary>
        readonly InstanceChunks m_SignalChunks = new();
        readonly List<Bounds> m_SignalChunkBounds = new();
        readonly List<float> m_SignalX = new(), m_SignalZ = new();

        /// <summary>The masts, arms and heads, which stand still: drawn chunk by chunk.</summary>
        readonly ChunkedInstances m_SignalSteel = new();

        TrafficNetwork m_SignalsFor;
        uint m_SignalsControl;
        bool m_SignalsLeft;
        readonly GroundWatch m_SignalGround = new();

        // Scratch for the layout.
        readonly List<Matrix4x4> m_Steel = new();
        readonly List<float> m_ApproachSides = new();
        readonly List<float> m_OpposingSides = new();
        readonly Dictionary<long, (float3 end, float2 heading, float side, bool left)> m_Approaches = new();
        readonly List<ApproachLane> m_ApproachLanes = new();
        readonly List<int> m_ApproachIds = new();
        readonly Dictionary<int, List<int>> m_Incoming = new(), m_Outgoing = new();
        CatalogAsset m_Signal;
        int m_SignalFor = -1;

        /// <summary>
        /// One traffic signal per approach to a signalled junction (the lanes that arrive side by side, one way, <see cref="SignalApproaches"/>, #1132): the
        /// package's model on the kerb side of the outermost lane, at the stop
        /// line, facing the drivers, with the lamp of its phase lit (green or
        /// amber if any lane of the road may go, else red). While no model is
        /// loaded, a coloured box stands in where the head would be.
        /// </summary>
        void DrawSignals(TrafficSim sim)
        {
            using var timing = DrawTimings.Measure(DrawTimings.Signals);
            m_Green.Clear();
            m_Amber.Clear();
            m_Red.Clear();
            if (m_SignalFor != AssetCatalog.Generation)
            {
                m_Signal = AssetCatalog.Current.FindLoose("traffic-signal");
                m_SignalFor = AssetCatalog.Generation;
            }

            TrafficNetwork network = sim.Network;
            bool driveOnLeft = Core.Setup.GameSetup.Current.TrafficSides.Road == Core.Setup.TrafficSide.Left;
            TerrainMap map = MapSession.Current;
            TramSignalStyle tramStyle = CurrentTramStyle(); // #1259
            if (network != m_SignalsFor || network.ControlRevision != m_SignalsControl || driveOnLeft != m_SignalsLeft || m_SignalGround.Moved(map) ||
                tramStyle != m_TramStyle)
            {
                m_SignalsFor = network;
                m_SignalsControl = network.ControlRevision;
                m_SignalsLeft = driveOnLeft;
                m_TramStyle = tramStyle;
                using (m_SignalGround.Watching(map)) LayOutSignals(sim, network, driveOnLeft);
            }

            DrawStopSignals(sim); // tram stop signals (#1561): TrafficPresenter.StopSignals.cs
            if (m_SignalApproaches.Count == 0 && m_TramHeads.Count == 0 && m_PointsIndicators.Count == 0 && m_BlockHeads.Count == 0 && m_StopHeads.Count == 0) return;
            Material steel = CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f));
            m_SignalSteel.Draw(new RenderParams(steel) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true }, m_Cube, 0, SignalReach);

            int[] order = m_SignalChunks.Order;
            for (int c = 0; c < m_SignalChunks.Chunks.Count; c++)
            {
                Bounds bounds = m_SignalChunkBounds[c];
                if (!ViewCulling.InView(bounds) || ViewCulling.Distance(bounds) > SignalReach) continue;
                InstanceChunks.Chunk chunk = m_SignalChunks.Chunks[c];
                for (int k = chunk.Start; k < chunk.Start + chunk.Count; k++) DrawApproach(sim, network, m_SignalApproaches[order[k]]);
            }

            Draw(m_Green, CityMaterials.UnlitInFog(new Color(0.1f, 0.9f, 0.2f)));
            Draw(m_Amber, CityMaterials.UnlitInFog(new Color(1f, 0.7f, 0.1f)));
            Draw(m_Red, CityMaterials.UnlitInFog(new Color(0.95f, 0.1f, 0.1f)));
            DrawTramSignals(sim, network); // #1259: TrafficPresenter.TramSignals.cs
        }

        /// <summary>One approach this frame: its lamp lit by its junction's phase, its posts' models.</summary>
        void DrawApproach(TrafficSim sim, TrafficNetwork network, in SignalApproach approach)
        {
            Intersection node = network.Intersections[approach.Node];
            if (node.Control != IntersectionControl.Signal || node.Signals == null) return;
            (int stage, SignalPhase phase, _) = sim.SignalState(node.Id); // the plan, or an emergency vehicle's pre-emption
            bool go = false;
            for (int t = approach.TurnStart; t < approach.TurnStart + approach.TurnCount && !go; t++)
            {
                go |= node.Signals.Allows(stage, m_SignalTurns[t], out _);
            }

            List<Matrix4x4> lit = phase == SignalPhase.Amber && go ? m_Amber : phase == SignalPhase.Green && go ? m_Green : m_Red;
            float lampHeight = lit == m_Green ? GreenLamp : lit == m_Amber ? AmberLamp : RedLamp;
            for (int p = approach.PostStart; p < approach.PostStart + approach.PostCount; p++)
            {
                (Vector3 post, float yaw, Quaternion turn) = m_SignalPosts[p];
                if (m_Signal != null && AssetModels.Draw(m_Signal.Key, post, yaw))
                {
                    lit.Add(Matrix4x4.TRS(post + turn * new Vector3(0f, lampHeight, LampForward), turn, Vector3.one * LampSize));
                }
                else
                {
                    lit.Add(Matrix4x4.TRS(post + Vector3.up * (RedLamp + 0.2f), turn, Vector3.one * 0.6f));
                }
            }

            for (int h = approach.HeadStart; h < approach.HeadStart + approach.HeadCount; h++)
            {
                (Vector3 head, Quaternion turn) = m_SignalHeads[h];
                lit.Add(Matrix4x4.TRS(head + turn * new Vector3(0f, 0.15f, LampForward * 0.5f), turn, Vector3.one * LampSize));
            }
        }

        /// <summary>
        /// Where every signalled approach's posts, arm and heads stand (#1132), worked out once: the lanes
        /// into and out of each signalled junction found in one pass over the lanes, not two per approach.
        /// </summary>
        void LayOutSignals(TrafficSim sim, TrafficNetwork network, bool driveOnLeft)
        {
            m_TramHeads.Clear();
            m_TramHeadTurns.Clear();
            m_SignalApproaches.Clear();
            m_SignalTurns.Clear();
            m_SignalPosts.Clear();
            m_SignalHeads.Clear();
            m_Steel.Clear();
            m_SignalX.Clear();
            m_SignalZ.Clear();
            foreach (List<int> list in m_Incoming.Values) list.Clear();
            foreach (List<int> list in m_Outgoing.Values) list.Clear();

            bool any = false;
            foreach (Intersection node in network.Intersections)
            {
                if (node.Control != IntersectionControl.Signal) continue;
                any = true;
                if (!m_Incoming.ContainsKey(node.Id)) m_Incoming[node.Id] = new List<int>();
                if (!m_Outgoing.ContainsKey(node.Id)) m_Outgoing[node.Id] = new List<int>();
            }

            if (any)
            {
                foreach (Lane lane in network.Lanes)
                {
                    if (lane.IsWalkway) continue;
                    if (m_Incoming.TryGetValue(lane.To, out List<int> into)) into.Add(lane.Id);
                    if (m_Outgoing.TryGetValue(lane.From, out List<int> outOf)) outOf.Add(lane.Id);
                }
            }

            for (int n = 0; any && n < network.Intersections.Count; n++)
            {
                Intersection node = network.Intersections[n];
                if (node.Control != IntersectionControl.Signal) continue;
                LayOutJunction(network, n, node, driveOnLeft);
                LayOutTramHeads(network, node, n, driveOnLeft); // #1259
            }

            m_SignalChunks.Group(m_SignalX, m_SignalZ, m_SignalApproaches.Count);
            m_SignalChunkBounds.Clear();
            int[] order = m_SignalChunks.Order;
            foreach (InstanceChunks.Chunk chunk in m_SignalChunks.Chunks)
            {
                var bounds = new Bounds();
                bool first = true;
                for (int k = chunk.Start; k < chunk.Start + chunk.Count; k++)
                {
                    SignalApproach a = m_SignalApproaches[order[k]];
                    for (int p = a.PostStart; p < a.PostStart + a.PostCount; p++) Grow(ref bounds, ref first, m_SignalPosts[p].at);
                    for (int h = a.HeadStart; h < a.HeadStart + a.HeadCount; h++) Grow(ref bounds, ref first, m_SignalHeads[h].at);
                }

                // The post and its head reach up from its foot; an arm's head hangs at its height.
                bounds.Expand(new Vector3(2f, 0f, 2f));
                bounds.SetMinMax(bounds.min - Vector3.up, bounds.max + Vector3.up * (ArmHeight + 1f));
                m_SignalChunkBounds.Add(bounds);
            }

            LayOutPointsIndicators(sim, driveOnLeft); // #1259
            LayOutLoopIndicators(sim, driveOnLeft); // #1279
            LayOutBlockHeads(sim, driveOnLeft); // single-track signals, #1259 with #1263
            m_SignalSteel.Set(m_Cube, m_Steel);
            m_Steel.Clear();
        }

        static void Grow(ref Bounds bounds, ref bool first, Vector3 point)
        {
            if (first)
            {
                bounds = new Bounds(point, Vector3.zero);
                first = false;
            }
            else
            {
                bounds.Encapsulate(point);
            }
        }

        /// <summary>What a signal by a road stands on: the ground, or the road's own height on a bridge or in a tunnel (#1679), as a railway's signals do.</summary>
        static float SignalFoot(float roadY, float2 at) => (float)Core.Rail.TrackEnds.StandHeight(roadY, MapSession.GroundHeight(at.x, at.y));

        void LayOutJunction(TrafficNetwork network, int nodeIndex, Intersection node, bool driveOnLeft)
        {
            m_Approaches.Clear();
            // Each lane has a key of its own, so the road cannot say which lanes make one approach: their stop lines do.
            m_ApproachLanes.Clear();
            m_ApproachIds.Clear();
            foreach (int laneId in m_Incoming[node.Id])
            {
                Lane lane = network.Lanes[laneId];
                if (HasOwnTramHead(lane)) continue; // tram track has a head of its own (#1259)
                float2 h = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                m_ApproachLanes.Add(new ApproachLane(lane.Path.End.x, lane.Path.End.z, h.x, h.y));
                m_ApproachIds.Add(laneId);
            }

            int[] approachOf = SignalApproaches.Group(m_ApproachLanes);
            for (int a = 0; a < approachOf.Length; a++)
            {
                Lane lane = network.Lanes[m_ApproachIds[a]];
                long approachKey = approachOf[a];

                // The kerb side of travel: right where traffic keeps right, on this road (#1729).
                bool left = driveOnLeft != lane.OtherSide;
                float2 heading = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                float2 kerb = left ? new float2(-heading.y, heading.x) : new float2(heading.y, -heading.x);
                float side = math.dot(lane.Path.End.xz, kerb);
                // The post goes by the lane nearest the kerb (parked cars stand beside it, so it goes outside them).
                if (m_Approaches.TryGetValue(approachKey, out var approach) && side <= approach.side) continue;
                m_Approaches[approachKey] = (lane.Path.End, heading, side, left);
            }

            List<int> outgoing = m_Outgoing[node.Id];
            foreach (var entry in m_Approaches)
            {
                (float3 end, float2 heading, float kerbSide, bool left) = entry.Value;
                float2 kerb = left ? new float2(-heading.y, heading.x) : new float2(heading.y, -heading.x);
                float2 facing = -heading;   // towards the drivers
                float yaw = AssetModels.YawOf(facing);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);

                var record = new SignalApproach
                {
                    Node = nodeIndex, TurnStart = m_SignalTurns.Count, PostStart = m_SignalPosts.Count, HeadStart = m_SignalHeads.Count,
                };

                // The road may go if any of its lanes may: every turn of every lane of the approach.
                // Where the lanes of this approach and of the opposing carriageway lie across the road (#1132).
                m_ApproachSides.Clear();
                m_OpposingSides.Clear();
                for (int a = 0; a < approachOf.Length; a++)
                {
                    if (approachOf[a] != entry.Key) continue;
                    m_ApproachSides.Add(math.dot(new float2(m_ApproachLanes[a].X, m_ApproachLanes[a].Z), kerb));
                    foreach (int t in network.Lanes[m_ApproachIds[a]].TurnsAtEnd) m_SignalTurns.Add(t);
                }

                foreach (int otherId in outgoing)
                {
                    Lane other = network.Lanes[otherId];
                    float2 oh = math.normalizesafe(other.Path.StartHeading, new float2(0f, 1f));
                    float2 d = other.Path.Start.xz - end.xz;
                    if (math.dot(oh, heading) < -math.cos(math.radians(SignalApproaches.HeadingDegrees)) &&
                        math.abs(math.dot(d, heading)) <= SignalApproaches.AcrossMetres && math.abs(math.dot(d, kerb)) <= SignalApproaches.AcrossMetres)
                    {
                        m_OpposingSides.Add(math.dot(other.Path.Start.xz, kerb));
                    }
                }

                SignalPostPlan plan = SignalPosts.Plan(m_ApproachSides, m_OpposingSides);

                void Post(float across)
                {
                    float2 xz = end.xz + kerb * (across - kerbSide);
                    m_SignalPosts.Add((new Vector3(xz.x, SignalFoot(end.y, xz), xz.y), yaw, turn));
                }

                Post(plan.KerbAcross);
                if (plan.HasMedian)
                {
                    Post(plan.MedianAcross);
                }

                if (plan.HasArm)
                {
                    // A mast on the kerb post, an arm across the lanes, and a head with the lit lamp over each lane.
                    float2 mast = end.xz + kerb * (plan.ArmFrom - kerbSide);
                    float2 tip = end.xz + kerb * (plan.ArmTo - kerbSide);
                    float ground = SignalFoot(end.y, mast);
                    float length = math.max(math.distance(mast, tip), 0.1f);
                    float2 middle = (mast + tip) * 0.5f;
                    Quaternion along = Quaternion.Euler(0f, AssetModels.YawOf(kerb), 0f);
                    m_Steel.Add(Matrix4x4.TRS(new Vector3(mast.x, ground + ArmHeight * 0.5f, mast.y), Quaternion.identity, new Vector3(ArmThickness, ArmHeight, ArmThickness)));
                    m_Steel.Add(Matrix4x4.TRS(new Vector3(middle.x, ground + ArmHeight, middle.y), along, new Vector3(ArmThickness, ArmThickness, length)));
                    foreach (float laneAcross in m_ApproachSides)
                    {
                        float2 at = end.xz + kerb * (laneAcross - kerbSide);
                        var head = new Vector3(at.x, ground + ArmHeight - 0.5f, at.y);
                        m_Steel.Add(Matrix4x4.TRS(head, turn, new Vector3(0.35f, 0.9f, 0.3f)));
                        m_SignalHeads.Add((head, turn));
                    }
                }

                record.TurnCount = m_SignalTurns.Count - record.TurnStart;
                record.PostCount = m_SignalPosts.Count - record.PostStart;
                record.HeadCount = m_SignalHeads.Count - record.HeadStart;
                m_SignalApproaches.Add(record);
                m_SignalX.Add(end.x);
                m_SignalZ.Add(end.z);
            }
        }
    }
}
