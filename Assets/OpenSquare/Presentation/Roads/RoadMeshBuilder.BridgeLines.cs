using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The pipes and cables a bridge carries (#1765), hung under its slab beside what holds it, or beside its edge, each in
    /// its colour: never lower than the deck is checked with (<see cref="BridgeLineLayout"/>). Seen near only. A span that
    /// opens has none: they go down the piers beside it and lie under the channel. Nothing hangs in fill or under a tube.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>Metres between two hangers of a line.</summary>
        const float LineHangers = 10f;

        /// <summary>The submesh of a line: blue for water, yellow for gas, red for medium voltage, black for the other cables.</summary>
        static int LineSubMesh(BoreLine line) => line switch
        {
            BoreLine.Water => BlueLaneSubMesh,
            BoreLine.Gas => YellowMarkingSubMesh,
            BoreLine.Sewer => TimberSubMesh,
            BoreLine.StormDrain => PaintedSteelSubMesh,
            BoreLine.Heating => CableSubMesh,
            BoreLine.MediumVoltage => RedLaneSubMesh,
            BoreLine.Fibre => BrickSubMesh,
            BoreLine.Telephone => ConcreteSubMesh,
            _ => AsphaltSubMesh,
        };

        /// <summary>The cross-section of a span to hang lines in, as its deck is drawn over <paramref name="slab"/> metres of slab. <paramref name="left"/> and <paramref name="right"/>: nothing else stands at that edge.</summary>
        internal static BridgeLineDeck LineDeckOf(IReadOnlyList<BridgeSpan> spans, int index, CrossSection section, float slab, bool left, bool right, BridgeRules rules)
        {
            BridgeSpan span = spans[index];
            BridgeFormSpec spec = rules.FormOf(span.Type, span.Form);
            var deck = new BridgeLineDeck { Half = section.HalfWidth, Slab = slab, Depth = rules.DepthAt(span.Type, span.Type == BridgeType.Viaduct && span.Form == BridgeForm.Standard ? 0f : span.Length, span.Form) };
            if (IsTube(section) || span.Type.IsMovable() || spec.Space == BridgeDeckSpace.Filled || !spec.Drawn) return deck;
            if (span.Type == BridgeType.Viaduct && IsMaglevGuideway(section))
            {
                deck.Bed = BridgeLineBed.Guideway;
                deck.Beams = TubeMiddles(section);
                deck.BeamHalf = IsTrough(section) ? 2.1f : 0.75f;
                deck.Depth = -(AsphaltY + MaglevGuideway.UndersideHeight);
                return deck;
            }

            bool held = span.Above || Tower(index - 1) || Tower(index) || Tower(index + 1);
            switch (span.Form)
            {
                case BridgeForm.ThroughTruss:
                    deck.Bed = BridgeLineBed.Beams;
                    held = true;
                    break;
                case BridgeForm.DeckTruss:
                    deck.Chord = ChordHalfOf(span.Length);
                    bool truss = deck.Depth - slab - FloorBeams >= 1.5f;
                    deck.Bed = truss ? BridgeLineBed.DeckTruss : BridgeLineBed.Box;
                    deck.Share = truss ? 0.6f : 0.7f;
                    if (truss) deck.Slab = slab + FloorBeams;
                    break;
                default:
                    deck.Share = span.Type switch { BridgeType.Girder => 0.7f, BridgeType.CableStayed => 0.75f, BridgeType.Suspension => 0.8f, _ => 0f };
                    deck.Bed = deck.Share > 0f ? BridgeLineBed.Box : BridgeLineBed.Beams;
                    break;
            }

            (deck.Left, deck.Right) = (left && !held, right && !held);
            return deck;

            bool Tower(int i) => i >= 0 && i < spans.Count && rules.TowerHeight(spans[i].Type, spans[i].Length, spans[i].Form) > 0f;
        }

        /// <summary>The places of the lines under one span, in the bays its deck is drawn with.</summary>
        internal static List<BridgeLinePlace> LinePlaces(BoreLineSet lines, IReadOnlyList<BridgeSpan> spans, int index, in BridgeLineDeck deck) =>
            BridgeLineLayout.Places(lines, deck, BeamHalf, BeamSpacing, BridgePiers.HeadShare, spans[index].Length < SlabSpan);

        /// <summary>
        /// The lines under the bridges of a segment. Called while <see cref="DeckEdgeDepth"/>, <see cref="OpenSpans"/> and
        /// <see cref="Stages"/> are still those of <see cref="AddBridges"/>.
        /// </summary>
        public void AddBridgeLines(BridgePath path, IReadOnlyList<BridgeSpan> spans, CrossSection section, bool left = true, bool right = true)
        {
            BoreLineSet lines = section == null ? BoreLineSet.None : BoreLines.Of(section);
            if (lines == BoreLineSet.None || spans == null || path.Points.Length < 2) return;
            BridgeRules rules = BridgeRules.Current;
            BeginLevelOfDetail(far: false);
            for (int i = 0; i < spans.Count; i++)
            {
                BridgeSpan span = spans[i];
                if (span.Length < 0.1f || (Stages is { } stages && !stages.Stands(i))) continue;
                BridgeLineDeck deck = LineDeckOf(spans, i, section, DeckEdgeDepth, left, right, rules);
                List<BridgeLinePlace> places = LinePlaces(lines, spans, i, deck);
                if (places.Count == 0) continue;
                int steps = math.max(1, (int)math.ceil(span.Length / LineHangers));
                foreach (BridgeLinePlace place in places)
                {
                    int subMesh = LineSubMesh(place.Line);
                    float3 previous = default;
                    for (int k = 0; k <= steps; k++)
                    {
                        float along = math.lerp(span.From, span.To, k / (float)steps);
                        float3 across = Bezier3.RightOf(path.DirectionAt(along)), at = path.PositionAt(along) + across * place.X + Up(place.Y);
                        if (k > 0) AddBeam(subMesh, previous, at, place.Size * 0.5f);
                        if (k > 0 && k < steps) AddLineHanger(deck, place, at, across);
                        previous = at;
                    }

                    DownThePier(i, false, place, subMesh);
                    DownThePier(i, true, place, subMesh);
                }
            }

            EndLevelOfDetail();

            // Beside a span that opens: down the face of the pier on this side of it, to the ground or the bed.
            void DownThePier(int i, bool end, in BridgeLinePlace place, int subMesh)
            {
                int other = end ? i + 1 : i - 1;
                if (other < 0 || other >= spans.Count || !spans[other].Type.IsMovable() || math.abs(end ? spans[other].From - spans[i].To : spans[i].From - spans[other].To) > 0.01f) return;
                float off = BridgePiers.HalfAlong(spans[i], spans[other], rules) + place.Size;
                if (off >= spans[i].Length) return;
                float along = end ? spans[i].To - off : spans[i].From + off;
                float3 at = path.PositionAt(along) + Bezier3.RightOf(path.DirectionAt(along)) * place.X + Up(place.Y);
                float ground = MapSession.GroundHeight(at.x, at.z) - 0.3f;
                if (at.y > ground) AddBeam(subMesh, at, new float3(at.x, ground, at.z), place.Size * 0.5f);
            }
        }

        /// <summary>What a line hangs by: a rod up to the slab, or a bracket to the edge or the beam it is beside.</summary>
        void AddLineHanger(in BridgeLineDeck deck, in BridgeLinePlace place, float3 at, float3 across)
        {
            const float rod = 0.03f;
            float to;
            if (deck.Bed == BridgeLineBed.Guideway)
            {
                float beam = deck.Beams[0];
                foreach (float middle in deck.Beams)
                {
                    if (math.abs(middle - place.X) < math.abs(beam - place.X)) beam = middle;
                }

                to = beam + math.sign(place.X - beam) * deck.BeamHalf;
            }
            else if (math.abs(place.X) > deck.Half)
            {
                to = math.sign(place.X) * deck.Half;
            }
            else
            {
                AddBeam(PaintedSteelSubMesh, at, at + Up(-deck.Slab - place.Y), rod);
                return;
            }

            AddBeam(PaintedSteelSubMesh, at, at + across * (to - place.X), rod);
        }
    }
}
