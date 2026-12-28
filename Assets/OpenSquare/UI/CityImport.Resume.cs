using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenSquare.Commands;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Finishing an interrupted import (issue #1089). A save made during the
    /// import records the stage it had reached; loading it offers to carry on
    /// (<see cref="CityImportOffer"/>). The rest runs as a new game's import
    /// does, but sends only what the city does not hold yet
    /// (<see cref="ImportResume"/>: the buildings that do not stand, the people
    /// only if nobody lives there, the lines only if none is open; streets
    /// already built are refused as "a road already there"; the new game's
    /// landmarks are looked at only as far as they were not, #1688).
    /// </summary>
    public sealed partial class CityImport
    {
        /// <summary>The stage being finished, 0 for a new game's import: with it the reading does not complain of what it was not asked to read.</summary>
        byte m_ResumeStage;

        ImportResume.Plan m_ResumePlan;
        ImportResume.Standing m_Standing;

        /// <summary>
        /// Finishes the open city's import from the stage its save recorded
        /// (<see cref="Core.Saving.SaveHeader.ImportStage"/>). False, and
        /// nothing done, when the stage cannot be finished, the map is not a
        /// real place in a folder, or there is no world.
        /// </summary>
        public static bool BeginResume(byte stage)
        {
            if (!CanFinish(stage)) return false;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;

            ImportResume.Standing standing = ReadStanding(world.EntityManager);
            (int[] landmarks, LandmarkLooks looks) = (InterruptedLandmarks, InterruptedLooks);
            // Looked at since its streets were in, one that clashes now stands over what the player dug (#1688): it stays.
            if ((looks & LandmarkLooks.AfterStreets) != 0) landmarks = LeaveOutClashingLandmarksCommand.Unclashing(world.EntityManager, landmarks);
            Stop();
            Last = new CityImportRecord { StartedAt = Time.realtimeSinceStartup };
            var host = new GameObject("City import (resumed)");
            DontDestroyOnLoad(host);
            s_Running = host.AddComponent<CityImport>();
            s_Running.m_Landmarks = landmarks; // the new game's, to look at as far as the import had not (#1688)
            s_Running.m_Looks = looks;
            s_Running.StartResume(stage, standing, MapSession.Folder, MapSession.Current.Definition, GameSetup.Current.TrafficSides.Road);
            return true;
        }

        /// <summary>Whether a save's recorded stage can be finished on the open map: a stage that is one, on a real place in a folder.</summary>
        public static bool CanFinish(byte stage) =>
            ImportResume.Resumable(stage) && MapSession.HasMap && MapSession.Current.Definition.IsGeographic && !string.IsNullOrEmpty(MapSession.Folder);

        /// <summary>What the loaded city holds that the import would add again.</summary>
        static ImportResume.Standing ReadStanding(EntityManager em)
        {
            var standing = new ImportResume.Standing();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp))
            {
                var keys = new HashSet<ulong>();
                for (int i = 0; i < buildings.Length; i++) keys.Add(buildings[i].PlotKey);
                standing.BuildingKeys = keys;
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Household>())) standing.Households = query.CalculateEntityCount();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<BusLine>())) standing.Lines = query.CalculateEntityCount();
            return standing;
        }

        void StartResume(byte stage, ImportResume.Standing standing, string folder, MapDefinition map, TrafficSide side)
        {
            m_ResumeStage = stage;
            m_Standing = standing;
            // Only what the stage still needs is read; the rest is given as nothing.
            m_ReadStreets = stage <= 1
                ? Task.Run(() => ImportStreetsCommand.LoadForMap(folder, map, side))
                : Task.FromResult<OsmStreetNetwork>(null);
            m_ReadBuildings = stage <= 2
                ? Task.Run(() => OsmBuildings.Load(folder))
                : Task.FromResult(new List<OsmBuilding>());
            m_ReadLines = stage <= 4 && standing.Lines == 0
                ? Task.Run(() => ImportTransitLinesCommand.LoadForMap(folder, map))
                : Task.FromResult(new List<RealLine>());
        }

        /// <summary>Once the map's files are read: keeps only the work the city lacks. Nothing for a new game's import.</summary>
        void ApplyResumePlan()
        {
            if (m_ResumeStage == 0) return;
            m_ResumePlan = ImportResume.PlanFor(m_ResumeStage, m_Buildings, m_Standing);
            m_Buildings = m_ResumePlan.BuildingsToStand;
            if (!m_ResumePlan.Streets) m_Pieces = Array.Empty<OsmStreetPiece>();
            Debug.Log($"OpenSquare: finishing the interrupted city import from stage {m_ResumeStage}: " +
                      $"{m_Pieces.Count} street pieces, {m_Buildings.Count} buildings to stand ({m_ResumePlan.BuildingsAlreadyStanding} already stand), " +
                      $"people {(m_ResumePlan.Population ? "to settle" : "left as they are")}, lines {(m_ResumePlan.Lines ? "to open" : "left as they are")}");
        }

        /// <summary>Whether the population step does nothing: in a new game's import when no building was placed, when finishing one when the plan says so.</summary>
        bool SkipsPopulation() => m_ResumePlan != null ? !m_ResumePlan.Population : m_BuildingsPlaced == 0;
    }
}
