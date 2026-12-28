using System.Collections.Generic;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Which of a city import's looks over the real landmarks the new game placed were done (#1688), kept in the save
    /// (<c>SaveHeader.ImportLooks</c>). One counts once the simulation has applied it, not when it was asked for.
    /// </summary>
    [System.Flags]
    public enum LandmarkLooks : byte
    {
        None = 0,

        /// <summary>Before the first street: the bridges in a mapped tunnel's way are left out.</summary>
        BeforeStreets = 1,

        /// <summary>Once the streets are in: what they really dug counts.</summary>
        AfterStreets = 2,

        All = BeforeStreets | AfterStreets,
    }

    /// <summary>
    /// What is left of an interrupted city import (issue #1089): a save made
    /// during the import records the stage it had reached (<c>SaveHeader.ImportStage</c>:
    /// 1 streets, 2 buildings, 3 population, 4 public transport lines), and
    /// this works out, from what the loaded city already holds, the work that
    /// finishes it without doing any of it twice. Unity-free, so it is tested
    /// in .NET; <c>CityImport.BeginResume</c> asks it and feeds the rest to the simulation.
    ///
    /// <list type="bullet">
    /// <item><b>Streets</b> (stage 1) are all sent again: a street that is
    /// already there is refused as "a road already there", which is how the
    /// import copes with any overlap, and the rest are built.</item>
    /// <item><b>Buildings</b> (stages 1 and 2) are sent again except those
    /// whose OpenStreetMap element already stands (its plot key,
    /// <see cref="OsmBuildings.PlotKeyOf"/>), so none is stood twice.</item>
    /// <item><b>The population</b> (stages 1 to 3) is settled only when no
    /// household lives in the city yet: settling twice would double it.</item>
    /// <item><b>The lines</b> (stages 1 to 4) are opened only when the city
    /// has none yet: a real line has no identity of its own in the game, so a
    /// city with some lines open is left as it is (a stage 4 save then still
    /// says some are missing, which is true).</item>
    /// <item><b>The landmarks</b> (#1688) are looked at only as far as they were not
    /// (<see cref="LandmarkLooks"/>), and after the streets again when more of them are built.</item>
    /// </list>
    /// </summary>
    public static class ImportResume
    {
        /// <summary>The first and last stage a save records.</summary>
        public const byte FirstStage = 1, LastStage = 4;

        /// <summary>Whether a save's stage is one that can be finished.</summary>
        public static bool Resumable(byte stage) => stage >= FirstStage && stage <= LastStage;

        /// <summary>
        /// Whether the landmarks are looked at before the first street: in a new game's import (stage 0), and in one that was
        /// saved before that look was applied, when no street is in yet.
        /// </summary>
        public static bool LooksBeforeStreets(byte stage, LandmarkLooks done) => stage <= FirstStage && (done & LandmarkLooks.BeforeStreets) == 0;

        /// <summary>
        /// Whether they are looked at once the streets are in: when this import built any, and when one being finished
        /// (<paramref name="stage"/> not 0) had built them and was saved before it looked. Not a second time over the same
        /// streets: what is below ground since then is the player's own (#1688).
        /// </summary>
        public static bool LooksAfterStreets(byte stage, LandmarkLooks done, int streetsBuilt) =>
            streetsBuilt > 0 || stage != 0 && (done & LandmarkLooks.AfterStreets) == 0;

        /// <summary>What the city already holds, found by the caller from the loaded world.</summary>
        public sealed class Standing
        {
            /// <summary>The plot keys of the buildings standing (<see cref="OsmBuildings.PlotKeyOf"/> for those from OpenStreetMap).</summary>
            public ISet<ulong> BuildingKeys = new HashSet<ulong>();

            /// <summary>How many households live in the city.</summary>
            public int Households;

            /// <summary>How many public transport lines are open.</summary>
            public int Lines;
        }

        /// <summary>The work left, from the stage the save records.</summary>
        public sealed class Plan
        {
            /// <summary>Whether a stage is sent to the simulation.</summary>
            public bool Streets, Buildings, Population, Lines;

            /// <summary>The map's buildings that do not stand yet, in the map's order.</summary>
            public List<OsmBuilding> BuildingsToStand = new List<OsmBuilding>();

            /// <summary>The map's buildings left alone because they already stand.</summary>
            public int BuildingsAlreadyStanding;

            /// <summary>Whether anything is left to do.</summary>
            public bool Any => Streets || Buildings || Population || Lines;
        }

        /// <summary>
        /// The work that finishes an import interrupted at <paramref name="stage"/>.
        /// Nothing (all false) for a stage that is not resumable.
        /// </summary>
        public static Plan PlanFor(byte stage, IReadOnlyList<OsmBuilding> mapBuildings, Standing standing)
        {
            var plan = new Plan();
            if (!Resumable(stage)) return plan;
            standing ??= new Standing();
            plan.Streets = stage <= 1;
            if (stage <= 2 && mapBuildings != null)
            {
                foreach (OsmBuilding building in mapBuildings)
                {
                    if (standing.BuildingKeys != null && standing.BuildingKeys.Contains(OsmBuildings.PlotKeyOf(building.Id))) plan.BuildingsAlreadyStanding++;
                    else plan.BuildingsToStand.Add(building);
                }

                plan.Buildings = plan.BuildingsToStand.Count > 0;
            }

            plan.Population = stage <= 3 && standing.Households == 0;
            plan.Lines = stage <= 4 && standing.Lines == 0;
            return plan;
        }
    }
}
