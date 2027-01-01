using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// What placed landmarks and placed buildings keep below ground, for the underground index (issue #1684,
    /// decided 25 Dec 2026): a tunnel, a station box, a gallery, a car park or a buried line may not be driven
    /// through a landmark that lies below ground (catacombs, a crypt) or under a building put down by hand, as
    /// they may not through a grown building's basement, and with the same room kept clear
    /// (<see cref="AssetUnderground"/>). A structure that carries a road or a railway keeps its foundations clear, and
    /// a tunnel may pass between them (#1686); one that does not list them stays out, as props do.
    /// Two things may still pass: the scenario editor and god mode (<see cref="MayPierce"/>), and what a real
    /// map's import builds as it is mapped (<see cref="AsMapped"/>), since the line was there before the game.
    /// Nothing built is ever taken away by this: it is asked only of new works.
    /// </summary>
    public static class PlacedUnderground
    {
        static int s_Mapped;
        static int s_Shown;

        static readonly List<(PlacedAsset placed, AssetDefinition definition)> s_Taking = new List<(PlacedAsset, AssetDefinition)>();
        static (ulong world, uint version, AssetCatalog catalog) s_TakingKey;

        /// <summary>Whether new works may go through what placed assets keep below ground here: in the scenario editor and in god mode.</summary>
        public static bool MayPierce => GameSession.IsScenarioEditor || GameSetup.Current?.Has(Cheats.GodModeGovernment) == true;

        sealed class Scope : IDisposable
        {
            readonly bool m_Shown;
            bool m_Done;

            public Scope(bool shown)
            {
                m_Shown = shown;
                if (shown) s_Shown++;
                else s_Mapped++;
            }

            public void Dispose()
            {
                if (m_Done) return;
                m_Done = true;
                if (m_Shown) s_Shown--;
                else s_Mapped--;
            }
        }

        /// <summary>
        /// Until disposed, placed assets are not in the way of what is built: for a real map's import, whose tunnels
        /// lie where they are mapped, under a landmark placed before them or not.
        /// </summary>
        public static IDisposable AsMapped() => new Scope(shown: false);

        /// <summary>
        /// Until disposed, the index lists placed assets' volumes whoever may pierce them: for what shows the
        /// underground (the view, the console's list), not for a check.
        /// </summary>
        public static IDisposable Shown() => new Scope(shown: true);

        /// <summary>Whether the index leaves out now what new works may pierce: placed assets' volumes and built bridges' and monorails' foundations (<see cref="BuiltBridgeFoundations"/>, <see cref="MonorailFoundations"/>).</summary>
        internal static bool Unlisted => s_Shown == 0 && (s_Mapped > 0 || MayPierce);

        /// <summary>The index's source: the volumes of every placed asset that takes room below ground, by its id (a bridge has one for each foundation, in its file's order).</summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            if (Unlisted)
            {
                return;
            }

            Func<double, double, double> ground = MapSession.HasMap ? (x, z) => MapSession.GroundHeight((float)x, (float)z) : (Func<double, double, double>)null;
            foreach ((PlacedAsset placed, AssetDefinition d) in Taking(em))
            {
                AssetUnderground.Volumes(d, placed.Id, placed.Position.x, placed.Position.y, placed.Yaw, placed.MapFrame, placed.SizeFactor, ground, into);
            }
        }

        /// <summary>The placed assets that take room below ground, by id; found again only when placed assets or the catalog change (props are many).</summary>
        static List<(PlacedAsset placed, AssetDefinition definition)> Taking(EntityManager em)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            var key = (em.World != null ? em.World.SequenceNumber : 0ul, PlacedAssets.Version(em), catalog);
            if (catalog != null && s_TakingKey.world == key.Item1 && s_TakingKey.version == key.Item2 && s_TakingKey.catalog == catalog)
            {
                return s_Taking;
            }

            s_Taking.Clear();
            s_TakingKey = key;
            if (catalog == null)
            {
                return s_Taking;
            }

            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                AssetDefinition d = catalog.Find(placed.AssetKey)?.Definition;
                if (AssetUnderground.TakesRoom(d))
                {
                    s_Taking.Add((placed, d));
                }
            }

            return s_Taking;
        }
    }
}
