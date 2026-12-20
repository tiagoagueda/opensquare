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
            }

            return join;
        }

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
            var points = new List<(double X, double Z)>();
            if (piece.Points != null && piece.Points.Length >= 2)
            {
                foreach (NVector2 p in piece.Points) points.Add((p.X, p.Y));
            }
            else
            {
                points.Add((piece.A.X, piece.A.Y));
                points.Add((piece.D.X, piece.D.Y));
            }

            bool elevated = piece.Bridge || (piece.Lifted && (piece.StartLevel > 0 || piece.EndLevel > 0));
            DeckEnds.Fit fit = DeckEnds.FitApproach(points, NetworkOf(section), elevated, decks.Lines, decks.Ends, DeckEnds.ImportRadius, GroundAt);
            if (!fit.Changed) return piece;
            Count(piece.WayId, fit.Change);
            if (fit.Points == null)
            {
                Carried++;
                return null;
            }

            if (fit.Cut) CutAtDecks++;

            var line = new NVector2[fit.Points.Count];
            float length = 0f;
            for (int i = 0; i < line.Length; i++)
            {
                line[i] = new NVector2((float)fit.Points[i].X, (float)fit.Points[i].Z);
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
            };

            // At a deck's end the street stands at the deck's height: a viaduct up to a deck in the air, a tunnel to one under the ground.
            float startY = fit.StartEnd >= 0 ? (float)decks.Ends[fit.StartEnd].Y : EndHeight(em, a, piece.StartLevel);
            float endY = fit.EndEnd >= 0 ? (float)decks.Ends[fit.EndEnd].Y : EndHeight(em, d, piece.EndLevel);
            float rise = math.max(startY - Ground(a), endY - Ground(d));
            float sink = math.min(startY - Ground(a), endY - Ground(d));
            if (!fitted.Bridge && !fitted.Tunnel && !fitted.Lifted)
            {
                if (rise > (float)DeckEnds.JoinHeight) fitted.Bridge = true;
                else if (sink < -(float)DeckEnds.JoinHeight) fitted.Tunnel = true;
            }

            edgeHeights[fitted.Edge] = new float2(startY, endY);
            if (fit.StartEnd >= 0 || fit.EndEnd >= 0) JoinedToDecks++;
            return fitted;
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
