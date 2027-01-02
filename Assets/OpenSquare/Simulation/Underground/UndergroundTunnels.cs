using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// Road tunnels: which parts of a tunnelled road run below ground, their
    /// clearance envelopes, and what digging them means (method, price, time,
    /// clashes with what is already there). The road editor plans and builds
    /// with it; the underground view draws its envelopes. Main thread only.
    /// </summary>
    public static partial class UndergroundTunnels
    {
        /// <summary>What the tunnels of a planned road would take.</summary>
        public struct Result
        {
            /// <summary>Metres of road in tunnel.</summary>
            public double Length;

            /// <summary>Price in euros: digging plus moving utility lines out of the way (0 in the scenario editor).</summary>
            public double Cost;

            /// <summary>Of <see cref="Cost"/>, the utility lines moved.</summary>
            public double RelocateCost;

            /// <summary>Days of works, the longest tunnel of the road.</summary>
            public int Days;

            /// <summary>The method used for the longest tunnel (the chosen one, or the recommended one).</summary>
            public DigMethod? Method;

            /// <summary>The ground most of the tunnel runs through.</summary>
            public DigClass Ground;

            /// <summary>Metres of tunnel below the water table.</summary>
            public double Wet;

            /// <summary>Why the tunnels cannot be dug, in English (translated when shown), or null.</summary>
            public string Problem;

            /// <summary>The first existing work it runs into that cannot be moved, when that is the problem.</summary>
            public UndergroundKind? BlockedBy;

            /// <summary>Everything in the way that cannot be moved, and where the tunnels meet it, to mark on the map (#2006); null when nothing is.</summary>
            public List<InTheWay> Blocking;

            /// <summary>Metres deeper that would clear what blocks it (NaN when none).</summary>
            public float Deeper;

            /// <summary>Metres of tunnel under open water (river, lake, sea).</summary>
            public double UnderWater;

            /// <summary>
            /// Where it runs under open water (issue #1267): the least ground between the bed and the tunnel's
            /// top, and the deepest water over it, metres. Meaningless while <see cref="UnderWater"/> is 0.
            /// </summary>
            public float CoverUnderWater, WaterDepth;

            /// <summary>The bores of the longest tunnel.</summary>
            public TunnelSection Section;

            /// <summary>Equipment of all the road's tunnels, summed.</summary>
            public int JetFanPairs, VentilationShafts, CrossPassages, ExitShafts, LayBys, Portals;
            public double EscapeGallery;

            /// <summary>
            /// Of <see cref="Cost"/>, the fit-out and safety works. Known also where nothing is charged and the cost is 0 (the scenario editor, a city import):
            /// upkeep, renewals and a later change of an entrance go by it.
            /// </summary>
            public double EquipmentCost;

            /// <summary>Of <see cref="EquipmentCost"/>, the entrances with their hoods (#1679); their kind and each hood's length, of the longest tunnel.</summary>
            public double PortalsCost;
            public TunnelPortalKind Portal;
            public float HoodLength;

            /// <summary>The entrance and hood at each end of the longest tunnel (#1679), Auto and 0 where it goes on underground.</summary>
            public TunnelPortalKind PortalStart, PortalEnd;
            public float HoodStart, HoodEnd;

            /// <summary>How the line comes to the mouth at each end of the longest tunnel (#1763); Auto where it does not open. And the metres of all tunnels that stand out of a hillside.</summary>
            public MouthApproach ApproachStart, ApproachEnd;
            public float BuiltOut;

            /// <summary>What the slowest entrance holds trains to and the hood it lacks, km/h and metres (#1679); 0 where none slows them.</summary>
            public float SlowKmh, NeedsHood;

            /// <summary>The form, mooring and extra equipment of the longest tunnel (#1679), as built.</summary>
            public TunnelForm Form;
            public TunnelMooring Mooring;
            public TunnelFittings Fittings;

            /// <summary>Whether the longest tunnel keeps the road's sidewalks (#1744), as built.</summary>
            public TunnelSidewalks Sidewalks;

            /// <summary>
            /// How the overhead line is fixed in the longest tunnel (#1757), as built, and what that holds the line's
            /// trains to inside, km/h: 0 where the line is no faster than it allows.
            /// </summary>
            public TunnelOverhead Overhead;
            public float OverheadLimitKmh;

            /// <summary>Metres of service bore of all the road's tunnels, and metres afloat.</summary>
            public double ServiceBore, Afloat;

            /// <summary>Electric load while open (kW) and upkeep a year (euros) of all the road's tunnels.</summary>
            public double LoadKw, UpkeepPerYear;

            /// <summary>Lowest speed limit inside, km/h (0 when no tunnel).</summary>
            public int SpeedLimitKmh;

            /// <summary>Junctions below ground it makes with tunnels already built, each enclosed by a chamber (#1153), priced in <see cref="Cost"/>.</summary>
            public int Chambers;

            public static Result operator +(Result a, Result b)
            {
                bool bLonger = b.Length > a.Length;
                return new Result
                {
                    Length = a.Length + b.Length,
                    Cost = a.Cost + b.Cost,
                    RelocateCost = a.RelocateCost + b.RelocateCost,
                    Days = math.max(a.Days, b.Days),
                    Method = bLonger ? b.Method : a.Method,
                    Ground = bLonger ? b.Ground : a.Ground,
                    Wet = a.Wet + b.Wet,
                    Problem = a.Problem ?? b.Problem,
                    BlockedBy = a.Problem != null ? a.BlockedBy : b.BlockedBy,
                    Deeper = a.Problem != null ? a.Deeper : b.Deeper,
                    Blocking = Both(a.Blocking, b.Blocking),
                    UnderWater = a.UnderWater + b.UnderWater,
                    CoverUnderWater = a.UnderWater <= 0.0 ? b.CoverUnderWater : b.UnderWater <= 0.0 ? a.CoverUnderWater : math.min(a.CoverUnderWater, b.CoverUnderWater),
                    WaterDepth = math.max(a.UnderWater > 0.0 ? a.WaterDepth : 0f, b.UnderWater > 0.0 ? b.WaterDepth : 0f),
                    Section = bLonger ? b.Section : a.Section,
                    JetFanPairs = a.JetFanPairs + b.JetFanPairs,
                    VentilationShafts = a.VentilationShafts + b.VentilationShafts,
                    CrossPassages = a.CrossPassages + b.CrossPassages,
                    ExitShafts = a.ExitShafts + b.ExitShafts,
                    LayBys = a.LayBys + b.LayBys,
                    Portals = a.Portals + b.Portals,
                    EscapeGallery = a.EscapeGallery + b.EscapeGallery,
                    EquipmentCost = a.EquipmentCost + b.EquipmentCost,
                    PortalsCost = a.PortalsCost + b.PortalsCost,
                    Portal = bLonger ? b.Portal : a.Portal,
                    HoodLength = bLonger ? b.HoodLength : a.HoodLength,
                    PortalStart = bLonger ? b.PortalStart : a.PortalStart,
                    PortalEnd = bLonger ? b.PortalEnd : a.PortalEnd,
                    HoodStart = bLonger ? b.HoodStart : a.HoodStart,
                    HoodEnd = bLonger ? b.HoodEnd : a.HoodEnd,
                    ApproachStart = bLonger ? b.ApproachStart : a.ApproachStart,
                    ApproachEnd = bLonger ? b.ApproachEnd : a.ApproachEnd,
                    BuiltOut = a.BuiltOut + b.BuiltOut,
                    SlowKmh = a.SlowKmh <= 0f ? b.SlowKmh : b.SlowKmh <= 0f ? a.SlowKmh : math.min(a.SlowKmh, b.SlowKmh),
                    NeedsHood = math.max(a.NeedsHood, b.NeedsHood),
                    Form = bLonger ? b.Form : a.Form,
                    Mooring = bLonger ? b.Mooring : a.Mooring,
                    Fittings = bLonger ? b.Fittings : a.Fittings,
                    Sidewalks = bLonger ? b.Sidewalks : a.Sidewalks,
                    Overhead = bLonger ? b.Overhead : a.Overhead,
                    OverheadLimitKmh = a.OverheadLimitKmh <= 0f ? b.OverheadLimitKmh : b.OverheadLimitKmh <= 0f ? a.OverheadLimitKmh : math.min(a.OverheadLimitKmh, b.OverheadLimitKmh),
                    ServiceBore = a.ServiceBore + b.ServiceBore,
                    Afloat = a.Afloat + b.Afloat,
                    LoadKw = a.LoadKw + b.LoadKw,
                    UpkeepPerYear = a.UpkeepPerYear + b.UpkeepPerYear,
                    SpeedLimitKmh = a.SpeedLimitKmh == 0 ? b.SpeedLimitKmh : b.SpeedLimitKmh == 0 ? a.SpeedLimitKmh : math.min(a.SpeedLimitKmh, b.SpeedLimitKmh),
                    Chambers = a.Chambers + b.Chambers,
                };
            }

            static List<InTheWay> Both(List<InTheWay> a, List<InTheWay> b)
            {
                if (a == null || b == null) return a ?? b;
                var both = new List<InTheWay>(a);
                both.AddRange(b);
                return both;
            }
        }

        /// <summary>Outside width of a tunnel for a road <paramref name="halfWidth"/> wide each side.</summary>
        public static float Width(float halfWidth) => halfWidth * 2f + RoadEngineering.TunnelWall * 2f;

        /// <summary>Outside height of a tunnel for a road of this class: floor slab, clear height, roof.</summary>
        public static float Height(RoadClass roadClass) => RoadEngineering.TunnelFloor + RoadEngineering.MinClearance(roadClass) + RoadEngineering.TunnelRoof;

        /// <summary>Height of a tunnel's centre above the road surface.</summary>
        static float CentreAbove(RoadClass roadClass) => Height(roadClass) * 0.5f - RoadEngineering.TunnelFloor;

        /// <summary>
        /// How far below the ground (the bed under water) a tunnelled road or
        /// railway of this section runs in its tunnel; shallower, it runs in a
        /// cutting (#1096). The top of the box its tunnel would be dug as from the
        /// surface, sized for what runs in it (a railway's overhead line, a road's
        /// clear height and wires), plus <see cref="RoadEngineering.TunnelMinCover"/>
        /// over it: where the planner (<see cref="DigPlanner"/>) finds every
        /// method's works in the ground. One bore or twin bores, whichever is
        /// taller, so the depth does not hang on the layout; jet fans, which hang
        /// further in, do not count. A road asked for as two decks (#1679) needs
        /// the depth of their taller box, and a railway whose overhead line is
        /// fixed with a design (#1757) the depth of the bore dug for it, one for car shuttles (<paramref name="wide"/>)
        /// that of its taller bore. <paramref name="rule"/>: the rules a tunnel from an older save was dug by (#1763).
        /// </summary>
        public static float TunnelFrom(CrossSection section, TunnelForm form = TunnelForm.Auto, TunnelOverhead overhead = TunnelOverhead.Unchosen,
            bool wide = false, TunnelDugRule rule = TunnelDugRule.Today) =>
            TunnelFrom(section, form, overhead, UseOf(section) == TunnelUse.FootCycle ? TunnelLineProfiles.PathCover : RoadEngineering.TunnelMinCover, wide, rule);   // an underpass lies right under the street (#1679)

        /// <summary>The same for a new tunnel as it is asked for.</summary>
        public static float TunnelFrom(CrossSection section, in TunnelWish wish) => TunnelFrom(section, wish.Form, OverheadOf(section, wish), WideOf(section, wish));

        /// <summary>The same for a tunnel as it was built.</summary>
        public static float TunnelFrom(CrossSection section, in RoadTunnel how) => TunnelFrom(section, how.Form, how.OverheadBore, WideOf(section, how.Fittings), how.Dug.Rule);

        /// <summary>
        /// The same for a box dug right under a street (#1763), with only <see cref="TunnelRules.UnderpassCover"/> of ground
        /// over it: the street stands on its roof.
        /// </summary>
        public static float StreetRoofFrom(CrossSection section, in TunnelWish wish) =>
            TunnelFrom(section, wish.Form, OverheadOf(section, wish), math.min(TunnelRules.Current.UnderpassCover, RoadEngineering.TunnelMinCover), WideOf(section, wish), TunnelDugRule.Today);

        /// <summary>Whether a tunnel asked for so may be a box with the street on its roof: dug from above, on one deck.</summary>
        public static bool MayHaveStreetRoof(CrossSection section, DigMethod? dig, TunnelForm form) =>
            (dig == null || dig == DigMethod.CutAndCover) && (form == TunnelForm.Auto || form == TunnelForm.Plain);

        /// <summary>How steep a line of this section may be in a tunnel and on its ramps (#1763); by the <paramref name="rule"/> of then for a tunnel from an older save.</summary>
        public static GradeLimits GradesOf(CrossSection section, TunnelDugRule rule = TunnelDugRule.Today)
        {
            // Two decks from an older save come down as they were built: as steep as any road tunnel might be then.
            if (rule != TunnelDugRule.Today && UseOf(section) == TunnelUse.Road) return new GradeLimits(TunnelRules.Current.RoadMaxGrade);
            float line = RoadNetworkEditor.LineGrade(section);
            return section.IsStairs ? new GradeLimits(line)   // steps inside as outside
                : TunnelGrades.For(UseOf(section), line, null, RailSections.RailOf(section)?.RubberTyred ?? false);
        }

        static float TunnelFrom(CrossSection section, TunnelForm form, TunnelOverhead overhead, float cover, bool wide, TunnelDugRule rule)
        {
            RoadTunnelNeeds needs = NeedsOf(section, rule: rule);
            if (HasDecks(section, needs, form))
            {
                return TunnelDesigner.TunnelFrom(RoadEngineering.TunnelMinCover, (shape, ground) => TunnelProfiles.DoubleDeck(needs, shape));
            }

            return TunnelDesigner.TunnelFrom(cover,
                (shape, ground) => Bores(section, needs, shape, TunnelLayout.SingleBore, 0f, ground, overhead: overhead, rule: rule, wide: wide),
                (shape, ground) => Bores(section, needs, shape, TunnelLayout.TwinBore, 0f, ground, overhead: overhead, rule: rule, wide: wide));
        }

        /// <summary>
        /// <see cref="TunnelFrom(CrossSection)"/> for a built segment: none
        /// (positive infinity) unless it is tunnelled, none at all (negative
        /// infinity: in the tunnel end to end) for a tunnel stretch, as
        /// <see cref="InTunnel(EntityManager, Entity, TerrainMap, float3[])"/>
        /// has it. For <see cref="RoadSegment.InTunnelAt"/>.
        /// </summary>
        public static float TunnelFrom(EntityManager em, Entity segment)
        {
            if (!IsTunnel(em, segment))
            {
                return float.PositiveInfinity;
            }

            return IsStretch(em, segment) ? float.NegativeInfinity : TunnelFrom(SegmentCrossSection.Read(em, segment), rule: RuleOf(em, segment));
        }

        /// <summary>
        /// Depth from which nothing on the ground over a built segment is in its way (#1763): as <see cref="TunnelFrom(EntityManager, Entity)"/>,
        /// but a stretch with a mouth straight in a hillside stands out of the ground there, and what is on the ground would be in its bore.
        /// </summary>
        public static float ClearFrom(EntityManager em, Entity segment)
        {
            float from = TunnelFrom(em, segment);
            if (!float.IsNegativeInfinity(from)) return from;
            TunnelRunning running = TunnelRunning.Of(em, segment);
            return running.ApproachStart == MouthApproach.Straight || running.ApproachEnd == MouthApproach.Straight ? TunnelFrom(SegmentCrossSection.Read(em, segment), em.GetComponentData<RoadTunnel>(segment)) : from;
        }

        /// <summary>The rules a built segment's tunnel was dug by (<see cref="TunnelDugBore.Rule"/>).</summary>
        static TunnelDugRule RuleOf(EntityManager em, Entity segment) => em.HasComponent<RoadTunnel>(segment) ? em.GetComponentData<RoadTunnel>(segment).Dug.Rule : TunnelDugRule.Today;

        /// <summary>How far a floating tunnel's top is above its road or rails (#1679), the taller of one bore and twin bores, with room for fans and for the overhead line it is dug for.</summary>
        public static float FloatTop(CrossSection section, bool wide = false, TunnelOverhead overhead = TunnelOverhead.Unchosen)
        {
            RoadTunnelNeeds needs = NeedsOf(section);
            needs.JetFans = true;
            return math.max(TunnelDesigner.ShapeOf(Bores(section, needs, TunnelShape.Circular, TunnelLayout.SingleBore, 0f, DigClass.Soil, overhead: overhead, wide: wide)).Top,
                TunnelDesigner.ShapeOf(Bores(section, needs, TunnelShape.Circular, TunnelLayout.TwinBore, 0f, DigClass.Soil, overhead: overhead, wide: wide)).Top);
        }

        /// <summary>
        /// Which profile points of a tunnelled road or railway are in a tunnel: at least <see cref="TunnelFrom(CrossSection, TunnelForm)"/>
        /// under the ground, or for a floating one (#1679) under water with ships' depth over it. <paramref name="depth"/>, when
        /// over 0, is the depth to count from instead (<see cref="StreetRoofFrom"/>).
        /// </summary>
        public static bool[] InTunnel(TerrainMap map, float3[] profile, CrossSection section, DigMethod? dig = null, TunnelForm form = TunnelForm.Auto,
            TunnelOverhead overhead = TunnelOverhead.Unchosen, bool wide = false, TunnelDugRule rule = TunnelDugRule.Today, float depth = 0f)
        {
            var result = new bool[profile.Length];
            if (map == null)
            {
                return result;
            }

            float from = depth > 0f ? depth : TunnelFrom(section, form, overhead, wide, rule);
            bool floats = dig == DigMethod.Floating;
            float under = floats ? FloatTop(section, wide, overhead) + TunnelRules.Current.FloatingShipDepth : 0f;
            for (int k = 0; k < profile.Length; k++)
            {
                result[k] = map.HeightAt(profile[k].xz) - profile[k].y >= from
                    || (floats && map.IsWater(profile[k].xz) && map.WaterSurfaceAt(profile[k].xz) - profile[k].y >= under - 1e-3f);
            }

            return result;
        }

        /// <summary>Runs of consecutive tunnel points, as first and last profile index.</summary>
        public static List<(int first, int last)> Runs(bool[] inTunnel)
        {
            var runs = new List<(int, int)>();
            int start = -1;
            for (int k = 0; k <= inTunnel.Length; k++)
            {
                bool on = k < inTunnel.Length && inTunnel[k];
                if (on && start < 0) start = k;
                if (!on && start >= 0)
                {
                    if (k - 1 > start) runs.Add((start, k - 1));
                    start = -1;
                }
            }

            return runs;
        }

        /// <summary>The envelope of one straight piece of road tunnel, the road surface at a and b.</summary>
        public static UndergroundVolume Volume(UndergroundOwner owner, float3 a, float3 b, float halfWidth, RoadClass roadClass)
        {
            float up = CentreAbove(roadClass);
            return new UndergroundVolume(owner, new Vector3(a.x, a.y + up, a.z), new Vector3(b.x, b.y + up, b.z),
                Width(halfWidth) * 0.5f, Height(roadClass) * 0.5f);
        }

        /// <summary>
        /// The envelopes of one straight piece of a tunnel with these bores, the
        /// road surface at a and b: one per bore (owner detail = bore number), a
        /// box with a cell per direction counted as one, and the service bore
        /// (#1679, owner detail <see cref="ServiceDetail"/>).
        /// </summary>
        public static void Volumes(UndergroundOwner owner, float3 a, float3 b, in TunnelSection section, List<UndergroundVolume> into)
        {
            float2 along = b.xz - a.xz;
            float2 side = math.lengthsq(along) > 1e-6f ? math.normalize(new float2(along.y, -along.x)) : new float2(1f, 0f);
            if (section.HasService)
            {
                float2 o = side * section.ServiceOffset;
                into.Add(new UndergroundVolume(new UndergroundOwner(owner.Kind, owner.Id, ServiceDetail),
                    new Vector3(a.x + o.x, a.y + section.ServiceCentreAbove, a.z + o.y), new Vector3(b.x + o.x, b.y + section.ServiceCentreAbove, b.z + o.y),
                    section.ServiceOuter * 0.5f, section.ServiceOuter * 0.5f));
            }

            if (section.Shape == TunnelShape.Box || section.Bores <= 1)
            {
                float w = section.Shape == TunnelShape.Box ? section.TotalWidth : section.OuterWidth;
                float2 o = section.Shape == TunnelShape.Box ? side * ((section.LeftFace + section.RightFace) * 0.5f) : float2.zero;   // a shared box reaches further to one side
                into.Add(new UndergroundVolume(owner, new Vector3(a.x + o.x, a.y + section.CentreAbove, a.z + o.y),
                    new Vector3(b.x + o.x, b.y + section.CentreAbove, b.z + o.y), w * 0.5f, section.OuterHeight * 0.5f));
                return;
            }

            for (int bore = 0; bore < section.Bores; bore++)
            {
                float2 o = side * section.BoreOffset(bore);
                into.Add(new UndergroundVolume(new UndergroundOwner(owner.Kind, owner.Id, bore + 1),
                    new Vector3(a.x + o.x, a.y + section.CentreAbove, a.z + o.y), new Vector3(b.x + o.x, b.y + section.CentreAbove, b.z + o.y),
                    section.OuterWidth * 0.5f, section.OuterHeight * 0.5f));
            }
        }

        /// <summary>The owner detail of a service bore's volumes (#1679): after the running bores' numbers, before the works'.</summary>
        public const int ServiceDetail = 9;

        /// <summary>
        /// What runs in a road's tunnel: its traffic lanes, which way, the clearance of its class, and how wide all it
        /// carries inside is (<see cref="TunnelStrips"/>): the bore is dug and priced for every strip in it. With
        /// <paramref name="sidewalks"/> the road's sidewalks too, where its tunnel can keep them (#1744), and the
        /// strips between them and the lanes. <paramref name="lanesOnly"/>: the traffic lanes alone, to tell what
        /// the other strips add. <paramref name="rule"/>: the rules of then for a tunnel that stays as it was dug
        /// (<see cref="TunnelStrips.Before"/>, <see cref="TunnelStrips.IsOneWay"/>).
        /// </summary>
        public static RoadTunnelNeeds NeedsOf(CrossSection section, bool sidewalks = false, bool lanesOnly = false, TunnelDugRule rule = TunnelDugRule.Today)
        {
            bool walks = sidewalks && HasSidewalks(section);
            TunnelCarried carried = lanesOnly ? default : rule == TunnelDugRule.BeforeStrips ? TunnelStrips.Before(section, walks) : TunnelStrips.Of(section, walks);
            int lanes = 0;
            float width = 0f;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Driving || lane.Type == LaneType.Bus || lane.Type == LaneType.LightRail)
                {
                    lanes++;
                    width += lane.Width;
                }
            }

            return new RoadTunnelNeeds
            {
                Lanes = math.max(1, lanes),
                OneWay = IsOneWay(section, rule),
                Divided = !IsOneWay(section, rule) && lanes >= 2 && (lanes >= 4 || section.Has(LaneType.Median)),
                LaneWidth = lanes > 0 ? width / lanes : 3.5f,
                WalkLeft = carried.Left,
                WalkRight = carried.Right,
                Carried = carried.Width,
                CarriedEachWay = carried.EachWay,
                // Trolleybus wires and tram contact wire hang from the roof: room for the wire and its hangers (#34).
                Clearance = TunnelProfiles.WiredClearance(RoadEngineering.MinClearance(section.Class),
                    (section.Overhead & OverheadWires.Trolleybus) != 0, (section.Overhead & OverheadWires.TramCatenary) != 0),
            };
        }

        /// <summary>Whether all that runs in a road's tunnel runs one way (<see cref="TunnelStrips.IsOneWay"/>).</summary>
        public static bool IsOneWay(CrossSection section, TunnelDugRule rule = TunnelDugRule.Today) => TunnelStrips.IsOneWay(section, rule);

        /// <summary>
        /// Whether a new railway tunnel is dug for car shuttles and rolling roads (#1763): asked for, on a line that can have them.
        /// </summary>
        public static bool WideOf(CrossSection section, in TunnelWish wish) => WideOf(section, wish.Fittings);

        static bool WideOf(CrossSection section, TunnelFittings fittings) => (fittings & TunnelFittings.WideShuttles) != 0 && IsRailway(section)
            && RailSections.RailOf(section) is RailCrossSection rail && TunnelProfiles.TakesWideShuttles(rail.Kind);

        /// <summary>Whether a tunnel of this road can keep sidewalks (#1744): a road, a bus road or a tram street that has them.</summary>
        public static bool HasSidewalks(CrossSection section) => section != null && !IsRailway(section) && TunnelSidewalkRules.Applies(section, UseOf(section));

        /// <summary>
        /// A tunnel as a place for utility lines (#1745): what runs in it, its bores, and its sidewalks where it is a
        /// road's tunnel dug wider for them (#1744), under which a gas main or a cable of the grid may lie.
        /// </summary>
        public static BoreLineSite LineSite(CrossSection section, TunnelSidewalks sidewalks, in TunnelSection bores)
        {
            var site = new BoreLineSite { Use = UseOf(section), Bores = bores };
            if (TunnelSidewalkRules.Sized(sidewalks) && bores.Decks < 2 && HasSidewalks(section))
            {
                TunnelSidewalkRules.Widths(section, out site.SidewalkLeft, out site.SidewalkRight);
            }

            return site;
        }

        /// <summary>
        /// What the lines of a road cost more in so many metres of its tunnel for lying under a sidewalk there, cents
        /// (#1745, <see cref="BoreLines.SidewalkExtraCents"/>): a gas main's filled trench and leak detection.
        /// </summary>
        public static long LinesUnderSidewalkExtraCents(CrossSection section, TunnelSidewalks sidewalks, in TunnelSection bores, double length)
        {
            BoreLineSet lines = BoreLines.Of(section);
            if (lines == BoreLineSet.None || length <= 0.0) return 0;
            long extra = 0;
            foreach (BoreLine line in BoreLines.In(BoreLines.UnderSidewalk(lines, LineSite(section, sidewalks, bores))))
            {
                extra += BoreLines.SidewalkExtraCents(section, line, length);
            }

            return extra;
        }

        /// <summary>Whether a built tunnel segment has no sidewalks, so the road's own are closed through it (#1744).</summary>
        public static bool SidewalksClosed(EntityManager em, Entity segment, CrossSection section) =>
            em.HasComponent<RoadTunnel>(segment) && !TunnelSidewalkRules.Walked(em.GetComponentData<RoadTunnel>(segment).Sidewalks) && HasSidewalks(section);

        /// <summary>
        /// The bores of a road's or railway's tunnel dug with a method, laid out as asked, for its length and ground;
        /// with <paramref name="sidewalks"/> wide enough for the road's sidewalks (#1744), and a railway's tall enough
        /// for the design its overhead line is fixed with (#1757), or for car shuttles (<paramref name="wide"/>, #1763).
        /// </summary>
        public static TunnelSection SectionOf(CrossSection section, DigMethod method, TunnelLayout layout, float length, DigClass ground,
            TunnelForm form = TunnelForm.Plain, bool sidewalks = false, TunnelOverhead overhead = TunnelOverhead.Unchosen, TunnelDugRule rule = TunnelDugRule.Today, bool wide = false)
        {
            RoadTunnelNeeds needs = NeedsOf(section, sidewalks, rule: rule);
            needs.JetFans = HasFans(section, length);
            form = TunnelForms.Built(form);
            return TunnelForms.Dress(Bores(section, needs, TunnelForms.ShapeOf(method, form), layout, length, ground, form, overhead, rule, wide), form, ground);
        }

        /// <summary>
        /// The bores a road's traffic lanes alone would have, with the walkways the rules ask for: what the bores
        /// are wider than this, for the other strips they carry and the sidewalks, adds to their upkeep (#1744).
        /// <paramref name="rule"/>: the rules the bores compared with it were dug by.
        /// </summary>
        public static TunnelSection LanesOnly(CrossSection section, DigMethod method, TunnelLayout layout, float length, DigClass ground, TunnelForm form = TunnelForm.Plain,
            TunnelDugRule rule = TunnelDugRule.Today)
        {
            RoadTunnelNeeds needs = NeedsOf(section, lanesOnly: true, rule: rule);
            needs.JetFans = HasFans(section, length);
            form = TunnelForms.Built(form);
            return TunnelForms.Dress(Bores(section, needs, TunnelForms.ShapeOf(method, form), layout, length, ground, form), form, ground);
        }

        /// <summary>
        /// How a new tunnel of this section fixes its overhead line (#1757): as the player asks where the line can
        /// have that, else as the game picks; <see cref="TunnelOverhead.Unchosen"/> for a line without wires.
        /// </summary>
        public static TunnelOverhead OverheadOf(CrossSection section, in TunnelWish wish) =>
            TunnelOverheads.Built(wish.Overhead, TunnelOverheads.Line(section));

        /// <summary>
        /// What the overhead line of a built tunnel segment holds its trains to, km/h (#1757): 0 where the line is no
        /// faster than its design allows, and in a tunnel without a choice (an older save's), whose trains keep their speed.
        /// </summary>
        public static float OverheadLimitKmh(EntityManager em, Entity segment, CrossSection section)
        {
            if (section == null || !em.HasComponent<RoadTunnel>(segment)) return 0f;
            TunnelOverhead fitted = em.GetComponentData<RoadTunnel>(segment).Overhead;
            if (fitted == TunnelOverhead.Unchosen) return 0f;
            OverheadLine line = TunnelOverheads.Line(section);
            return line.Wired ? TunnelOverheads.Slows(fitted, line.Kmh) : 0f;
        }

        /// <summary>
        /// A built tunnel segment's section as its trains run through it (#1757): a railway signed at what its overhead
        /// line allows, a street's tram tracks signed at that. The same section where nothing slows them.
        /// </summary>
        public static CrossSection WithOverheadLimit(EntityManager em, Entity segment, CrossSection section)
        {
            float kmh = OverheadLimitKmh(em, segment, section);
            if (!(kmh > 0f)) return section;
            float limit = kmh / 3.6f;
            if (IsRailway(section)) return limit < section.SpeedLimit ? section.WithSpeedLimit(limit) : section;
            CrossSection copy = null;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type != LaneType.LightRail || section.LaneSpeedLimit(i) <= limit) continue;
                copy ??= section.Clone();
                copy.SetLaneSpeedLimit(i, limit);
            }

            return copy ?? section;
        }

        /// <summary>Whether a tunnel of this section is a road's, a bus road's or a tram street's, whose bores go round its strips (#1744): not a railway's nor a path's.</summary>
        public static bool CarriesStrips(CrossSection section) => section != null && !IsRailway(section) && UseOf(section) != TunnelUse.FootCycle;

        /// <summary>
        /// The bores of a built segment (#1679): its method, layout and form, and in a shared box the wall it has
        /// in common with the line beside it (<see cref="SharedStructure"/>).
        /// </summary>
        public static TunnelSection SectionOf(EntityManager em, Entity segment, CrossSection cross, in RoadTunnel how, float length)
        {
            TunnelSection bores = SectionOf(cross, how, length);
            if (how.Form != TunnelForm.SharedBox || bores.Shape != TunnelShape.Box)
            {
                return bores;
            }

            if (em.HasComponent<SharedStructure>(segment))
            {
                SharedStructure share = em.GetComponentData<SharedStructure>(segment);
                if (share.Host != Entity.Null && em.Exists(share.Host) && em.HasComponent<RoadTunnel>(share.Host))
                {
                    bores = TunnelProfiles.Shared(bores, Neighbour(em, share.Host, length), -share.Offset);
                }

                return bores;
            }

            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>(), ComponentType.ReadOnly<RoadTunnel>());
            using Unity.Collections.NativeArray<Entity> decks = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity deck in decks)   // one on each side at most, so the order does not matter
            {
                SharedStructure share = em.GetComponentData<SharedStructure>(deck);
                if (share.Host == segment)
                {
                    bores = TunnelProfiles.Shared(bores, Neighbour(em, deck, length), share.Offset);
                }
            }

            return bores;
        }

        /// <summary>The bores of a segment as built, in a tunnel of a length: its method, layout and form, and room for its sidewalks where it keeps them (#1744).</summary>
        public static TunnelSection SectionOf(CrossSection section, in RoadTunnel how, float length) => how.Dug.Kept
            // Dug for more than its lanes need now (#1758): the bores stay as dug, and a form adds to them as it did.
            ? TunnelForms.Dress(DugBores(section, how, length), TunnelForms.Built(how.Form), DigClass.Soil)
            // From an older save (#1744, #1763): as it was dug, by the rules of then.
            : SectionOf(section, how.Method, how.Layout, length, DigClass.Soil, how.Form, TunnelSidewalkRules.Sized(how.Sidewalks), how.OverheadBore, how.Dug.Rule,
                WideOf(section, how.Fittings));

        /// <summary>The cells of the other line in a shared box, without their own neighbour.</summary>
        static TunnelSection Neighbour(EntityManager em, Entity segment, float length)
        {
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            CrossSection section = SegmentCrossSection.Read(em, segment);
            return SectionOf(section, how.Method, how.Layout, length, DigClass.Soil, sidewalks: TunnelSidewalkRules.Sized(how.Sidewalks),
                overhead: how.OverheadBore, rule: how.Dug.Rule, wide: WideOf(section, how.Fittings));
        }

        /// <summary>Whether jet fans hang from the roof: long tunnels with exhaust in them, not a tram's or a path's (#1679).</summary>
        static bool HasFans(CrossSection section, float length) =>
            length >= TunnelRules.Current.MechanicalVentilationFrom && TunnelRules.Current.For(UseOf(section)).JetFans;

        /// <summary>
        /// How far under a road or railway a new tunnel of this section must pass, its surface below the
        /// other's: its clear height, roof and floor; a path's box right under the street (#1679), and a low one such as a
        /// small metro's too (#1763).
        /// </summary>
        public static float PassesUnder(CrossSection section) => UseOf(section) == TunnelUse.FootCycle
            ? TunnelFrom(section) - 0.3f   // the crossed surface may lie a little over or under the ground read beside it
            : math.min(RoadEngineering.MinClearance(section.Class) + RoadEngineering.TunnelRoof + RoadEngineering.TunnelFloor, StreetRoofFrom(section, default) - 0.3f);

        /// <summary>Whether a section is a railway (its tunnels sized for trains, not road traffic).</summary>
        internal static bool IsRailway(CrossSection section) => section.Network == TrackNetwork.Rail;

        /// <summary>What runs in a tunnel of this section, whose rules it follows (#1679): its kind of railway, tram track alone, buses alone, or a road.</summary>
        public static TunnelUse UseOf(CrossSection section)
        {
            if (IsRailway(section))
            {
                RailCrossSection rail = RailSections.RailOf(section);
                return rail != null ? TunnelUses.Of(rail.Kind) : TunnelUse.MainLine;
            }

            bool cars = false, buses = false, trams = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                cars |= lane.Type == LaneType.Driving;
                buses |= lane.Type == LaneType.Bus;
                trams |= lane.Type == LaneType.LightRail;
            }

            return cars ? TunnelUse.Road : buses ? TunnelUse.BusRoad : trams ? TunnelUse.Tram : section.Class == RoadClass.Footway ? TunnelUse.FootCycle : TunnelUse.Road;
        }

        /// <summary>The speed trains are built to run at on this section, or a road's speed limit, km/h: fast ones get other entrances.</summary>
        static float SpeedOf(CrossSection section)
        {
            RailCrossSection rail = IsRailway(section) ? RailSections.RailOf(section) : null;
            return rail != null ? RailRules.Current.Kind(rail.Kind).DesignSpeed * 3.6f
                : IsRailway(section) ? 0f : section.SpeedLimit * 3.6f;
        }

        /// <summary>
        /// The bores for what runs in a section: a railway by its kind, tracks,
        /// overhead wire and gauge (<see cref="TunnelProfiles.Rail(RailCrossSection, TunnelShape, TunnelLayout, float, DigClass, RailRules, TunnelRules, TunnelOverhead)"/>),
        /// a road or tram track by its lanes, on two decks when its <paramref name="form"/> is that and it may be.
        /// A railway's bore is as tall as the design its overhead line is fixed with needs (#1757).
        /// </summary>
        static TunnelSection Bores(CrossSection section, RoadTunnelNeeds road, TunnelShape shape, TunnelLayout layout, float length, DigClass ground,
            TunnelForm form = TunnelForm.Plain, TunnelOverhead overhead = TunnelOverhead.Unchosen, TunnelDugRule rule = TunnelDugRule.Today, bool wide = false)
        {
            if (UseOf(section) == TunnelUse.FootCycle)
            {
                // All that lies between its strips for walking and cycling is inside too (#1744); not in an underpass that stays as it was dug before.
                float walk, cycle;
                if (rule == TunnelDugRule.BeforeStrips) TunnelStrips.PathBefore(section, out walk, out cycle);
                else TunnelStrips.Path(section, out walk, out cycle);
                return TunnelLineProfiles.Path(walk, cycle, shape, length);
            }

            if ((shape == TunnelShape.Circular || shape == TunnelShape.Box) && HasDecks(section, road, form))
            {
                return TunnelProfiles.DoubleDeck(road, shape);
            }

            if (!IsRailway(section))
            {
                return TunnelProfiles.Road(road, shape, layout, length, ground);
            }

            RailCrossSection rail = RailSections.RailOf(section);
            if (rail != null)
            {
                return TunnelProfiles.Rail(rail, shape, layout, length, ground, overhead: overhead, wide: wide, before: rule != TunnelDugRule.Today);
            }

            // Not a railway preset (a gauge changer): its tracks, wire and gauge as laid.
            int tracks = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail) tracks++;
            }

            Electrification wire = (section.Overhead & OverheadWires.RailCatenary) != 0 ? Electrification.Overhead
                : (section.Overhead & OverheadWires.ThirdRail) != 0 ? Electrification.ThirdRail
                : Electrification.None;
            return TunnelProfiles.Rail(RailKind.Heavy, tracks, wire, section.TrackGaugeMm, shape, layout, length, ground, overhead: overhead, before: rule != TunnelDugRule.Today);
        }

        /// <summary>Whether a road asked for as two decks can have them: only a divided road can (#1679).</summary>
        static bool HasDecks(CrossSection section, in RoadTunnelNeeds road, TunnelForm form) =>
            form == TunnelForm.DoubleDeck && road.Divided && UseOf(section) == TunnelUse.Road;

        /// <summary>Open water's surface at a map point, NaN where dry.</summary>
        public static float WaterAt(float x, float z)
        {
            if (!MapSession.HasMap)
            {
                return float.NaN;
            }

            var xz = new float2(x, z);
            return MapSession.Current.IsWater(xz) ? MapSession.Current.WaterSurfaceAt(xz) : float.NaN;
        }

        public static bool IsTunnel(EntityManager em, Entity segment) =>
            em.HasComponent<RoadSegment>(segment) && em.GetComponentData<RoadSegment>(segment).Vertical.Tunnels();

        /// <summary>
        /// Whether a segment's lanes run in a tunnel, where the tunnel's limits
        /// hold (speed, no lane changes, longer gaps): a tunnelled segment with
        /// its <see cref="RoadTunnel"/>. Roads built since tunnels were split
        /// from their approaches have the tunnel stretch as segments of its own
        /// (<see cref="RoadTunnel.Stretch"/>); in older saves the whole tunnelled
        /// segment counts, approaches included.
        /// </summary>
        public static bool IsInTunnel(EntityManager em, Entity segment) =>
            em.HasComponent<RoadTunnel>(segment) && IsTunnel(em, segment);

        /// <summary>Whether the whole segment is a tunnel stretch, split from its approaches at the portals.</summary>
        public static bool IsStretch(EntityManager em, Entity segment) =>
            em.HasComponent<RoadTunnel>(segment) && em.GetComponentData<RoadTunnel>(segment).Stretch;

        /// <summary>
        /// Which points of a built segment's profile are in its tunnel: all of
        /// them for a tunnel stretch, else those deep enough below the ground
        /// (<see cref="InTunnel(TerrainMap, float3[], CrossSection)"/>).
        /// </summary>
        public static bool[] InTunnel(EntityManager em, Entity segment, TerrainMap map, float3[] profile)
        {
            if (IsStretch(em, segment))
            {
                var all = new bool[profile.Length];
                for (int k = 0; k < all.Length; k++) all[k] = true;
                return all;
            }

            return InTunnel(map, profile, SegmentCrossSection.Read(em, segment), rule: RuleOf(em, segment));
        }

        /// <summary>What an entrance chosen without the hood its line needs holds trains to (#1679), so the tool can say so before it is built.</summary>
        static void SlowAt(ref Result run, TunnelUse use, float lineKmh, bool joinedStart, bool joinedEnd)
        {
            float area = run.Section.FreeArea, length = (float)run.Length;
            for (int end = 0; end < 2; end++)
            {
                if (end == 0 ? joinedStart : joinedEnd) continue;
                float slow = TunnelMouths.SlowTo(use, lineKmh, end == 0 ? run.HoodStart : run.HoodEnd, area, length);
                if (slow <= 0f) continue;
                run.SlowKmh = run.SlowKmh > 0f ? math.min(run.SlowKmh, slow) : slow;
                run.NeedsHood = PressureWave.HoodLength(use, lineKmh, area, length);
            }
        }

        /// <summary>
        /// Whether a tunnel stretch comes out of the ground at one of its ends:
        /// no other tunnelled segment goes on from the node there (a stretch
        /// split by a junction or a toll goes on underground), and the node is
        /// not a dead end below the ground (a tunnel drawn with its end down
        /// there and not built on yet ends in a wall, not in a mouth).
        /// </summary>
        public static bool PortalAtEnd(EntityManager em, Entity segment, bool atEnd)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            Entity node = atEnd ? s.End : s.Start;
            if (!em.HasBuffer<NodeSegment>(node))
            {
                return true;
            }

            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node);
            bool alone = true;
            for (int i = 0; i < arms.Length; i++)
            {
                if (arms[i].Segment == segment)
                {
                    continue;
                }

                alone = false;
                if (IsInTunnel(em, arms[i].Segment))
                {
                    return false;
                }
            }

            if (alone && MapSession.HasMap && em.HasComponent<RoadNode>(node))
            {
                float3 at = em.GetComponentData<RoadNode>(node).Position;
                if (MapSession.Current.HeightAt(at.xz) - at.y >= DeadEndDepth)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>From this far below the ground a tunnel's free end is a dead end, not a mouth, metres.</summary>
        public const float DeadEndDepth = 2f;

        /// <summary>
        /// Whether a road node lies below ground at a tunnel (#1153): at least
        /// 2 m under <paramref name="ground"/> (the surface over it) with a
        /// tunnelled road among its arms. Its junction is then drawn at its own
        /// depth, not laid on the ground above it.
        /// </summary>
        public static bool NodeBelowGround(EntityManager em, Entity node, float ground)
        {
            if (!em.HasComponent<RoadNode>(node) || !em.HasBuffer<NodeSegment>(node)
                || ground - em.GetComponentData<RoadNode>(node).Position.y < 2f)
            {
                return false;
            }

            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            for (int i = 0; i < arms.Length; i++)
            {
                if (IsTunnel(em, arms[i].Segment))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The chamber round a junction below ground (#1153): the tunnelled
        /// arms of <paramref name="node"/> that are in their tunnel where they
        /// meet it, each sized as its tunnel run is built
        /// (<see cref="SectionOf"/>), enclosed by one cavern or box
        /// (<see cref="TunnelJunctions.Plan"/>). <paramref name="arms"/>, when
        /// given, gets those arms' segments in persistent-id order, the order of
        /// the chamber's <see cref="JunctionChamber.Reach"/>. None when fewer
        /// than two tunnels meet there, or two run straight on. On a roundabout's ring it is
        /// the whole ring's cavern or box, the same at each of its nodes, and the arms are the
        /// tunnels that meet it there (#1679); where trains change from one bore to the other,
        /// the crossover's cavern.
        /// </summary>
        public static JunctionChamber ChamberAt(EntityManager em, Entity node, TerrainMap map, List<Entity> arms = null)
        {
            arms?.Clear();
            if (map == null || !em.HasComponent<RoadNode>(node) || !em.HasBuffer<NodeSegment>(node))
            {
                return default;
            }

            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            if (buffer.Length < 2)
            {
                return default;
            }

            if (RingChamberAt(em, node, out JunctionChamber ring, out _))
            {
                return ArmsOfRing(em, node, map, ring, arms);
            }

            // In persistent-id order, so every machine sizes the same chamber (#1077).
            var keyed = new List<(long id, Entity e)>(buffer.Length);
            for (int i = 0; i < buffer.Length; i++)
            {
                Entity e = buffer[i].Segment;
                if (IsTunnel(em, e)) keyed.Add((UndergroundIndex.OwnerId(em, e), e));
            }

            if (keyed.Count < 2)
            {
                return default;
            }

            keyed.Sort((a, b) => a.id.CompareTo(b.id));
            var shapes = new List<ChamberArm>(keyed.Count);
            foreach ((long id, Entity e) in keyed)
            {
                if (ArmOf(em, e, node, map, out ChamberArm arm))
                {
                    shapes.Add(arm);
                    arms?.Add(e);
                }
            }

            float3 at = em.GetComponentData<RoadNode>(node).Position;
            JunctionChamber chamber = TunnelJunctions.Plan(new Vector3(at.x, at.y, at.z), shapes);
            return chamber.Exists || shapes.Count != 2 ? chamber : CrossoverChamberAt(em, node, at, keyed, shapes, map);
        }

        /// <summary>A tunnelled segment as an arm of a chamber at <paramref name="node"/>; false when it is not in its tunnel there.</summary>
        static bool ArmOf(EntityManager em, Entity segment, Entity node, TerrainMap map, out ChamberArm arm)
        {
            arm = default;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            bool atStart = s.Start == node;
            if (!atStart && s.End != node)
            {
                return false;
            }

            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            bool[] tunnel = InTunnel(em, segment, map, profile);
            int end = atStart ? 0 : profile.Length - 1;
            if (profile.Length < 2 || !tunnel[end])
            {
                return false;
            }

            // The run of tunnel that reaches the node.
            float length = 0f;
            for (int k = end; atStart ? (k + 1 < profile.Length && tunnel[k + 1]) : (k > 0 && tunnel[k - 1]); k += atStart ? 1 : -1)
            {
                length += math.distance(profile[k].xz, profile[atStart ? k + 1 : k - 1].xz);
            }

            CrossSection cross = SegmentCrossSection.Read(em, segment);
            RoadTunnel how = em.HasComponent<RoadTunnel>(segment)
                ? em.GetComponentData<RoadTunnel>(segment)
                : new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.Auto };
            TunnelSection bores = SectionOf(em, segment, cross, how, length);
            float2 direction = math.normalizesafe(RoadGeometry.ArmDirection(s.Curve, atStart).xz, new float2(1f, 0f));
            arm = new ChamberArm
            {
                Direction = new System.Numerics.Vector2(direction.x, direction.y),
                HalfWidth = bores.TotalWidth * 0.5f,
                Height = bores.OuterHeight,
                CentreAbove = bores.CentreAbove,
                MaxReach = math.max(0.01f, length * 0.45f),   // two chambers on one short stretch never meet
                FromSurface = how.Method == DigMethod.CutAndCover || how.Method == DigMethod.ImmersedTube,
                Path = PathFrom(profile, end, atStart ? 1 : -1, length * 0.45f),
            };
            return true;
        }

        /// <summary>A profile's middle line on the ground plane from one of its points on, <paramref name="most"/> metres of it.</summary>
        static System.Numerics.Vector2[] PathFrom(float3[] profile, int from, int step, float most)
        {
            var path = new List<System.Numerics.Vector2> { new System.Numerics.Vector2(profile[from].x, profile[from].z) };
            float left = math.min(most, TunnelJunctions.LongestFlare);
            for (int k = from + step; k >= 0 && k < profile.Length && left > 0f; k += step)
            {
                float2 a = profile[k - step].xz, b = profile[k].xz;
                float piece = math.distance(a, b);
                if (piece < 1e-3f) continue;
                float2 p = piece <= left ? b : math.lerp(a, b, left / piece);
                path.Add(new System.Numerics.Vector2(p.x, p.y));
                left -= piece;
            }

            return path.ToArray();
        }

        /// <summary>
        /// The road segments the volume sources look at, in persistent-id order (#1077): under a
        /// <see cref="UndergroundIndex.CollectNear"/> on the spatial index only those near its
        /// window, else every one (issue #566).
        /// </summary>
        static List<Entity> SegmentsInOrder(EntityManager em)
        {
            List<Entity> near = UndergroundIndex.WindowSegments(em);
            if (near != null)
            {
                return near;
            }

            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using Unity.Collections.NativeArray<Entity> entities = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            return UndergroundIndex.InOrder(em, entities);
        }

        /// <summary>Adds the envelopes of every road tunnel, segment by segment in persistent-id order.</summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            if (!MapSession.HasMap)
            {
                return;
            }

            List<Entity> sorted = SegmentsInOrder(em);
            var chambers = new Dictionary<Entity, (JunctionChamber chamber, List<Entity> arms)>();   // looked up, never walked
            var rings = new HashSet<long>();   // the roundabouts whose caverns are in already (#1679)
            foreach (Entity e in sorted)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                if (!s.Vertical.Tunnels())
                {
                    continue;
                }

                if (RingChamberAt(em, s.Start, out JunctionChamber ring, out long ringOwner))
                {
                    if (rings.Add(ringOwner)) ring.Volumes(UndergroundKind.Tunnel, ringOwner, into);
                }

                CrossSection cross = SegmentCrossSection.Read(em, e);
                if (ring.Exists && RoundaboutDesign.IsRing(cross))
                {
                    continue;   // the ring's road lies in its cavern: no tube of its own
                }

                RoadTunnel how = em.HasComponent<RoadTunnel>(e)
                    ? em.GetComponentData<RoadTunnel>(e)
                    : new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.Auto };
                float3[] profile = RoadGrading.CurveProfile(s.Curve);
                bool[] tunnel = InTunnel(em, e, MapSession.Current, profile);
                var owner = new UndergroundOwner(UndergroundKind.Tunnel, UndergroundIndex.OwnerId(em, e));

                // Where it meets other tunnels below ground, its tube stops inside the junction's chamber (#1153).
                float fromStart = ChamberReach(em, chambers, rings, s.Start, e, into);
                float fromEnd = ChamberReach(em, chambers, rings, s.End, e, into);
                foreach ((int first, int last) in Runs(tunnel))
                {
                    float length = 0f;
                    for (int k = first + 1; k <= last; k++) length += math.distance(profile[k - 1].xz, profile[k].xz);
                    TunnelSection bores = SectionOf(em, e, cross, how, length);
                    float cutStart = first == 0 ? fromStart : 0f;
                    float cutEnd = last == profile.Length - 1 ? fromEnd : 0f;
                    float along = 0f;
                    for (int k = first + 1; k <= last; k++)
                    {
                        float piece = math.distance(profile[k - 1].xz, profile[k].xz);
                        if (CutBack(profile[k - 1], profile[k], along, piece, length, cutStart, cutEnd, out float3 a, out float3 b))
                        {
                            Volumes(owner, a, b, bores, into);
                        }

                        along += piece;
                    }

                    if (bores.Decks > 1)
                    {
                        WideMouths(owner, profile, first, last, cross, bores, first > 0 || PortalAtEnd(em, e, false), last < profile.Length - 1 || PortalAtEnd(em, e, true), into, how.Dug.Rule);
                    }
                }
            }
        }

        /// <summary>
        /// How far from <paramref name="node"/> the tube of <paramref name="segment"/>
        /// stops, inside the junction's chamber there (0 when there is none); the
        /// first time a node is met, its chamber's envelope goes into
        /// <paramref name="into"/> (owner: the lowest persistent id of its arms,
        /// detail <see cref="TunnelJunctions.Detail"/> plus its kind).
        /// </summary>
        static float ChamberReach(EntityManager em, Dictionary<Entity, (JunctionChamber chamber, List<Entity> arms)> chambers, HashSet<long> rings, Entity node,
            Entity segment, List<UndergroundVolume> into)
        {
            if (!chambers.TryGetValue(node, out (JunctionChamber chamber, List<Entity> arms) found))
            {
                var arms = new List<Entity>();
                found = (ChamberAt(em, node, MapSession.Current, arms), arms);
                chambers.Add(node, found);
                if (found.chamber.IsRing)
                {
                    if (RingChamberAt(em, node, out _, out long ring) && rings.Add(ring)) found.chamber.Volumes(UndergroundKind.Tunnel, ring, into);
                }
                else if (found.chamber.Exists)
                {
                    found.chamber.Volumes(UndergroundKind.Tunnel, UndergroundIndex.OwnerId(em, arms[0]), into);
                }
            }

            int index = found.arms.IndexOf(segment);
            return found.chamber.Exists && index >= 0 ? found.chamber.Reach[index] : 0f;
        }

        /// <summary>
        /// One straight piece of a tunnel run, <paramref name="along"/> metres
        /// from the run's start and <paramref name="piece"/> long, of a run
        /// <paramref name="length"/> long, cut back to leave out the first
        /// <paramref name="cutStart"/> and the last <paramref name="cutEnd"/>
        /// metres. False when nothing of it is left.
        /// </summary>
        public static bool CutBack(float3 p0, float3 p1, float along, float piece, float length, float cutStart, float cutEnd, out float3 a, out float3 b)
        {
            a = p0;
            b = p1;
            if (cutStart <= 0f && cutEnd <= 0f)
            {
                return true;
            }

            float from = math.max(along, cutStart), to = math.min(along + piece, length - cutEnd);
            if (to - from < 0.01f)
            {
                return false;
            }

            if (piece > 1e-4f)
            {
                a = math.lerp(p0, p1, (from - along) / piece);
                b = math.lerp(p0, p1, (to - along) / piece);
            }

            return true;
        }

        /// <summary>
        /// The safety works of one tunnel run of a built segment (profile points
        /// <paramref name="first"/> to <paramref name="last"/>, bores
        /// <paramref name="bores"/>): equipped by the tunnel rules as the road
        /// tool designed it (<see cref="TunnelSafety"/>) and placed along the
        /// run (<see cref="TunnelWorks.Place"/>). Each stretch is equipped on
        /// its own. Derived from the road and the ground, so nothing is saved. <paramref name="rule"/>: the
        /// rules a tunnel from an older save was built by (<see cref="TunnelDugBore.Rule"/>).
        /// </summary>
        public static List<TunnelWork> Works(CrossSection cross, float3[] profile, int first, int last, in TunnelSection bores, List<TunnelWork> into = null, TunnelDugRule rule = TunnelDugRule.Today)
        {
            into ??= new List<TunnelWork>();
            var route = new List<Vector3>(last - first + 1);
            for (int k = first; k <= last; k++) route.Add(new Vector3(profile[k].x, profile[k].y, profile[k].z));
            RoadTunnelNeeds needs = NeedsOf(cross, rule: rule);
            TunnelBrief brief = TunnelWorks.Brief(route, bores, IsRailway(cross), !needs.OneWay, TunnelStrips.ShoulderSavesLayBys(cross, rule), Surface, WaterAt, UseOf(cross), SpeedOf(cross));
            TunnelEquipment equipment = TunnelSafety.Equip(brief);
            return TunnelWorks.Place(route, equipment, Surface, WaterAt, into);
        }

        /// <summary>
        /// Adds the envelopes of every road tunnel's safety works (shafts,
        /// cross-passages, exit stairs, lay-bys), segment by segment in persistent-id
        /// order; owner detail <see cref="TunnelWorks.Detail"/> plus the kind.
        /// </summary>
        public static void AddWorkVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            if (!MapSession.HasMap)
            {
                return;
            }

            List<Entity> sorted = SegmentsInOrder(em);
            var works = new List<TunnelWork>();
            foreach (Entity e in sorted)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                if (!s.Vertical.Tunnels())
                {
                    continue;
                }

                CrossSection cross = SegmentCrossSection.Read(em, e);
                if (RoundaboutDesign.IsRing(cross))
                {
                    continue;   // its works come with its cavern (#1679)
                }

                RoadTunnel how = em.HasComponent<RoadTunnel>(e)
                    ? em.GetComponentData<RoadTunnel>(e)
                    : new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.Auto };
                float3[] profile = RoadGrading.CurveProfile(s.Curve);
                bool[] tunnel = InTunnel(em, e, MapSession.Current, profile);
                var owner = new UndergroundOwner(UndergroundKind.Tunnel, UndergroundIndex.OwnerId(em, e));
                foreach ((int first, int last) in Runs(tunnel))
                {
                    float length = 0f;
                    for (int k = first + 1; k <= last; k++) length += math.distance(profile[k - 1].xz, profile[k].xz);
                    TunnelSection bores = SectionOf(em, e, cross, how, length);
                    works.Clear();
                    Works(cross, profile, first, last, bores, works, how.Dug.Rule);
                    foreach (TunnelWork w in works)
                    {
                        TunnelWorks.Volumes(owner, bores, w, into);
                    }
                }
            }
        }

        /// <summary>Adds the envelopes of the tunnel parts of a profile.</summary>
        public static void AddVolumes(UndergroundOwner owner, float3[] profile, float halfWidth, CrossSection section, List<UndergroundVolume> into)
        {
            RoadClass roadClass = section.Class;
            bool[] tunnel = InTunnel(MapSession.Current, profile, section);
            for (int k = 1; k < profile.Length; k++)
            {
                if (tunnel[k - 1] && tunnel[k])
                {
                    into.Add(Volume(owner, profile[k - 1], profile[k], halfWidth, roadClass));
                }
            }
        }

        public static RoadClass ClassOf(EntityManager em, Entity segment) =>
            em.HasComponent<RoadCrossSectionInfo>(segment) ? em.GetComponentData<RoadCrossSectionInfo>(segment).Class : RoadClass.Local;

        static float Surface(float x, float z) => MapSession.GroundHeight(x, z);

        /// <summary>
        /// Designs and prices the tunnels of a planned road's profile: each run
        /// sized for the road's lanes or the railway's tracks (<see cref="TunnelProfiles"/>), dug with
        /// <paramref name="method"/> (null: the recommended one for that run) in
        /// the bore <paramref name="layout"/>, under land or water, equipped
        /// by the tunnel rules, and checked against <paramref name="existing"/>
        /// (the city's underground, leaving out the roads in
        /// <paramref name="exempt"/> (by <see cref="UndergroundIndex.OwnerId"/>), which it joins). Utility lines in the way
        /// are moved at a price; anything else stops it. Each tunnel's own
        /// result goes into <paramref name="perRun"/> when given, in the order of
        /// <see cref="Runs"/>. <paramref name="wish"/> is what the player asks for besides (#1679);
        /// the entrances asked for go to the ends of the road, not to those between its tunnels. <paramref name="mouths"/>: where
        /// its mouths were put (#1763); without them all are in cuttings.
        /// <paramref name="limits"/>: how steep it may be (#1763), the rules' for its use when left out.
        /// </summary>
        public static Result Assess(float3[] profile, bool[] inTunnel, CrossSection section, DigMethod? method, TunnelLayout layout,
            IReadOnlyList<UndergroundVolume> existing, HashSet<long> exempt, bool priced, List<Result> perRun = null,
            in TunnelWish wish = default, TunnelMouthPlan mouths = null, GradeLimits limits = default)
        {
            var total = new Result { Deeper = float.NaN };
            List<(int first, int last)> runs = Runs(inTunnel);
            if (runs.Count == 0)
            {
                return total;
            }

            var others = new List<UndergroundVolume>();
            if (existing != null)
            {
                foreach (UndergroundVolume v in existing)
                {
                    if (exempt != null && (v.Kind == UndergroundKind.Tunnel || v.Kind == UndergroundKind.UtilityLine) && exempt.Contains(v.Owner.Id))
                    {
                        // Its own street's lines and the tunnels it joins.
                        continue;
                    }

                    others.Add(v);
                }
            }

            // As the road unless asked for none (#1744): the bores have room for its sidewalks.
            bool walks = HasSidewalks(section), kept = walks && !wish.NoSidewalks;
            RoadTunnelNeeds needs = NeedsOf(section, kept);
            // The overhead line fixed to the roof (#1757): as asked where the line can have that, else the game's pick; a railway's bore is dug for it.
            OverheadLine wires = TunnelOverheads.Line(section);
            TunnelOverhead overhead = TunnelOverheads.Built(wish.Overhead, wires);
            bool wide = WideOf(section, wish);
            var owner = new UndergroundOwner(UndergroundKind.Tunnel, -1);
            foreach ((int first, int last) in runs)
            {
                var route = new List<Vector3>();
                float length = 0f;
                for (int k = first; k <= last; k++)
                {
                    route.Add(new Vector3(profile[k].x, profile[k].y, profile[k].z));
                    if (k > first) length += math.distance(profile[k - 1].xz, profile[k].xz);
                }

                RoadTunnelNeeds runNeeds = needs;
                runNeeds.JetFans = HasFans(section, length);
                TunnelWish asked = wish;
                if (runs.Count > 1)
                {
                    if (first != runs[0].first) (asked.PortalStart, asked.HoodStart, asked.InStreetStart) = (TunnelPortalKind.Auto, 0f, false);
                    if (last != runs[runs.Count - 1].last) (asked.PortalEnd, asked.HoodEnd, asked.InStreetEnd) = (TunnelPortalKind.Auto, 0f, false);
                }

                TunnelForm form = asked.Form;
                bool joinedStart = first == 0 && JoinsBore(profile[0], existing, exempt);
                bool joinedEnd = last == profile.Length - 1 && JoinsBore(profile[last], existing, exempt);
                MouthPlace mouthStart = mouths?.StartAt(first) ?? default, mouthEnd = mouths?.EndAt(last) ?? default;
                TunnelDesign design = TunnelDesigner.Design(route,
                    (shape, ground) => Bores(section, runNeeds, shape, layout, length, ground, form, overhead, wide: wide),
                    method, rail: IsRailway(section), twoWayBore: !needs.OneWay, hardShoulder: false, GroundModel.Current, Surface, WaterAt, use: UseOf(section), speedKmh: SpeedOf(section),
                    wish: asked, joinedStart: joinedStart, joinedEnd: joinedEnd, mouthStart: mouthStart, mouthEnd: mouthEnd, limits: limits);
                design.Problem ??= mouthStart.Problem ?? mouthEnd.Problem;   // what the ground does not give the player (#1763)

                if (wide && design.Problem == null)
                {
                    design.Problem = TunnelProfiles.WideShuttlesProblem(RailSections.RailOf(section), design.Section.Shape, layout, length);
                }

                if (form == TunnelForm.DoubleDeck && design.Problem == null)
                {
                    design.Problem = TunnelDecks.Problem(section, design.Section, Pieces(route), GradesOf(section), TunnelRules.Current.DoubleDeckSpeedLimitKmh);
                }

                var run = new Result
                {
                    Deeper = float.NaN,
                    Length = design.Dig.Length,
                    Ground = design.Dig.MainGround,
                    Wet = design.Dig.LengthBelowWaterTable,
                    UnderWater = design.Dig.LengthUnderWater,
                    CoverUnderWater = design.Dig.MinCoverUnderWater,
                    WaterDepth = design.Dig.MaxWaterDepth,
                    Method = design.Method,
                    Days = design.Days,
                    Section = design.Section,
                    Problem = design.Problem,
                    JetFanPairs = design.Equipment.JetFanPairs,
                    VentilationShafts = design.Equipment.VentilationShafts,
                    CrossPassages = design.Equipment.CrossPassages,
                    ExitShafts = design.Equipment.ExitShafts,
                    LayBys = design.Equipment.LayBys,
                    Portals = design.Equipment.Portals,
                    EscapeGallery = design.Equipment.EscapeGallery,
                    LoadKw = design.Equipment.LoadKw,
                    UpkeepPerYear = design.Equipment.UpkeepPerYearCents / 100.0,
                    SpeedLimitKmh = design.Equipment.SpeedLimitKmh,
                    Portal = design.Equipment.Portal,
                    HoodLength = design.Equipment.HoodLength,
                    PortalStart = design.Equipment.PortalStart,
                    PortalEnd = design.Equipment.PortalEnd,
                    HoodStart = design.Equipment.HoodStart,
                    HoodEnd = design.Equipment.HoodEnd,
                    ApproachStart = mouthStart.Approach,
                    ApproachEnd = mouthEnd.Approach,
                    BuiltOut = mouthStart.BuiltOut + mouthEnd.BuiltOut,
                    Form = design.Form,
                    Mooring = design.Mooring,
                    Fittings = design.Equipment.Fittings,
                    ServiceBore = design.Equipment.ServiceBore,
                    Afloat = design.Method == DigMethod.Floating ? design.Dig.LengthAfloat : 0f,
                    Sidewalks = TunnelSidewalkRules.Built(walks, wish.NoSidewalks, design.Section.Decks > 1),
                    Overhead = overhead,
                    OverheadLimitKmh = TunnelOverheads.Slows(overhead, wires.Kmh),
                };

                // A bore wider than its traffic lanes need (for the sidewalks, a median, parking, a cycle lane) costs
                // more to keep, by the share it is wider (#1744).
                if (CarriesStrips(section) && design.Problem == null && design.Method.HasValue && design.Section.Decks < 2)
                {
                    TunnelSection narrow = LanesOnly(section, design.Method.Value, layout, length, design.Dig.MainGround, design.Form);
                    run.UpkeepPerYear += TunnelSidewalkRules.UpkeepExtraCents(narrow, design.Section, (float)run.Length, TunnelUpkeep.PerMetreYearCents(TunnelRules.Current, UseOf(section))) / 100.0;
                }

                if (design.Problem == null) SlowAt(ref run, UseOf(section), SpeedOf(section), joinedStart, joinedEnd);
                if (design.Problem == null)
                {
                    run.EquipmentCost = design.Equipment.CostCents / 100.0;
                    run.PortalsCost = design.Equipment.PortalsCents / 100.0;
                }

                if (priced && design.Problem == null)
                {
                    run.Cost = design.CostCents / 100.0;
                    float wider = WideMouths(owner, profile, first, last, section, design.Section, !joinedStart, !joinedEnd, null);   // two decks (#1679)
                    if (wider > 0f && run.Length > 0.0) run.Cost += (run.Cost - run.EquipmentCost) / run.Length * wider;
                    // A gas main in the trench under a sidewalk costs more than the same main under the road (#1745).
                    run.Cost += LinesUnderSidewalkExtraCents(section, run.Sidewalks, design.Section, run.Length) / 100.0;
                }

                // Joining a tunnel already built below ground: the junction's chamber (#1153).
                if (design.Problem == null && exempt != null && exempt.Count > 0 && existing != null)
                {
                    if (first == 0) AddChamber(ref run, profile, 0, last, length, design, existing, exempt, priced);
                    if (last == profile.Length - 1) AddChamber(ref run, profile, last, first, length, design, existing, exempt, priced);
                }

                var volumes = new List<UndergroundVolume>();
                for (int k = first + 1; k <= last; k++)
                {
                    Volumes(owner, profile[k - 1], profile[k], design.Section, volumes);
                }

                WideMouths(owner, profile, first, last, section, design.Section, !joinedStart, !joinedEnd, volumes);

                // A railway through a station box at its rails' level, between its platforms, is the
                // station's own track (#16): laid later, or extended from track ending there.
                List<UndergroundVolume> against = others;
                if (IsRailway(section))
                {
                    against = others.FindAll(v => !(v.Kind == UndergroundKind.Station && v.Owner.Detail == UndergroundStations.BoxDetail
                                                     && UndergroundStations.RunsThrough(v, route, section.HalfWidth)));
                }

                ClashResolution clash = ClashCheck.Resolve(volumes, against, Surface, RoadEngineering.TunnelMinCover);
                if (!clash.Clear)
                {
                    if (clash.CanRelocate)
                    {
                        if (priced)
                        {
                            run.RelocateCost = clash.RelocateCents / 100.0;
                            run.Cost += run.RelocateCost;
                        }
                    }
                    else if (run.Problem == null)
                    {
                        List<Clash> clashes = ClashCheck.Find(volumes, against);
                        UndergroundOwner blocker = default;
                        foreach (Clash c in clashes)
                        {
                            if (c.Owner.Kind != UndergroundKind.UtilityLine)
                            {
                                run.BlockedBy = c.Owner.Kind;
                                blocker = c.Owner;
                                break;
                            }
                        }

                        run.Deeper = clash.Deeper;
                        run.Blocking = SitingCheck.Along(volumes, against);
                        run.Problem = AssetUnderground.IsNamed(blocker) ? UndergroundIndex.BlockedText(blocker) : BlockedText(run.BlockedBy); // a landmark says so (#1684), and a bridge (#1686)
                    }
                }

                perRun?.Add(run);
                total += run;
            }

            return total;
        }

        /// <summary>Whether a road's end lies in the bore of a tunnel it joins (one of <paramref name="exempt"/>'s), so nothing opens there (#1679).</summary>
        static bool JoinsBore(float3 p, IReadOnlyList<UndergroundVolume> existing, HashSet<long> exempt)
        {
            if (existing == null || exempt == null || exempt.Count == 0) return false;
            foreach (UndergroundVolume v in existing)
            {
                if (v.Kind != UndergroundKind.Tunnel || !exempt.Contains(v.Owner.Id) || p.y < v.Bottom - 1f || p.y > v.Top + 1f) continue;
                if (v.Owner.Detail >= TunnelWorks.Detail && !TunnelJunctions.IsChamber(v.Owner.Detail, out _)) continue;
                var a = new float2(v.A.X, v.A.Z);
                var b = new float2(v.B.X, v.B.Z);
                float2 ab = b - a;
                float t = math.saturate(math.dot(p.xz - a, ab) / math.max(1e-6f, math.lengthsq(ab)));
                // Twin bores leave the centre line between them.
                if (math.distance(p.xz, a + ab * t) <= v.HalfWidth * 3f + 1f) return true;
            }

            return false;
        }

        /// <summary>How far a chamber may reach along a tunnel already built, its length unknown to the planner.</summary>
        const float BuiltArmReach = 50f;

        /// <summary>
        /// Prices the chamber where a planned tunnel run ends at
        /// <paramref name="profile"/>[<paramref name="end"/>] inside a tunnel it
        /// joins (one of <paramref name="exempt"/>'s bores in
        /// <paramref name="existing"/>), the run going on towards
        /// <paramref name="other"/> (#1153): the bores met there are its other
        /// arms, and a chamber already built there is priced only for what it
        /// grows by. Adds its price, equipment and days to <paramref name="run"/>.
        /// </summary>
        static void AddChamber(ref Result run, float3[] profile, int end, int other, float length, in TunnelDesign design,
            IReadOnlyList<UndergroundVolume> existing, HashSet<long> exempt, bool priced)
        {
            float3 p = profile[end];
            var at = new System.Numerics.Vector2(p.x, p.z);
            bool Level(in UndergroundVolume v) => p.y >= v.Bottom - 1f && p.y <= v.Top + 1f;

            // A chamber built there already, to price only what it grows by.
            JunctionChamber before = default;
            float beforeArea = 0f;
            foreach (UndergroundVolume v in existing)
            {
                if (v.Kind == UndergroundKind.Tunnel && TunnelJunctions.IsChamber(v.Owner.Detail, out _) && exempt.Contains(v.Owner.Id) && Level(v))
                {
                    if (TunnelJunctions.IsRing(v.Owner.Detail))
                    {
                        return;   // a tunnel joins a roundabout through its wall: no cavern of its own (#1679)
                    }

                    JunctionChamber built = ChamberOf(v);
                    if (built.Covers(at, 0.5f)) before = built;
                    beforeArea += built.PlanArea;
                }
            }

            // The bores it meets: their tubes stop short of a chamber that is there already.
            float gap = before.Exists ? (before.Length + before.Width) * 0.5f : 1f;
            var arms = new List<ChamberArm>();
            foreach (UndergroundVolume v in existing)
            {
                if (v.Kind != UndergroundKind.Tunnel || v.Owner.Detail >= TunnelWorks.Detail || v.Owner.Detail == ServiceDetail || !exempt.Contains(v.Owner.Id) || !Level(v))
                {
                    continue;
                }

                var a = new System.Numerics.Vector2(v.A.X, v.A.Z);
                var b = new System.Numerics.Vector2(v.B.X, v.B.Z);
                System.Numerics.Vector2 ab = b - a;
                float len = ab.Length();
                if (len < 0.1f)
                {
                    continue;
                }

                System.Numerics.Vector2 dir = ab / len;
                float along = System.Numerics.Vector2.Dot(at - a, dir);
                float side = math.abs(dir.X * (at.Y - a.Y) - dir.Y * (at.X - a.X));
                float beyond = math.max(0f, math.max(-along, along - len));
                if (side > v.HalfWidth * 3f + 1f || beyond > gap)
                {
                    continue;
                }

                float2 offset = new float2(a.X, a.Y) + math.saturate(along / len) * new float2(ab.X, ab.Y) - p.xz;
                float centreAbove = v.A.Y + (v.B.Y - v.A.Y) * math.saturate(along / len) - p.y;
                foreach (System.Numerics.Vector2 to in new[] { a, b })
                {
                    System.Numerics.Vector2 d = to - at;
                    float dl = d.Length();
                    if (dl >= 1f)
                    {
                        AddArm(arms, new ChamberArm
                        {
                            Direction = d / dl, HalfWidth = side + v.HalfWidth, Height = v.HalfHeight * 2f,
                            CentreAbove = centreAbove, MaxReach = BuiltArmReach, FromSurface = before.Kind == ChamberKind.Box,
                            Path = PathOf(existing, v, at, d / dl, offset),
                        });
                    }
                }
            }

            if (arms.Count == 0)
            {
                return;
            }

            // The planned run's own arm, away from the node.
            int step = other > end ? 1 : -1;
            int k = end + step;
            while (k != other && math.distance(profile[k].xz, p.xz) < 2f) k += step;
            float2 own = math.normalizesafe(profile[k].xz - p.xz, new float2(1f, 0f));
            TunnelSection section = design.Section;
            var ownArm = new ChamberArm
            {
                Direction = new System.Numerics.Vector2(own.x, own.y), HalfWidth = section.TotalWidth * 0.5f, Height = section.OuterHeight,
                CentreAbove = section.CentreAbove, MaxReach = math.max(0.01f, length * 0.45f),
                FromSurface = design.Method == DigMethod.CutAndCover || design.Method == DigMethod.ImmersedTube,
                Path = PathFrom(profile, end, step, length * 0.45f),
            };

            // A slip road that leaves nearly in line is an arm of its own, whose tube parts slowly from the tunnel's (#1679).
            var withOwn = new List<ChamberArm>(arms) { ownArm };
            JunctionChamber chamber = TunnelJunctions.Plan(new Vector3(p.x, p.y, p.z), withOwn);
            if (chamber.Slices != null)
            {
                arms = withOwn;
                if (before.Exists)
                {
                    before.Slices = System.Array.Empty<ChamberSlice>();
                    before.SliceArea = beforeArea;
                }
            }
            else
            {
                AddArm(arms, ownArm);
                chamber = TunnelJunctions.Plan(new Vector3(p.x, p.y, p.z), arms);
            }

            if (!chamber.Exists)
            {
                return;
            }

            ChamberPrice price = TunnelJunctions.Price(chamber, arms, design.Dig.MainGround, Surface(p.x, p.z) - chamber.Floor, before);
            run.Chambers++;
            run.Days += price.Days;
            run.EquipmentCost += price.EquipmentCents / 100.0;
            if (priced) run.Cost += price.TotalCents / 100.0;
        }

        /// <summary>Adds an arm, or widens one already there in nearly the same direction (the twin bores of one tunnel, its pieces).</summary>
        static void AddArm(List<ChamberArm> arms, ChamberArm arm)
        {
            for (int i = 0; i < arms.Count; i++)
            {
                if (System.Numerics.Vector2.Dot(arms[i].Direction, arm.Direction) > 0.985f)   // within 10 degrees
                {
                    ChamberArm merged = arms[i];
                    merged.HalfWidth = math.max(merged.HalfWidth, arm.HalfWidth);
                    merged.Height = math.max(merged.Height, arm.Height);
                    merged.FromSurface |= arm.FromSurface;
                    arms[i] = merged;
                    return;
                }
            }

            arms.Add(arm);
        }

        /// <summary>A chamber read back from its envelope in the underground index (its plan and height; no reaches).</summary>
        static JunctionChamber ChamberOf(in UndergroundVolume v)
        {
            var a = new System.Numerics.Vector2(v.A.X, v.A.Z);
            var b = new System.Numerics.Vector2(v.B.X, v.B.Z);
            float length = (b - a).Length();
            return new JunctionChamber
            {
                Kind = TunnelJunctions.IsChamber(v.Owner.Detail, out ChamberKind kind) ? kind : ChamberKind.Cavern,
                Centre = (a + b) * 0.5f,
                Forward = length > 1e-4f ? (b - a) / length : System.Numerics.Vector2.UnitY,
                Length = length,
                Width = v.HalfWidth * 2f,
                Floor = v.Bottom,
                Roof = v.Top,
                Reach = System.Array.Empty<float>(),
            };
        }

        /// <summary>What is in the way, a landmark named as one (#1684), and a bridge (#1686).</summary>
        internal static string BlockedText(UndergroundOwner owner) =>
            AssetUnderground.IsNamed(owner) ? UndergroundIndex.BlockedText(owner) : BlockedText(owner.Kind);

        internal static string BlockedText(UndergroundKind? kind) => kind switch
        {
            UndergroundKind.Foundation => Core.Localization.Translations.Mark("Runs into the basement of a building."),
            UndergroundKind.CarPark => Core.Localization.Translations.Mark("Runs into an underground car park."),
            UndergroundKind.Tunnel => Core.Localization.Translations.Mark("Runs into another tunnel."),
            UndergroundKind.Station => Core.Localization.Translations.Mark("Runs into a station."),
            UndergroundKind.Gallery => Core.Localization.Translations.Mark("Runs into a utility gallery."),
            _ => Core.Localization.Translations.Mark("Runs into something below ground."),
        };
    }
}
