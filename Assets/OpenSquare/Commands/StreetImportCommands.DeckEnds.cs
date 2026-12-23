using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A real map's streets and railways joined to the landmarks' decks (issue
    /// #925), as the tools join an approach: the landmarks stand before the
    /// city is imported, so a street a landmark's deck carries (the bridge
    /// itself, in OpenStreetMap) is left out, the part of a street running onto
    /// a deck is cut off where the deck takes over, and a street ending near a
    /// deck's end is joined to it, at the deck's height (a viaduct up to a deck
    /// in the air) and along its heading. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>Pieces left out because a landmark's deck is that street, pieces cut where a deck takes over, and pieces joined to a deck's end.</summary>
        public int Carried { get; private set; }
        public int CutAtDecks { get; private set; }
        public int JoinedToDecks { get; private set; }

        /// <summary>
        /// The ways (OpenStreetMap's ids) behind those pieces: left out, cut at a deck, joined
        /// to a deck's end without a cut. The city import adds them up over its batches
        /// (<see cref="DeckImportTally"/>), counting each way once, in its progress and its summary.
        /// </summary>
        [Net.NotSent] public HashSet<long> CarriedWays { get; private set; } = new HashSet<long>();
        [Net.NotSent] public HashSet<long> CutWays { get; private set; } = new HashSet<long>();
        [Net.NotSent] public HashSet<long> JoinedWays { get; private set; } = new HashSet<long>();

        /// <summary>The placed decks, read once before the pieces are built.</summary>
        sealed class DeckJoin
        {
            public readonly List<DeckEnds.Line> Lines = new List<DeckEnds.Line>();
            public readonly List<DeckEnd> Ends = new List<DeckEnd>();

            /// <summary>The deck each of <see cref="Lines"/> was read from.</summary>
            public readonly List<Bezier3> Curves = new List<Bezier3>();
        }

        /// <summary>Edge numbers for pieces fitted to a deck, each its own even grade: below OSM's, which count up from 0.</summary>
        [Net.NotSent] int m_NextFittedEdge = -1;

        static DeckJoin ReadDecks(EntityManager em)
        {
            List<LandmarkDeckEnd> ends = RoadNetworkEditor.LandmarkDeckEnds(em);
            if (ends.Count == 0) return null;
            var join = new DeckJoin();
            foreach (LandmarkDeckEnd end in ends) join.Ends.Add(end.ToDeckEnd());
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);
            foreach (Entity segment in segments)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
                var line = new DeckEnds.Line
                {
                    Network = NetworkOf(SegmentCrossSection.Read(em, segment)),
                    Reach = SegmentCrossSection.HalfWidth(em, segment) + DeckEnds.ImportReach,
                };
                const int samples = 8;
                for (int i = 0; i <= samples; i++)
                {
                    float3 p = curve.Position(i / (float)samples);
                    line.Points.Add((p.x, p.y, p.z));
                }

                join.Lines.Add(line);
                join.Curves.Add(curve);
            }

            return join;
        }

        /// <summary>
        /// Settles, over all the pieces of an import before its first batch, which join a landmark's deck and which the deck is
        /// (<see cref="OsmDeckJoins"/>). Before the heights are planned, so a street joined to a deck is planned to its height.
        /// </summary>
        public static void JoinToDecks(EntityManager em, IReadOnlyList<OsmStreetPiece> pieces)
        {
            DeckJoin decks = ReadDecks(em);
            if (decks == null) return;
            var sections = new OsmStreetSections { RailSides = Core.Setup.GameSetup.Current.TrafficSides };
            OsmDeckJoins.Mark(pieces, decks.Lines, decks.Ends, piece => NetworkOf(sections.For(piece.Profile)), GroundAt);
        }

        /// <summary>
        /// Bars the turns from one one-way road at a landmark's deck end straight back into another (#1205). OSM has a motorway bridge's two
        /// carriageways apart; the landmark's deck is one road with one node at its end, where both meet, and routes turned round there
        /// across the motorway: every stuck car of the Sacavem test run was on one. Again after each batch, as a road cut by a later
        /// crossing is a new one there.
        /// </summary>
        static void BarHairpins(EntityManager em)
        {
            var rules = new List<JunctionLaneRule>();
            var entering = new List<(Entity Road, float2 Away)>();
            var leaving = new List<(Entity Road, float2 Away)>();
            foreach (LandmarkDeckEnd end in RoadNetworkEditor.LandmarkDeckEnds(em))
            {
                if (end.Free || end.DeckNetwork != DeckNetwork.Road) continue;
                entering.Clear();
                leaving.Clear();
                foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(end.Node, isReadOnly: true))
                {
                    Entity road = arm.Segment;
                    if (road == end.Segment || !em.Exists(road) || em.HasComponent<LandmarkDeck>(road)) continue;
                    CrossSection section = SegmentCrossSection.Read(em, road);
                    if (!section.IsOneWay) continue;
                    RoadSegment data = em.GetComponentData<RoadSegment>(road);
                    bool fromHere = data.Start == end.Node;
                    float3 away = fromHere ? data.Curve.Direction(0f) : -data.Curve.Direction(1f);
                    bool leaves = fromHere == section.Count(LaneType.Driving, LaneDirection.Forward) > 0;
                    (leaves ? leaving : entering).Add((road, math.normalizesafe(away.xz)));
                }

                if (entering.Count == 0 || leaving.Count == 0) continue;
                LaneConnectionEditor.GetRules(em, end.Node, rules);
                int had = rules.Count;
                foreach ((Entity from, float2 back) in entering)
                {
                    foreach ((Entity to, float2 on) in leaving)
                    {
                        if (math.dot(back, on) < HairpinCos || rules.Exists(r => r.FromSegment == from && r.ToSegment == to)) continue;
                        rules.Add(new JunctionLaneRule
                        {
                            FromSegment = from, FromLane = JunctionLaneRule.AnyLane, ToSegment = to, ToLane = JunctionLaneRule.AnyLane,
                            Kind = LaneRuleKind.Disconnect, Vehicles = VehicleMask.None,
                        });
                    }
                }

                if (rules.Count > had) LaneConnectionEditor.SetRules(em, end.Node, rules);
            }
        }

        /// <summary>The cosine of the widest angle between two roads out of a node whose turn from one to the other is a turn back: 60 degrees.</summary>
        const float HairpinCos = 0.5f;

        /// <summary>A section's network as a deck's: railway, path (no lane for vehicles) or road.</summary>
        static DeckNetwork NetworkOf(CrossSection section) =>
            section.Network == TrackNetwork.Rail ? DeckNetwork.Rail
            : section.Network == TrackNetwork.Road && !section.Has(LaneType.Driving) && !section.Has(LaneType.Bus) ? DeckNetwork.Path
            : DeckNetwork.Road;

        static double GroundAt(double x, double z) => MapSession.HasMap ? MapSession.Current.HeightAt(new float2((float)x, (float)z)) : 0.0;

        /// <summary>
        /// The piece as it is built with the decks there (<see cref="DeckEnds.FitApproach"/>): itself when
        /// no deck touches it, null when a deck carries it all, else a new piece of its own even grade
        /// from deck end to where it goes on, as a viaduct when the deck end stands in the air.
        /// </summary>
        OsmStreetPiece FitToDecks(EntityManager em, OsmStreetPiece piece, CrossSection section, DeckJoin decks, Dictionary<int, float2> edgeHeights)
        {
            if (decks == null || piece == null || section == null) return piece;
            if (piece.OnDeck)
            {
                Count(piece.WayId, DeckEnds.ImportChange.Dropped);
                Carried++;
                return null;
            }

            DeckEnds.Fit fit = OsmDeckJoins.Fit(piece, NetworkOf(section), decks.Lines, decks.Ends, GroundAt);
            if (!fit.Changed) return piece;
            Count(piece.WayId, fit.Change);
            if (fit.Points == null)
            {
                Carried++;
                return null;
            }

            if (fit.Cut) CutAtDecks++;

            // Where it leaves a deck from the side (#1238): the place on the deck's own curve, which the line read from it only nears.
            float3? startOn = OnDeck(decks, fit.StartOn, fit.StartOnDeck), endOn = OnDeck(decks, fit.EndOn, fit.EndOnDeck);
            var line = new NVector2[fit.Points.Count];
            float length = 0f;
            for (int i = 0; i < line.Length; i++)
            {
                line[i] = new NVector2((float)fit.Points[i].X, (float)fit.Points[i].Z);
                if (i == 0 && startOn.HasValue) line[i] = new NVector2(startOn.Value.x, startOn.Value.z);
                if (i == line.Length - 1 && endOn.HasValue) line[i] = new NVector2(endOn.Value.x, endOn.Value.z);
                if (i > 0) length += NVector2.Distance(line[i - 1], line[i]);
            }

            NVector2 a = line[0], d = line[line.Length - 1];
            (double X, double Z)? startHeading = null, endHeading = null;
            if (fit.StartEnd >= 0) startHeading = (decks.Ends[fit.StartEnd].HeadingX, decks.Ends[fit.StartEnd].HeadingZ);
            else if (line.Length > 2) startHeading = Unit(line[0], line[1]);
            if (fit.EndEnd >= 0) endHeading = (decks.Ends[fit.EndEnd].HeadingX, decks.Ends[fit.EndEnd].HeadingZ);
            else if (line.Length > 2) endHeading = Unit(line[line.Length - 1], line[line.Length - 2]);
            var handles = DeckEnds.Handles((a.X, a.Y), startHeading, (d.X, d.Y), endHeading);

            var fitted = new OsmStreetPiece
            {
                WayId = piece.WayId,
                Edge = m_NextFittedEdge--,
                Index = 0,
                Profile = piece.Profile,
                A = a,
                B = new NVector2((float)handles.B.X, (float)handles.B.Z),
                C = new NVector2((float)handles.C.X, (float)handles.C.Z),
                D = d,
                Points = line,
                StartLevel = piece.StartLevel,
                EndLevel = piece.EndLevel,
                Bridge = piece.Bridge,
                Tunnel = piece.Tunnel,
                Lifted = piece.Lifted,
                EdgeStart = a,
                EdgeEnd = d,
                EdgeStartLevel = piece.StartLevel,
                EdgeEndLevel = piece.EndLevel,
                EdgeLength = length,
                StartAlong = 0f,
                EndAlong = length,
                StartControl = piece.StartControl,
                EndControl = piece.EndControl,
                Under = piece.Under,   // the streets still to come under it (#1246)
                Passes = piece.Passes,   // those it is never joined to (#1205, #1206)
                Joins = piece.Joins,   // and the roads OSM joins it to, never taken for them (#1238)
            };

            // At a deck's end the street stands at the deck's height: a viaduct up to a deck in the air, a tunnel to one under the ground.
            // So does one that leaves the deck from its side: the road editor joins it to the deck there, within 2 m of its height.
            float startY = fit.StartEnd >= 0 ? (float)decks.Ends[fit.StartEnd].Y : startOn.HasValue ? startOn.Value.y : EndHeight(em, a, piece.StartLevel);
            float endY = fit.EndEnd >= 0 ? (float)decks.Ends[fit.EndEnd].Y : endOn.HasValue ? endOn.Value.y : EndHeight(em, d, piece.EndLevel);
            float rise = math.max(startY - Ground(a), endY - Ground(d));
            float sink = math.min(startY - Ground(a), endY - Ground(d));
            if (!fitted.Bridge && !fitted.Tunnel && !fitted.Lifted)
            {
                if (rise > (float)DeckEnds.JoinHeight) fitted.Bridge = true;
                else if (sink < -(float)DeckEnds.JoinHeight) fitted.Tunnel = true;
            }

            edgeHeights[fitted.Edge] = new float2(startY, endY);
            if (fit.StartEnd >= 0 || fit.EndEnd >= 0 || startOn.HasValue || endOn.HasValue) JoinedToDecks++;
            return fitted;
        }

        /// <summary>
        /// The place on a deck's own curve nearest where a street leaves the deck from its side
        /// (<see cref="DeckEnds.Fit.StartOn"/>, #1238), at the deck's height there; null when it leaves none.
        /// </summary>
        static float3? OnDeck(DeckJoin decks, (double X, double Y, double Z)? on, int deck)
        {
            if (!on.HasValue) return null;
            var p = new float3((float)on.Value.X, (float)on.Value.Y, (float)on.Value.Z);
            if (deck < 0 || deck >= decks.Curves.Count) return p;
            Bezier3 curve = decks.Curves[deck];
            return curve.Position(curve.ClosestT(p));
        }

        /// <summary>Notes the way of a piece the decks changed, by what was done to it.</summary>
        void Count(long wayId, DeckEnds.ImportChange change)
        {
            switch (change)
            {
                case DeckEnds.ImportChange.Dropped:
                    (CarriedWays ??= new HashSet<long>()).Add(wayId);
                    break;
                case DeckEnds.ImportChange.Cut:
                    (CutWays ??= new HashSet<long>()).Add(wayId);
                    break;
                case DeckEnds.ImportChange.Joined:
                    (JoinedWays ??= new HashSet<long>()).Add(wayId);
                    break;
            }
        }

        static (double X, double Z) Unit(NVector2 from, NVector2 to)
        {
            NVector2 v = to - from;
            float l = v.Length();
            if (l <= 1e-6f) return (0.0, 1.0);
            return ((double)(v.X / l), (double)(v.Y / l));
        }
    }
}
