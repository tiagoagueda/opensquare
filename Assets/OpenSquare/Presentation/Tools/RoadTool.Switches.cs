using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The track tool's switch choice (#1147): where a railway drawn branches off track, the size of
    /// the switches laid there, the game's (to suit the line's speed) or one the player picks with
    /// its key. Once the track is built, the choice is set on that junction, as the junction's page
    /// sets it; the lane network lays it where its curve fits, else the longest that does. This
    /// machine's choice, kept while the game runs.
    /// </summary>
    public sealed partial class RoadTool
    {
        /// <summary>The switch size chosen (<see cref="RailSwitches.Sizes"/> index + 1), 0 for the game's.</summary>
        public static byte SwitchChoice { get; set; }

        /// <summary>The kind of railway in hand, or null for a road or street track (whose tram switches are the game's).</summary>
        static RailKind? SwitchKind => RailSections.RailOf(Section) is RailCrossSection rail ? rail.Kind : (RailKind?)null;

        /// <summary>A switch choice by name: its size ("1:12"), or the game's.</summary>
        public static string SwitchName(byte choice) =>
            RailSwitches.Of(choice) is SwitchSize size ? size.Name : Translations.T("to suit the line's speed");

        /// <summary>
        /// Sets the chosen switch size on each junction the railway just sent to be built branches
        /// off track at (<see cref="RoadNetworkEditor.BranchesOffTrack"/>), keeping the junction's
        /// other settings. Sent after the build, so the junction stands when it is applied.
        /// </summary>
        void SendSwitchChoice(Bezier3 curve)
        {
            if (SwitchChoice == 0 || SwitchKind == null) return;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            foreach (float3 end in new[] { curve.A, curve.D })
            {
                if (!RoadNetworkEditor.BranchesOffTrack(em, end)) continue;
                Entity node = RoadNetworkEditor.FindNode(em, end, RoadSpec.SnapRadius);
                JunctionSettings settings = node != Entity.Null ? JunctionEditor.Get(em, node) : JunctionSettings.Auto;
                settings.SwitchSize = SwitchChoice;
                CommandQueue.Enqueue(new SetJunctionCommand(end, settings));
            }
        }
    }
}
