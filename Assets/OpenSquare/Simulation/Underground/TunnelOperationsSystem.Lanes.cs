using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// What a change of the lanes or tracks in a standing tunnel's segment is (#1758): nothing of the tunnel's, an
    /// ordinary rebuild of the road in bores that stay as dug, or tunnel works with their price and days; or why it
    /// cannot be. Made by <see cref="TunnelOperationsSystem.PlanLanes"/> before anything changes, so the lane editor
    /// and the card by the cursor show the price the command asks.
    /// </summary>
    public struct TunnelLanePlan
    {
        /// <summary>The segment is in a tunnel and the change is one of what it carries; otherwise nothing here applies.</summary>
        public bool InTunnel;

        public TunnelLaneChangeKind Kind;

        /// <summary>Why the change cannot be made, in English for the UI to translate, or null.</summary>
        public string Problem;

        /// <summary>What lies below ground in the way of the wider bores, and where (#2006), when that is the problem; else null.</summary>
        public List<InTheWay> Blocking;

        /// <summary>What the tunnel works cost, cents, beside the road's own rebuild: 0 unless it is works.</summary>
        public long Cents;

        /// <summary>Of <see cref="Cents"/>: the wider bores, the equipment and safety works the rules ask for, the wider entrances, and moving utility lines out of the way.</summary>
        public long WidenCents, EquipmentCents, PortalsCents, RelocateCents;

        /// <summary>Days the tunnel is closed for the works, at the game's construction speed; with <see cref="HalfOpen"/> half of it at a time.</summary>
        public int Days;
        public bool HalfOpen;

        /// <summary>After the change the bores are more than the lanes need: they stay as dug, and nothing is paid back.</summary>
        public bool Keeps;

        /// <summary>
        /// The works make the bores bigger, as against fitting them out only: the dig method is set up in the
        /// tunnel for them, and while they run a further piece of it is widened without a set-up of its own.
        /// </summary>
        public bool Widens;

        /// <summary>The whole tunnel the segment is a piece of (<see cref="TunnelOperationsSystem.Tunnel.Key"/>): a set-up is paid once in each.</summary>
        public ulong Tunnel;

        /// <summary>The bores to keep (<see cref="RoadTunnel.Dug"/>), and by how much its saved prices and load change.</summary>
        internal TunnelDugBore Dug;
        internal long EquipmentBy, PortalsBy;
        internal float LoadBy;

        /// <summary>It is tunnel works: priced here, and the tunnel is closed for them.</summary>
        public readonly bool Works => InTunnel && Problem == null && Kind == TunnelLaneChangeKind.Works;
    }

    /// <summary>
    /// The lanes and tracks of a tunnel that stands (#1758, docs/TUNNELS.md "Changing a tunnel that stands"). Every
    /// change of a built road's cross-section goes through <see cref="RoadNetworkEditor.SetCrossSection(EntityManager, Entity, CrossSection, TerraformContext, out TerraformResult, out RoadGrading.StructureResult, bool)"/>,
    /// which asks here: lanes the dug bores hold are an ordinary rebuild; lanes that need more are tunnel works,
    /// priced as the widening for sidewalks is and with the tunnel closed meanwhile; fewer or narrower lanes leave
    /// the bores as dug. Whatever it is, the tunnel's saved figures follow the lanes. The rules are Core's
    /// (<see cref="TunnelLaneChanges"/>).
    /// </summary>
    public partial class TunnelOperationsSystem
    {
        // TRANSLATORS: Why the lanes of a road or track cannot be changed in its tunnel: the change needs a wider tunnel, and this one comes from an old saved city, where a tunnel and the roads leading to it were one piece
        static readonly string OldTunnel = Translations.Mark("This old tunnel is one piece with its approaches: build it again for that.");

        /// <summary>
        /// What changing a segment from <paramref name="old"/> to <paramref name="becomes"/> is for its tunnel, and
        /// what it costs; changes nothing. Not in a tunnel, or a change of nothing the tunnel carries (paint, speed
        /// limits, the lines under the road): an empty plan. The works are priced for this segment, at its share of the
        /// tunnel's length; setting the method up again is asked once, not while a widening is under way in the tunnel
        /// (<paramref name="setUp"/> says so for a caller that prices several segments before any is changed). In the
        /// scenario editor nothing costs and nothing closes.
        /// </summary>
        public static TunnelLanePlan PlanLanes(EntityManager em, Entity segment, CrossSection old, CrossSection becomes, TerraformContext context,
            TunnelRules rules = null, bool? setUp = null)
        {
            var plan = new TunnelLanePlan();
            if (old == null || becomes == null || !em.Exists(segment) || !UndergroundTunnels.IsInTunnel(em, segment) || CarriesTheSame(old, becomes)) return plan;
            Tunnel unit = UnitOf(em, segment);
            if (unit == null) return plan;
            rules ??= TunnelRules.Current;
            Tunnel whole = unit.Whole ?? unit;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            TunnelForm form = TunnelForms.Built(how.Form);
            plan.InTunnel = true;
            plan.Tunnel = whole.Key;

            // The bores: what the lanes needed, what is dug, what the new lanes need, and what there is after.
            TunnelSection neededBefore = UndergroundTunnels.NeededBores(old, how, whole.Length);
            TunnelSection dug = UndergroundTunnels.DugBores(old, how, whole.Length);
            TunnelSection needed = UndergroundTunnels.NeededBores(becomes, how, whole.Length);
            TunnelUse from = UndergroundTunnels.UseOf(old), to = UndergroundTunnels.UseOf(becomes);
            if (form == TunnelForm.DoubleDeck || dug.Decks > 1 || needed.Decks > 1)
            {
                // Two decks are made for their lanes: the same lanes with other paint or surfaces, or nothing.
                if (from != to || needed.Decks != neededBefore.Decks || !TunnelLaneChanges.Same(needed, neededBefore))
                {
                    plan.Problem = TunnelLaneChanges.TwoDecks;
                    return plan;
                }
            }

            // A road's tunnel that became a street for people keeps its bores (#1758): they hold a road's lanes again.
            plan.Problem = TunnelLaneChanges.UseProblem(from, to, how.Dug.Kept && TunnelLaneChanges.Holds(dug, needed));
            // A railway's slope is held to its line's limits, which another kind of railway may not have (#1763).
            plan.Problem ??= RoadNetworkEditor.RetrackRefusal(em, segment, old, becomes);
            if (plan.Problem != null) return plan;
            // A tunnel that stays as it was dug by older rules (#1744, #1763) holds the lanes it has, and its bores
            // are measured by the rules of then until works make them wider.
            TunnelBoreChange change = how.Dug.Pinned
                ? TunnelLaneChanges.ChangePinned(dug, neededBefore, needed, UndergroundTunnels.NeededBores(becomes, how, whole.Length, how.Dug.Rule), how.Dug.Rule)
                : TunnelLaneChanges.Change(dug, needed);
            // Nothing dug: it gets no lay-bys nobody paid for either (#1763).
            if (how.Dug.Pinned && TunnelStrips.AsksOtherwise(becomes))
            {
                change.Keep = TunnelLaneChanges.Stays(change, UndergroundTunnels.NeededBores(becomes, how, whole.Length, TunnelDugRule.BeforeLoadingGauge));
            }

            TunnelSection after = change.After;
            bool grows = change.Grows;
            TunnelSection dugAll = TunnelForms.Dress(dug, form, DigClass.Soil), afterAll = TunnelForms.Dress(after, form, DigClass.Soil);
            plan.Dug = change.Keep;
            plan.Keeps = plan.Dug.Kept;

            // The equipment and safety works the rules ask for the whole tunnel with these lanes, at this segment's share.
            float water = 0f, depth = 0f, metres = 0f, grade = 0f, here = 0f;
            foreach (Entity e in whole.Segments)
            {
                float inside = Inside(em, e, out float wet, out float deep);
                metres += inside;
                water += inside * wet;
                depth += inside * deep;
                grade = math.max(grade, UndergroundTunnels.SteepestGrade(em.GetComponentData<RoadSegment>(e)));
                if (e == segment) here = inside;
            }

            metres = math.max(1f, metres);
            double share = math.saturate(here / metres);
            RoadTunnel then = how;
            then.Dug = plan.Dug;   // after works it is equipped by today's rules, at their price
            TunnelEquipment before = TunnelSafety.Equip(UndergroundTunnels.BriefOf(old, dugAll, how, metres, water, depth / metres, grade), rules);
            TunnelEquipment equipped = TunnelSafety.Equip(UndergroundTunnels.BriefOf(becomes, afterAll, then, metres, water, depth / metres, grade), rules);
            if (equipped.Problem != null && equipped.Problem != before.Problem)
            {
                plan.Problem = equipped.Problem;
                return plan;
            }

            long equipment = (long)Math.Round((equipped.CostCents - equipped.PortalsCents - (before.CostCents - before.PortalsCents)) * share);
            plan.EquipmentBy = (long)Math.Round((equipped.EquipmentCents - before.EquipmentCents) * share);
            plan.LoadBy = (float)((equipped.LoadKw - before.LoadKw) * share);

            // Its entrances: each as wide as the bores, at the price of what runs through it.
            long portals = 0;
            for (int end = 0; end < 2 && how.Stretch; end++)
            {
                bool atEnd = end == 1;
                if (!UndergroundTunnels.PortalAtEnd(em, segment, atEnd)) continue;
                TunnelPortalKind kind = atEnd ? how.PortalEnd : how.PortalStart;
                float hood = atEnd ? how.HoodEnd : how.HoodStart;
                if (!TunnelPortals.Allows(to, kind))
                {
                    plan.Problem = TunnelLaneChanges.Entrance;
                    return plan;
                }

                long more = TunnelEntranceWorks.PriceCents(rules, to, kind, hood, afterAll.TotalWidth) - TunnelEntranceWorks.PriceCents(rules, from, kind, hood, dugAll.TotalWidth);
                plan.PortalsBy += more;
                portals += Math.Max(0L, more);
            }

            equipment = Math.Max(0L, equipment);
            plan.Kind = TunnelLaneChanges.Kind(change, needed, equipment + portals);

            // The lines the tunnel carries keep their places: none loses its trench under a sidewalk, nor its room.
            plan.Problem = LinesLost(em, whole, segment, becomes, how, plan.Dug, rules);
            if (plan.Problem != null || plan.Kind != TunnelLaneChangeKind.Works) return plan;

            // Tunnel works.
            if (!how.Stretch) plan.Problem = OldTunnel;
            else if (how.UnderConstruction || whole.UnderConstruction) plan.Problem = Translations.Mark("The tunnel is still being built.");
            else if (grows) plan.Problem = WideningProblem(em, segment, becomes, how, form, dugAll, afterAll, whole, out plan.RelocateCents, out plan.Blocking);
            if (plan.Problem != null) return plan;

            plan.HalfOpen = HalfOpen(em, unit);
            plan.Widens = grows;
            if (context == TerraformContext.ScenarioEditor)
            {
                plan.RelocateCents = 0;
                return plan;
            }

            DigClass ground = GroundOf(em, segment);
            float length = em.GetComponentData<RoadSegment>(segment).Length;
            bool first = setUp ?? !WideningUnderWay(em, whole);
            plan.WidenCents = grows ? TunnelLaneChanges.WidenCents(how.Method, ground, dugAll, afterAll, length, first) : 0;
            plan.Widens = plan.WidenCents > 0;
            plan.EquipmentCents = equipment;
            plan.PortalsCents = portals;
            plan.Cents = plan.WidenCents + plan.EquipmentCents + plan.PortalsCents + plan.RelocateCents;
            // As every construction: at the game's construction speed.
            plan.Days = ConstructionSpeeds.Days(TunnelLaneChanges.Days(rules, how.Method, ground, grows, equipment > 0, length, plan.HalfOpen, first), GameSetup.Current.ConstructionSpeed);
            return plan;
        }

        /// <summary>
        /// Makes a tunnel's figures follow the lanes its segment just got, as <paramref name="plan"/> says
        /// (<see cref="PlanLanes"/>, made before the change): the bores kept as dug, the price of its equipment and
        /// entrances, its load, and the upkeep of the whole tunnel at once. Tunnel works close the tunnel for their
        /// days, half at a time where it can be; works already under way in it go on first and these follow
        /// (<see cref="RoadWorksSystem.StartAfter"/>): night works on its lines keep their nights, and the tunnel is
        /// closed all day for these works' own days only. Works that widen it are told apart from works that only fit
        /// it out (<see cref="RoadWorksKind.TunnelWidening"/>, <see cref="RoadWorksKind.TunnelRenewal"/>), so that a
        /// further piece widened meanwhile pays no set-up, and only then. Whether the tunnel is closed for them:
        /// then the road's own rebuild needs no works of its own. The caller paid, and commits the road network.
        /// </summary>
        public static bool ApplyLanes(EntityManager em, Entity segment, in TunnelLanePlan plan, TerraformContext context, TunnelRules rules = null)
        {
            if (!plan.InTunnel || plan.Problem != null || !em.Exists(segment) || !em.HasComponent<RoadTunnel>(segment)) return false;
            rules ??= TunnelRules.Current;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            how.Dug = plan.Dug;
            how.EquipmentCents = Math.Max(0L, how.EquipmentCents + plan.EquipmentBy);
            how.PortalsCents = Math.Max(0L, how.PortalsCents + plan.PortalsBy);
            how.LoadKw = math.max(0f, how.LoadKw + plan.LoadBy);
            em.SetComponentData(segment, how);

            Tunnel unit = UnitOf(em, segment);
            if (unit == null) return false;
            FollowLanes(em, unit, rules);
            if (!plan.Works || plan.Days <= 0) return false;
            RoadWorksSystem.Schedule(em, context, plan.Days, out _, out int days);
            if (days <= 0) return false;
            return RoadWorksSystem.StartAfter(em, unit.Segments, plan.Widens ? RoadWorksKind.TunnelWidening : RoadWorksKind.TunnelRenewal, days, plan.HalfOpen, context);
        }

        /// <summary>The upkeep of a tunnel's segments worked out again now, not at the month's end: its lanes changed.</summary>
        internal static void FollowLanes(EntityManager em, Tunnel t, TunnelRules rules)
        {
            if (t.UnderConstruction) return;
            long day = TunnelOperationsSession.LastDay == long.MinValue ? 0 : TunnelOperationsSession.LastDay;
            TunnelSection bores = BoresOf(t);
            float whole = (t.Whole ?? t).Length;
            double perBore = TunnelTraffic.PerBoreADay(KmPerDay(t), t.Length, bores.Bores);
            foreach (Entity e in t.Segments)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                float length = Inside(em, e, out float wet, out _);
                how.UpkeepPerYearCents = UpkeepOf(em, e, how, t.Use, bores, whole, length, wet, perBore, TunnelRunning.Of(em, e).Hot, day, rules);
                em.SetComponentData(e, how);
            }

            TunnelOperationsSession.UpkeepVersion++;
        }

        /// <summary>
        /// Whether works that widen a tunnel are under way in it: the method is set up already. Told by the works'
        /// kind, which a widening gives to whatever works it joins (<see cref="RoadWorksRules.Joined"/>): maintenance
        /// or line works under way do not hide it, and works that only fit the tunnel out are not taken for one.
        /// </summary>
        static bool WideningUnderWay(EntityManager em, Tunnel whole)
        {
            foreach (Entity e in whole.Segments)
            {
                if (em.HasComponent<RoadWorks>(e) && em.GetComponentData<RoadWorks>(e).Kind == RoadWorksKind.TunnelWidening) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether two cross-sections are the same for a tunnel: the same strips of the same widths going the same
        /// ways, the same class, wires and track. Paint, surfaces, speed limits and the lines under the road are not
        /// the tunnel's.
        /// </summary>
        static bool CarriesTheSame(CrossSection a, CrossSection b)
        {
            if (a.Lanes.Count != b.Lanes.Count || a.Class != b.Class || a.Overhead != b.Overhead || a.TrackGaugeMm != b.TrackGaugeMm) return false;
            if (RailSections.RailOf(a)?.Id != RailSections.RailOf(b)?.Id) return false;
            for (int i = 0; i < a.Lanes.Count; i++)
            {
                LaneSpec x = a.Lanes[i], y = b.Lanes[i];
                if (x.Type != y.Type || x.Direction != y.Direction || math.abs(x.Width - y.Width) > 0.005f) return false;
            }

            return true;
        }

        /// <summary>
        /// Why the lines a tunnel carries cannot stay with a segment's new lanes, or null: a gas main or a cable of the
        /// grid whose trench lies under a sidewalk that goes or gets too narrow (#1745; the player takes the line out
        /// first), or lines that may not lie beside what runs in it now.
        /// </summary>
        static string LinesLost(EntityManager em, Tunnel whole, Entity segment, CrossSection becomes, in RoadTunnel how, in TunnelDugBore dug, TunnelRules rules)
        {
            BoreLineSet carried = LinesBeingLaid(em, whole) | BoreLines.Of(becomes);
            foreach (Entity e in whole.Segments)
            {
                if (e != segment) carried |= BoreLines.Of(SegmentCrossSection.Read(em, e));
            }

            if (carried == BoreLineSet.None) return null;
            BoreLineSite before = LineSite(em, whole);
            RoadTunnel then = how;
            then.Dug = dug;
            BoreLineSite after = LineSiteWith(em, whole, segment, becomes, then);
            BoreLineSet lost = BoreLines.UnderSidewalk(carried, before, rules.Lines) & ~BoreLines.UnderSidewalk(carried, after, rules.Lines);
            if (BoreLines.SidewalksNeeded(lost) is string needed) return needed;
            return BoreLines.Refusal(carried, before, rules.Lines) == null ? BoreLines.Refusal(carried, after, rules.Lines) : null;
        }

        /// <summary>As <see cref="LineSite"/>, with one segment as it would be.</summary>
        static BoreLineSite LineSiteWith(EntityManager em, Tunnel whole, Entity segment, CrossSection becomes, in RoadTunnel then)
        {
            bool first = whole.Segments.Count > 0 && whole.Segments[0] == segment;
            // The tunnel is told by its first segment: so are its use and bores.
            var site = new BoreLineSite
            {
                Use = first ? UndergroundTunnels.UseOf(becomes) : whole.Use,
                Bores = first ? Bores(becomes, then, whole.Length) : BoresOf(whole),
            };
            float wide = float.MaxValue, narrow = float.MaxValue;
            foreach (Entity e in whole.Segments)
            {
                CrossSection section = e == segment ? becomes : SegmentCrossSection.Read(em, e);
                RoadTunnel how = e == segment ? then : em.GetComponentData<RoadTunnel>(e);
                BoreLineSite here = UndergroundTunnels.LineSite(section, how.Sidewalks, Bores(section, how, whole.Length));
                wide = Math.Min(wide, Math.Max(here.SidewalkLeft, here.SidewalkRight));
                narrow = Math.Min(narrow, Math.Min(here.SidewalkLeft, here.SidewalkRight));
            }

            if (whole.Segments.Count > 0) (site.SidewalkLeft, site.SidewalkRight) = (wide, narrow);
            return site;
        }

        /// <summary>
        /// Why a segment's bores cannot grow, or null: a tube in water, the chamber where tunnels meet below ground,
        /// a box shared with the line beside it, a hall dug at it, or something below the city in the way that cannot
        /// be moved. Utility lines in the way are moved, at <paramref name="relocateCents"/>;
        /// <paramref name="blocking"/> is what of the last stops it, and where.
        /// </summary>
        static string WideningProblem(EntityManager em, Entity segment, CrossSection becomes, in RoadTunnel how, TunnelForm form, in TunnelSection dug, in TunnelSection after,
            Tunnel whole, out long relocateCents, out List<InTheWay> blocking)
        {
            relocateCents = 0;
            blocking = null;
            if (TunnelSidewalkRules.WidenProblem(how.Method, form) is string built) return built;
            if (form == TunnelForm.SharedBox || em.HasComponent<SharedStructure>(segment)) return TunnelLaneChanges.SharedBox;
            if (UndergroundTunnels.IsRingBelow(em, segment)) return TunnelLaneChanges.AtJunction;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            if (MapSession.HasMap && (UndergroundTunnels.ChamberAt(em, s.Start, MapSession.Current).Exists || UndergroundTunnels.ChamberAt(em, s.End, MapSession.Current).Exists))
            {
                return TunnelLaneChanges.AtJunction;
            }

            foreach (Entity hall in TunnelHallEditor.All(em))
            {
                if (TunnelHallEditor.SegmentOf(em, hall) == segment) return TunnelLaneChanges.AtHall;
            }

            return UndergroundTunnels.WideningClash(em, segment, becomes, dug, after, whole.Segments, out relocateCents, out blocking);
        }

        /// <summary>
        /// A cross-section sent for a segment in a tunnel with the tunnel's lines left as they are (#1745): a line is
        /// laid through a standing tunnel, or taken out, from the tunnel's card, as works that close it, never with a
        /// rebuild of the road. Lines no tunnel line stands for are as sent. <paramref name="changed"/>: the section
        /// sent asked for other lines.
        /// </summary>
        public static CrossSection KeepLines(CrossSection old, CrossSection sent, out bool changed)
        {
            changed = false;
            if (old == null || sent == null || BoreLines.Of(old) == BoreLines.Of(sent)) return sent;
            changed = true;
            CrossSection kept = sent.Clone();
            kept.Modules.RemoveAll(m => BoreLines.LineOf(m) != null);
            float half = kept.HalfWidth;
            foreach (UndergroundModule m in old.Modules)
            {
                if (BoreLines.LineOf(m) == null) continue;
                // Under the road still, where it got narrower.
                kept.Modules.Add(new UndergroundModule(m.Kind, m.Rating, math.clamp(m.Offset, -half, half), m.Depth));
            }

            return kept;
        }

        /// <summary>
        /// Why a pipe or cable cannot be laid under, or taken out of, a segment with the utility tools, or null: in a
        /// tunnel that is works which close it, ordered on the tunnel's card (#1745, #1758).
        /// </summary>
        public static string LineToolRefusal(EntityManager em, Entity segment, in UndergroundModule module) =>
            segment != Entity.Null && UndergroundTunnels.IsInTunnel(em, segment) && BoreLines.LineOf(module) != null ? TunnelLaneChanges.LinesOnCard : null;
    }
}
