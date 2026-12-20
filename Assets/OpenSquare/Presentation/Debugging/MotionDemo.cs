using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Debugging
{
    /// <summary>
    /// <c>-osmotiondemo</c>: a row of vehicle models beside the start point
    /// showing their moving parts: each twice, doors shut and wheels at rest
    /// beside doors open and wheels turning, so one screenshot shows both;
    /// and a row of people (core.europe-people) standing beside the same
    /// people walking, with cyclists on their bicycles; and a playground,
    /// park gates, a windmill and a fire station shut (as at night) beside
    /// open, swinging and turning; and every articulated vehicle of the catalog
    /// (#1330) going round a street corner on a slope. Display only; nothing
    /// in the simulation.
    /// </summary>
    public sealed class MotionDemo : MonoBehaviour
    {
        static readonly string[] Models =
        {
            "core.europe-vehicles/city-bus",
            "core.europe-vehicles/articulated-bus",
            "core.europe-vehicles/trolleybus",
            "core.europe-vehicles/electric-midibus",
            "core.europe-vehicles/tram",
            "core.europe-vehicles/metro-car",
            "core.europe-vehicles/commuter-train-car",
            "core.europe-vehicles/hatchback",
            "core.europe-vehicles/rigid-lorry",
        };

        static readonly string[] People =
        {
            "walker-man-coat", "walker-woman-dress", "walker-man-casual", "walker-woman-trousers", "walker-woman-short",
            "walker-man-tall", "walker-teen", "walker-child", "walker-older-stick", "walker-shopping-bag",
            "walker-business", "walker-backpack", "walker-pushchair", "walker-wheelchair",
        };

        static readonly string[] Riders = { "rider-commuter", "rider-helmet", "rider-summer" };

        /// <summary>Where the row starts, relative to the start point.</summary>
        public static readonly float3 Offset = new float3(650f, 0f, -220f);

        const float Gap = 9f;

        void LateUpdate()
        {
            float3 start = Terrain.MapBootstrap.StartPoint + Offset;
            // Turning slowly enough to see in a still: about a metre of travel a second.
            // Under wires, so the moving row shows its pantographs up (#919); the row at rest has them down.
            var moving = new ModelPose(Time.time * 1.1 + 0.25, 1f).WithWire(true);
            for (int i = 0; i < Models.Length; i++)
            {
                float x = start.x + i * Gap;
                Place(Models[i], new float3(x, 0f, start.z), default);
                Place(Models[i], new float3(x, 0f, start.z + 36f), moving);
            }

            // People 1.5 m apart, standing (in front of the vehicles) and walking a stride every 1.5 s.
            var walking = new ModelPose(Time.time * 1.0 + 0.4, 0f, 1f);
            for (int i = 0; i < People.Length; i++)
            {
                float x = start.x + i * 1.5f;
                Place("core.europe-people/" + People[i], new float3(x, 0f, start.z - 24f), default);
                Place("core.europe-people/" + People[i], new float3(x, 0f, start.z - 30f), walking);
            }

            var riding = new ModelPose(Time.time * 3.0 + 1.1, 0f, 1f);
            for (int i = 0; i < Riders.Length; i++)
            {
                var at = new float3(start.x + 24f + i * 2.5f, 0f, start.z - 27f);
                Place("core.europe-vehicles/bicycle", at, riding);
                Place("core.europe-people/" + Riders[i], at, riding);
            }

            // Parts that move with the clock, in a row behind the vehicles: shut (night) and open (day).
            var day = new ModelPose(0, 1f, 0f, Time.time + 0.7, 1f);
            for (int i = 0; i < Places.Length; i++)
            {
                float x = start.x + i * 30f;
                Place(Places[i], new float3(x, 0f, start.z + 90f), default);
                Place(Places[i], new float3(x, 0f, start.z + 150f), day);
            }

            PlaceBent(start + new float3(0f, 0f, 220f), moving);
        }

        static readonly Core.Assets.VehiclePath s_Way = new Core.Assets.VehiclePath();
        static readonly Core.Assets.SectionPose[] s_Sections = new Core.Assets.SectionPose[Core.Assets.VehicleSections.MaxSections];

        /// <summary>Every vehicle with body sections, half-way round a corner of 18 m radius that climbs 8 %, all standing over their place on the ground.</summary>
        static void PlaceBent(float3 start, in ModelPose pose)
        {
            if (Core.Assets.AssetCatalog.Current == null) return;
            int n = 0;
            foreach (Core.Assets.CatalogAsset asset in Core.Assets.AssetCatalog.Current.Vehicles)
            {
                Core.Assets.VehicleSections sections = asset.Definition.Spec?.Sections;
                if (sections == null) continue;
                float3 at = start + new float3(n % 12 * 45f, 0f, n / 12 * 50f);
                n++;
                at.y = MapSession.GroundHeight(at.x, at.z) + 1f;
                float length = (float)asset.Definition.DepthMetres;
                bool road = asset.Definition.Mode == Core.Assets.VehicleMode.Road;
                float front = 14f + length * 0.5f;
                s_Way.Clear();
                for (float back = 0f; back <= Core.Assets.SectionPlacement.PathLength(sections, road, length); back += Core.Assets.VehiclePath.Spacing) s_Way.Add(at + Corner(front - back));
                Core.Assets.SectionPlacement.Place(sections, road, s_Way, length * 0.5f, s_Sections);
                AssetModels.DrawSections(asset.Key, s_Sections, pose);
            }
        }

        /// <summary>The corner of <see cref="PlaceBent"/> by the distance along it: north, then round to the east.</summary>
        static float3 Corner(float s)
        {
            const float Radius = 18f, Climb = 0.08f;
            float quarter = Radius * math.PI * 0.5f, a = math.clamp(s, 0f, quarter) / Radius;
            return new float3(Radius * (1f - math.cos(a)) + math.max(0f, s - quarter), Climb * s, Radius * math.sin(a) + math.min(0f, s));
        }

        static readonly string[] Places =
        {
            "core.europe-parks/playground",
            "core.europe-parks/park-gate",
            "core.europe-landmarks/tower-windmill",
            "core.europe-services/fire-station-small",
        };

        static void Place(string fullId, float3 at, in ModelPose pose)
        {
            Core.Assets.CatalogAsset asset = Core.Assets.AssetCatalog.Current?.Find(fullId);
            if (asset == null) return;
            // Facing +Z (north): the right-hand side, where buses have their doors, is towards +X (east).
            AssetModels.Draw(asset.Key, new Vector3(at.x, MapSession.GroundHeight(at.x, at.z), at.z), 0f, pose);
        }
    }
}
