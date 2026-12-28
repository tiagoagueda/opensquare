using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// Tunnels of every use over the years (#1679, docs/TUNNELS.md): the entrances fast trains slow down for, upkeep that
    /// follows traffic and age, the equipment's renewal, trains' fires, a tube's leaks, breakdowns, power, and new
    /// entrances and fittings on a finished tunnel. The rules are Core's (<see cref="TunnelRunningRules"/>).
    /// </summary>
    public partial class TunnelOperationsSystem
    {
        /// <summary>How far outside a tunnel its crossovers may lie for trains to run through it on one track: wrong-line running reaches no further.</summary>
        const float CrossoverReach = LaneNetworkBuilder.WrongLineReachMetres;

        /// <summary>Days until a renewal is tried again that the city could not pay for.</summary>
        const int RenewalRetryDays = 30;

        static void Describe(Tunnel t, CrossSection section)
        {
            t.Section = section;
            t.Use = UndergroundTunnels.UseOf(section);
            t.SpeedKmh = section.SpeedLimit * 3.6f;
            t.Municipal = RoadCosts.OwnerOf(section) == TransportOwner.Municipal;
        }

        // ------------------------------------------------------------------ what is closed and worked on together

        /// <summary>
        /// What is closed, maintained and renewed together: each tunnel, but of a town railway, whose tunnels join into
        /// one network, each stretch between junctions (<see cref="TunnelTraffic.ByStretch"/>).
        /// </summary>
        public static List<Tunnel> Units(EntityManager em, List<Tunnel> tunnels)
        {
            var units = new List<Tunnel>(tunnels.Count);
            foreach (Tunnel t in tunnels)
            {
                if (t.Road || !TunnelTraffic.ByStretch(t.Use) || t.Segments.Count < 2)
                {
                    units.Add(t);
                    continue;
                }

                foreach (Entity e in t.Segments) units.Add(StretchOf(em, t, e));
            }

            return units;
        }

        static Tunnel StretchOf(EntityManager em, Tunnel whole, Entity e)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(e);
            var part = new Tunnel
            {
                Key = PersistentIds.Of(em, e), Built = em.GetComponentData<RoadTunnel>(e), Length = s.Length, At = s.Curve.Position(0.5f), Whole = whole,
            };
            part.Segments.Add(e);
            part.UnderConstruction = part.Built.UnderConstruction;
            part.Twin = part.Built.Layout == TunnelLayout.TwinBore;
            Describe(part, SegmentCrossSection.Read(em, e));
            return part;
        }

        /// <summary>The tunnel, or the stretch of a town railway's, that is worked on together with a segment; null when it is not in one.</summary>
        public static Tunnel UnitOf(EntityManager em, Entity segment)
        {
            Tunnel t = TunnelOf(em, segment);
            return t == null || t.Road || !TunnelTraffic.ByStretch(t.Use) || t.Segments.Count < 2 ? t : StretchOf(em, t, segment);
        }

        /// <summary>The tunnel of any use nearest a point (<see cref="UnitOf"/>), or null.</summary>
        public static Tunnel FindTunnel(EntityManager em, float3 point, float radius) => UnitOf(em, NearestSegment(em, point, radius, false));

        /// <summary>The bores of a tunnel.</summary>
        public static TunnelSection BoresOf(Tunnel t) => Bores(t.Section, t.Built, (t.Whole ?? t).Length);

        /// <summary>The bores of a segment as built, in a tunnel of a length. The one place here that sizes them.</summary>
        static TunnelSection Bores(CrossSection section, in RoadTunnel how, float length) => UndergroundTunnels.SectionOf(section, how, length);

        /// <summary>
        /// Whether works can keep half of it open: a road's lanes (<see cref="Tunnel.Twin"/>); a railway's other bore, where
        /// trains can change to it and back on each side of every part (<see cref="TunnelLine.KeepsOneOpen"/>).
        /// </summary>
        public static bool HalfOpen(EntityManager em, Tunnel t)
        {
            if (TunnelUses.IsRoad(t.Use)) return t.Twin;
            if (!TunnelTraffic.Trains(t.Use) || BoresOf(t).Bores < 2) return false;
            TunnelLine line = TunnelLine.Of(em, (t.Whole ?? t).Segments);
            foreach (Entity e in t.Segments)
            {
                if (Tracks(SegmentCrossSection.Read(em, e)) < 2) return false; // bores of their own, each closed whole
                float at = line.At(em, e, 0.5f);
                if (float.IsNaN(at) || !line.KeepsOneOpen(at, out float from, out float to) || from < -CrossoverReach || to > line.Length + CrossoverReach) return false;
            }

            return true;
        }

        static int Tracks(CrossSection section)
        {
            int tracks = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail) tracks++;
            }

            return tracks;
        }

        // ------------------------------------------------------------------ entrances (docs/TUNNELS.md "Fast trains at an entrance")

        /// <summary>An entrance of a tunnel for fast trains, and what its hood would have to be.</summary>
        public struct Entrance
        {
            public Entity Segment;

            /// <summary>At the segment's end, not its start.</summary>
            public bool AtEnd;

            /// <summary>Where it is, along the segment (a share of its length) and on the map.</summary>
            public float Share;
            public float3 At;

            public TunnelUse Use;
            public TunnelPortalKind Kind;
            public float Hood, TotalWidth;

            /// <summary>The line's speed, and what trains slow to here (0: they need not), km/h.</summary>
            public float LineKmh, SlowKmh;

            /// <summary>The hood that would let them run on, metres (0: none is needed), and its price, cents.</summary>
            public float NeedsHood;
            public long HoodCents;
        }

        /// <summary>
        /// The entrances of finished tunnels, or only those trains slow down at. Where one tunnel goes on
        /// into another there is none (<see cref="UndergroundTunnels.PortalAtEnd"/>).
        /// </summary>
        public static List<Entrance> Entrances(EntityManager em, List<Tunnel> tunnels, TunnelRules rules, bool slowOnly)
        {
            var found = new List<Entrance>();
            foreach (Tunnel t in tunnels)
            {
                if (slowOnly && t.Use != TunnelUse.MainLine && t.Use != TunnelUse.HighSpeed && t.Use != TunnelUse.Maglev) continue;
                foreach (Entity e in t.Segments)
                {
                    RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                    if (how.UnderConstruction) continue;
                    CrossSection section = SegmentCrossSection.Read(em, e);
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    TunnelSection bores = default;
                    bool sized = false;
                    if (how.Stretch)
                    {
                        if (UndergroundTunnels.PortalAtEnd(em, e, false)) Add(0f, false);
                        if (UndergroundTunnels.PortalAtEnd(em, e, true)) Add(1f, true);
                        continue;
                    }

                    // An older save's segment runs on through its approaches: its tunnel is found from the ground.
                    if (!MapSession.HasMap) continue;
                    float3[] profile = RoadGrading.CurveProfile(s.Curve);
                    bool[] inside = UndergroundTunnels.InTunnel(em, e, MapSession.Current, profile);
                    int first = Array.IndexOf(inside, true), last = Array.LastIndexOf(inside, true);
                    if (first < 0) continue;
                    if (first > 0 || UndergroundTunnels.PortalAtEnd(em, e, false)) Add(ShareAt(profile, first), false);
                    if (last < profile.Length - 1 || UndergroundTunnels.PortalAtEnd(em, e, true)) Add(ShareAt(profile, last), true);

                    void Add(float share, bool atEnd)
                    {
                        if (!sized)
                        {
                            bores = Bores(section, how, t.Length);
                            sized = true;
                        }

                        var entrance = new Entrance
                        {
                            Segment = e, AtEnd = atEnd, Share = share, At = s.Curve.Position(s.Curve.A.Equals(s.Curve.D) ? 0f : share), Use = UndergroundTunnels.UseOf(section),
                            Kind = atEnd ? how.PortalEnd : how.PortalStart, Hood = atEnd ? how.HoodEnd : how.HoodStart, TotalWidth = bores.TotalWidth,
                            LineKmh = section.SpeedLimit * 3.6f,
                        };
                        entrance.SlowKmh = TunnelMouths.SlowTo(entrance.Use, entrance.LineKmh, entrance.Hood, bores.FreeArea, t.Length);
                        if (slowOnly && entrance.SlowKmh <= 0f) return;
                        entrance.NeedsHood = PressureWave.HoodLength(entrance.Use, entrance.LineKmh, bores.FreeArea, t.Length);
                        if (entrance.NeedsHood > 0f)
                        {
                            entrance.HoodCents = TunnelEntranceWorks.CostCents(rules, entrance.Use, entrance.Kind, entrance.Hood, TunnelEntranceWorks.HoodKind(entrance.NeedsHood), entrance.NeedsHood, bores.TotalWidth);
                        }

                        found.Add(entrance);
                    }
                }
            }

            return found;
        }

        static float ShareAt(float3[] profile, int k)
        {
            float before = 0f, whole = 0f;
            for (int i = 1; i < profile.Length; i++)
            {
                float d = math.distance(profile[i - 1], profile[i]);
                whole += d;
                if (i <= k) before += d;
            }

            return whole > 0f ? before / whole : 0f;
        }

        /// <summary>The entrances trains slow down at, by segment, for the lane network; read when the lanes are built, not each tick.</summary>
        public static Dictionary<Entity, List<SlowMouth>> Mouths(EntityManager em, List<Tunnel> tunnels)
        {
            var mouths = new Dictionary<Entity, List<SlowMouth>>();
            foreach (Entrance e in Entrances(em, tunnels, TunnelRules.Current, slowOnly: true))
            {
                if (!mouths.TryGetValue(e.Segment, out List<SlowMouth> on)) mouths[e.Segment] = on = new List<SlowMouth>();
                on.Add(new SlowMouth(e.Share, !e.AtEnd, e.SlowKmh / 3.6f, e.Hood));
            }

            return mouths;
        }

        /// <summary>After an older save opened: tells once which entrances trains slow down at now, and what hoods would cost. Whether it told anything.</summary>
        public static bool TellOldEntrances(EntityManager em, long nowMs, TunnelRules rules)
        {
            List<Entrance> slow = Entrances(em, Tunnels(em), rules, slowOnly: true);
            if (slow.Count == 0) return false;
            long cents = 0;
            float slowest = float.PositiveInfinity;
            var names = new List<string>();
            foreach (Entrance e in slow)
            {
                cents += e.HoodCents;
                slowest = math.min(slowest, e.SlowKmh);
                string name = StreetNameEditor.Get(em, e.Segment);
                if (!string.IsNullOrEmpty(name) && names.Count < 4 && !names.Contains(name)) names.Add(name);
            }

            // TRANSLATORS: A notice after opening an older game. A hood is a long concrete roof built in front of a railway tunnel. {0} is a number of entrances; {1} is a speed; {2} is an amount of money
            string text = Translations.T("Fast trains push a wave of air into a tunnel, so they now slow down at an entrance without a long enough hood. Entrances without one: {0}. Slowest: {1}. Hoods for all of them: about {2}.",
                slow.Count, DisplayUnits.Speed(slowest), DisplayUnits.Money(cents / 100.0));
            // TRANSLATORS: Added to the notice above when the railway lines have names. {0} is a list of names
            if (names.Count > 0) text += " " + Translations.T("Lines: {0}.", string.Join(", ", names));
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Trains slow down at tunnel entrances"), text, slow[0].At);
            return true;
        }

        /// <summary>The entrance nearest a point on the map within <paramref name="radius"/>; false for none.</summary>
        public static bool FindEntrance(EntityManager em, float3 point, float radius, TunnelRules rules, out Entrance entrance)
        {
            entrance = default;
            float best = radius;
            bool found = false;
            foreach (Entrance e in Entrances(em, Tunnels(em), rules, slowOnly: false))
            {
                float d = math.distance(e.At.xz, point.xz);
                if (d > best || found && d == best) continue;
                best = d;
                entrance = e;
                found = true;
            }

            return found;
        }

        /// <summary>Whether a tunnel still being dug, which has no entrance to change yet, ends within <paramref name="radius"/> metres.</summary>
        public static bool BeingDugNear(EntityManager em, float3 point, float radius)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (!em.GetComponentData<RoadTunnel>(e).UnderConstruction) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                if (math.min(math.distance(s.Curve.A.xz, point.xz), math.distance(s.Curve.D.xz, point.xz)) <= radius) return true;
            }

            return false;
        }

        /// <summary>
        /// What building another entrance costs and how long it takes. <paramref name="hood"/> 0 for a hood: as long as the
        /// line's speed needs. Returns why it cannot be, in English for the UI to translate, or null.
        /// </summary>
        public static string PriceEntrance(EntityManager em, in Entrance e, TunnelRules rules, ref TunnelPortalKind kind, ref float hood, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            if (TunnelEntranceWorks.IsHood(kind))
            {
                if (hood <= 0f) hood = e.NeedsHood;
                if (hood <= 0f) return Translations.Mark("Trains do not need a hood at this entrance.");
                kind = TunnelEntranceWorks.HoodKind(hood);
            }
            else
            {
                hood = 0f;
            }

            string problem = TunnelEntranceWorks.Problem(e.Use, kind, hood);
            if (problem != null) return problem;
            TunnelRunning running = TunnelRunning.Of(em, e.Segment);
            if ((e.AtEnd ? running.EndUntilMs : running.StartUntilMs) != 0) return Translations.Mark("This entrance is being rebuilt already.");
            cents = TunnelEntranceWorks.CostCents(rules, e.Use, e.Kind, e.Hood, kind, hood, e.TotalWidth);
            if (cents == 0 && e.Kind == kind && math.abs(e.Hood - hood) < 0.5f) return Translations.Mark("The entrance is like that already.");
            days = TunnelEntranceWorks.Days(rules, e.Hood, hood);
            return null;
        }

        /// <summary>
        /// Starts works on an entrance priced by <see cref="PriceEntrance"/>; the caller paid. Trains run on, at the old
        /// entrance's speed, until it is done. Done at once where works take no time: then the caller touches the road network. Whether it is done.
        /// </summary>
        public static bool ChangeEntrance(EntityManager em, in Entrance e, TunnelPortalKind kind, float hood, int days, TunnelRules rules)
        {
            RoadWorksSystem.Schedule(em, TerraformContext.Game, days, out long start, out int worksDays);
            if (worksDays <= 0)
            {
                SetEntrance(em, e.Segment, e.AtEnd, kind, hood, e.TotalWidth, rules);
                return true;
            }

            TunnelRunning running = TunnelRunning.Of(em, e.Segment);
            long until = start + worksDays * GameCalendar.MsPerDay;
            if (e.AtEnd) (running.EndUntilMs, running.EndKind, running.EndHood) = (until, kind, hood);
            else (running.StartUntilMs, running.StartKind, running.StartHood) = (until, kind, hood);
            TunnelRunning.Put(em, e.Segment, running);
            return false;
        }

        static void SetEntrance(EntityManager em, Entity segment, bool atEnd, TunnelPortalKind kind, float hood, float totalWidth, TunnelRules rules)
        {
            RoadTunnel t = em.GetComponentData<RoadTunnel>(segment);
            TunnelPortalKind was = atEnd ? t.PortalEnd : t.PortalStart;
            float had = atEnd ? t.HoodEnd : t.HoodStart;
            TunnelUse use = UndergroundTunnels.UseOf(SegmentCrossSection.Read(em, segment));
            t.PortalsCents = Math.Max(0, t.PortalsCents - TunnelEntranceWorks.PriceCents(rules, use, was, had, totalWidth)) + TunnelEntranceWorks.PriceCents(rules, use, kind, hood, totalWidth);
            if (atEnd) (t.PortalEnd, t.HoodEnd) = (kind, hood);
            else (t.PortalStart, t.HoodStart) = (kind, hood);
            em.SetComponentData(segment, t);
        }

        // ------------------------------------------------------------------ ducts and cooling

        /// <summary>
        /// What fitting ducts or cooling to a whole tunnel costs and how long it takes, in the nights beside its trains. Returns
        /// why it cannot be, in English for the UI to translate, or null.
        /// </summary>
        public static string PriceFittings(EntityManager em, Tunnel t, TunnelFittings wanted, TunnelRules rules, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            if (wanted == TunnelFittings.None || !TunnelTraffic.Trains(t.Use) || t.Use == TunnelUse.VacuumTube) return Translations.Mark("Only railway tunnels have ducts or cooling.");
            if ((wanted & TunnelFittings.ReliefDucts) != 0 && (!rules.For(t.Use).PushesAir || BoresOf(t).Bores < 2)) return Translations.Mark("Relief ducts join the twin bores of a fast railway.");
            bool fitting = false;
            foreach (Entity e in t.Segments)
            {
                cents += TunnelEntranceWorks.FittingsCents(rules, em.GetComponentData<RoadTunnel>(e).Fittings, wanted, em.GetComponentData<RoadSegment>(e).Length);
                fitting |= TunnelRunning.Of(em, e).FittingsUntilMs != 0;
            }

            if (fitting) return Translations.Mark("The tunnel is being fitted out already.");
            if (cents == 0) return Translations.Mark("The tunnel has that already.");
            days = TunnelRenewal.Days(rules, t.Length, oneBoreAtATime: true);
            return null;
        }

        /// <summary>Starts fitting ducts or cooling, priced by <see cref="PriceFittings"/>; the caller paid.</summary>
        public static void Fit(EntityManager em, Tunnel t, TunnelFittings wanted, int days, TunnelRules rules)
        {
            RoadWorksSystem.Schedule(em, TerraformContext.Game, days, out long start, out int worksDays);
            foreach (Entity e in t.Segments)
            {
                if (worksDays <= 0)
                {
                    SetFittings(em, e, wanted, rules);
                    continue;
                }

                TunnelRunning running = TunnelRunning.Of(em, e);
                running.FittingsUntilMs = start + worksDays * GameCalendar.MsPerDay;
                running.Fittings = wanted;
                TunnelRunning.Put(em, e, running);
            }
        }

        static void SetFittings(EntityManager em, Entity segment, TunnelFittings wanted, TunnelRules rules)
        {
            RoadTunnel t = em.GetComponentData<RoadTunnel>(segment);
            // Pipes and plants wear out and are renewed with the equipment; ducts are part of the lining.
            t.EquipmentCents += TunnelEntranceWorks.FittingsCents(rules, t.Fittings, wanted & TunnelFittings.Cooling, em.GetComponentData<RoadSegment>(segment).Length);
            t.Fittings |= wanted;
            em.SetComponentData(segment, t);
        }

        /// <summary>Ends the works on entrances and fittings that are done. A segment whose entrance changed, for the lanes to be built again, or Entity.Null.</summary>
        static Entity FinishWorks(EntityManager em, List<Tunnel> tunnels, long nowMs, TunnelRules rules)
        {
            Entity changed = Entity.Null;
            foreach (Tunnel t in tunnels)
            {
                foreach (Entity e in t.Segments)
                {
                    if (!em.HasComponent<TunnelRunning>(e)) continue;
                    TunnelRunning running = em.GetComponentData<TunnelRunning>(e);
                    bool start = running.StartUntilMs != 0 && nowMs >= running.StartUntilMs, end = running.EndUntilMs != 0 && nowMs >= running.EndUntilMs;
                    bool fitted = running.FittingsUntilMs != 0 && nowMs >= running.FittingsUntilMs;
                    if (!start && !end && !fitted) continue;
                    if (start || end)
                    {
                        RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                        float width = Bores(SegmentCrossSection.Read(em, e), how, t.Length).TotalWidth;
                        if (start) SetEntrance(em, e, false, running.StartKind, running.StartHood, width, rules);
                        if (end) SetEntrance(em, e, true, running.EndKind, running.EndHood, width, rules);
                        if (start) (running.StartUntilMs, running.StartKind, running.StartHood) = (0, TunnelPortalKind.Auto, 0f);
                        if (end) (running.EndUntilMs, running.EndKind, running.EndHood) = (0, TunnelPortalKind.Auto, 0f);
                        changed = e;
                        NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Tunnel entrance finished"), null,
                            em.GetComponentData<RoadSegment>(e).Curve.Position(end ? 1f : 0f));
                    }

                    if (fitted)
                    {
                        SetFittings(em, e, running.Fittings, rules);
                        (running.FittingsUntilMs, running.Fittings) = (0, TunnelFittings.None);
                    }

                    TunnelRunning.Put(em, e, running);
                }
            }

            return changed;
        }

        // ------------------------------------------------------------------ age, traffic, upkeep, power

        /// <summary>
        /// Counts the equipment of tunnels that opened (or came with an older save) as new from today; an older save's, which has
        /// no prices, is priced once from the rules for its length and use. Nothing is charged.
        /// </summary>
        static void CountEquipment(EntityManager em, List<Tunnel> tunnels, long day, TunnelRules rules)
        {
            foreach (Tunnel t in tunnels)
            {
                float unpriced = 0f, water = 0f, depth = 0f;
                bool any = false;
                foreach (Entity e in t.Segments)
                {
                    RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                    if (how.EquipmentDay != 0 || how.UnderConstruction) continue;
                    any = true;
                    if (how.EquipmentCents != 0) continue;
                    float length = Inside(em, e, out float wet, out float deep);
                    unpriced += length;
                    water += length * wet;
                    depth += length * deep;
                }

                if (!any) continue;
                TunnelEquipment priced = default;
                if (unpriced > 0f)
                {
                    priced = TunnelSafety.Equip(new TunnelBrief
                    {
                        Length = unpriced, UnderWater = water, MeanDepth = depth / unpriced, MaxDepth = depth / unpriced, Use = t.Use,
                        Section = Bores(t.Section, t.Built, unpriced),
                        Rail = !TunnelUses.IsRoad(t.Use) && t.Use != TunnelUse.FootCycle && t.Use != TunnelUse.Canal,
                        // No speed: its entrances have no hoods.
                    }, rules);
                }

                foreach (Entity e in t.Segments)
                {
                    RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                    if (how.EquipmentDay != 0 || how.UnderConstruction) continue;
                    if (how.EquipmentCents == 0 && unpriced > 0f)
                    {
                        double share = Inside(em, e, out _, out _) / unpriced;
                        how.EquipmentCents = (long)Math.Round(priced.EquipmentCents * share);
                        if (how.PortalsCents == 0) how.PortalsCents = (long)Math.Round(priced.PortalsCents * share);
                    }

                    how.EquipmentDay = Day(day);
                    em.SetComponentData(e, how);
                }
            }
        }

        /// <summary>A day as saved: 0 says none is known.</summary>
        static long Day(long day) => day == 0 ? 1 : day;

        /// <summary>Metres of a segment in its tunnel, the share of them under water, and their mean depth below ground.</summary>
        static float Inside(EntityManager em, Entity segment, out float wet, out float depth)
        {
            wet = depth = 0f;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            if (!MapSession.HasMap) return s.Length;
            TerrainMap map = MapSession.Current;
            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            bool[] inside = UndergroundTunnels.InTunnel(em, segment, map, profile);
            float length = 0f;
            int points = 0, water = 0;
            for (int k = 0; k < profile.Length; k++)
            {
                if (!inside[k]) continue;
                points++;
                if (!float.IsNaN(UndergroundTunnels.WaterAt(profile[k].x, profile[k].z))) water++;
                depth += math.max(0f, map.HeightAt(profile[k].xz) - profile[k].y);
                if (k > 0 && inside[k - 1]) length += math.distance(profile[k - 1], profile[k]);
            }

            if (points == 0 || length <= 0f) return s.Length;
            wet = water / (float)points;
            depth /= points;
            return length;
        }

        /// <summary>Trains', trams', cars' or buses' kilometres a day on one segment, from the mean traffic counted on it.</summary>
        static double KmPerDay(Entity segment, TunnelUse use, float speedKmh)
        {
            if (!NoiseSession.Average.TryGetValue(segment, out SegmentTraffic traffic)) return 0.0;
            double on = TunnelTraffic.Trains(use) ? traffic.Trains + traffic.Trams : traffic.Light + traffic.Heavy + traffic.Trams;
            return TunnelFires.VehicleKmPerDay(on, speedKmh > 0f ? speedKmh : 50.0);
        }

        static double KmPerDay(Tunnel t)
        {
            double km = 0.0;
            foreach (Entity e in t.Segments) km += KmPerDay(e, t.Use, t.SpeedKmh);
            return km;
        }

        /// <summary>Each day the power trains, cooling and pumps draw; in a new month whether it gets hot, and what it costs to keep.</summary>
        static void FollowTraffic(EntityManager em, List<Tunnel> units, long nowMs, long before, long day, TunnelRules rules)
        {
            bool month = GameCalendar.MonthNumber(before * GameCalendar.MsPerDay) != GameCalendar.MonthNumber(day * GameCalendar.MsPerDay);
            foreach (Tunnel t in units)
            {
                if (t.UnderConstruction) continue;
                bool trains = TunnelTraffic.Trains(t.Use);
                if (!trains && !month) continue;
                TunnelSection bores = BoresOf(t);
                float whole = (t.Whole ?? t).Length;
                double perBore = TunnelTraffic.PerBoreADay(KmPerDay(t), t.Length, bores.Bores);
                bool needsCooling = TunnelHeat.NeedsCooling(rules, t.Use, perBore, whole), turnedHot = false;
                foreach (Entity e in t.Segments)
                {
                    RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                    TunnelRunning running = TunnelRunning.Of(em, e);
                    float length = Inside(em, e, out float wet, out _);
                    if (trains)
                    {
                        // Air goes round a train where a duct leads to the other bore, or a second track lies beside.
                        bool round = (how.Fittings & TunnelFittings.ReliefDucts) != 0 || bores.Bores < 2 && Tracks(t.Section) >= 2;
                        running.ExtraKw = (float)Math.Round(TunnelTractionPower.DragKw(rules, t.Use, KmPerDay(e, t.Use, t.SpeedKmh), t.SpeedKmh, whole, round)
                            + TunnelTractionPower.PumpKw(rules, t.Use, length * bores.Bores) + TunnelTractionPower.CoolingKw(rules, how.Fittings, length));
                    }

                    if (month)
                    {
                        bool hot = needsCooling && (how.Fittings & TunnelFittings.Cooling) == 0;
                        turnedHot |= hot && !running.Hot;
                        running.Hot = hot;
                        how.UpkeepPerYearCents = UpkeepOf(em, e, how, t.Use, bores, whole, length, wet, perBore, hot, day, rules);
                        em.SetComponentData(e, how);
                    }

                    TunnelRunning.Put(em, e, running);
                }

                if (turnedHot)
                {
                    NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("A tunnel is getting hot"),
                        Translations.T("So many trains run through it that it wears out faster. Cooling would help."), t.At);
                }
            }

            if (month) TunnelOperationsSession.UpkeepVersion++;
        }

        /// <summary>
        /// A segment's upkeep a year, cents: <paramref name="length"/> metres of it in a tunnel <paramref name="whole"/>
        /// metres long with <paramref name="bores"/>, so busy and so old. Worked out each month, and when its lanes
        /// change (#1758).
        /// </summary>
        static long UpkeepOf(EntityManager em, Entity e, in RoadTunnel how, TunnelUse use, in TunnelSection bores, float whole, float length, float wet, double perBore, bool hot,
            long day, TunnelRules rules) => TunnelUpkeep.PerYearCents(new TunnelUpkeepBrief
        {
            Use = use, BoreLength = length * bores.Bores * (how.Form == TunnelForm.DoubleDeck ? 2 : 1) + (how.Form == TunnelForm.ServiceBore ? length * TunnelUpkeep.ServiceBoreShare : 0f), UnderWaterShare = wet, PerDay = perBore, EquipmentCents = how.EquipmentCents, PortalsCents = how.PortalsCents,
            EquipmentAge = TunnelRenewal.AgeYears(how.EquipmentDay, day), Hot = hot, ExtraPerYearCents = BuiltExtra(how, length, rules) + SidewalksUpkeep(SegmentCrossSection.Read(em, e), how, whole, length, rules),
        }, TunnelUpkeep.PerMetreYearCents(rules, use), rules.For(use).RenewalYears);

        /// <summary>
        /// What the way a segment was built adds to its upkeep a year, cents: a floating tunnel's moorings and divers (#1679).
        /// The whole segment counts as afloat: its short landfalls are not told apart once built.
        /// </summary>
        static long BuiltExtra(in RoadTunnel how, float length, TunnelRules rules) =>
            how.Method == DigMethod.Floating ? (long)System.Math.Round(length * (double)rules.FloatingUpkeepPerMetreYearCents) : 0;

        // ------------------------------------------------------------------ renewal

        /// <summary>The equipment's oldest day in a tunnel (0: not known), and what renewing it all costs, cents.</summary>
        public static void Equipment(EntityManager em, Tunnel t, TunnelRules rules, out long oldest, out long renewalCents)
        {
            long cents = 0;
            oldest = 0;
            foreach (Entity e in t.Segments)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                cents += how.EquipmentCents;
                if (how.EquipmentDay != 0 && (oldest == 0 || how.EquipmentDay < oldest)) oldest = how.EquipmentDay;
            }

            renewalCents = TunnelUpkeep.RenewalCents(cents, rules.For(t.Use));
        }

        /// <summary>Plans the renewal of a tunnel's equipment for a day, or with 0 cancels it. Paid when the works start.</summary>
        public static void PlanRenewal(EntityManager em, Tunnel t, long day)
        {
            foreach (Entity e in t.Segments)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                how.RenewalDay = day;
                em.SetComponentData(e, how);
            }
        }

        /// <summary>The day a tunnel's renewal is planned for; 0 for none.</summary>
        public static long PlannedRenewal(EntityManager em, Tunnel t)
        {
            long planned = 0;
            foreach (Entity e in t.Segments)
            {
                long day = em.GetComponentData<RoadTunnel>(e).RenewalDay;
                if (day != 0 && (planned == 0 || day < planned)) planned = day;
            }

            return planned;
        }

        /// <summary>The company that owns a tunnel (issue #1414, <see cref="InfrastructureOwners"/>) and pays for what happens in it, or null.</summary>
        static OrganisationDefinition CompanyOf(EntityManager em, Tunnel t) => CompanyBooks.OfOperator(InfrastructureOwners.OwnerOf(em, t.Segments));

        /// <summary>
        /// Pays for the repairs after an accident, whether or not its owner can afford it: a company out of its books, the
        /// city out of its budget (none in a test), the state at its own expense (counted when <paramref name="states"/>).
        /// </summary>
        static void PayRepairs(EntityManager em, Tunnel t, long cents, long nowMs, MunicipalBudget budget, bool states)
        {
            if (cents <= 0) return;
            if (CompanyOf(em, t) is { } company)
            {
                CompanyBooks.Book(company, CompanyBooks.MonthOf(nowMs), CompanyMoney.Repairs, cents);
            }
            else if (!t.Municipal)
            {
                if (states) GameSession.StateRoadSpent += cents / 100.0;
            }
            else if (budget != null)
            {
                budget.Pay(RepairsLine, cents);
                TunnelOperationsSession.RepairsPaidCents += cents;
            }
        }

        /// <summary>Starts a planned renewal when its day has come and its owner can pay (a company nobody plays plans its own when the equipment is worn out): closed one bore at a time where trains or cars can use the other. Whether it is closed now.</summary>
        static bool Renew(EntityManager em, Tunnel t, long nowMs, long day, TunnelRules rules, MunicipalBudget budget)
        {
            long planned = PlannedRenewal(em, t);
            Equipment(em, t, rules, out long oldest, out long cents);
            OrganisationDefinition company = CompanyOf(em, t);
            int life = rules.For(t.Use).RenewalYears;
            if (planned == 0 && company != null && !CompanyBooks.IsPlayed(company) && life > 0 && cents > 0 && oldest != 0 && TunnelRenewal.AgeYears(oldest, day) >= life)
            {
                planned = day; // nobody else may order it (#1414)
            }

            if (planned == 0 || day < planned) return false;
            if (company != null && !CompanyBooks.CanAfford(company, cents))
            {
                PlanRenewal(em, t, Day(day + RenewalRetryDays));
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Tunnel renewal put off"),
                    // TRANSLATORS: A notice about renewing the equipment of a private company's tunnel. {0} is the company's name; {1} is an amount of money; {2} is a number of days
                    Translations.T("{0} cannot pay the {1} now. It is tried again in {2} days.", company.Name, DisplayUnits.Money(cents / 100.0), RenewalRetryDays), t.At);
                return false;
            }

            if (company == null && t.Municipal && budget != null && !budget.CanAfford(cents))
            {
                PlanRenewal(em, t, Day(day + RenewalRetryDays));
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Tunnel renewal put off"),
                    // TRANSLATORS: A notice about renewing a tunnel's equipment. {0} is an amount of money; {1} is a number of days
                    Translations.T("The city cannot pay the {0} now. It is tried again in {1} days.", DisplayUnits.Money(cents / 100.0), RenewalRetryDays), t.At);
                return false;
            }

            if (company != null) CompanyBooks.Book(company, CompanyBooks.MonthOf(nowMs), CompanyMoney.Works, cents);
            else if (!t.Municipal) GameSession.StateRoadSpent += cents / 100.0;
            else if (cents > 0) budget?.Pay(RepairsLine, cents);
            bool half = HalfOpen(em, t);
            int days = TunnelRenewal.Days(rules, t.Length, half);
            bool closed = CloseForWorks(em, t, days, half, RoadWorksKind.TunnelRenewal);
            foreach (Entity e in t.Segments)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                how.RenewalDay = 0;
                how.EquipmentDay = Day(closed ? day + days : day); // new when it opens again
                em.SetComponentData(e, how);
            }

            if (closed)
            {
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Tunnel equipment being renewed"),
                    half
                        // TRANSLATORS: A notice about renewing a tunnel's equipment. {0} is a number of days
                        ? Translations.T("Half of it is closed at a time, for {0} days in all.", days)
                        // TRANSLATORS: A notice about renewing a tunnel's equipment. {0} is a number of days
                        : Translations.T("The tunnel is closed for {0} days.", days), t.At);
            }

            return closed;
        }

        /// <summary>One notice for all the tunnels whose equipment reached the end of its life since the day before, and again every few years.</summary>
        static void TellRenewals(EntityManager em, List<Tunnel> units, long nowMs, long before, long day, TunnelRules rules)
        {
            int due = 0;
            long cents = 0;
            float3 at = default;
            foreach (Tunnel t in units)
            {
                if (t.UnderConstruction || PlannedRenewal(em, t) != 0) continue;
                if (CompanyOf(em, t) is { } company && !CompanyBooks.IsPlayed(company)) continue; // it renews its own (#1414)
                Equipment(em, t, rules, out long oldest, out long cost);
                if (!TunnelRenewal.Tell(oldest, before, day, rules.For(t.Use))) continue;
                if (due++ == 0) at = t.At;
                cents += cost;
            }

            if (due == 0) return;
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Tunnel equipment worn out"),
                // TRANSLATORS: A notice. The equipment is the tunnels' lights, fans, pumps and signals. {0} is a number of tunnels; {1} is an amount of money
                Translations.T("Tunnels whose equipment is due for renewal: {0}. Renewing it costs {1}. Until then it costs more to keep and fails more often.",
                    due, DisplayUnits.Money(cents / 100.0)), at);
        }

        // ------------------------------------------------------------------ incidents

        /// <summary>What goes wrong in a tunnel on a day, if anything: by its use a fire on a road or a train, a tube's leak, or worn-out equipment that fails.</summary>
        static TunnelFireKind Incident(EntityManager em, Tunnel t, uint seed, long day, TunnelRules rules)
        {
            Equipment(em, t, rules, out long oldest, out _);
            double age = TunnelRenewal.AgeYears(oldest, day);
            if (TunnelRunning.Of(em, t.Segments[0]).Hot) age *= 1.0 + TunnelUpkeep.HotExtra; // it wears faster
            TunnelFireKind incident = TunnelFireKind.None;
            switch (rules.For(t.Use).Incident)
            {
                case TunnelIncident.PressureLoss:
                    if (TubeLeaks.Strikes(rules, seed, day, t.Key, t.Length * (double)BoresOf(t).Bores)) incident = TunnelFireKind.PressureLoss;
                    break;
                case TunnelIncident.Fire when TunnelUses.IsRoad(t.Use):
                    VehicleKm(t, rules, out double light, out double heavy);
                    // A gas main under a sidewalk makes a lorry's fire a major one a little more often (#1745).
                    BoreLineSet carried = LinesOf(em, t);
                    double major = carried.Has(BoreLine.Gas) ? BoreLines.MajorFireFactor(carried, LineSite(em, t), rules.Lines) : 1.0;
                    incident = TunnelFires.Roll(rules, seed, day, t.Key, light, heavy, CategoryOf(t, rules), majorFactor: major);
                    break;
                case TunnelIncident.Fire:
                    incident = TunnelTrainFires.Roll(rules, seed, day, t.Key, KmPerDay(t));
                    break;
            }

            return incident != TunnelFireKind.None ? incident : TunnelRenewal.BreaksDown(rules, t.Use, seed, day, t.Key, age) ? TunnelFireKind.Breakdown : TunnelFireKind.None;
        }

        /// <summary>Whether an incident can happen in a tunnel of a use (for commands).</summary>
        public static bool CanHappen(TunnelUse use, TunnelFireKind kind, TunnelRules rules) => kind switch
        {
            TunnelFireKind.Car or TunnelFireKind.Lorry => TunnelUses.IsRoad(use),
            TunnelFireKind.Train => TunnelTraffic.Trains(use) && rules.For(use).Incident == TunnelIncident.Fire,
            TunnelFireKind.Major => rules.For(use).Incident == TunnelIncident.Fire,
            TunnelFireKind.PressureLoss => rules.For(use).Incident == TunnelIncident.PressureLoss,
            TunnelFireKind.Breakdown => true,
            _ => false,
        };

        /// <summary>Closes a tunnel for hours: a small fire on a train, whose people walk out by the exits first, or equipment that failed.</summary>
        static bool CloseForHours(EntityManager em, Tunnel t, TunnelFireKind why, long nowMs, TunnelRules rules)
        {
            double hours = TunnelFires.ClosureHours(rules, why), walk = 0.0;
            if (why == TunnelFireKind.Train)
            {
                double covered = TunnelHallEditor.RescueCover(em, t, rules);
                walk = RescuePlatforms.Minutes(rules, t.Use, t.Length, covered);
                hours = RescuePlatforms.Lessened(hours, rules.Running.RescueFireShare, covered) + walk / 60.0;
            }

            Shut(em, t.Segments, why, nowMs, hours);
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning,
                why == TunnelFireKind.Train ? Translations.T("Fire in a tunnel") : Translations.T("Tunnel closed: its equipment failed"),
                why == TunnelFireKind.Train
                    // TRANSLATORS: A notice about a railway tunnel. {0} is a number of minutes; {1} is a number of hours
                    ? Translations.T("A train caught fire. Its people are out in about {0} minutes. The tunnel is closed for {1} hours.", (int)Math.Ceiling(walk), (int)Math.Ceiling(hours))
                    // TRANSLATORS: A notice about a tunnel whose old equipment failed. {0} is a number of hours
                    : Translations.T("It is closed for {0} hours. Renewing its old equipment would prevent this.", (int)Math.Ceiling(hours)), t.At);
            return true;
        }

        static void Shut(EntityManager em, List<Entity> segments, TunnelFireKind why, long nowMs, double hours)
        {
            long until = nowMs + (long)Math.Round(hours * GameCalendar.MsPerHour);
            foreach (Entity e in segments)
            {
                RoadTunnel rt = em.GetComponentData<RoadTunnel>(e);
                rt.Fire = why;
                rt.ClosedUntilMs = Math.Max(Math.Max(rt.ClosedUntilMs, until), 1);
                em.SetComponentData(e, rt);
            }
        }

        /// <summary>
        /// Air leaks into a vacuum tube somewhere: the two safety valves round it shut, the pods between them stop, that section
        /// fills with air and its people leave by the service bore. It opens again after the repair and the pumping. The
        /// game closes whole segments: every one with its middle between the valves, and the one that leaks.
        /// </summary>
        static bool Leak(EntityManager em, Tunnel t, long nowMs, TunnelRules rules, MunicipalBudget budget, uint seed)
        {
            double at = TunnelFires.Uniform(seed, GameCalendar.DayNumber(nowMs), t.Key, 5) * t.Length;
            Entity leaks = t.Segments[t.Segments.Count - 1];
            foreach (Entity e in t.Segments)
            {
                at -= em.GetComponentData<RoadSegment>(e).Length;
                if (at >= 0.0) continue;
                leaks = e;
                break;
            }

            TunnelLine line = TunnelLine.Of(em, t.Segments);
            float middle = line.At(em, leaks, 0.5f);
            var shut = new List<Entity>();
            foreach (Entity e in t.Segments)
            {
                if (e == leaks || math.abs(line.At(em, e, 0.5f) - middle) <= rules.Running.TubeValveSpacing * 0.5f) shut.Add(e);
            }

            double hours = TubeLeaks.ClosedHours(rules, t.Length);
            Shut(em, shut, TunnelFireKind.PressureLoss, nowMs, hours);
            PayRepairs(em, t, rules.Running.TubeRepairCents, nowMs, budget, states: true);
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Critical, Translations.T("Air leak in a vacuum tube"),
                // TRANSLATORS: A notice about a tube in which pods run without air. {0} is a length; {1} is a number of hours
                Translations.T("Its valves shut {0} of the tube and the pods in it stopped. Their people leave by the service bore. It opens again in {1} hours.",
                    DisplayUnits.Length(TubeLeaks.Section(rules, t.Length)), (int)Math.Ceiling(hours)), em.GetComponentData<RoadSegment>(leaks).Curve.Position(0.5f));
            return true;
        }
    }
}
