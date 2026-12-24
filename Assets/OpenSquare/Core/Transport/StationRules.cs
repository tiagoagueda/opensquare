using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// What stations and stops ask of the streets about them, as sums on plain numbers (issues #881 and #824):
    /// the transport editor reads the roads and passes them in.
    /// </summary>
    public static class StationRules
    {
        /// <summary>How far above or below a platform a street may be and still cross it on the level, metres.</summary>
        public const float LevelMetres = 4f;

        /// <summary>Why a surface station is refused when a street crosses its platform on the level (#881): no track lane lies in a level crossing, so no train could stand there.</summary>
        public static string PlatformCrossedMessage => Translations.Mark("A street crosses its platform: place the station clear of the level crossing.");

        /// <summary>
        /// Whether a street runs on the level through a platform: the rectangle centred on (<paramref name="cx"/>,
        /// <paramref name="cz"/>), its long side along (<paramref name="fx"/>, <paramref name="fz"/>) with the
        /// half lengths given, at <paramref name="platformY"/>. The street is the points taken along its centre
        /// line (x, y, z); it crosses when a point within <paramref name="level"/> metres of the platform's height
        /// is nearer the rectangle than <paramref name="streetHalfWidth"/>. A bridge or tunnel far above or
        /// below does not count.
        /// </summary>
        public static bool StreetCrossesPlatform(
            float cx, float cz, float fx, float fz, float halfAlong, float halfAcross, float platformY,
            IReadOnlyList<(float x, float y, float z)> street, float streetHalfWidth, float level = LevelMetres)
        {
            float length = (float)Math.Sqrt(fx * fx + fz * fz);
            if (!(length > 0f)) return false;
            fx /= length;
            fz /= length;
            foreach ((float x, float y, float z) in street)
            {
                if (Math.Abs(y - platformY) > level) continue;
                float dx = x - cx, dz = z - cz;
                float along = Math.Abs(dx * fx + dz * fz);
                float across = Math.Abs(dx * fz - dz * fx);
                float outside = (float)Math.Sqrt(Math.Pow(Math.Max(along - halfAlong, 0f), 2) + Math.Pow(Math.Max(across - halfAcross, 0f), 2));
                if (outside < streetHalfWidth) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether people can step straight from one stop to another <paramref name="metres"/> away, in a line
        /// and not by the streets (#824). Two stops on the ground can. A stop on a deck or in a tunnel
        /// (height known) cannot step to one on the ground, nor to a deck at another level: they are walked
        /// between by the walkways. NaN is a stop on the ground.
        /// </summary>
        public static bool StepsBetween(float heightA, float heightB, float metres)
        {
            bool deckA = !float.IsNaN(heightA), deckB = !float.IsNaN(heightB);
            if (deckA != deckB) return false;
            return !deckA || BusStopRules.SameWalkingLevel(heightA, heightB, metres);
        }
    }

    /// <summary>
    /// The reason to give when a new line is refused after several vehicles were tried (#881): the one of
    /// the vehicle that got furthest along the line, the first tried when none got further. Of those that got equally
    /// far, a reason that says what is in the way (a street too steep, #1339) comes before one that only says there is no way.
    /// </summary>
    public struct LineRefusal
    {
        /// <summary>The reason to give; null before any was offered.</summary>
        public string Reason { get; private set; }

        /// <summary>How far the vehicle that gave it got (0: it could not leave the depot).</summary>
        public int Reached { get; private set; }

        /// <summary>Whether the reason kept says what is in the way.</summary>
        bool m_NamesCause;

        /// <summary>
        /// Offers the reason of a vehicle that got <paramref name="reached"/> stops along; it is kept, and this returns true, when it is the
        /// first, got further than the one kept, or got as far and alone names the cause (<paramref name="namesCause"/>).
        /// </summary>
        public bool Offer(string reason, int reached, bool namesCause = false)
        {
            if (Reason != null && reached <= Reached && !(reached == Reached && namesCause && !m_NamesCause)) return false;
            Reason = reason;
            Reached = reached;
            m_NamesCause = namesCause;
            return true;
        }
    }
}
