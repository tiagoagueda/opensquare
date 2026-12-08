using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// A hauled train standing at a terminus while its locomotive runs round
    /// its coaches (issue #427, #592; <see cref="RunRound"/>): the coaches stay
    /// at the platform; the locomotive crosses to the loop beside them at the
    /// head, runs back past them and crosses back to couple up behind the last
    /// one, facing the way the train leaves. Reads the simulation only.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        /// <summary>How far beside the platform track the run-round loop is drawn, metres: the usual distance between track centres.</summary>
        const float RunRoundLoopMetres = 4.5f;

        /// <summary>
        /// Draws a standing train whose locomotive is running round (or has run
        /// round) its coaches at this terminus. False when it is not one: the
        /// caller draws the train as usual.
        /// </summary>
        bool DrawRunningRound(Simulation.Transport.BusService.Line line, Simulation.Transport.BusService.Run run, Polyline path, float d, sbyte doorSide, float doors, ulong tick)
        {
            AgentProfile profile = line.Profile;
            if (profile == null || profile.Cars < 2 || profile.EndCars != 1 || run.ShortLeg || run.At < 0 || !line.RunsRoundAt(run.At, run)) return false;
            if (Core.Transit.TransitVehicleCatalog.CarsPerUnit(profile.AssetKey, profile.Cars) != profile.Cars) return false;
            if (profile.AssetKey == null || AssetCatalog.Current.Find(profile.AssetKey) is not CatalogAsset loco) return false;
            if (AssetCatalog.Current.Find(profile.MiddleAssetKey ?? profile.AssetKey) is not CatalogAsset coach) return false;

            float car = profile.Length / profile.Cars;
            (float3 at, float3 dir) Behind(float back)
            {
                float b = math.clamp(d - back, 0f, path.Length);
                return (OnGround(path.PointAt(b)), path.DirectionAt(b));
            }

            // The coaches stand where they pulled in, behind the place the locomotive left.
            var pose = new ModelPose(0, doors, doorSide: doorSide);
            for (int k = 1; k < profile.Cars; k++)
            {
                (float3 at, float3 dir) = Behind(k * car);
                float3 f = math.normalizesafe(new float3(dir.x, 0f, dir.z), new float3(0f, 0f, 1f));
                float3 c = at - f * (float)(coach.Definition.DepthMetres * 0.5);
                AssetModels.Draw(coach.Key, new Vector3(c.x, at.y, c.z), AssetModels.YawOf(f.xz), pose);
            }

            // The locomotive, so far through its run-round since the train pulled in.
            float span = RunRound.Seconds * (float)SimConstants.TicksPerSecond;
            float phase = tick <= run.ArrivedTick ? 0f : (float)(tick - run.ArrivedTick) / span;
            RunRound.LocoPlace(phase, profile.Cars, car, out float along, out float aside, out bool turned);
            (float3 lat, float3 ldir) = Behind(turned ? along + car : along);
            float3 track = math.normalizesafe(new float3(ldir.x, 0f, ldir.z), new float3(0f, 0f, 1f));
            float3 facing = turned ? -track : track;
            // The loop is on the side away from the platform (the right of the track when the platform is on both or neither).
            float3 right = new float3(track.z, 0f, -track.x);
            float loopSide = doorSide != 0 ? -doorSide : 1f;
            float3 centre = lat - facing * (float)(loco.Definition.DepthMetres * 0.5) + right * (loopSide * RunRoundLoopMetres * aside);
            AssetModels.Draw(loco.Key, new Vector3(centre.x, lat.y, centre.z), AssetModels.YawOf(facing.xz), new ModelPose(0, 0f));
            return true;
        }
    }
}
