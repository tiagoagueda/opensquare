using UnityEngine;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// The views drawing this frame (the city's camera, photo mode's, the asset editor's
    /// preview), gathered once a frame for presenters that leave out what no camera sees
    /// (issue #1124): each camera's frustum and position.
    /// </summary>
    public static class ViewCulling
    {
        static Plane[][] s_Frustums = new Plane[4][];
        static Vector3[] s_Positions = new Vector3[4];
        static Camera[] s_Cameras = new Camera[4];
        static int s_Count;
        static int s_Frame = -1;

        /// <summary>How far past its own height a batch may cast a shadow into view, as a multiple of that height, and at most, metres (as <c>AssetModels.Visible</c>).</summary>
        const float ShadowReach = 3f, ShadowReachMax = 600f;

        /// <summary>How many cameras draw this frame; 0 when none is known (then everything counts as in view).</summary>
        public static int Count
        {
            get
            {
                Gather();
                return s_Count;
            }
        }

        static void Gather()
        {
            if (s_Frame == Time.frameCount) return;
            s_Frame = Time.frameCount;
            s_Count = 0;
            int n = Camera.allCamerasCount;
            if (s_Cameras.Length < n) s_Cameras = new Camera[n];
            n = Camera.GetAllCameras(s_Cameras);
            for (int i = 0; i < n; i++)
            {
                Camera camera = s_Cameras[i];
                s_Cameras[i] = null;
                if (camera == null || !camera.isActiveAndEnabled) continue;
                if (s_Frustums.Length <= s_Count)
                {
                    System.Array.Resize(ref s_Frustums, s_Count * 2);
                    System.Array.Resize(ref s_Positions, s_Count * 2);
                }

                s_Frustums[s_Count] ??= new Plane[6];
                GeometryUtility.CalculateFrustumPlanes(camera, s_Frustums[s_Count]);
                s_Positions[s_Count] = camera.transform.position;
                s_Count++;
            }
        }

        /// <summary>
        /// Whether something with these bounds may show this frame: inside a camera's view, or
        /// near enough to it to cast a shadow into it. True when no camera is known.
        /// </summary>
        public static bool InView(Bounds bounds)
        {
            Gather();
            if (s_Count == 0) return true;
            float reach = Mathf.Min(bounds.size.y * ShadowReach, ShadowReachMax);
            bounds.Expand(new Vector3(reach * 2f, 0f, reach * 2f));
            for (int i = 0; i < s_Count; i++)
            {
                if (GeometryUtility.TestPlanesAABB(s_Frustums[i], bounds)) return true;
            }

            return false;
        }

        /// <summary>How far the nearest camera is from these bounds, metres (0 inside them, and when no camera is known).</summary>
        public static float Distance(Bounds bounds)
        {
            Gather();
            if (s_Count == 0) return 0f;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < s_Count; i++)
            {
                nearest = Mathf.Min(nearest, bounds.SqrDistance(s_Positions[i]));
            }

            return Mathf.Sqrt(nearest);
        }
    }
}
