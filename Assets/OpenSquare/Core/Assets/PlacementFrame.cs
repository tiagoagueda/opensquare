using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The local linear map of a real map's projection at a located asset's
    /// place (issue #951), in the model's own game axes (x to its right, the
    /// glTF x negated; z to its front), after its heading. A real map scales
    /// each point's longitude by its own latitude (<see cref="AssetLocation.ToMap"/>),
    /// which shears the map away from the centre's meridian: a rigid model
    /// turned to the map's north (<see cref="AssetLocation.MapHeading"/>) still
    /// cannot follow it, and a long structure in pieces opens at its joins. A
    /// point of the model at (x, z) stands at
    /// <c>position + right * x' + front * z'</c> with (x', z') this frame
    /// applied to (x, z), right and front the heading's.
    ///
    /// Kept as its difference from the identity, so the default is "no frame"
    /// (a rigid model, as everything placed by hand). On any map 4 km across
    /// it differs from the identity by well under a thousandth.
    /// Free of Unity.
    /// </summary>
    public readonly struct PlacementFrame : IEquatable<PlacementFrame>
    {
        /// <summary>The most any entry may differ from the identity's (a command from a peer is checked against it): a hundredth, ten times what a real map ever needs.</summary>
        public const double MaxDeviation = 0.01;

        /// <summary>The frame less the identity: x' = x + Dxx x + Dxz z, z' = z + Dzx x + Dzz z.</summary>
        public readonly float Dxx, Dxz, Dzx, Dzz;

        public PlacementFrame(float dxx, float dxz, float dzx, float dzz)
        {
            Dxx = dxx;
            Dxz = dxz;
            Dzx = dzx;
            Dzz = dzz;
        }

        public static PlacementFrame Identity => default;

        public bool IsIdentity => Dxx == 0f && Dxz == 0f && Dzx == 0f && Dzz == 0f;

        /// <summary>Whether every entry is finite and within <see cref="MaxDeviation"/> of the identity's.</summary>
        public bool IsPlausible => Within(Dxx) && Within(Dxz) && Within(Dzx) && Within(Dzz);

        static bool Within(float v) => !float.IsNaN(v) && Math.Abs(v) <= MaxDeviation;

        /// <summary>The model point (x, z), game axes, through the frame.</summary>
        public (double X, double Z) Apply(double x, double z) => (x + Dxx * x + Dxz * z, z + Dzx * x + Dzz * z);

        /// <summary>
        /// The frame that puts the model's axes, turned <paramref name="trueHeadingDegrees"/>
        /// from true north, where <paramref name="jacobian"/> (true east and
        /// north metres to map x and z: xe, xn, ze, zn) sends them, given that the
        /// model is placed turned <paramref name="mapYawDegrees"/> on the map.
        /// The map yaw is the one placed (snapped to a hundredth), so the frame
        /// takes up the snapping too.
        /// </summary>
        public static PlacementFrame Of(double trueHeadingDegrees, double mapYawDegrees, double xe, double xn, double ze, double zn)
        {
            double h = trueHeadingDegrees * Math.PI / 180.0, y = mapYawDegrees * Math.PI / 180.0;
            // The model's +x and +z in true (east, north), then on the map.
            double rxe = Math.Cos(h), rxn = -Math.Sin(h), fze = Math.Sin(h), fzn = Math.Cos(h);
            double lxX = xe * rxe + xn * rxn, lxZ = ze * rxe + zn * rxn;
            double lzX = xe * fze + xn * fzn, lzZ = ze * fze + zn * fzn;
            // The placed yaw's right and front on the map.
            double rX = Math.Cos(y), rZ = -Math.Sin(y), fX = Math.Sin(y), fZ = Math.Cos(y);
            double sxx = lxX * rX + lxZ * rZ, sxz = lzX * rX + lzZ * rZ;
            double szx = lxX * fX + lxZ * fZ, szz = lzX * fX + lzZ * fZ;
            return new PlacementFrame((float)(sxx - 1.0), (float)sxz, (float)szx, (float)(szz - 1.0));
        }

        /// <summary>
        /// The model point (x, y, z) in its game axes to the map: placed at
        /// (<paramref name="px"/>, <paramref name="pz"/>), turned
        /// <paramref name="yawDegrees"/> clockwise from north, its base at
        /// <paramref name="baseY"/>.
        /// </summary>
        public (double X, double Y, double Z) ToWorld(double px, double pz, double yawDegrees, double baseY, double x, double y, double z)
        {
            double a = yawDegrees * Math.PI / 180.0;
            double fx = Math.Sin(a), fz = Math.Cos(a);
            double rx = fz, rz = -fx;
            (double sx, double sz) = Apply(x, z);
            return (px + rx * sx + fx * sz, baseY + y, pz + rz * sx + fz * sz);
        }

        /// <summary>
        /// The footprint of a <paramref name="width"/> by <paramref name="depth"/> model placed at (<paramref name="px"/>, <paramref name="pz"/>),
        /// turned <paramref name="yawDegrees"/>, through the frame (issue #951): the unit direction of its depth axis and its half
        /// width and half depth. The frame is close to a rotation, so the footprint stays a rectangle: its axes are the model's
        /// front and right through the frame, its half sizes scaled by their lengths (the shear, under a hundredth, is left out).
        /// The identity gives the rigid footprint.
        /// </summary>
        public (double ForwardX, double ForwardZ, double HalfWidth, double HalfDepth) Footprint(double yawDegrees, double width, double depth)
        {
            double a = yawDegrees * Math.PI / 180.0;
            double fx = Math.Sin(a), fz = Math.Cos(a), rx = fz, rz = -fx;
            // The model's +z (front) and +x (right) through the frame, then turned onto the map.
            (double fsx, double fsz) = Apply(0.0, 1.0);
            (double rsx, double rsz) = Apply(1.0, 0.0);
            double frontLength = Math.Sqrt(fsx * fsx + fsz * fsz), rightLength = Math.Sqrt(rsx * rsx + rsz * rsz);
            double wx = rx * fsx + fx * fsz, wz = rz * fsx + fz * fsz;
            double n = Math.Sqrt(wx * wx + wz * wz);
            return (wx / n, wz / n, width * 0.5 * rightLength, depth * 0.5 * frontLength);
        }

        public bool Equals(PlacementFrame other) => Dxx == other.Dxx && Dxz == other.Dxz && Dzx == other.Dzx && Dzz == other.Dzz;

        public override bool Equals(object obj) => obj is PlacementFrame f && Equals(f);

        public override int GetHashCode() => HashCode.Combine(Dxx, Dxz, Dzx, Dzz);

        public static bool operator ==(PlacementFrame a, PlacementFrame b) => a.Equals(b);

        public static bool operator !=(PlacementFrame a, PlacementFrame b) => !a.Equals(b);

        public override string ToString() => FormattableString.Invariant($"[{1 + Dxx:F6} {Dxz:F6}; {Dzx:F6} {1 + Dzz:F6}]");
    }
}
