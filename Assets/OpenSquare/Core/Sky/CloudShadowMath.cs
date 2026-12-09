using System;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// The maths behind the cloud shadows, which are the sun's light cookie:
    /// how far the clouds drift in a frame of game time (capped, so they do
    /// not strobe at the fastest speeds) and how the cookie lies so that the
    /// pattern stays fixed to the ground as the sun turns (issue #891).
    /// Plain C#, tested in <c>CloudShadowMathTests</c>.
    /// </summary>
    public static class CloudShadowMath
    {
        /// <summary>The most game seconds the clouds drift in one real second: at the fastest speeds they hold at 8 times the wind, so a frame never jumps far.</summary>
        public const double MaxGameSecondsPerSecond = 8.0;

        /// <summary>The smallest share of a tile the cookie may be squeezed to, for a sun on the horizon.</summary>
        const double MinTileShare = 0.05;

        /// <summary>The game seconds the clouds drift over this frame: the game time that passed, never negative, never more than the cap allows for the real time.</summary>
        public static double DriftSeconds(double gameDeltaSeconds, double realDeltaSeconds, double maxScale = MaxGameSecondsPerSecond)
        {
            double cap = Math.Max(0.0, realDeltaSeconds) * Math.Max(0.0, maxScale);
            return Math.Min(Math.Max(0.0, gameDeltaSeconds), cap);
        }

        /// <summary>How far the clouds move downwind over a frame, metres (X east, Z north).</summary>
        public static (double X, double Z) Step(float windFromDegrees, float windSpeed, double gameDeltaSeconds, double realDeltaSeconds)
            => CloudLayer.Drift(windFromDegrees, windSpeed, DriftSeconds(gameDeltaSeconds, realDeltaSeconds));

        /// <summary>
        /// The cookie's axes for a light shining along (<paramref name="fx"/>,
        /// <paramref name="fy"/>, <paramref name="fz"/>), a unit vector pointing
        /// down. The light is rolled about its beam so that the cookie's right
        /// axis has no north part: east on the ground is always along the
        /// cookie's right, whatever way the sun shines, so the pattern never
        /// turns. The tile sizes undo the stretch of a low sun.
        /// </summary>
        public static CookieFrame Frame(double fx, double fy, double fz, double tileMetres)
        {
            // Right is level-ish and perpendicular to the beam, with no Z part: (-fy, fx, 0) normalised.
            double n = Math.Sqrt(fx * fx + fy * fy);
            double rx, ry;
            if (n < 1e-6)
            {
                // A beam along the ground's north-south line: right is plain east.
                rx = 1.0;
                ry = 0.0;
            }
            else
            {
                double sign = fy <= 0.0 ? 1.0 : -1.0;
                rx = sign * -fy / n;
                ry = sign * fx / n;
            }

            // Up = forward x right.
            double ux = fy * 0.0 - fz * ry;
            double uy = fz * rx - fx * 0.0;
            double uz = fx * ry - fy * rx;
            double tileX = tileMetres * Math.Max(MinTileShare, Math.Abs(rx));
            double tileY = tileMetres * Math.Max(MinTileShare, Math.Abs(uz));
            return new CookieFrame(rx, ry, 0.0, ux, uy, uz, tileX, tileY);
        }

        /// <summary>Where a ground point (X east, Z north) falls on the cookie, in tiles, once the clouds have drifted (<paramref name="driftX"/>, <paramref name="driftZ"/>) metres.</summary>
        public static (double U, double V) CookieCoordinates(in CookieFrame frame, double x, double z, double driftX, double driftZ)
        {
            (double ox, double oy) = frame.Offset(driftX, driftZ, false);
            return ((x * frame.Rx + z * frame.Rz - ox) / frame.TileX, (x * frame.Ux + z * frame.Uz - oy) / frame.TileY);
        }
    }

    /// <summary>The light cookie's right and up axes (unit vectors) and the metres one tile covers along each.</summary>
    public readonly struct CookieFrame
    {
        public readonly double Rx, Ry, Rz, Ux, Uy, Uz, TileX, TileY;

        public CookieFrame(double rx, double ry, double rz, double ux, double uy, double uz, double tileX, double tileY)
        {
            Rx = rx; Ry = ry; Rz = rz;
            Ux = ux; Uy = uy; Uz = uz;
            TileX = tileX; TileY = tileY;
        }

        /// <summary>The cookie offset, in metres along its axes, that carries the pattern by the drift; wrapped to one tile unless <paramref name="wrap"/> is false.</summary>
        public (double X, double Y) Offset(double driftX, double driftZ, bool wrap = true)
        {
            double ox = driftX * Rx + driftZ * Rz;
            double oy = driftX * Ux + driftZ * Uz;
            return wrap ? (Repeat(ox, TileX), Repeat(oy, TileY)) : (ox, oy);
        }

        static double Repeat(double value, double length) => value - Math.Floor(value / length) * length;
    }
}
