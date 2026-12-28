using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Terrain;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// An invented map opened from the command line as a whole new game (issue #1822: a server started with
    /// <c>-osnewmap</c>, or <c>-osoutsideroad</c>) skips <c>GameFlow.StartGame</c>: it gets its road to the outside
    /// world, with the grid and water connections, here.
    /// </summary>
    static class CommandLineCity
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            MapBootstrap.CommandLineMapInvented -= LayRoad;
            MapBootstrap.CommandLineMapInvented += LayRoad;
        }

        static void LayRoad()
        {
            // Before the first tick, so before anybody can join: a player's first copy of the city has the road.
            OutsideRoadPlan road = MapCreation.QueueOutsideRoad(MapSession.Current, beforeTurns: true);
            if (road != null) GameFlow.PostOutsideRoad(GameSetup.Current.StartCalendarMs, road);
            else Debug.LogWarning("OpenSquare: no road can lead out of this map; try another seed in -osnewmap");
        }
    }
}
