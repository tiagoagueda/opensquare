using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    // Stops, stations, depots and car parks a disaster put out of use (#1816, docs/TRANSIT.md "Wrecked stops"): told to the
    // running lines and the car parks as it happens, on loading and at every rebuild, and to the player on the next update.
    public sealed partial class TransportSystem
    {
        /// <summary>The facilities whose state changed since the last update, for the news.</summary>
        readonly List<(long key, TransportFacilityKind kind, float3 at, bool wrecked)> m_WreckNews = new List<(long, TransportFacilityKind, float3, bool)>();

        /// <summary>The keys of the facilities out of use by damage.</summary>
        HashSet<long> WreckedKeys()
        {
            var keys = new HashSet<long>();
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(EntityManager))
            {
                if (DisasterDamage.IsCut(e)) keys.Add((long)PersistentIds.Of(EntityManager, e));
            }

            return keys;
        }

        /// <summary>Before the lines are rebuilt: which stops, depots and car parks are out of use.</summary>
        void ReadWrecked()
        {
            HashSet<long> keys = WreckedKeys();
            Buses.Wrecked.Clear();
            Buses.Wrecked.UnionWith(keys);
            Parking.SetWrecked(keys);
        }

        /// <summary>The damage records were read (a load): the lines built before them learn what is out of use. Nothing is told, it is old news.</summary>
        public static void KeepWrecked(EntityManager em)
        {
            if (!(Of(em.World) is TransportSystem transport)) return;
            HashSet<long> keys = transport.WreckedKeys();
            if (keys.Count == 0 && transport.Buses.Wrecked.Count == 0) return;
            transport.KeepWrecked(keys);
        }

        /// <summary>A facility went out of use, or was repaired: its lines pass it by, or call there again, from now on.</summary>
        public static void KeepWrecked(EntityManager em, Entity facility, bool wrecked)
        {
            if (!(Of(em.World) is TransportSystem transport) || !em.HasComponent<TransportFacility>(facility)) return;
            long key = (long)PersistentIds.Of(em, facility);
            var keys = new HashSet<long>(transport.Buses.Wrecked);
            if (!(wrecked ? keys.Add(key) : keys.Remove(key))) return;
            transport.KeepWrecked(keys);
            TransportFacility f = em.GetComponentData<TransportFacility>(facility);
            if (TransportCatalog.Type(f.Type.ToString()) is TransportFacilityType type) transport.m_WreckNews.Add((key, type.Kind, f.Position, wrecked));
        }

        void KeepWrecked(HashSet<long> keys)
        {
            using EntityQuery query = EntityManager.CreateEntityQuery(typeof(Core.SimClock));
            Buses.KeepWrecked(keys, query.TryGetSingleton(out Core.SimClock clock) ? clock.Tick : 0);
            Parking.SetWrecked(keys);
        }

        /// <summary>One notice for what went out of use since the last update, and one for what is back.</summary>
        void NotifyWrecks(long now)
        {
            if (m_WreckNews.Count == 0) return;
            if (WreckNews(true, out float3 where) is string closed)
            {
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Stops, depots or car parks out of use"), closed, where);
            }

            if (WreckNews(false, out where) is string open)
            {
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Info, Translations.T("Stops, depots or car parks repaired"), open, where);
            }

            m_WreckNews.Clear();
        }

        string WreckNews(bool wrecked, out float3 where)
        {
            where = default;
            bool any = false;
            int carParks = 0;
            var passing = new SortedSet<int>();
            var kept = new SortedSet<int>();
            foreach ((long key, TransportFacilityKind kind, float3 at, bool now) in m_WreckNews)
            {
                if (now != wrecked) continue;
                if (!any) where = at;
                any = true;
                if (kind == TransportFacilityKind.SurfaceParking || kind == TransportFacilityKind.ParkingGarage || kind == TransportFacilityKind.UndergroundParking) carParks++;
                passing.UnionWith(Buses.LinesAt(key, depot: false));
                kept.UnionWith(Buses.LinesAt(key, depot: true));
            }

            if (!any) return null;
            var says = new List<string>();
            if (passing.Count > 0)
            {
                says.Add(wrecked
                    // TRANSLATORS: Part of a notice after a disaster. {0} is a list of line numbers, such as "2, 5"
                    ? Translations.T("Stops are wrecked: until they are repaired these lines pass them by: {0}.", Numbers(passing))
                    // TRANSLATORS: Part of a notice when repairs are done. {0} is a list of line numbers, such as "2, 5"
                    : Translations.T("Lines that call at their repaired stops again: {0}.", Numbers(passing)));
            }

            if (kept.Count > 0)
            {
                says.Add(wrecked
                    // TRANSLATORS: Part of a notice after a disaster. {0} is a list of line numbers, such as "2, 5"
                    ? Translations.T("Depots are wrecked: until they are repaired no vehicle leaves them for these lines: {0}.", Numbers(kept))
                    // TRANSLATORS: Part of a notice when repairs are done. {0} is a list of line numbers, such as "2, 5"
                    : Translations.T("Lines whose depot sends vehicles out again: {0}.", Numbers(kept)));
            }

            if (carParks > 0)
            {
                says.Add(wrecked
                    // TRANSLATORS: Part of a notice after a disaster. {0} is how many car parks
                    ? Translations.N(carParks, "{0} car park is closed until it is repaired.", "{0} car parks are closed until they are repaired.", carParks)
                    // TRANSLATORS: Part of a notice when repairs are done. {0} is how many car parks
                    : Translations.N(carParks, "{0} car park is open again.", "{0} car parks are open again.", carParks));
            }

            return says.Count > 0 ? string.Join(" ", says) : null; // one no line uses is on the damage lists only
        }

        /// <summary>Whether each suspended line can be split in two, worked out when first asked and until the next rebuild. For the interface alone.</summary>
        readonly Dictionary<int, bool> m_Splits = new Dictionary<int, bool>();

        /// <summary>Whether a suspended line could run as two until its way is whole (<see cref="TransportEditor.SplitReason(EntityManager, int)"/>).</summary>
        public bool CanSplit(int line)
        {
            if (!m_Splits.TryGetValue(line, out bool can))
            {
                m_Splits[line] = can = TransportEditor.StateLineReason(EntityManager, line) == null && TransportEditor.SplitReason(EntityManager, line) == null;
            }

            return can;
        }

        /// <summary>Whether a road or track is closed for the repair of a disaster's damage.</summary>
        static bool DamagedWays()
        {
            foreach (Core.Disasters.DamageRecord r in DisasterDamage.City.Records)
            {
                if (r.Target == Core.Disasters.DamageTarget.Road && r.Closed) return true;
            }

            return false;
        }

        /// <summary>
        /// The news of a line whose way was cut while roads or track are damaged: it waits for the repair, and the player may
        /// split it in two where a depot reaches both parts.
        /// </summary>
        void NotifyCutByDamage(long now, int line, string reason)
        {
            bool split = CanSplit(line);
            string says = split
                ? Translations.T("The way is damaged. The line stays suspended until the repair, unless you split it in two: each part runs from a depot on its side, and they join again by themselves.")
                : Translations.T("The way is damaged. The line stays suspended until the repair: no depot reaches both sides of the cut.");
            NoticeAction open = NoticeAction.Line(line, Translations.Mark("Open the line"));
            // TRANSLATORS: A text in the transport system. {0} is the line
            NotificationFeed.Post(now, NotificationArea.Transport, Importance.Warning, Translations.T("Line {0} suspended", line), reason + " " + says,
                actions: split ? new[] { NoticeAction.Split(line, Translations.Mark("Split the line in two until the repair")), open } : new[] { open });
        }

        /// <summary>Each morning: lines split in two whose way is whole again are one line again.</summary>
        void JoinSplits(in Core.SimClock clock)
        {
            if (!clock.StartedNewDay) return;
            foreach (int line in TransportEditor.JoinSplitLines(EntityManager))
            {
                // TRANSLATORS: A notice. {0} is a line's number
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.Transport, Importance.Info, Translations.T("Line {0} is one line again", line),
                    Translations.T("Its way is open again: the two parts it was split into are joined."), actions: new[] { NoticeAction.Line(line, Translations.Mark("Open the line")) });
            }
        }

        static string Numbers(SortedSet<int> lines)
        {
            const int Shown = 8;
            var numbers = new List<string>();
            foreach (int line in lines)
            {
                if (numbers.Count == Shown) return string.Join(", ", numbers) + "...";
                numbers.Add(line.ToString(CultureInfo.InvariantCulture));
            }

            return string.Join(", ", numbers);
        }
    }
}
