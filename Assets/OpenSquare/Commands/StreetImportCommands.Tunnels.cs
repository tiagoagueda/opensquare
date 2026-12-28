using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Commands
{
    /// <summary>The tunnels a real map's import is going to dig, before it digs them (<see cref="ImportStreetsCommand.PlanTunnels"/>, issue #1688).</summary>
    public sealed class TunnelsToCome
    {
        /// <summary>Their bores as the underground index would list them; an owner's id is its place in <see cref="Uses"/>.</summary>
        public readonly List<UndergroundVolume> Volumes = new List<UndergroundVolume>();

        /// <summary>What runs in each.</summary>
        public readonly List<TunnelUse> Uses = new List<TunnelUse>();

        /// <summary>Where each comes out of the ground or goes on in a landmark's own deck, by owner id.</summary>
        public readonly Dictionary<long, List<float3>> Mouths = new Dictionary<long, List<float3>>();
    }

    /// <summary>
    /// Where the mapped tunnels will run (issue #1688), for the landmarks that carry a road or a railway: the import joins
    /// its streets to their decks, so one that stands in a mapped tunnel's way has to be left out before the first street
    /// is laid. Each tunnel is planned by the road editor as the import plans it, without building it. An estimate all the
    /// same: the approaches do not stand yet, so an end on the ground is taken at the ground, not at the height its railway
    /// is graded to. Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>Whether a piece is built as a tunnel.</summary>
        public static bool IsTunnel(OsmStreetPiece piece) => piece?.Profile != null && ModeOf(piece) == RoadVerticalMode.ConstantSlopeTunnel;

        /// <summary>The tunnels among <see cref="Pieces"/> as they would be dug now. Changes nothing in the city.</summary>
        public TunnelsToCome PlanTunnels(EntityManager em)
        {
            var found = new TunnelsToCome();
            if (!MapSession.HasMap) return found;
            using System.IDisposable mapped = PlacedUnderground.AsMapped();
            ImportHeights.Prepare(em, null, null); // forgets an earlier import's heights
            var sections = new OsmStreetSections { RailSides = GameSetup.Current.TrafficSides };
            var edgeHeights = new Dictionary<int, float2>();
            DeckJoin decks = ReadDecks(em);
            float[] radii = OsmStreetNetwork.RoadRadii(Pieces);
            RoadNetworkEditor.AllowingSystemLinks(() => RoadNetworkEditor.WithEndpointSnap(JoinRadius, () =>
            {
                for (int i = 0; i < Pieces.Count; i++)
                {
                    if (!IsTunnel(Pieces[i])) continue;
                    OsmStreetProfile profile = FitCurveSpeed(Pieces[i].Profile, radii[i]);
                    CrossSection section = InHand(sections.For(profile), profile);
                    OsmStreetPiece piece = FitToDecks(em, Pieces[i], section, decks, edgeHeights);
                    if (IsTunnel(piece)) PlanTunnel(em, piece, section, radii[i], decks, edgeHeights, found); // none: a landmark's deck is that tunnel
                }

                return 0;
            }));
            return found;
        }

        static void PlanTunnel(EntityManager em, OsmStreetPiece piece, CrossSection section, float radius, DeckJoin decks,
            Dictionary<int, float2> edgeHeights, TunnelsToCome found)
        {
            RoadVerticalMode mode = ModeOf(piece);
            float2 heights = HeightsOf(em, piece, section, edgeHeights);
            var shape = new RoadShape(StyleOf(piece), Elevation(piece, heights, piece.A, piece.StartAlong, mode), Elevation(piece, heights, piece.D, piece.EndAlong, mode));
            var curve = new Bezier3(At(piece.A), At(piece.B), At(piece.C), At(piece.D));
            curve.A.y = Ground(piece.A) + shape.StartElevation;
            curve.D.y = Ground(piece.D) + shape.EndElevation;
            RoadPlan Plan() => RoadNetworkEditor.Plan(em, curve, section, mode, TerraformContext.ScenarioEditor, null, TunnelLayout.Auto, shape);
            RoadPlan plan = piece.Profile.Rail != null && !OsmStreetSections.IsTramTrack(piece.Profile)
                ? RoadNetworkEditor.WithImportRailCurve(RailLeastRadius(piece.Profile.Rail), piece.Turnout, Plan)
                : RoadNetworkEditor.WithImportCurve(radius, ImportCurves.IsRamp(piece.Profile.Highway), Plan);

            float3[] line;
            bool[] below;
            TunnelSection bores = default;
            if (plan.Valid && plan.Profile.Count > 1)
            {
                line = plan.Profile.ToArray();
                below = plan.InTunnel.ToArray();
                bores = plan.Tunnel.Section;
            }
            else
            {
                // Refused as one curve: the import tries it in other ways, so it is taken along its line at its even grade.
                curve.B.y = math.lerp(curve.A.y, curve.D.y, 1f / 3f);
                curve.C.y = math.lerp(curve.A.y, curve.D.y, 2f / 3f);
                line = RoadGrading.CurveProfile(curve);
                below = UndergroundTunnels.InTunnel(MapSession.Current, line, section);
            }

            if (bores.Bores <= 0) bores = UndergroundTunnels.SectionOf(section, DigMethod.TunnelBoring, TunnelLayout.Auto, piece.EdgeLength, DigClass.Soil);
            long id = found.Uses.Count;
            var owner = new UndergroundOwner(UndergroundKind.Tunnel, id);
            var mouths = new List<float3>();
            int last = line.Length - 1, before = found.Volumes.Count;
            for (int k = 0; k <= last; k++)
            {
                if (!below[k]) continue;
                if (k > 0 && below[k - 1])
                {
                    if (math.distancesq(line[k - 1].xz, line[k].xz) > 1e-4f) UndergroundTunnels.Volumes(owner, line[k - 1], line[k], bores, found.Volumes);
                }
                else if (k > 0 || AtADeck(decks, piece.A)) mouths.Add(line[k]);

                if (k < last ? !below[k + 1] : AtADeck(decks, piece.D)) mouths.Add(line[k]);
            }

            if (found.Volumes.Count == before) return; // too shallow for a tunnel: a cutting
            found.Uses.Add(UndergroundTunnels.UseOf(section));
            if (mouths.Count > 0) found.Mouths[id] = mouths;
        }

        /// <summary>Whether a tunnel's end is a landmark's deck's end, where it goes on in the landmark.</summary>
        static bool AtADeck(DeckJoin decks, NVector2 end)
        {
            if (decks == null) return false;
            foreach (Core.Assets.DeckEnd d in decks.Ends)
            {
                if (NVector2.DistanceSquared(end, new NVector2((float)d.X, (float)d.Z)) < JoinRadius * JoinRadius) return true;
            }

            return false;
        }
    }
}
