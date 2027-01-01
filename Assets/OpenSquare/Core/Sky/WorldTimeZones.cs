using System;
using System.IO;
using System.Text;
using System.Threading;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// The time zone of every place on land (issue #1819), shipped with the
    /// game (<c>Resources/Data/time_zones.bytes</c>, written by
    /// <c>Tools/climate/build_time_zones.py</c>): a map of a twentieth of a
    /// degree made from Natural Earth's countries and provinces, and each
    /// zone's standard time and summer time rule from the IANA database.
    ///
    /// Format, little-endian: "OSTZ", version 1; cells a degree (uint16); the
    /// count of zones (uint16) and each one's name (a byte's length, then
    /// ASCII), standard offset (int16, minutes) and <see cref="DaylightSaving"/>
    /// (a byte); then the rows from 90 S, each a count of runs from 180 W, the
    /// runs' lengths and their zones (uint16, 65535 at sea).
    /// </summary>
    sealed class WorldTimeZones
    {
        const ushort Sea = ushort.MaxValue;

        /// <summary>A place at sea has the clocks of land this near, degrees.</summary>
        const double NearDegrees = 1;

        readonly int m_PerDegree;
        readonly string[] m_Names;
        readonly MapTimeZone[] m_Rules;
        readonly ushort[][] m_Lengths, m_Zones;

        static readonly Lazy<WorldTimeZones> s_Shipped = new Lazy<WorldTimeZones>(() =>
        {
            using BinaryReader r = WorldTable.Open(WorldTable.TimeZones);
            return r == null ? null : new WorldTimeZones(r);
        }, LazyThreadSafetyMode.PublicationOnly); // so a first question off the main thread, where nothing can be loaded, is not the last

        /// <summary>The table that ships with the game, or null if it is missing.</summary>
        public static WorldTimeZones Shipped => s_Shipped.Value;

        WorldTimeZones(BinaryReader r)
        {
            if (r.ReadUInt32() != 0x5A54534F || r.ReadUInt32() != 1) throw new InvalidDataException("Not a time zone table."); // "OSTZ"
            m_PerDegree = r.ReadUInt16();
            int zones = r.ReadUInt16();
            m_Names = new string[zones];
            m_Rules = new MapTimeZone[zones];
            for (int i = 0; i < zones; i++)
            {
                m_Names[i] = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
                m_Rules[i] = new MapTimeZone(r.ReadInt16(), (DaylightSaving)r.ReadByte());
            }

            int rows = 180 * m_PerDegree;
            m_Lengths = new ushort[rows][];
            m_Zones = new ushort[rows][];
            for (int row = 0; row < rows; row++)
            {
                int runs = r.ReadUInt16();
                ushort[] lengths = m_Lengths[row] = new ushort[runs], ids = m_Zones[row] = new ushort[runs];
                for (int i = 0; i < runs; i++) lengths[i] = r.ReadUInt16();
                for (int i = 0; i < runs; i++) ids[i] = r.ReadUInt16();
            }
        }

        /// <summary>The rules of a zone by its name, whatever its case.</summary>
        public bool TryRules(string id, out MapTimeZone rules)
        {
            for (int i = 0; i < m_Names.Length; i++)
            {
                if (!string.Equals(m_Names[i], id, StringComparison.OrdinalIgnoreCase)) continue;
                rules = m_Rules[i];
                return true;
            }

            rules = MapTimeZone.Utc;
            return false;
        }

        /// <summary>The name of a place's zone, or of the nearest land's from a bay or a strait; null out at sea.</summary>
        public string At(double latitude, double longitude)
        {
            int rows = m_Lengths.Length, columns = 360 * m_PerDegree;
            int row = Math.Max(0, Math.Min(rows - 1, (int)Math.Floor((latitude + 90) * m_PerDegree)));
            int column = Wrap((int)Math.Floor((longitude + 180) * m_PerDegree), columns);
            ushort zone = Cell(row, column);
            if (zone != Sea) return m_Names[zone];

            int reach = (int)(NearDegrees * m_PerDegree);
            double narrow = Math.Max(0.1, Math.Cos(latitude * Math.PI / 180));
            int wide = (int)(reach / narrow);
            double best = (double)reach * reach;
            for (int r = Math.Max(0, row - reach); r <= Math.Min(rows - 1, row + reach); r++)
            {
                for (int c = -wide; c <= wide; c++)
                {
                    double x = c * narrow, d = x * x + (r - row) * (r - row);
                    if (d >= best) continue;
                    ushort there = Cell(r, Wrap(column + c, columns));
                    if (there == Sea) continue;
                    best = d;
                    zone = there;
                }
            }

            return zone == Sea ? null : m_Names[zone];
        }

        ushort Cell(int row, int column)
        {
            ushort[] lengths = m_Lengths[row];
            for (int i = 0; i < lengths.Length; i++)
            {
                column -= lengths[i];
                if (column < 0) return m_Zones[row][i];
            }

            return Sea;
        }

        static int Wrap(int i, int count) => (i % count + count) % count;
    }
}
