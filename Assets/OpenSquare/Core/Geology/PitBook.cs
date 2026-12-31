using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Geology
{
    /// <summary>
    /// A quarry's or clay pit's own plot: a yard along the street, which holds
    /// the building and the gate and stays level, and the ground behind it,
    /// where the pit begins.
    /// </summary>
    public readonly struct PitFrame
    {
        public readonly Rect2 Plot;

        /// <summary>Depth of the yard from the plot's street edge, metres.</summary>
        public readonly float YardM;

        public PitFrame(Rect2 plot, float yardM)
        {
            Plot = plot;
            YardM = Math.Max(0f, Math.Min(yardM, plot.HalfSize.y * 2f));
        }

        /// <summary>A square of a site's floor area round its position, without a yard: premises with no plot of their own.</summary>
        public static PitFrame Square(MapPoint at, int floorAreaM2)
        {
            float half = (float)Math.Sqrt(Math.Max(0, floorAreaM2)) * 0.5f;
            return new PitFrame(new Rect2(new float2(at.X, at.Z), new float2(0f, 1f), new float2(half, half)), 0f);
        }

        /// <summary>A point in the plot's axes: x to the right of its street direction, y towards the street.</summary>
        public float2 Local(float x, float z)
        {
            float2 d = new float2(x, z) - Plot.Centre;
            return new float2(math.dot(d, Plot.Right), math.dot(d, Plot.Forward));
        }

        /// <summary>The line between yard and pit, on <see cref="Local"/>'s y.</summary>
        public float YardLine => Plot.HalfSize.y - YardM;

        /// <summary>Metres from the ground behind the yard: negative inside it.</summary>
        public float DistanceTo(float x, float z)
        {
            float2 p = Local(x, z);
            float dx = Math.Abs(p.x) - Plot.HalfSize.x;
            float dy = Math.Max(p.y - YardLine, -Plot.HalfSize.y - p.y);
            float ox = Math.Max(dx, 0f), oy = Math.Max(dy, 0f);
            return (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(dx, dy), 0f);
        }

        public bool InYard(float x, float z)
        {
            float2 p = Local(x, z);
            return Math.Abs(p.x) <= Plot.HalfSize.x && p.y > YardLine && p.y <= Plot.HalfSize.y;
        }
    }

    /// <summary>The disc of a permit a pit works under (<see cref="ExtractionPermit"/>).</summary>
    public readonly struct PitGrant : IEquatable<PitGrant>
    {
        public readonly MapPoint Centre;
        public readonly int RadiusM;

        public PitGrant(MapPoint centre, int radiusM)
        {
            Centre = centre;
            RadiusM = radiusM;
        }

        public bool Contains(float x, float z)
        {
            float dx = Centre.X - x, dz = Centre.Z - z;
            return dx * dx + dz * dz <= (float)RadiusM * RadiusM;
        }

        public bool Equals(PitGrant other) => Centre.Equals(other.Centre) && RadiusM == other.RadiusM;
        public override bool Equals(object obj) => obj is PitGrant other && Equals(other);
        public override int GetHashCode() => (Centre.X * 397 ^ Centre.Z) * 397 ^ RadiusM;
    }

    /// <summary>How far one working pit has got.</summary>
    public sealed class PitSite
    {
        public string Resource { get; internal set; }
        public MapPoint At { get; internal set; }
        public PitFrame Frame { get; internal set; }

        /// <summary>The floor's depth below the original ground, metres.</summary>
        public float DepthM { get; internal set; }

        /// <summary>The land bought so far, outside its own plot.</summary>
        public PitLand Land { get; internal set; }

        /// <summary>
        /// The permits it has worked under, as discs. It keeps them when the city
        /// gives a permit up: that stops new sites, and this one carries on until it closes.
        /// </summary>
        public IReadOnlyList<PitGrant> Grants => m_Grants;

        readonly List<PitGrant> m_Grants = new List<PitGrant>();

        internal void Granted(in PitGrant grant)
        {
            if (!m_Grants.Contains(grant)) m_Grants.Add(grant);
        }

        /// <summary>How far from its own plot the land it bought reaches, metres.</summary>
        public float ReachM { get; internal set; }

        /// <summary>Dug and not hauled yet, tonnes.</summary>
        public double LooseTonnes { get; internal set; }

        /// <summary>What it could still take out when last measured, less what it took since, tonnes.</summary>
        public double LeftTonnes { get; internal set; }

        /// <summary>Days until what is left is measured again; 0: now.</summary>
        public int MeasureInDays { get; internal set; }

        /// <summary>Days it waits before it looks again for ground to dig, after finding little it could dig or pay for.</summary>
        public int RestDays { get; internal set; }

        /// <summary>Whether a point lies on the plot or the land bought so far.</summary>
        public bool Holds(float x, float z) => Frame.Plot.Contains(new float2(x, z)) || Land.Contains(x, z);
    }

    /// <summary>
    /// The map's working quarries and clay pits (issue #1811): how deep and how
    /// far each has dug, and the land it holds. How deep each point was ever dug
    /// is a number layer beside it (<see cref="EverDugLayerName"/>), kept when a
    /// pit is filled back. Saved as <c>geology.pits</c>.
    /// </summary>
    public sealed class PitBook
    {
        public const byte FormatVersion = 1;

        /// <summary>The saved layer of the deepest a pit has dug, metres below the original ground, one cell per terrain sample.</summary>
        public const string EverDugLayerName = "pit-depth";

        readonly List<PitSite> m_Sites = new List<PitSite>();

        /// <summary>The working pits, oldest first.</summary>
        public IReadOnlyList<PitSite> Sites => m_Sites;

        /// <summary>Goes up when land is taken or given back.</summary>
        public uint Version { get; private set; }

        /// <summary>True for a save from before this book: <see cref="Migrate"/> has yet to find the pits dug in it.</summary>
        public bool MigratePending { get; private set; }

        public static PitBook FromOlderSave() => new PitBook { MigratePending = true };

        public static NumberLayer EverDug(NumberLayerSet layers) =>
            layers.GetOrCreate(EverDugLayerName, NumberLayerKind.Saved, 0, baseline: 0f, min: 0f);

        /// <summary>Whether a sample is a hole a pit left: dug by one once (<paramref name="everDug"/>), and lying lower than the original ground still (<paramref name="delta"/>).</summary>
        public static bool IsHole(float everDug, float delta) => everDug > OpenPits.DisturbedDepth && delta < -OpenPits.DisturbedDepth;

        /// <summary>
        /// A number that stands for which samples are holes (<see cref="IsHole"/>), 0 for none. It follows from the
        /// ground alone, whatever happened to it on the way, so every player's machine finds the same.
        /// </summary>
        public static ulong HolesStamp(NumberLayer ever, Func<int, int, float> delta)
        {
            if (ever == null || ever.IsEmpty) return 0;
            ulong stamp = 0;
            for (int tj = 0; tj < ever.TilesZ; tj++)
            {
                for (int ti = 0; ti < ever.TilesX; ti++)
                {
                    if (!ever.HasTile(ti, tj)) continue;
                    int i0 = ti << NumberLayer.TileShift, j0 = tj << NumberLayer.TileShift;
                    int i1 = Math.Min(ever.CellsX, i0 + NumberLayer.TileSize), j1 = Math.Min(ever.CellsZ, j0 + NumberLayer.TileSize);
                    for (int j = j0; j < j1; j++)
                    {
                        for (int i = i0; i < i1; i++)
                        {
                            float dug = ever.Get(i, j);
                            if (!(dug > OpenPits.DisturbedDepth) || !IsHole(dug, delta(i, j))) continue;
                            stamp = (stamp ^ (((ulong)(uint)j << 32) + (uint)i + 1UL)) * 0x9E3779B97F4A7C15UL;
                            stamp ^= stamp >> 29;
                        }
                    }
                }
            }

            return stamp;
        }

        public PitSite Find(string resource, MapPoint at)
        {
            foreach (PitSite s in m_Sites)
            {
                if (s.At.Equals(at) && s.Resource == resource) return s;
            }

            return null;
        }

        internal PitSite Open(string resource, MapPoint at, in PitFrame frame, PitLand land)
        {
            var s = new PitSite { Resource = resource, At = at, Frame = frame, Land = land };
            m_Sites.Add(s);
            Version++;
            return s;
        }

        /// <summary>The land or the ground of a pit changed: what is laid out round it looks again.</summary>
        public void Changed() => Version++;

        /// <summary>Whether a pit holds a point, leaving out one of them.</summary>
        public bool Holds(float x, float z, PitSite except = null)
        {
            foreach (PitSite s in m_Sites)
            {
                if (s != except && s.Holds(x, z)) return true;
            }

            return false;
        }

        /// <summary>Closes the pits no firm works any more and gives their land back. Returns how many.</summary>
        public int CloseIdle(IEnumerable<Firm> firms)
        {
            if (m_Sites.Count == 0) return 0;
            var working = new HashSet<(string, MapPoint)>();
            if (firms != null)
            {
                foreach (Firm f in firms)
                {
                    if (f.State == FirmState.Active && f.Industry != null && OpenPits.IsOpenPit(f.Industry.Resource)) working.Add((f.Industry.Resource, f.Position));
                }
            }

            int closed = m_Sites.RemoveAll(s => !working.Contains((s.Resource, s.At)));
            if (closed > 0) Version++;
            return closed;
        }

        /// <summary>
        /// Finds the pits of a save from before this book: ground standing lower
        /// than the original within a cell from which sand, stone or clay was
        /// taken, or right beside it. Clears <see cref="MigratePending"/>.
        /// </summary>
        public void Migrate(IPitGround ground, ResourceDeposits deposits)
        {
            MigratePending = false;
            if (ground == null || deposits == null) return;
            NumberLayer ever = null;
            foreach (string resource in new[] { "aggregates", "clay" })
            {
                foreach (ResourceKind kind in ResourceDeposits.ForIndustryResource(resource))
                {
                    NumberLayer taken = deposits.Extracted(kind);
                    if (taken.IsEmpty) continue;
                    float half = taken.CellSize * 0.5f + ground.CellSize;
                    for (int cj = 0; cj < taken.CellsZ; cj++)
                    {
                        for (int ci = 0; ci < taken.CellsX; ci++)
                        {
                            if (!taken.HasTile(ci >> NumberLayer.TileShift, cj >> NumberLayer.TileShift))
                            {
                                ci |= NumberLayer.TileMask;
                                continue;
                            }

                            if (!(taken.Get(ci, cj) > 0f)) continue;
                            float x = taken.CellX(ci), z = taken.CellZ(cj);
                            int i0 = Math.Max(0, (int)Math.Ceiling((x - half - ground.MinX) / ground.CellSize));
                            int i1 = Math.Min(ground.SamplesX - 1, (int)Math.Floor((x + half - ground.MinX) / ground.CellSize));
                            int j0 = Math.Max(0, (int)Math.Ceiling((z - half - ground.MinZ) / ground.CellSize));
                            int j1 = Math.Min(ground.SamplesZ - 1, (int)Math.Floor((z + half - ground.MinZ) / ground.CellSize));
                            for (int j = j0; j <= j1; j++)
                            {
                                for (int i = i0; i <= i1; i++)
                                {
                                    float dug = -ground.Delta(i, j);
                                    if (dug <= OpenPits.DisturbedDepth) continue;
                                    ever ??= EverDug(deposits.Layers);
                                    if (dug > ever.Get(i, j)) ever.Set(i, j, dug);
                                }
                            }
                        }
                    }
                }
            }

            ever?.Flush();
            Version++;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(FormatVersion);
            w.Write(MigratePending);
            w.Write(m_Sites.Count);
            foreach (PitSite s in m_Sites)
            {
                w.Write(s.Resource);
                w.Write(s.At.X);
                w.Write(s.At.Z);
                Rect2 plot = s.Frame.Plot;
                w.Write(plot.Centre.x);
                w.Write(plot.Centre.y);
                w.Write(plot.Forward.x);
                w.Write(plot.Forward.y);
                w.Write(plot.HalfSize.x);
                w.Write(plot.HalfSize.y);
                w.Write(s.Frame.YardM);
                w.Write(s.DepthM);
                w.Write(s.ReachM);
                w.Write(s.LooseTonnes);
                w.Write(s.LeftTonnes);
                w.Write(s.MeasureInDays);
                w.Write(s.RestDays);
                w.Write(s.Grants.Count);
                foreach (PitGrant g in s.Grants)
                {
                    w.Write(g.Centre.X);
                    w.Write(g.Centre.Z);
                    w.Write(g.RadiusM);
                }

                s.Land.Write(w);
            }
        }

        public static PitBook Read(BinaryReader r)
        {
            byte version = r.ReadByte();
            if (version > FormatVersion) throw new InvalidDataException($"Open pits of version {version}, newer than {FormatVersion}.");
            var book = new PitBook { MigratePending = r.ReadBoolean() };
            int count = r.ReadInt32();
            if (count < 0) throw new InvalidDataException("A negative number of open pits.");
            for (int n = 0; n < count; n++)
            {
                string resource = r.ReadString();
                var at = new MapPoint(r.ReadInt32(), r.ReadInt32());
                var centre = new float2(r.ReadSingle(), r.ReadSingle());
                var forward = new float2(r.ReadSingle(), r.ReadSingle());
                var half = new float2(r.ReadSingle(), r.ReadSingle());
                // Set as saved, not made unit length again, so a loaded pit digs exactly as the saved one.
                var plot = new Rect2 { Centre = centre, Forward = forward, HalfSize = half };
                var site = new PitSite
                {
                    Resource = resource,
                    At = at,
                    Frame = new PitFrame(plot, r.ReadSingle()),
                    DepthM = r.ReadSingle(),
                    ReachM = r.ReadSingle(),
                    LooseTonnes = r.ReadDouble(),
                    LeftTonnes = r.ReadDouble(),
                    MeasureInDays = r.ReadInt32(),
                    RestDays = r.ReadInt32(),
                };
                int grants = r.ReadInt32();
                if (grants < 0) throw new InvalidDataException("A negative number of permits of an open pit.");
                for (int k = 0; k < grants; k++) site.Granted(new PitGrant(new MapPoint(r.ReadInt32(), r.ReadInt32()), r.ReadInt32()));
                site.Land = PitLand.Read(r);
                book.m_Sites.Add(site);
            }

            return book;
        }
    }
}
