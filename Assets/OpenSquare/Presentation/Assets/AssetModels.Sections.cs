using System.Collections.Generic;
using OpenSquare.Core.Assets;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Assets
{
    /// <summary>
    /// Articulated vehicles drawn section by section (#1330): each part of the model goes with its body
    /// section (<c>section-N</c> nodes, <see cref="VehicleSections"/>), and the rings of a bellows turn
    /// between the two they join.
    /// </summary>
    public static partial class AssetModels
    {
        static Matrix4x4[] s_Sections = new Matrix4x4[VehicleSections.MaxSections];

        /// <summary>
        /// Queues one instance of a vehicle with body sections, each where <paramref name="sections"/> has it
        /// (<see cref="SectionPlacement"/>), its moving parts posed as ever. False when the model is not loaded
        /// yet or has no sections.
        /// </summary>
        public static bool DrawSections(uint key, SectionPose[] sections, in ModelPose pose)
        {
            VehicleSections layout = AssetCatalog.Current.Find(key)?.Definition.Spec?.Sections;
            if (layout == null || sections.Length < layout.Count || !TryGet(key, out AssetModel model)) return false;
            for (int s = 0; s < layout.Count; s++) s_Sections[s] = MatrixOf(sections[s]);

            bool snowShows = SeasonalModels.SnowShows;
            foreach (AssetModel.Part part in model.Parts)
            {
                Matrix4x4 world = part.Bellows < 0 || part.Bellows + 1 >= layout.Count
                    ? s_Sections[math.min(part.Section, layout.Count - 1)]
                    : MatrixOf(SectionPlacement.Between(sections[part.Bellows], sections[part.Bellows + 1], (float)layout.Joints[part.Bellows], part.RingShare));
                QueuePart(part, world, pose, default, FireMark.None, snowShows);
            }

            List<AssetLight> lights = model.Asset.Definition.Lights;
            for (int i = 0; i < lights.Count; i++) QueueLight(lights[i], s_Sections[layout.SectionAt(lights[i].Z)], default, s_Lamps, s_Beacons);
            QueueLiving(model, s_Sections[layout.SectionAt(0.0)], pose);
            AssetModelRenderer.EnsureExists();
            return true;
        }

        /// <summary>The matrix of a body that stands so: turned and tilted, never leaning sideways.</summary>
        public static Matrix4x4 MatrixOf(in SectionPose pose) =>
            Matrix4x4.TRS(pose.Origin, Quaternion.LookRotation(pose.Forward, Vector3.up), Vector3.one);

        /// <summary>
        /// Where a vehicle's first and last wheels are, metres along its model (#1331): the middles of its <c>wheel</c>
        /// parts, or for a model without them (or not loaded yet) a share of its <paramref name="length"/>.
        /// </summary>
        public static void Wheels(uint key, float length, out float front, out float back)
        {
            front = length * 0.3f;
            back = -front;
            if (!TryGet(key, out AssetModel model) || model.FrontWheelZ - model.BackWheelZ < 0.3f) return;
            front = model.FrontWheelZ;
            back = model.BackWheelZ;
        }

        /// <summary>Says which section each part of a model just loaded is in, how far round each ring of its bellows turns, and where its wheels are.</summary>
        static void SetSections(AssetModel model, List<(int part, int section, int bellows, bool bogie)> nodes)
        {
            List<AssetModel.Part> parts = model.m_Parts;
            float front = float.NegativeInfinity, back = float.PositiveInfinity;
            foreach (AssetModel.Part part in parts)
            {
                if (part.Motion != PartMotion.Wheel) continue;
                front = math.max(front, part.Local.m23);
                back = math.min(back, part.Local.m23);
            }

            if (front > back)
            {
                model.FrontWheelZ = front;
                model.BackWheelZ = back;
            }

            VehicleSections layout = model.Asset.Definition.Spec?.Sections;
            if (layout == null) return;

            var first = new float[layout.Count];
            var last = new float[layout.Count];
            for (int j = 0; j < layout.Count; j++)
            {
                first[j] = float.NegativeInfinity;
                last[j] = float.PositiveInfinity;
            }

            foreach ((int part, int _, int bellows, bool bogie) in nodes)
            {
                if (bellows < 1 || bellows >= layout.Count || bogie) continue;
                float z = MiddleZ(parts[part]);
                first[bellows - 1] = math.max(first[bellows - 1], z);
                last[bellows - 1] = math.min(last[bellows - 1], z);
            }

            foreach ((int part, int section, int bellows, bool bogie) in nodes)
            {
                AssetModel.Part p = parts[part];
                if (bellows >= 1 && bellows < layout.Count)
                {
                    float share = bogie ? 0.5f : SectionPlacement.RingShare(MiddleZ(p), first[bellows - 1], last[bellows - 1]);
                    parts[part] = p.InSection(bellows - 1, bellows - 1, share);
                }
                else
                {
                    parts[part] = p.InSection(section >= 1 ? math.min(section, layout.Count) - 1 : layout.SectionAt(p.Local.m23), -1, 0f);
                }
            }
        }

        static float MiddleZ(in AssetModel.Part part) => part.Local.MultiplyPoint3x4(part.Mesh.bounds.center).z;

        /// <summary>The section and bellows numbers (0 for none) of the nearest node up from a mesh that names one, and whether a bogie lies between.</summary>
        static (int section, int bellows, bool bogie) SectionOf(Transform node, Transform root)
        {
            bool bogie = false;
            for (Transform t = node; t != null && t != root; t = t.parent)
            {
                int bellows = VehicleSections.BellowsNumber(t.name), section = VehicleSections.SectionNumber(t.name);
                if (bellows > 0 || section > 0) return (section, bellows, bogie);
                bogie |= ModelMotion.FromNodeName(t.name) == PartMotion.Bogie;
            }

            return (0, 0, bogie);
        }
    }
}
