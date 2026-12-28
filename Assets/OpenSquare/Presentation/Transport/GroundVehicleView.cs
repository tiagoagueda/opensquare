using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the ground vehicles of the airports of parts (issue #1417
    /// follow-up, decision AG1; docs/AVIATION.md "Ground handling") with the
    /// models of core.vehicles-airport, in their handler's colour (issue
    /// #1432): round each parked plane the vehicles of its turn's tasks,
    /// driving out from their yard over the apron roads and back, queueing and
    /// giving way (<see cref="GroundTraffic"/>, issue #1455), the tug with the
    /// plane it pushes back, and in each yard the vehicles not out on a turn.
    /// A thin view: the turn's arithmetic and the traffic are Core's, worked
    /// out again only when the plane, its stand or the airport change. The
    /// parked vehicles stand still for hours, so their batches are kept until a
    /// plane comes or goes or the airports change; those of a turn are queued
    /// each frame, for the planes near enough to see them (issue #1457). Reads
    /// the simulation only.
    /// </summary>
    public sealed class GroundVehicleView : MonoBehaviour
    {
        /// <summary>The most vehicles drawn parked in one yard.</summary>
        const int MaxParked = 120;

        /// <summary>How far from the camera a plane's vehicles are drawn, metres: further off the tallest of them is a pixel high.</summary>
        const float TurnDistance = 3000f;

        /// <summary>The most turns whose drives are planned in one frame, some milliseconds each (coming to a busy airport).</summary>
        const int PlansPerFrame = 1;

        /// <summary>An airport's vehicles on its roads, for as long as its layout stays.</summary>
        sealed class Site
        {
            public AirportLayout Layout;
            public bool KeepLeft;
            public GroundTraffic Traffic;
        }

        sealed class Turn
        {
            public AirportLayout Layout;
            public int Airport, Stand, Yard;
            public uint TypeKey;

            /// <summary>The second of the traffic's clock the plane came to the stand, as its turn's minutes count.</summary>
            public double Start;

            public List<GroundMovements.Visit> Visits;

            /// <summary>How many of its yard's vehicles the turn takes.</summary>
            public int Agents;

            /// <summary>Where the tug was last with the plane, while it is pushed back.</summary>
            public GsePose? Tug;

            /// <summary>The plane has left the stand: its last vehicles drive home.</summary>
            public bool Left;
        }

        readonly Dictionary<uint, ModelSet> m_Parked = new Dictionary<uint, ModelSet>();
        readonly Dictionary<uint, Material> m_Liveries = new Dictionary<uint, Material>();
        readonly Dictionary<int, Site> m_Sites = new Dictionary<int, Site>();
        readonly Dictionary<int, Turn> m_Turns = new Dictionary<int, Turn>();
        readonly Dictionary<string, uint> m_Keys = new Dictionary<string, uint>();

        /// <summary>How many vehicles are out on turns, by airport and yard (a part's id is its own airport's only): this frame, and when the parked ones were placed.</summary>
        Dictionary<(int airport, int yard), int> m_Out = new Dictionary<(int airport, int yard), int>(), m_OutPlaced = new Dictionary<(int airport, int yard), int>();

        readonly List<GsePose> m_Poses = new List<GsePose>();
        readonly HashSet<int> m_Seen = new HashSet<int>();
        readonly List<int> m_Gone = new List<int>();
        AssetCatalog m_Catalog;
        AirportBook m_Book;
        AirTraffic m_Traffic;
        TerrainMap m_Map;
        uint m_Revision, m_Terrain;
        long m_Day;
        double m_Clock;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            AirportBook book = AirportSystem.Of(world)?.Book;
            AirTraffic traffic = AirTrafficSession.Traffic;
            if (book == null || traffic == null) return;
            // The ground moves under them when disasters or terraforming change it.
            uint terrain = MapSession.Current?.DeltaRevision ?? 0;
            bool changed = book != m_Book || book.Revision != m_Revision || book.Day != m_Day || AssetCatalog.Current != m_Catalog
                || MapSession.Current != m_Map || terrain != m_Terrain;
            if (AssetCatalog.Current != m_Catalog)
            {
                m_Catalog = AssetCatalog.Current;
                m_Keys.Clear();
            }

            double now = traffic.Clock;
            if (book != m_Book || traffic != m_Traffic || now < m_Clock)
            {
                // Another city, or this one loaded again: other planes, another clock.
                m_Sites.Clear();
                m_Turns.Clear();
            }

            m_Book = book;
            m_Traffic = traffic;
            m_Clock = now;
            m_Revision = book.Revision;
            m_Day = book.Day;
            m_Map = MapSession.Current;
            m_Terrain = terrain;

            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            m_Poses.Clear();
            m_Out.Clear();
            m_Seen.Clear();
            int plans = 0;
            foreach (Aircraft plane in traffic.Aircraft)
            {
                bool pushed = plane.Phase == FlightPhase.Pushback;
                if ((plane.Phase != FlightPhase.AtStand && !pushed) || plane.Type == null || plane.AirfieldId <= 0 || plane.AirfieldId > int.MaxValue) continue;
                Airport airport = book.Find((int)plane.AirfieldId);
                AirportLayout layout = airport?.Plan != null ? airport.Layout : null;
                AirportPart stand = layout?.Plan.Find(plane.Stand);
                if (stand == null) continue;
                m_Seen.Add(plane.Id);
                Turn turn = TurnOf(plane, airport, layout, stand, now);
                GroundTraffic roads = SiteOf(airport, layout).Traffic;
                (float x, float z) = stand.At;
                bool near = camera == null || Near(eye, x, z);
                if (near && !roads.Has(plane.Id) && plans < PlansPerFrame)
                {
                    plans++;
                    roads.Begin(plane.Id, stand.Id, turn.Visits, turn.Start, now);
                }

                GroundMovements.Visit tug = pushed && plane.Path != null ? roads.TugOf(plane.Id) : null;
                if (tug != null)
                {
                    roads.Push(plane.Id);
                    GsePose at = GroundMovements.PushTug(tug, plane.Type.Design, plane.Path, plane.Agent.Distance);
                    turn.Tug = at;
                    if (near) m_Poses.Add(at);
                }

                Count(turn);
                if (near) roads.Poses(plane.Id, now, m_Poses);
            }

            // The turns of planes that have left: their last vehicles drive home.
            m_Gone.Clear();
            foreach (KeyValuePair<int, Turn> t in m_Turns)
            {
                if (m_Seen.Contains(t.Key)) continue;
                Turn turn = t.Value;
                if (!m_Sites.TryGetValue(turn.Airport, out Site site) || site.Layout != turn.Layout || book.Find(turn.Airport) == null)
                {
                    m_Gone.Add(t.Key);
                    continue;
                }

                if (!turn.Left)
                {
                    turn.Left = true;
                    site.Traffic.Release(t.Key, turn.Tug, now);
                }

                if (!site.Traffic.Active(t.Key, now))
                {
                    site.Traffic.Forget(t.Key);
                    m_Gone.Add(t.Key);
                    continue;
                }

                Count(turn);
                (float x, float z) = turn.Layout.Plan.Find(turn.Stand)?.At ?? (0f, 0f);
                if (camera == null || Near(eye, x, z)) site.Traffic.Poses(t.Key, now, m_Poses);
            }

            foreach (int id in m_Gone) m_Turns.Remove(id);

            foreach (GsePose p in m_Poses)
            {
                uint key = Key(p.Model);
                if (key != 0) AssetModels.DrawLivery(key, OnGround(p), p.YawDeg, LiveryOf(p.Colour));
            }

            if (changed || !SameOut()) PlaceParked(book);
            foreach (ModelSet set in m_Parked.Values) set.Draw();
        }

        /// <summary>Counts a turn's vehicles as out of their yard.</summary>
        void Count(Turn turn)
        {
            if (turn.Yard == 0) return;
            m_Out.TryGetValue((turn.Airport, turn.Yard), out int n);
            m_Out[(turn.Airport, turn.Yard)] = n + turn.Agents;
        }

        /// <summary>The traffic on an airport's apron roads; a new one when its layout is another.</summary>
        Site SiteOf(Airport airport, AirportLayout layout)
        {
            bool left = GameSetup.Current?.TrafficSides.Road == TrafficSide.Left;
            if (m_Sites.TryGetValue(airport.Number, out Site site) && site.Layout == layout && site.KeepLeft == left) return site;
            site = new Site { Layout = layout, KeepLeft = left, Traffic = new GroundTraffic(layout.Ground, left) };
            m_Sites[airport.Number] = site;
            return site;
        }

        /// <summary>The material a handler's livery is drawn with.</summary>
        Material LiveryOf(uint colour)
        {
            if (!m_Liveries.TryGetValue(colour, out Material material) || material == null)
            {
                material = CityMaterials.Lit(new Color32((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour, 255), 0.5f);
                m_Liveries[colour] = material;
            }

            return material;
        }

        /// <summary>Puts the vehicles that are not out on turns in their yards, a set for each colour.</summary>
        void PlaceParked(AirportBook book)
        {
            foreach (ModelSet set in m_Parked.Values) set.Clear();
            m_Poses.Clear();
            foreach (Airport a in book.All)
            {
                GroundService ground = a.Plan != null ? a.Layout?.Ground : null;
                if (ground == null || !ground.UsesYards) continue;
                foreach (GroundYard y in ground.Yards)
                {
                    if (!y.Part.IsOpenOn(book.Day)) continue;
                    m_Out.TryGetValue((a.Number, y.Part.Id), out int busy);
                    GroundMovements.Parked(y, busy, MaxParked, m_Poses, AirportHandling.LiveryOf(a.Plan, y.Setting.HandlerId));
                }
            }

            foreach (GsePose p in m_Poses)
            {
                if (!m_Parked.TryGetValue(p.Colour, out ModelSet set))
                {
                    set = new ModelSet { Livery = LiveryOf(p.Colour) };
                    m_Parked[p.Colour] = set;
                }

                set.Add(Key(p.Model), OnGround(p), p.YawDeg);
            }

            (m_Out, m_OutPlaced) = (m_OutPlaced, m_Out);
        }

        /// <summary>Whether as many vehicles of each yard are out as when the parked ones were placed.</summary>
        bool SameOut()
        {
            if (m_Out.Count != m_OutPlaced.Count) return false;
            foreach (KeyValuePair<(int airport, int yard), int> o in m_Out)
            {
                if (!m_OutPlaced.TryGetValue(o.Key, out int n) || n != o.Value) return false;
            }

            return true;
        }

        static bool Near(Vector3 eye, float x, float z)
        {
            float dx = x - eye.x, dz = z - eye.z;
            return dx * dx + dz * dz <= TurnDistance * TurnDistance;
        }

        static Vector3 OnGround(in GsePose p) => new Vector3(p.X, MapSession.GroundHeight(p.X, p.Z), p.Z);

        Turn TurnOf(Aircraft plane, Airport airport, AirportLayout layout, AirportPart stand, double now)
        {
            bool known = m_Turns.TryGetValue(plane.Id, out Turn t) && t.Stand == plane.Stand && t.Airport == airport.Number && t.TypeKey == plane.TypeKey && !t.Left;
            if (known && t.Layout == layout) return t;
            AircraftDesign d = plane.Type.Design;
            Turnaround.Plan plan = GroundMovements.TurnOf(airport, stand, d, null, plane.Cargo);
            double seconds = plan.Minutes > 0 ? plan.Minutes * 60 : plane.Type.TurnaroundSeconds;
            // How far on its turn is, from what is left of it; all over when it is found being pushed back (a city just loaded).
            double start = known ? t.Start : plane.Phase == FlightPhase.Pushback ? now - seconds : Math.Min(now, now + plane.Wait - seconds);
            t = new Turn
            {
                Layout = layout, Airport = airport.Number, Stand = plane.Stand, TypeKey = plane.TypeKey, Start = start,
                Yard = layout.Ground?.YardOf(stand.Id)?.Part.Id ?? 0,
                Visits = GroundMovements.Visits(layout, stand, d, plan),
            };
            t.Agents = Agents(t.Visits);
            // Another turn of the same plane on the same roads: the drives of the one before are not this one's.
            if (!known && m_Sites.TryGetValue(airport.Number, out Site site) && site.Layout == layout) site.Traffic.Forget(plane.Id);
            m_Turns[plane.Id] = t;
            return t;
        }

        static int Agents(List<GroundMovements.Visit> visits)
        {
            int n = 0;
            foreach (GroundMovements.Visit v in visits)
            {
                if (v.Type.Tier == GseTier.Agent && v.Type.Pool >= 0) n++;
            }

            return n;
        }

        uint Key(string fullId)
        {
            if (string.IsNullOrEmpty(fullId)) return 0;
            if (!m_Keys.TryGetValue(fullId, out uint key))
            {
                key = m_Catalog?.Find(fullId)?.Key ?? 0;
                m_Keys[fullId] = key;
            }

            return key;
        }
    }
}
