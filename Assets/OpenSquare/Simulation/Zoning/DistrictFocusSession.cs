using System;
using System.Collections.Generic;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Zoning
{
    /// <summary>
    /// What each district of the running game specialises in (issue #751;
    /// <see cref="DistrictFocus"/>), from the policies in force: read again only
    /// when they change, and never saved (the policies are). Every question is
    /// answered without looking at the ground while no district has a focus.
    /// </summary>
    public static class DistrictFocusSession
    {
        static PolicyCatalog s_Catalog;
        static uint s_BookRevision;
        static DistrictFocusKind[] s_Table;

        static DistrictFocusKind[] Table
        {
            get
            {
                if (s_Catalog == PolicySession.Catalog && s_BookRevision == PolicySession.Book.Revision) return s_Table;
                s_Catalog = PolicySession.Catalog;
                s_BookRevision = PolicySession.Book.Revision;
                s_Table = DistrictFocus.Table(PolicySession.Book, s_Catalog);
                return s_Table;
            }
        }

        /// <summary>The focus of a district.</summary>
        public static DistrictFocusKind Of(byte district) => Table?[district] ?? DistrictFocusKind.None;

        /// <summary>The focus of the district at a place.</summary>
        public static DistrictFocusKind At(TerrainMap map, float2 at)
        {
            DistrictFocusKind[] table = Table;
            return table == null || map == null ? DistrictFocusKind.None : table[DistrictLayer.At(map, at)];
        }

        /// <summary>How much likelier a developer is to build what a zone grows (<paramref name="useWeights"/>) there, thousandths.</summary>
        public static int DevelopmentPermille(TerrainMap map, float2 at, IReadOnlyList<long> useWeights) =>
            DistrictFocus.DevelopmentPermille(At(map, at), useWeights);

        /// <summary>What homes at a place let for because of their district's focus, thousandths.</summary>
        public static int HomeRentPermille(TerrainMap map, float2 at) => DistrictFocus.HomeRentPermille(At(map, at));

        /// <summary>What each attraction's place makes of it (<see cref="Core.People.Tourism.DrawPermille(IReadOnlyList{Core.People.Attraction}, Func{MapPoint, int})"/>); null while no district has a focus.</summary>
        public static Func<MapPoint, int> AttractionPermille(TerrainMap map)
        {
            if (Table == null || map == null) return null;
            return p => DistrictFocus.AttractionPermille(At(map, new float2(p.X, p.Z)));
        }

        /// <summary>Changes when a focus may have changed what homes let for: the focuses, and once a district has one, which land is whose.</summary>
        public static uint RentStamp(TerrainMap map)
        {
            DistrictFocusKind[] table = Table;
            if (table == null || map == null) return 0;
            uint stamp = 1;
            bool any = false;
            for (int d = 0; d < table.Length; d++)
            {
                int rent = DistrictFocus.HomeRentPermille(table[d]);
                if (rent == 1000) continue;
                any = true;
                stamp = unchecked(stamp * 31u + (uint)d * 65599u + (uint)rent);
            }

            return any ? unchecked(stamp * 65599u + map.DistrictCells.Revision) : 0;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Catalog = null;
            s_BookRevision = 0;
            s_Table = null;
        }
    }
}
