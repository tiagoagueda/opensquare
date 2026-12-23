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
    /// out again only when the plane, its stand or the airport change. Reads
    /// the simulation only.
    /// </summary>
    public sealed class GroundVehicleView : MonoBehaviour
    {
        /// <summary>The most vehicles drawn parked in one yard.</summary>
        const int MaxParked = 120;

        sealed class Turn
        {
            public uint Revision;
            public int Stand;
            public uint TypeKey;
            public double Minutes;
            public List<GroundMovements.Visit> Visits;
        }

        readonly ModelSet m_Models = new ModelSet();
        readonly Dictionary<int, Turn> m_Turns = new Dictionary<int, Turn>();
        readonly Dictionary<string, uint> m_Keys = new Dictionary<string, uint>();
        readonly Dictionary<int, int> m_Out = new Dictionary<int, int>();
        readonly List<GsePose> m_Poses = new List<GsePose>();
        readonly HashSet<int> m_Seen = new HashSet<int>();
        readonly List<int> m_Gone = new List<int>();
        AssetCatalog m_Catalog;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            AirportBook book = AirportSystem.Of(world)?.Book;
            if (book == null) return;
            if (AssetCatalog.Current != m_Catalog)
            {
                m_Catalog = AssetCatalog.Current;
                m_Keys.Clear();
            }

            m_Models.Clear();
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
                double minute = System.Math.Max(0, turn.Minutes - plane.Wait / 60.0);
                GroundMovements.Poses(turn.Visits, minute, m_Poses);
                GroundYard yard = layout.Ground?.YardOf(stand.Id);
                if (yard != null)
                {
                    m_Out.TryGetValue(yard.Part.Id, out int n);
                    m_Out[yard.Part.Id] = n + Agents(turn.Visits);
                }
            }

            // Forget the turns of planes no longer parked.
            m_Gone.Clear();
            foreach (int id in m_Turns.Keys)
            {
                if (!m_Seen.Contains(id)) m_Gone.Add(id);
            }

            foreach (int id in m_Gone) m_Turns.Remove(id);

            foreach (Airport a in book.All)
            {
                GroundService ground = a.Plan != null ? a.Layout?.Ground : null;
                if (ground == null || !ground.UsesYards) continue;
                foreach (GroundYard y in ground.Yards)
                {
                    if (!y.Part.IsOpenOn(book.Day)) continue;
                    m_Out.TryGetValue(y.Part.Id, out int busy);
                    GroundMovements.Parked(y, busy, MaxParked, m_Poses);
                }
            }

            foreach (GsePose p in m_Poses)
            {
                uint key = Key(p.Model);
                if (key == 0) continue;
                float y = MapSession.HasMap ? MapSession.GroundHeight(p.X, p.Z) : 0f;
                m_Models.Add(key, new Vector3(p.X, y, p.Z), p.YawDeg);
            }

            m_Models.Draw();
        }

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
