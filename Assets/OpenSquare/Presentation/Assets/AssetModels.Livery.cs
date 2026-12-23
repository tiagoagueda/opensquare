using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using UnityEngine;

namespace OpenSquare.Presentation.Assets
{
    /// <summary>
    /// Vehicles in their handler's colours (issue #1432): a model's livery slot, the material
    /// <see cref="HandlerLivery"/>, is drawn with a material of the handler's colour instead, its other
    /// parts, its moving ones and its lamps as ever.
    /// </summary>
    public static partial class AssetModels
    {
        /// <summary>The name of the livery slot in the airport vehicles' models (docs/ASSETS.md).</summary>
        public const string HandlerLivery = "handler_livery";

        static readonly Dictionary<Material, bool> s_IsLivery = new Dictionary<Material, bool>();
        static int s_IsLiveryVersion = int.MinValue;

        /// <summary>Whether a material is the livery slot (reading a material's name makes garbage, so the answer is kept).</summary>
        internal static bool IsLivery(Material material)
        {
            if (material == null) return false;
            if (s_IsLiveryVersion != Version)
            {
                // Models loaded or let go: their materials with them.
                s_IsLiveryVersion = Version;
                s_IsLivery.Clear();
            }

            if (!s_IsLivery.TryGetValue(material, out bool livery))
            {
                livery = material.name.StartsWith(HandlerLivery, StringComparison.Ordinal);
                s_IsLivery[material] = livery;
            }

            return livery;
        }

        /// <summary>Queues one instance standing at <paramref name="position"/>, its livery slot drawn with <paramref name="livery"/>. False when it is not loaded yet.</summary>
        public static bool DrawLivery(uint key, Vector3 position, float yawDegrees, Material livery)
        {
            if (!TryGet(key, out AssetModel model)) return false;
            Matrix4x4 world = Matrix4x4.TRS(position, Quaternion.Euler(0f, yawDegrees, 0f), Vector3.one);
            QueueLiveryParts(model, world, default, livery, posedOnly: false);
            QueueLights(model, world, default, s_Lamps, s_Beacons);
            QueueLiving(model, world, default);
            AssetModelRenderer.EnsureExists();
            return true;
        }

        /// <summary>As <see cref="DrawPosed"/>, for an instance of a <see cref="ModelSet"/> with a livery.</summary>
        internal static void DrawPosedLivery(uint key, in Matrix4x4 world, in ModelPose pose, Material livery)
        {
            if (!TryGet(key, out AssetModel model)) return;
            QueueLiveryParts(model, world, pose, livery, posedOnly: true);
            QueueLiving(model, world, pose);
        }

        static void QueueLiveryParts(AssetModel model, in Matrix4x4 world, in ModelPose pose, Material livery, bool posedOnly)
        {
            bool snowShows = SeasonalModels.SnowShows;
            foreach (AssetModel.Part part in model.Parts)
            {
                if (posedOnly && !IsPosed(part)) continue;
                if (livery != null && IsLivery(part.Material)) Enqueue(part.Mesh, part.SubMesh, livery, Pose(part, world, pose));
                else QueuePart(part, world, pose, default, FireMark.None, snowShows);
            }
        }
    }
}
