using OpenSquare.Core.Draw;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The drawing aids as every network tool uses them (issues #598, #413; docs/UI.md "The card by the cursor"):
    /// Shift snaps the end of the line being drawn to the angle and length steps, Alt keeps it straight on from the
    /// line before, guide lines show while a snap holds, and the length, angle and slope (or a gravity line's fall)
    /// go to the card by the cursor. The maths is <see cref="DrawAids"/>; this reads the keys and the ground and
    /// draws the guides. The road tool has its own copy of the input part (<c>RoadTool.Aims.cs</c>).
    /// </summary>
    public static class LineAids
    {
        const float GuideHalfWidth = 0.35f, GuideLift = 0.4f, GuideReach = 80f;
        const float ArrowSpacing = 24f, ArrowArm = 3.5f, ArrowHalfWidth = 0.45f, ArrowLift = 1.2f;

        static Mesh s_Mesh;
        static UtilityMeshBuilder s_Builder;
        static Rgb s_Tone;
        static Material s_Material;

        /// <summary>
        /// Moves <paramref name="point"/> to where the held keys put it, the line starting at <paramref name="anchor"/>.
        /// <paramref name="pinned"/>: the point joins something already built, so it stays and is only measured.
        /// Bends that take Shift for themselves pass <paramref name="shiftIsTaken"/>.
        /// </summary>
        public static Aim Apply(float3 anchor, ref float3 point, bool hasReference, float3 reference, Keyboard keyboard,
            bool pinned = false, bool shiftIsTaken = false)
        {
            bool snap = !pinned && !shiftIsTaken && keyboard != null && keyboard.shiftKey.isPressed;
            bool straight = !pinned && keyboard != null && keyboard.altKey.isPressed;
            Aim aim = DrawAids.Resolve(anchor.x, anchor.z, point.x, point.z, hasReference, reference.x, reference.z,
                snap, straight, DrawAids.StepDegrees, DrawAids.LengthStepMetres);
            if (aim.Snapped)
            {
                point.x = (float)aim.X;
                point.z = (float)aim.Z;
            }

            return aim;
        }

        /// <summary>The ground under a point, the bed under water; 0 with no map.</summary>
        public static float Ground(float3 p) => MapSession.HasMap ? MapSession.GroundHeight(p.x, p.z) : 0f;

        /// <summary>Gives the card by the cursor this frame's length and angle from <paramref name="from"/> to <paramref name="to"/>, and the ground's slope.</summary>
        public static void Show(in Aim aim, float3 from, float3 to)
        {
            double length = math.distance(from.xz, to.xz);
            if (length < 0.01) return;
            DrawAids.Show(aim, length, (Ground(to) - Ground(from)) / length, Time.frameCount);
        }

        /// <summary>A sewer or storm drain from <paramref name="from"/> to <paramref name="to"/> (issue #413): its fall and flow, on the card by the cursor.</summary>
        public static GravityFall ShowFall(float3 from, float3 to, int diameterMm)
        {
            GravityFall fall = GravityFall.Judge(Ground(from), Ground(to), math.distance(from.xz, to.xz), diameterMm);
            if (fall.Length > 0.01) DrawAids.ShowFall(fall, Time.frameCount);
            return fall;
        }

        /// <summary>Arrows along a gravity line the way the water goes: from <paramref name="from"/> to <paramref name="to"/> when <paramref name="forward"/>.</summary>
        public static void AddFlowArrows(UtilityMeshBuilder builder, int bucket, float3 from, float3 to, bool forward)
        {
            if (!forward) (from, to) = (to, from);
            float2 d = to.xz - from.xz;
            float length = math.length(d);
            if (length < ArrowSpacing * 0.5f) return;
            float2 dir = d / length;
            float2 side = new float2(dir.y, -dir.x);
            for (float t = ArrowSpacing * 0.5f; t < length; t += ArrowSpacing)
            {
                float2 tip = from.xz + dir * t;
                float2 left = tip - dir * ArrowArm + side * ArrowArm * 0.7f;
                float2 right = tip - dir * ArrowArm - side * ArrowArm * 0.7f;
                builder.AddRibbon(bucket, new float3(left.x, 0f, left.y), new float3(tip.x, 0f, tip.y), ArrowHalfWidth, ArrowLift);
                builder.AddRibbon(bucket, new float3(right.x, 0f, right.y), new float3(tip.x, 0f, tip.y), ArrowHalfWidth, ArrowLift);
            }
        }

        /// <summary>
        /// Draws the guide lines while a snap holds (call each frame from the tool's Update or LateUpdate): through
        /// <paramref name="anchor"/>, along the line before and square to it, or north-south and east-west.
        /// </summary>
        public static void DrawGuides(in Aim aim, float3 anchor, bool hasReference, float3 reference)
        {
            (double dx, double dz)[] guides = DrawAids.Guides(aim, hasReference, reference.x, reference.z);
            if (guides.Length == 0) return;
            if (s_Mesh == null)
            {
                s_Mesh = new Mesh { name = "Drawing guides" };
                s_Mesh.MarkDynamic();
                s_Builder = new UtilityMeshBuilder(1);
            }

            Rgb tone = ColourPalettes.Tone(UiTone.Info);
            if (s_Material == null || !tone.Equals(s_Tone))
            {
                s_Tone = tone;
                s_Material = CityMaterials.Unlit(new Color(tone.R, tone.G, tone.B));
            }

            float reach = math.max(GuideReach, (float)aim.Length * 1.5f);
            s_Builder.Clear();
            foreach ((double dx, double dz) in guides)
            {
                s_Builder.AddRibbon(0, anchor, anchor + new float3((float)dx * reach, 0f, (float)dz * reach), GuideHalfWidth, GuideLift);
            }

            s_Builder.ToMesh(s_Mesh);
            if (s_Mesh.GetSubMesh(0).indexCount == 0) return;
            var rp = new RenderParams(s_Material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(rp, s_Mesh, 0, Matrix4x4.identity);
        }
    }
}
