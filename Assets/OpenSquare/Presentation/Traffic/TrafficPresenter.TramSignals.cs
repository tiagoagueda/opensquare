using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rendering;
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
    /// Tram signal heads and points indicators (#1259; docs/design/TRAFFIC.md "Tram signals"): a head of
    /// the ruleset's regional style (<see cref="TramSignalRules"/>) on a post beside each tram track into
    /// a signalled junction, at its stop line, its lamps lit by Core's <see cref="TramSignals.LampsOf"/>;
    /// and an indicator beside the track before each set of facing points, showing which way they lie
    /// (<see cref="TramPoints"/>). Laid out with the car signals (<see cref="LayOutSignals"/>); where the
    /// tram heads stand alone, tram track has no car head of its own any more.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        /// <summary>Head centre height and post offset from the track's centre line, metres.</summary>
        const float TramHeadHeight = 3.1f, TramPostAside = 1.9f;

        /// <summary>
        /// A lit lamp's thickness, how far it stands proud of its lens face, and the face of the plain plate drawn
        /// when there is no model, metres: the lamp sits on its lens, not in front of it (#1259 review).
        /// </summary>
        const float TramLampDepth = 0.004f, TramLampProud = 0.003f, TramPlateDepth = 0.08f;

        /// <summary>Points indicators stand this far before the points, and their plate this high, metres.</summary>
        const float PointsBefore = 8f, PointsHeight = 2.4f;

        struct TramHead
        {
            public int Node;
            public int TurnStart, TurnCount;
            public Vector3 At;
            public Quaternion Turn;
            public float Yaw;
        }

        struct PointsIndicator
        {
            public int Lane;
            public Vector3 At;
            public Quaternion Turn;
            public float Yaw;
        }

        readonly List<TramHead> m_TramHeads = new();
        readonly List<int> m_TramHeadTurns = new();
        readonly List<PointsIndicator> m_PointsIndicators = new();
        readonly List<Matrix4x4> m_TramLit = new(), m_TramLitRound = new(), m_TramPlates = new();
        Mesh m_TramDisc;
        TramSignalStyle m_TramStyle;
        CatalogAsset m_TramModel, m_PointsModel;
        int m_TramModelFor = -1;
        TramSignalStyle m_TramModelStyle;

        /// <summary>The tram signal style in force: the ruleset's, for the map's country.</summary>
        static TramSignalStyle CurrentTramStyle() => TramSignalRules.StyleFor(MapSession.Current?.Territory?.Country ?? string.Empty);

        /// <summary>Whether a lane of a signalled junction's approach is left to its tram head (not grouped into a car head's approach).</summary>
        bool HasOwnTramHead(Lane lane) => lane.Kind == LaneKind.Tram && TramSignals.ReplacesCarHead(m_TramStyle);

        /// <summary>A tram head by each tram track into the signalled junction <paramref name="node"/>, at its stop line.</summary>
        void LayOutTramHeads(TrafficNetwork network, Intersection node, int nodeIndex, bool driveOnLeft)
        {
            if (!TramSignals.HasTramHeads(m_TramStyle))
            {
                return;
            }

            foreach (int laneId in m_Incoming[node.Id])
            {
                Lane lane = network.Lanes[laneId];
                if (lane.Kind != LaneKind.Tram) continue;
                float2 heading = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                float2 aside = driveOnLeft ? new float2(-heading.y, heading.x) : new float2(heading.y, -heading.x); // the kerb side of the track
                float2 xz = lane.Path.End.xz + aside * TramPostAside;
                float yaw = AssetModels.YawOf(-heading); // facing the driver
                float ground = MapSession.GroundHeight(xz.x, xz.y);
                var head = new TramHead
                {
                    Node = nodeIndex, TurnStart = m_TramHeadTurns.Count, Turn = Quaternion.Euler(0f, yaw, 0f), Yaw = yaw,
                    At = new Vector3(xz.x, ground + TramHeadHeight, xz.y),
                };
                foreach (int t in lane.TurnsAtEnd)
                {
                    if (!network.Turns[t].IsWalking) m_TramHeadTurns.Add(t);
                }

                head.TurnCount = m_TramHeadTurns.Count - head.TurnStart;
                m_TramHeads.Add(head);
                m_Steel.Add(Matrix4x4.TRS(new Vector3(xz.x, ground + TramHeadHeight * 0.5f, xz.y), Quaternion.identity,
                    new Vector3(0.12f, TramHeadHeight, 0.12f))); // its post
            }
        }

        /// <summary>An indicator before each set of facing tram points, beside the track.</summary>
        void LayOutPointsIndicators(TrafficSim sim, bool driveOnLeft)
        {
            m_PointsIndicators.Clear();
            if (sim == null || !TramSignals.HasTramHeads(m_TramStyle))
            {
                return;
            }

            foreach (KeyValuePair<int, (int[] turns, PointsLie[] lies)> points in sim.FacingTramPoints)
            {
                Lane lane = sim.Network.Lanes[points.Key];
                float2 heading = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                float2 aside = driveOnLeft ? new float2(-heading.y, heading.x) : new float2(heading.y, -heading.x);
                float back = math.min(PointsBefore, lane.Length * 0.5f);
                float2 xz = lane.Path.End.xz - heading * back + aside * TramPostAside;
                float yaw = AssetModels.YawOf(-heading);
                float ground = MapSession.GroundHeight(xz.x, xz.y);
                m_PointsIndicators.Add(new PointsIndicator
                {
                    Lane = points.Key, Turn = Quaternion.Euler(0f, yaw, 0f), Yaw = yaw, At = new Vector3(xz.x, ground + PointsHeight, xz.y),
                });
                m_Steel.Add(Matrix4x4.TRS(new Vector3(xz.x, ground + PointsHeight * 0.5f, xz.y), Quaternion.identity, new Vector3(0.1f, PointsHeight, 0.1f)));
            }
        }

        /// <summary>The tram heads and points indicators this frame, after the car signals.</summary>
        void DrawTramSignals(TrafficSim sim, TrafficNetwork network)
        {
            if (m_TramHeads.Count == 0 && m_PointsIndicators.Count == 0)
            {
                return;
            }

            if (m_TramModelFor != AssetCatalog.Generation || m_TramModelStyle != m_TramStyle)
            {
                string model = TramSignals.ModelOf(m_TramStyle);
                m_TramModel = model != null ? AssetCatalog.Current.FindLoose(model) : null;
                m_PointsModel = AssetCatalog.Current.FindLoose(TramSignals.PointsModel);
                m_TramModelFor = AssetCatalog.Generation;
                m_TramModelStyle = m_TramStyle;
            }

            m_TramLit.Clear();
            m_TramLitRound.Clear();
            m_TramPlates.Clear();
            bool flashOn = (int)(Time.time * 2f) % 2 == 0;
            Vector3 eye = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            float reach = SignalReach * 0.5f;
            (float plateWidth, float plateHeight) = TramSignals.PlateOf(m_TramStyle);

            foreach (TramHead head in m_TramHeads)
            {
                if ((head.At - eye).sqrMagnitude > reach * reach) continue;
                Intersection node = network.Intersections[head.Node];
                if (node.Control != IntersectionControl.Signal || node.Signals == null) continue;
                (int stage, SignalPhase phase, _) = sim.SignalState(node.Id);
                TramDirections allowed = TramDirections.None;
                for (int t = head.TurnStart; t < head.TurnStart + head.TurnCount; t++)
                {
                    int turn = m_TramHeadTurns[t];
                    if (node.Signals.Allows(stage, turn, out _)) allowed |= DirectionOf(network.Turns[turn].Kind);
                }

                // The model's origin is At (its depth centred there), its lens faces LensFace in front; a plain plate is centred on At.
                float face = TramSignals.LensFace;
                if (m_TramModel == null || !AssetModels.Draw(m_TramModel.Key, head.At - Vector3.up * (plateHeight * 0.5f), head.Yaw))
                {
                    m_TramPlates.Add(Matrix4x4.TRS(head.At, head.Turn, new Vector3(plateWidth, plateHeight, TramPlateDepth)));
                    face = TramPlateDepth * 0.5f;
                }

                AddLamps(TramSignals.LampsOf(m_TramStyle, phase, allowed), m_TramStyle, head.At, head.Turn, face, false, flashOn);
            }

            foreach (PointsIndicator indicator in m_PointsIndicators)
            {
                if ((indicator.At - eye).sqrMagnitude > reach * reach) continue;
                float face = TramSignals.LensFace;
                if (m_PointsModel == null || !AssetModels.Draw(m_PointsModel.Key, indicator.At - Vector3.up * (TramSignals.PointsPlate.height * 0.5f), indicator.Yaw))
                {
                    m_TramPlates.Add(Matrix4x4.TRS(indicator.At, indicator.Turn, new Vector3(TramSignals.PointsPlate.width, TramSignals.PointsPlate.height, TramPlateDepth)));
                    face = TramPlateDepth * 0.5f;
                }

                AddLamps(sim.TramPoints.LampsAt(indicator.Lane, sim.Tick), TramSignalStyle.Bars, indicator.At, indicator.Turn, face, true, flashOn);
            }

            Draw(m_TramPlates, CityMaterials.Lit(new Color(0.06f, 0.06f, 0.07f)));
            Material lit = TramSignals.YellowLamps(m_TramStyle) ? CityMaterials.Unlit(new Color(1f, 0.78f, 0.15f)) : CityMaterials.Unlit(new Color(0.95f, 0.95f, 0.88f));
            Draw(m_TramLit, lit);
            DrawTramDiscs(lit);
        }

        /// <summary>The round lit lamps, as flat discs on their lenses (Unity's cylinder, squashed).</summary>
        void DrawTramDiscs(Material material)
        {
            if (m_TramLitRound.Count == 0) return;
            if (m_TramDisc == null) m_TramDisc = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            var parameters = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
            for (int start = 0; start < m_TramLitRound.Count; start += Batch)
            {
                int count = Mathf.Min(Batch, m_TramLitRound.Count - start);
                m_TramLitRound.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(m_TramDisc, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_TramDisc, 0, m_Buffer, count);
            }
        }

        static TramDirections DirectionOf(TurnKind kind) => kind switch
        {
            TurnKind.Left => TramDirections.Left,
            TurnKind.Right => TramDirections.Right,
            TurnKind.UTurn => TramDirections.Left,
            _ => TramDirections.Straight,
        };

        /// <summary>
        /// The lit lamps of one head or indicator: thin bars and discs lying on its lenses, <paramref name="face"/>
        /// in front of <paramref name="centre"/>, each centred on its lens (the model's lenses stay dark).
        /// </summary>
        void AddLamps(TramLamps lamps, TramSignalStyle style, Vector3 centre, Quaternion turn, float face, bool points, bool flashOn)
        {
            if (lamps == TramLamps.None || ((lamps & TramLamps.Flashing) != 0 && !flashOn))
            {
                return;
            }

            // The model faces +Z, towards the driver, so the driver's right is the model's -X.
            Vector3 right = turn * Vector3.left;
            Vector3 normal = turn * Vector3.forward;
            for (int bit = 0; bit < 15; bit++)
            {
                var lamp = (TramLamps)(1 << bit);
                if ((lamps & lamp) == 0) continue;
                TramLampShape shape = TramSignals.ShapeOf(style, lamp, points);
                if (shape.Length <= 0f) continue;
                Vector3 at = centre + right * shape.X + Vector3.up * shape.Y + normal * (face + TramLampProud + TramLampDepth * 0.5f);
                if (shape.Round)
                {
                    // Unity's cylinder is 1 m across and 2 m tall along its Y: its axis turned to the driver.
                    m_TramLitRound.Add(Matrix4x4.TRS(at, Quaternion.LookRotation(Vector3.up, normal), new Vector3(shape.Length, TramLampDepth * 0.5f, shape.Length)));
                    continue;
                }

                float angle = math.radians(shape.Angle);
                Vector3 along = right * math.cos(angle) + Vector3.up * math.sin(angle);
                m_TramLit.Add(Matrix4x4.TRS(at, Quaternion.LookRotation(normal, along), new Vector3(shape.Width, shape.Length, TramLampDepth)));
            }
        }
    }
}
