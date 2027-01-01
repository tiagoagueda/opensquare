using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The foundations of the monorails, for the underground index (issue #1716): one box under every pier of a line's
    /// beam, its stations' too, under those of its switches and turning loops, and under those of its depots' access
    /// beams, where <c>MonorailView</c> draws them. A suspended line's portal has one under each leg. Sized by
    /// <see cref="BridgeFoundations.Monorail"/>, and kept clear as a built bridge's are (<see cref="BuiltBridgeFoundations"/>):
    /// of new works below ground only, and nothing that is there is taken away. Derived from the lines; never saved.
    /// </summary>
    public static class MonorailFoundations
    {
        /// <summary>How far outside the beams a suspended line's portal has its legs, metres.</summary>
        const float LegOut = 1.5f;

        static readonly List<UndergroundVolume> s_All = new List<UndergroundVolume>();
        static (ulong world, uint lines, uint placed, TerrainMap map, uint ground, GeologyModel geology, uint soil) s_AllKey;

        /// <summary>
        /// The index's source: every monorail's foundations, by its number and along it, then its depots'. Kept until a
        /// monorail, a placed landmark (its deck may carry one) or the ground changes.
        /// </summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            uint lines = MonorailEditor.Version(em);
            if (lines == 0 || PlacedUnderground.Unlisted)
            {
                return;
            }

            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            (ulong, uint, uint, TerrainMap, uint, GeologyModel, uint) key = (em.World != null ? em.World.SequenceNumber : 0ul, lines, PlacedAssets.Version(em),
                map, map?.DeltaRevision ?? 0u, MapGeology.Current, map != null ? GeologyLayer.Revision(map) : 0u);
            if (!key.Equals(s_AllKey))
            {
                s_AllKey = key;
                s_All.Clear();
                List<List<(double X, double Y, double Z)>> decks = MonorailDecks.All(em);
                foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em)) AddLine(em, e, line, decks);
                foreach ((Entity e, MonorailDepot _) in MonorailDepotEditor.Depots(em)) AddDepot(em, e);
            }

            into.AddRange(s_All);
        }

        /// <summary>A line's own piers: not those of the lines it shares beams with, nor where a landmark's deck carries it (#592).</summary>
        static void AddLine(EntityManager em, Entity e, MonorailLine line, List<List<(double X, double Y, double Z)>> decks)
        {
            MonorailType type = MonorailCatalog.Type(line.TypeId);
            if (type == null) return;
            long id = UndergroundIndex.OwnerId(em, e);
            MonorailLayout built = MonorailEditor.Built(em, e);
            List<MonorailSupport> s = built.Supports;
            for (int i = built.Shared; i <= built.OwnLast; i++)
            {
                if (!s[i].Pier || (!s[i].Station && MonorailDecks.OnDeck(decks, s[i].X, s[i].Y, s[i].Z))) continue;
                Vector2 along = Along(s, i);
                var at = new float3(s[i].X, s[i].Y, s[i].Z);
                if (!type.Suspended)
                {
                    Add(id, at, along);
                    continue;
                }

                float3 leg = new float3(along.Y, 0f, -along.X) * (type.BeamGaugeM * 0.5f + LegOut);
                Add(id, at - leg, along);
                Add(id, at + leg, along);
            }

            foreach (MonorailSwitch w in built.Switches(type))
            {
                var at = new float3(w.X, w.Y, w.Z);
                var along = new Vector2(math.sin(w.Yaw), math.cos(w.Yaw));
                if (w.Kind == MonorailSwitchKind.Loop)
                {
                    // Four posts round the loop.
                    float3 forward = new float3(along.X, 0f, along.Y) * type.LoopRadiusM, right = new float3(forward.z, 0f, -forward.x);
                    foreach (float3 post in new[] { forward, right, -forward, -right }) Add(id, at + post, along);
                }
                else if (w.Kind != MonorailSwitchKind.Crossover || !type.Suspended)
                {
                    Add(id, at, along);
                }
            }
        }

        /// <summary>The piers of a depot's switch and of its access beam; its yard lies on the ground.</summary>
        static void AddDepot(EntityManager em, Entity e)
        {
            long id = UndergroundIndex.OwnerId(em, e);
            MonorailDepotLayout built = MonorailDepotEditor.Built(em, e);
            if (built.Switch) Add(id, new float3(built.SwitchX, built.SwitchY, built.SwitchZ), new Vector2(built.SwitchDirX, built.SwitchDirZ));
            for (int i = 0; i < built.Access.Count; i++)
            {
                MonorailSupport p = built.Access[i];
                if (p.Pier) Add(id, new float3(p.X, p.Y, p.Z), Along(built.Access, i));
            }
        }

        /// <summary>The way the beam goes at a support, on the map.</summary>
        static Vector2 Along(List<MonorailSupport> s, int i)
        {
            MonorailSupport a = s[math.max(0, i - 1)], b = s[math.min(s.Count - 1, i + 1)];
            var d = new Vector2(b.X - a.X, b.Z - a.Z);
            return d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : Vector2.UnitY;
        }

        static void Add(long id, float3 at, Vector2 along)
        {
            bool map = MapSession.HasMap;
            BridgeFoundationSize size = BridgeFoundations.Monorail(BuiltBridgeFoundations.Stand(at, map ? MapSession.GroundHeight(at.x, at.z) : 0f));
            Func<double, double, double> ground = map ? (x, z) => MapSession.GroundHeight((float)x, (float)z) : (Func<double, double, double>)null;
            s_All.Add(BridgeUnderground.Volume(id, at.x, at.z, along, size, ground, BridgeUnderground.MonorailDetail));
        }
    }
}
