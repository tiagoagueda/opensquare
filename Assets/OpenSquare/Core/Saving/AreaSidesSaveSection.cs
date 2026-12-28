using System.Collections.Generic;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// The municipalities that ask for sides of the road and track (issue #1729, <see cref="Municipality.Sides"/>), or whose
    /// map does: each area's number and what it asks for now, the map's own flags too, for an invented map is made again
    /// where its folder is missing, as on another player's machine. After the map. A game without any leaves the section
    /// out, so it saves as it did before.
    /// </summary>
    [SaveSection]
    public sealed class AreaSidesSaveSection : SaveSection
    {
        public override string Id => "core.area-sides";
        public override int Version => 1;
        public override int Order => 4;
        public override bool LeftOutWhenEmpty => true;

        public override void Write(SaveWriter w)
        {
            if (!MapSession.HasMap) return;
            var asking = new List<Municipality>();
            foreach (Municipality m in MapSession.Current.Territory.All)
            {
                if (!m.Sides.IsDefault || !m.MapSides.IsDefault) asking.Add(m);
            }

            if (asking.Count == 0) return;
            w.Out.Write(asking.Count);
            foreach (Municipality m in asking)
            {
                w.Out.Write(m.Number);
                w.Out.Write((byte)m.Sides.Road);
                w.Out.Write((byte)m.Sides.HeavyRail);
                w.Out.Write((byte)m.Sides.LightRail);
                w.Out.Write((byte)m.Sides.Tram);
                w.Out.Write((byte)m.Sides.Metro);
            }
        }

        public override void Read(SaveReader r)
        {
            AsTheMapSays();
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                byte number = r.In.ReadByte();
                DrivingSide Side()
                {
                    var side = (DrivingSide)r.In.ReadByte();
                    return side <= DrivingSide.Reverse ? side : DrivingSide.Default;
                }

                var sides = new DrivingSides { Road = Side(), HeavyRail = Side(), LightRail = Side(), Tram = Side(), Metro = Side() };
                if (MapSession.HasMap && MapSession.Current.Territory.Find(number) is Municipality m) m.Sides = sides;
            }
        }

        public override void ReadMissing(SaveReader r) => AsTheMapSays();

        /// <summary>The open map may be the one another game was played on: its areas back to their files' sides.</summary>
        static void AsTheMapSays()
        {
            if (!MapSession.HasMap) return;
            foreach (Municipality m in MapSession.Current.Territory.All) m.Sides = m.MapSides;
        }
    }
}
