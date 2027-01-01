using System;
using System.Numerics;
using OpenSquare.Core.Underground;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>Where a vehicle is, for who hears it.</summary>
    public enum SoundWhere
    {
        /// <summary>In the open: on the ground, on a viaduct or in an open cutting.</summary>
        Open,

        /// <summary>In a tunnel near an open end: heard from both sides.</summary>
        Mouth,

        /// <summary>In a tunnel or under the ground.</summary>
        Underground,
    }

    /// <summary>
    /// What the ground lets through (#1932): a vehicle in a tunnel is not heard
    /// from outside or from another tunnel, nor one outside from a tunnel. Also how far a warning
    /// siren is. Unity-free so it can be tested.
    /// </summary>
    public static class HeardUnderground
    {
        /// <summary>This near to daylight a vehicle in a tunnel is still at its mouth, metres.</summary>
        public const float MouthReach = 20f;

        /// <param name="inBore">Whether the vehicle is inside a tunnel's bore.</param>
        /// <param name="toDaylight">Metres along the tunnel to the nearest open end; only read in a bore.</param>
        /// <param name="belowFrom">How far below the ground counts as under it, metres.</param>
        public static SoundWhere Where(float y, float ground, bool inBore, float toDaylight, float belowFrom)
        {
            if (inBore) return toDaylight <= MouthReach ? SoundWhere.Mouth : SoundWhere.Underground;
            return ground - y > belowFrom ? SoundWhere.Underground : SoundWhere.Open;
        }

        /// <summary>
        /// Whether somebody is under the ground, for the hum of the streets: as <see cref="Where"/>, without the
        /// look at the tunnels, which is too dear for everybody in view. The ground is only asked for off the surface.
        /// </summary>
        public static bool OutOfTheStreets(float y, float ground, float belowFrom) => ground - y > belowFrom;

        /// <summary>Whether a camera, inside a tunnel or not, hears a vehicle there.</summary>
        /// <param name="sameTunnel">Whether the vehicle is in the tunnel the camera is in.</param>
        public static bool Heard(bool cameraInTunnel, SoundWhere where, bool sameTunnel) => where switch
        {
            SoundWhere.Open => !cameraInTunnel,
            SoundWhere.Mouth => !cameraInTunnel || sameTunnel,
            _ => sameTunnel,
        };

        /// <summary>Whether a camera hears a vehicle at a place, by the bores of <see cref="TunnelBoreRegistry"/>.</summary>
        /// <param name="at">Where the vehicle is drawn.</param>
        /// <param name="ground">The ground there, metres.</param>
        /// <param name="camera">The bore the camera is in, or null in the open.</param>
        public static bool HeardAt(Vector3 at, float ground, float belowFrom, TunnelBore camera)
        {
            bool inBore = TunnelBoreRegistry.TryLocate(at + new Vector3(0f, 0.5f, 0f), 0.5f, out BoreSpot spot);
            float toDaylight = inBore ? TunnelBoreRegistry.ToDaylight(spot.Bore, spot.Along) : 0f;
            return Heard(camera != null, Where(at.Y, ground, inBore, toDaylight, belowFrom),
                inBore && TunnelBoreRegistry.SameTunnel(camera, spot.Bore));
        }

        /// <summary>From the camera to a siren that stands on the ground at <paramref name="ground"/>, metres.</summary>
        public static float SirenDistance(float dx, float dz, float cameraY, float ground)
        {
            float dy = ground - cameraY;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
