using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the ground vehicles of the airports of parts (issue #1417
    /// follow-up, decision AG1; docs/AVIATION.md "Ground handling") with the
    /// models of core.vehicles-airport: round each parked plane the vehicles
    /// of its turn's tasks, driving out from their yard over the apron roads
    /// and back (<see cref="GroundMovements"/>), and in each yard the vehicles
    /// not out on a turn. A thin view: the turn's arithmetic is Core's, worked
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

        sealed class Turn
        {
            public uint Revision;
            public int Stand;
            public uint TypeKey;
            public double Minutes;
            public List<GroundMovements.Visit> Visits;

            /// <summary>How many of its yard's vehicles the turn takes.</summary>
            public int Agents;
        }

        readonly ModelSet m_Parked = new ModelSet();
        readonly Dictionary<int, Turn> m_Turns = new Dictionary<int, Turn>();
        readonly Dictionary<string, uint> m_Keys = new Dictionary<string, uint>();

        /// <summary>How many vehicles are out on turns, by airport and yard (a part's id is its own airport's only): this frame, and when the parked ones were placed.</summary>
        Dictionary<(int airport, int yard), int> m_Out = new Dictionary<(int airport, int yard), int>(), m_OutPlaced = new Dictionary<(int airport, int yard), int>();

        readonly List<GsePose> m_Poses = new List<GsePose>();
        readonly HashSet<int> m_Seen = new HashSet<int>();
        readonly List<int> m_Gone = new List<int>();
        AssetCatalog m_Catalog;
        AirportBook m_Book;
        TerrainMap m_Map;
        uint m_Revision, m_Terrain;
        long m_Day;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            AirportBook book = AirportSystem.Of(world)?.Book;
            if (book == null) return;
            // The ground moves under them when disasters or terraforming change it.
            uint terrain = MapSession.Current?.DeltaRevision ?? 0;
            bool changed = book != m_Book || book.Revision != m_Revision || book.Day != m_Day || AssetCatalog.Current != m_Catalog
                || MapSession.Current != m_Map || terrain != m_Terrain;
            if (AssetCatalog.Current != m_Catalog)
            {
                m_Catalog = AssetCatalog.Current;
                m_Keys.Clear();
            }

            m_Book = book;
            m_Revision = book.Revision;
            m_Day = book.Day;
            m_Map = MapSession.Current;
            m_Terrain = terrain;

            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            m_Poses.Clear();
            m_Out.Clear();
            m_Seen.Clear();
            foreach (Aircraft plane in AirTrafficSession.Traffic.Aircraft)
            {
                if (plane.Phase != FlightPhase.AtStand || plane.Type == null || plane.AirfieldId <= 0 || plane.AirfieldId > int.MaxValue) continue;
                Airport airport = book.Find((int)plane.AirfieldId);
                AirportLayout layout = airport?.Plan != null ? airport.Layout : null;
                AirportPart stand = layout?.Plan.Find(plane.Stand);
                if (stand == null) continue;
                m_Seen.Add(plane.Id);
                Turn turn = TurnOf(plane, airport, layout, stand, book.Revision);
                GroundYard yard = layout.Ground?.YardOf(stand.Id);
                if (yard != null)
                {
                    var place = (airport.Number, yard.Part.Id);
                    m_Out.TryGetValue(place, out int n);
                    m_Out[place] = n + turn.Agents;
                }

                (float x, float z) = stand.At;
                if (camera != null && !Near(eye, x, z)) continue;
                GroundMovements.Poses(turn.Visits, System.Math.Max(0, turn.Minutes - plane.Wait / 60.0), m_Poses);
            }

            // Forget the turns of planes no longer parked.
            m_Gone.Clear();
            foreach (int id in m_Turns.Keys)
            {
                if (!m_Seen.Contains(id)) m_Gone.Add(id);
            }

            foreach (int id in m_Gone) m_Turns.Remove(id);

            foreach (GsePose p in m_Poses)
            {
                uint key = Key(p.Model);
                if (key != 0) AssetModels.Draw(key, OnGround(p), p.YawDeg);
            }

            if (changed || !SameOut()) PlaceParked(book);
            m_Parked.Draw();
        }

        /// <summary>Puts the vehicles that are not out on turns in their yards.</summary>
        void PlaceParked(AirportBook book)
        {
            m_Parked.Clear();
            m_Poses.Clear();
            foreach (Airport a in book.All)
            {
                GroundService ground = a.Plan != null ? a.Layout?.Ground : null;
                if (ground == null || !ground.UsesYards) continue;
                foreach (GroundYard y in ground.Yards)
                {
                    if (!y.Part.IsOpenOn(book.Day)) continue;
                    m_Out.TryGetValue((a.Number, y.Part.Id), out int busy);
                    GroundMovements.Parked(y, busy, MaxParked, m_Poses);
                }
            }

            foreach (GsePose p in m_Poses) m_Parked.Add(Key(p.Model), OnGround(p), p.YawDeg);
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

        Turn TurnOf(Aircraft plane, Airport airport, AirportLayout layout, AirportPart stand, uint revision)
        {
            if (m_Turns.TryGetValue(plane.Id, out Turn t) && t.Revision == revision && t.Stand == plane.Stand && t.TypeKey == plane.TypeKey) return t;
            AircraftDesign d = plane.Type.Design;
            Turnaround.Plan plan = GroundMovements.TurnOf(airport, stand, d);
            t = new Turn
            {
                Revision = revision, Stand = plane.Stand, TypeKey = plane.TypeKey,
                Minutes = plan.Minutes > 0 ? plan.Minutes : plane.Type.TurnaroundSeconds / 60.0,
                Visits = GroundMovements.Visits(layout, stand, d, plan),
            };
            t.Agents = Agents(t.Visits);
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
