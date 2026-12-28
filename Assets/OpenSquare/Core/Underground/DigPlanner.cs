using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>How underground works are dug.</summary>
    public enum DigMethod : byte
    {
        /// <summary>Dig a trench from the surface, build the box, cover it again. Cheap when shallow, but closes the surface above while it lasts.</summary>
        CutAndCover,

        /// <summary>A tunnel boring machine. Dear to bring in and set up, then fast in soil and soft rock; needs cover above it.</summary>
        TunnelBoring,

        /// <summary>Drill, blast, muck out, support, repeat. For rock only.</summary>
        DrillAndBlast,

        /// <summary>
        /// Concrete box elements cast in a dry dock, floated out and sunk into a
        /// trench dredged in a river or sea bed, then covered. Only under open
        /// water; its approaches on land are dug from the surface.
        /// </summary>
        ImmersedTube,

        /// <summary>
        /// A tube hanging in open water, held by cables or floats (#1679), for water too deep for every other
        /// method; its ends are bored or dug from the surface. None has ever been built.
        /// </summary>
        Floating,
    }

    /// <summary>
    /// Prices and speeds of the dig methods, in euro cents and metres a day. The
    /// defaults are set so that a whole tunnel, with its safety works, comes near what
    /// real ones cost, in euros of 2025 (#1679). Contract prices were brought to today by
    /// construction costs, an estimate: about 2.0 times from 1995-99, 1.85 from 2003, 1.65 from 2007,
    /// 1.5 from 2012, 1.4 from 2015. Millions of euros a kilometre, today:
    /// <code>
    /// soft ground, bored   Westerschelde (2003), twin 11.3 m, 6.6 km       170
    ///                      Groene Hart (1999), one 14.9 m bore, 7.2 km     120
    ///                      Katzenberg (2012), twin railway, 9.4 km          95
    ///                      HS2's guide (2011), twin 8.8 m inside, 7 km     120
    /// hard rock, bored     Guadarrama (2007), twin railway, 28.4 km         70
    ///                      Gotthard (2016), twin railway, 57 km            170
    /// blasted              Rennsteig (2003), twin 2-lane road, 7.9 km       50
    ///                      Eysturoy (2020), undersea road, 11.2 km          20
    /// immersed             Drogden (Øresund, 1995), 4 lanes + 2 tracks     280
    ///                      Fehmarnbelt (2020s), 4 lanes + 2 tracks         250 to 350
    ///                      Warnow (2003), 4 lanes, 790 m                   500
    /// cut and cover        Hamburg-Altona, 8 lanes, 2.2 km                 350
    ///                      Gaasperdammertunnel (2014), 5 cells, 3 km       330
    /// </code>
    /// </summary>
    public sealed class DigRates
    {
        public static DigRates Default { get; } = new DigRates();

        /// <summary>How many dig methods there are.</summary>
        public const int Methods = 5;

        /// <summary>The rates in force. Never null.</summary>
        public static DigRates Current { get; set; } = Default;

        // Cut and cover.
        public float CutAndCoverMaxDepth = 25f;
        // Hamburg-Altona's cover (42 m wide) came to 8 000 to 10 000 € a m² of plan with the motorway's widening under it:
        // a four-lane box at these prices is 150 to 200 M€ a kilometre.
        public long[] CutAndCoverExcavationPerCubicMetreCents = { 6_000, 12_000, 25_000 };     // soil, soft rock, hard rock
        public long CutAndCoverSlabPerSquareMetreCents = 300_000;                             // floor and roof slab, per m² of plan
        public long CutAndCoverWallPerSquareMetreCents = 150_000;                             // diaphragm walls, per m² of wall
        public float[] CutAndCoverMetresPerDay = { 3f, 1.5f, 0.75f };
        public float CutAndCoverWallThickness = 1f;

        // Tunnel boring machine.
        public long TunnelBoringSetupCents = 1_200_000_000;                                  // machine, launch and reception shafts
        public int TunnelBoringSetupDays = 120;
        // Soft ground and soft rock (#1679): between Katzenberg's and Westerschelde's twin bores, fit-out and shafts apart.
        // Hard rock (#1679): the Gotthard's two 9.5 m bores came to about CHF 85 000 a metre of bore, track and systems included.
        public long[] TunnelBoringPerCubicMetreCents = { 60_000, 55_000, 90_000 };
        public float[] TunnelBoringMetresPerDay = { 12f, 15f, 6f };
        public float TunnelBoringMinCoverDiameters = 1f;

        // Drill and blast.
        public long DrillAndBlastSetupCents = 100_000_000;
        public int DrillAndBlastSetupDays = 20;
        // #1679: between Norway's finished road tunnels (NOK 150 000 to 300 000 a metre) and the Lötschberg's (some CHF 50 000 a metre of bore).
        // Soft rock is held up close behind the face, by steel and sprayed concrete, so it costs the most.
        public long[] DrillAndBlastPerCubicMetreCents = { 0, 50_000, 28_000 };               // no blasting in soil
        public float[] DrillAndBlastMetresPerDay = { 0f, 4f, 5f };
        public float DrillAndBlastMinCoverDiameters = 0.5f;

        // Immersed tube (#1679): Drogden's elements, 38.8 m by 8.6 m, came to some 277 000 € a metre in today's money and Fehmarnbelt's,
        // 42 m by 8.9 m, to 250 000 to 350 000 €, dredging and systems included: 750 € per m³ of envelope for the elements themselves.
        public long ImmersedSetupCents = 6_000_000_000;                                     // casting basin, its dredged channel and the first elements
        public int ImmersedSetupDays = 300;
        public long ImmersedElementPerCubicMetreCents = 75_000;                             // per m³ of the element's outside envelope
        public long ImmersedDredgePerCubicMetreCents = 3_000;
        public long ImmersedArmourPerSquareMetreCents = 40_000;                             // backfill and rock armour over the trench
        public float ImmersedMetresPerDay = 6f;                                             // a 120 m element every three weeks
        public float ImmersedTrenchSlope = 3f;                                              // trench side slope, horizontal per vertical
        public float ImmersedBedding = 1f;                                                  // gravel bed under the elements
        public float ImmersedMaxTrenchDepth = 30f;                                          // floor of the elements below the bed

        // Floating tube (#1679): estimates all, none having been built. After Norway's studies for its fjords: a concrete or
        // steel tube at about twice an immersed element's price for its size, cables or floats, and joints at the shores.
        public long FloatingSetupCents = 9_000_000_000;                                      // dry dock, anchoring vessels, trials
        public int FloatingSetupDays = 400;
        public long FloatingPerCubicMetreCents = 140_000;                                    // per m³ of the tube's outside envelope
        public long FloatingLandfallPerCubicMetreCents = 200_000;                            // where it goes from the ground into the water
        public long TethersPerMetreCents = 3_000_000;                                        // cables and anchors, a metre of tunnel
        public long TethersPerMetrePerDepthCents = 10_000;                                   // and for each metre of water
        public long PontoonsPerMetreCents = 5_000_000;                                       // floats some 250 m apart
        public float FloatingMetresPerDay = 4f;

        /// <summary>Boring under open water: face pressure, slurry handling and the risk of the bed; basis points of the price.</summary>
        public int UnderWaterBoringPremiumBp = 2_500;

        /// <summary>Extra price below the water table (dewatering, sealing, grouting), basis points of the dry price, per method.</summary>
        public int[] BelowWaterTablePremiumBp = { 3_000, 1_000, 4_000, 0, 0 };

        /// <summary>Speed below the water table, basis points of the dry speed, per method.</summary>
        public int[] BelowWaterTableSpeedBp = { 8_000, 9_500, 7_000, 10_000, 10_000 };
    }

    /// <summary>
    /// The outside size of what one dig method builds: its width and height,
    /// how many such bores lie side by side, and how far its centre lies above
    /// the route given to the planner.
    /// </summary>
    public struct DigShape
    {
        public float Width;
        public float Height;
        public int Bores;
        public float Rise;

        /// <summary>Extra price of the digging for its form (a flat arch's support), basis points.</summary>
        public int PremiumBp;

        public DigShape(float width, float height, int bores = 1, float rise = 0f)
        {
            Width = width;
            Height = height;
            Bores = Math.Max(1, bores);
            Rise = rise;
            PremiumBp = 0;
        }

        /// <summary>Height of the works' top (outside) above the route.</summary>
        public float Top => Rise + Height * 0.5f;

        /// <summary>The same works for every method, one bore, centred on the route.</summary>
        public static DigShape[] Same(float width, float height)
        {
            var shapes = new DigShape[DigRates.Methods];
            for (int m = 0; m < shapes.Length; m++) shapes[m] = new DigShape(width, height);
            return shapes;
        }
    }

    /// <summary>What one dig method would mean for a route.</summary>
    public struct DigEstimate
    {
        public DigMethod Method;
        public bool Feasible;

        /// <summary>Why it cannot be used here, in English (translated when shown), or null.</summary>
        public string Reason;

        public long CostCents;
        public int Days;

        /// <summary>Surface closed while the works last, m² (cut and cover only).</summary>
        public float SurfaceClosedArea;

        /// <summary>Ground dug out, m³.</summary>
        public float ExcavatedVolume;
    }

    /// <summary>A route below ground and how each method would dig it.</summary>
    public sealed class DigPlan
    {
        public float Length;
        public float[] LengthIn = new float[3];

        /// <summary>Metres of route under open water (a river, lake or the sea), and the deepest water over it.</summary>
        public float LengthUnderWater;
        public float MaxWaterDepth;

        /// <summary>Least ground over the works' top where it runs under open water (NaN when it never does).</summary>
        public float MinCoverUnderWater = float.NaN;

        /// <summary>Metres of route whose floor is below the water table.</summary>
        public float LengthBelowWaterTable;

        /// <summary>Least and most cover above the works' top along the route, metres.</summary>
        public float MinCover;
        public float MaxCover;

        /// <summary>Deepest floor below the surface along the route, metres.</summary>
        public float MaxDepth;

        /// <summary>
        /// By method, the metres dug from the surface as a box before the bore starts, from the route's start and
        /// from its end (#1679); the whole route for the methods that build nothing else.
        /// </summary>
        public float[] BoxFromStart = new float[DigRates.Methods];
        public float[] BoxFromEnd = new float[DigRates.Methods];

        /// <summary>Metres a floating tunnel hangs in the water, and what holds it.</summary>
        public float LengthAfloat;
        public TunnelMooring Mooring;

        public DigEstimate[] Estimates = new DigEstimate[DigRates.Methods];

        /// <summary>The cheapest feasible method (the quicker one on a tie), or null when none can dig it.</summary>
        public DigMethod? Recommended;

        public DigEstimate Estimate(DigMethod m) => Estimates[(int)m];

        /// <summary>Rules a method out for a reason of the tunnel's own (its form), and recommends again.</summary>
        public void Refuse(DigMethod m, string reason)
        {
            ref DigEstimate e = ref Estimates[(int)m];
            if (!e.Feasible) return;
            e.Feasible = false;
            e.Reason = reason;
            Recommend();
        }

        /// <summary>Picks the cheapest feasible method, the quicker one on a tie.</summary>
        internal void Recommend()
        {
            Recommended = null;
            foreach (DigEstimate e in Estimates)
            {
                if (!e.Feasible) continue;
                if (Recommended != null)
                {
                    DigEstimate best = Estimates[(int)Recommended.Value];
                    if (e.CostCents > best.CostCents || (e.CostCents == best.CostCents && e.Days >= best.Days)) continue;
                }

                Recommended = e.Method;
            }
        }

        /// <summary>The method the player chose, or the recommended one when that is null.</summary>
        public DigEstimate Chosen(DigMethod? choice) =>
            choice.HasValue ? Estimates[(int)choice.Value] : Recommended.HasValue ? Estimates[(int)Recommended.Value] : default;

        /// <summary>The ground most of the route runs through.</summary>
        public DigClass MainGround
        {
            get
            {
                int best = 0;
                for (int i = 1; i < 3; i++) if (LengthIn[i] > LengthIn[best]) best = i;
                return (DigClass)best;
            }
        }
    }

    /// <summary>
    /// Prices a route below ground with each dig method, reading the ground from
    /// an <see cref="IGroundModel"/>, and recommends one. The route is the
    /// centre line of the works (absolute elevations), with the outside width
    /// and height of what is built.
    /// </summary>
    public static class DigPlanner
    {
        /// <summary>The route is read every this many metres.</summary>
        public const float SampleSpacing = 5f;

        /// <summary>
        /// Where the whole of a tunnel could be dug from the surface, a bored or blasted one may have this
        /// share of its length with too little ground above (its approaches), dug from the surface as a box;
        /// past it, cut and cover is the method. Where cut and cover cannot be (too deep, under water), the
        /// approaches may be as long as they must.
        /// </summary>
        public const float MaxShallowShare = 0.5f;

        public static DigPlan Plan(IReadOnlyList<Vector3> route, float width, float height, IGroundModel ground,
            Func<float, float, float> surface, DigRates rates = null) =>
            Plan(route, DigShape.Same(width, height), ground, surface, null, rates);

        /// <summary>
        /// As the shorter overload, with the size of the works for each method
        /// (<paramref name="shapes"/>, indexed by <see cref="DigMethod"/>: a box
        /// for cut and cover and immersed tubes, round bores for a boring
        /// machine, a horseshoe for blasting) and the height of open water over
        /// the ground from <paramref name="water"/> (NaN or at the ground where
        /// dry; null for a dry map). Under open water the ground height is the
        /// river or sea bed: nothing is dug from the surface there, a boring
        /// machine pays for the water's pressure, blasting needs
        /// <see cref="TunnelRules.SubseaRockCover"/> of rock, and an immersed
        /// tube becomes possible, or in deep water a floating one, held as
        /// <paramref name="mooring"/> asks (None: by the depth). For <paramref name="builtStart"/> and <paramref name="builtEnd"/>
        /// metres at its ends the tunnel stands out of a hillside (#1763, <see cref="MouthPlace.BuiltOut"/>): a box on the ground with
        /// earth laid over it, whatever the method.
        /// </summary>
        public static DigPlan Plan(IReadOnlyList<Vector3> route, DigShape[] shapes, IGroundModel ground,
            Func<float, float, float> surface, Func<float, float, float> water, DigRates rates = null, TunnelRules tunnelRules = null,
            TunnelMooring mooring = TunnelMooring.None, float builtStart = 0f, float builtEnd = 0f)
        {
            rates ??= DigRates.Current;
            ground ??= GroundModel.Current;
            tunnelRules ??= TunnelRules.Current;
            const int M = DigRates.Methods;
            var plan = new DigPlan { MinCover = float.PositiveInfinity, MaxCover = float.NegativeInfinity };
            for (int m = 0; m < M; m++)
            {
                plan.Estimates[m] = new DigEstimate { Method = (DigMethod)m, Feasible = true };
            }

            if (route == null || route.Count < 2 || shapes == null || shapes.Length < M)
            {
                // TRANSLATORS: A name or label in the dig planner. Short text: keep the translation short too
                for (int m = 0; m < M; m++) Fail(ref plan.Estimates[m], Translations.Mark("No route."));
                plan.MinCover = plan.MaxCover = 0f;
                return plan;
            }

            DigShape box = shapes[0], bore = shapes[1], horseshoe = shapes[2], tube = shapes[3], floating = shapes[4];
            float diameter = Math.Max(bore.Width, bore.Height);
            float boreArea = (float)(Math.PI * diameter * diameter * 0.25);
            float boxWidth = box.Width + 2f * rates.CutAndCoverWallThickness;
            float tubeWidth = tube.Width + 2f * rates.CutAndCoverWallThickness;   // of its approaches on land, dug from the surface
            float tallest = 0f;
            for (int m = 0; m < M; m++) tallest = Math.Max(tallest, shapes[m].Height);

            // Running totals per method, kept as doubles of cents and days.
            var cost = new double[M];
            var days = new double[M];
            var volume = new double[M];
            var minCrown = new float[M];
            var maxFloor = new float[M];
            for (int m = 0; m < M; m++) minCrown[m] = float.PositiveInfinity;
            float minRockCoverUnderWater = float.PositiveInfinity;
            float maxDryFloorTube = 0f, maxWetFloorTube = 0f, minWetCrownTube = float.PositiveInfinity;
            var shallow = new float[M];
            var shallowUnderWater = new bool[M];
            bool soilToBlast = false;
            bool landAbove = false;               // out of the ground on land, whatever the method
            float afloat = 0f, landfall = 0f, longestLandfall = 0f, deepestAfloat = 0f;
            bool nearSurface = false;
            double envelope = Math.PI * floating.Width * floating.Width * 0.25 * floating.Bores;
            var trailing = new float[M];          // metres of box up to the sample
            var bored = new bool[M];
            float whole = 0f, along = 0f, standing = 0f;
            for (int i = 0; i + 1 < route.Count; i++) whole += new Vector2(route[i + 1].X - route[i].X, route[i + 1].Z - route[i].Z).Length();

            for (int i = 0; i + 1 < route.Count; i++)
            {
                Vector3 a = route[i], b = route[i + 1];
                float length = new Vector2(b.X - a.X, b.Z - a.Z).Length();
                int n = Math.Max(1, (int)Math.Ceiling(length / SampleSpacing));
                float piece = length / n;
                for (int s = 0; s < n; s++)
                {
                    Vector3 p = Vector3.Lerp(a, b, (s + 0.5f) / n);
                    float top = surface != null ? surface(p.X, p.Z) : 0f;
                    float Crown(DigShape d) => top - (p.Y + d.Rise + d.Height * 0.5f);
                    float Floor(DigShape d) => top - (p.Y + d.Rise - d.Height * 0.5f);
                    float mid = Math.Max(0f, top - p.Y);
                    var cls = ground.DigClassAt(p.X, p.Z, mid);
                    float waterTop = water != null ? water(p.X, p.Z) : float.NaN;
                    float waterDepth = float.IsNaN(waterTop) ? 0f : waterTop - top;
                    bool underWater = waterDepth > 0.5f;
                    int c = (int)cls;
                    along += piece;
                    float here = along - piece * 0.5f;
                    bool builtOut = !underWater && (here < builtStart || whole - here < builtEnd);

                    // The plan's own figures, for the tallest of the works.
                    float crownAll = top - (p.Y + tallest * 0.5f), floorAll = top - (p.Y - tallest * 0.5f);
                    for (int m = 0; m < M; m++)
                    {
                        crownAll = Math.Min(crownAll, Crown(shapes[m]));
                        floorAll = Math.Max(floorAll, Floor(shapes[m]));
                        if (!builtOut) minCrown[m] = Math.Min(minCrown[m], Crown(shapes[m]));
                        maxFloor[m] = Math.Max(maxFloor[m], Floor(shapes[m]));
                    }

                    bool wet = underWater || floorAll > ground.WaterTableDepth(p.X, p.Z);
                    plan.Length += piece;
                    plan.LengthIn[c] += piece;
                    if (wet) plan.LengthBelowWaterTable += piece;
                    if (!builtOut) plan.MinCover = Math.Min(plan.MinCover, crownAll);
                    plan.MaxCover = Math.Max(plan.MaxCover, crownAll);
                    plan.MaxDepth = Math.Max(plan.MaxDepth, floorAll);
                    if (underWater)
                    {
                        plan.LengthUnderWater += piece;
                        plan.MaxWaterDepth = Math.Max(plan.MaxWaterDepth, waterDepth);
                        plan.MinCoverUnderWater = float.IsNaN(plan.MinCoverUnderWater) ? crownAll : Math.Min(plan.MinCoverUnderWater, crownAll);
                        minRockCoverUnderWater = cls == DigClass.Soil ? float.NegativeInfinity : Math.Min(minRockCoverUnderWater, Crown(horseshoe));
                        maxWetFloorTube = Math.Max(maxWetFloorTube, Floor(tube));
                        minWetCrownTube = Math.Min(minWetCrownTube, Crown(tube));
                    }
                    else
                    {
                        maxDryFloorTube = Math.Max(maxDryFloorTube, Floor(tube));
                        if (!builtOut) landAbove |= Math.Min(Crown(box), Crown(tube)) < 0f;
                    }

                    // Cut and cover: dig from the surface to the floor. An immersed tube's approaches on land are dug the same way.
                    void CutAndCover(int m, float w, float floor)
                    {
                        float depth = Math.Max(0f, floor);
                        double v = w * depth * piece;
                        double price = v * rates.CutAndCoverExcavationPerCubicMetreCents[c]
                            + w * piece * rates.CutAndCoverSlabPerSquareMetreCents
                            + 2.0 * depth * piece * rates.CutAndCoverWallPerSquareMetreCents;
                        if (builtOut)
                        {
                            // Its walls stand their full height, and earth is laid over it and against it, at 1:1.5 down each side.
                            float height = m == 3 ? tube.Height : box.Height, over = Math.Max(0f, height - depth) + tunnelRules.Mouths.Cover;
                            price += 2.0 * Math.Max(0f, height - depth) * piece * rates.CutAndCoverWallPerSquareMetreCents
                                + (w * tunnelRules.Mouths.Cover + 1.5 * over * over) * piece * rates.CutAndCoverExcavationPerCubicMetreCents[(int)DigClass.Soil];
                        }

                        Add(m, price, piece / rates.CutAndCoverMetresPerDay[c], v, wet);
                    }

                    CutAndCover(0, boxWidth, Floor(box));
                    if (!underWater)
                    {
                        CutAndCover(3, tubeWidth, Floor(tube));
                    }

                    // How far each method digs a box from the surface before (and after) its bore.
                    void Boxed(int m, bool boxed)
                    {
                        if (boxed)
                        {
                            trailing[m] += piece;
                            if (!bored[m]) plan.BoxFromStart[m] += piece;
                        }
                        else
                        {
                            bored[m] = true;
                            trailing[m] = 0f;
                        }

                        plan.BoxFromEnd[m] = trailing[m];
                    }

                    Boxed(0, true);
                    Boxed(3, true);

                    // Where there is too little ground over a machine or a blasted bore (the
                    // approaches to the portals), that stretch is dug from the surface as a box.
                    bool shallowBore = Crown(bore) < rates.TunnelBoringMinCoverDiameters * diameter;
                    bool shallowBlast = Crown(horseshoe) < rates.DrillAndBlastMinCoverDiameters * Math.Max(horseshoe.Width, horseshoe.Height);

                    if (builtOut)
                    {
                        // A box standing out of the hillside, no part of the ground a machine or a blast would have to go through.
                        shallowBore = shallowBlast = true;
                        standing += piece;
                    }

                    Boxed(1, shallowBore);
                    Boxed(2, shallowBlast);

                    // Tunnel boring machine, one per bore.
                    if (shallowBore)
                    {
                        shallow[1] += piece;
                        if (underWater) shallowUnderWater[1] = true;
                        CutAndCover(1, boxWidth, Floor(box));
                    }
                    else
                    {
                        double v = boreArea * piece * bore.Bores;
                        double price = v * rates.TunnelBoringPerCubicMetreCents[c];
                        if (underWater) price *= (10_000 + rates.UnderWaterBoringPremiumBp) / 10_000.0;
                        Add(1, price, piece / rates.TunnelBoringMetresPerDay[c], v, wet);
                    }

                    // Drill and blast, one face after the other.
                    if (shallowBlast)
                    {
                        shallow[2] += piece;
                        if (underWater) shallowUnderWater[2] = true;
                        CutAndCover(2, boxWidth, Floor(box));
                    }
                    else
                    {
                        if (cls == DigClass.Soil) soilToBlast = true;
                        double v = horseshoe.Width * horseshoe.Height * piece * horseshoe.Bores;
                        float speed = rates.DrillAndBlastMetresPerDay[c];
                        Add(2, v * rates.DrillAndBlastPerCubicMetreCents[c] * ((10_000 + horseshoe.PremiumBp) / 10_000.0), speed > 0f ? piece * horseshoe.Bores / speed : 0.0, v, wet);
                    }

                    // Immersed tube under the water: dredge a trench to below the elements, sink them, cover them.
                    if (underWater)
                    {
                        float trenchDepth = Math.Max(0f, Floor(tube) + rates.ImmersedBedding);
                        double trench = (tube.Width + rates.ImmersedTrenchSlope * trenchDepth) * trenchDepth * piece;
                        double element = tube.Width * tube.Height * piece;
                        double price = trench * rates.ImmersedDredgePerCubicMetreCents
                            + element * rates.ImmersedElementPerCubicMetreCents
                            + (tube.Width + 2f * rates.ImmersedTrenchSlope * Math.Max(0f, Crown(tube))) * piece * rates.ImmersedArmourPerSquareMetreCents;
                        Add(3, price, piece / rates.ImmersedMetresPerDay, trench, false);
                    }

                    // Floating: bored (or dug from the surface) in the ground, then through the shore's slope into the water.
                    bool buried = Crown(floating) >= rates.TunnelBoringMinCoverDiameters * floating.Height;
                    Boxed(4, !underWater && !buried);
                    if (!underWater && !buried)
                    {
                        CutAndCover(4, boxWidth, Floor(box));
                        landfall = 0f;
                    }
                    else if (buried)
                    {
                        double price = envelope * piece * rates.TunnelBoringPerCubicMetreCents[c];
                        if (underWater) price *= (10_000 + rates.UnderWaterBoringPremiumBp) / 10_000.0;
                        Add(4, price, piece / rates.TunnelBoringMetresPerDay[c], envelope * piece, false);
                        landfall = 0f;
                    }
                    else
                    {
                        // Its top sticks out of the bed or hangs over it: ships must pass over it.
                        nearSurface |= Crown(floating) < 0f && waterDepth + Crown(floating) < tunnelRules.FloatingShipDepth - 0.05f;
                        if (-Floor(floating) >= tunnelRules.FloatingBedClearance)
                        {
                            afloat += piece;
                            deepestAfloat = Math.Max(deepestAfloat, waterDepth);
                            double price = envelope * rates.FloatingPerCubicMetreCents
                                + (mooring == TunnelMooring.Pontoons || (mooring == TunnelMooring.None && waterDepth > tunnelRules.FloatingTetherMaxWater)
                                    ? rates.PontoonsPerMetreCents
                                    : rates.TethersPerMetreCents + waterDepth * (double)rates.TethersPerMetrePerDepthCents);
                            Add(4, price * piece, piece / rates.FloatingMetresPerDay, 0.0, false);
                            landfall = 0f;
                        }
                        else
                        {
                            landfall += piece;
                            longestLandfall = Math.Max(longestLandfall, landfall);
                            Add(4, envelope * piece * rates.FloatingLandfallPerCubicMetreCents, piece / rates.FloatingMetresPerDay, envelope * piece, false);
                        }
                    }
                }
            }

            void Add(int m, double price, double d, double v, bool wet)
            {
                if (wet)
                {
                    price *= (10_000 + rates.BelowWaterTablePremiumBp[m]) / 10_000.0;
                    d *= 10_000.0 / rates.BelowWaterTableSpeedBp[m];
                }

                cost[m] += price;
                days[m] += d;
                volume[m] += v;
            }

            if (float.IsPositiveInfinity(plan.MinCover)) plan.MinCover = 0f;   // it stands out of the ground all the way

            // Feasibility.
            if (plan.LengthUnderWater > 0f)
            {
                Fail(ref plan.Estimates[0], Translations.Mark("Cannot dig from the surface under open water."));
            }

            if (maxFloor[0] > rates.CutAndCoverMaxDepth)
            {
                Fail(ref plan.Estimates[0], Translations.Mark("Too deep to dig from the surface."));
            }

            // The approaches dug as boxes must be on land, and a short part of the route where the whole of it
            // could be dug from the surface instead (then cut and cover is the method). Where that cannot be,
            // through a hill too deep at its middle or under water, long boxed approaches are the only way,
            // as long as some of it is bored at all (#1679).
            bool fromSurface = plan.Estimates[0].Feasible;
            if (shallowUnderWater[1])
            {
                Fail(ref plan.Estimates[1], Translations.Mark("Too little ground under the water for a boring machine."));
            }
            else if (shallow[1] >= plan.Length - 1e-3f || (fromSurface && shallow[1] - standing > (plan.Length - standing) * MaxShallowShare))
            {
                Fail(ref plan.Estimates[1], Translations.Mark("Too little ground above for a boring machine."));
            }

            if (soilToBlast)
            {
                Fail(ref plan.Estimates[2], Translations.Mark("Blasting needs rock all the way; this route runs through soil."));
            }
            else if (shallow[2] >= plan.Length - 1e-3f || (fromSurface && shallow[2] - standing > (plan.Length - standing) * MaxShallowShare) || shallowUnderWater[2])
            {
                Fail(ref plan.Estimates[2], Translations.Mark("Too little rock above to blast safely."));
            }
            else if (plan.LengthUnderWater > 0f && minRockCoverUnderWater < tunnelRules.SubseaRockCover)
            {
                Fail(ref plan.Estimates[2], Translations.Mark("Too little rock between the tunnel and the water to blast safely."));
            }

            if (plan.LengthUnderWater <= 0f)
            {
                Fail(ref plan.Estimates[3], Translations.Mark("An immersed tube is sunk into open water; there is none on this route."));
            }
            else if (maxDryFloorTube > rates.CutAndCoverMaxDepth)
            {
                Fail(ref plan.Estimates[3], Translations.Mark("The approaches are too deep to dig from the surface."));
            }
            else if (minWetCrownTube < tunnelRules.ImmersedTubeCover - 0.05f)
            {
                Fail(ref plan.Estimates[3], Translations.Mark("An immersed tube needs to lie deeper, under a layer of backfill on the bed."));
            }
            else if (maxWetFloorTube > rates.ImmersedMaxTrenchDepth)
            {
                Fail(ref plan.Estimates[3], Translations.Mark("Too deep under the bed to dredge a trench for an immersed tube."));
            }
            else if (plan.MaxWaterDepth > tunnelRules.ImmersedMaxWaterDepth)
            {
                // TRANSLATORS: Why a tunnel cannot be built from boxes sunk to the sea floor
                Fail(ref plan.Estimates[3], Translations.Mark("The water is too deep for an immersed tube."));
            }

            // A floating tube is for water the others cannot cross.
            plan.LengthAfloat = afloat;
            plan.Mooring = afloat <= 0f ? TunnelMooring.None : mooring != TunnelMooring.None ? mooring
                : deepestAfloat > tunnelRules.FloatingTetherMaxWater ? TunnelMooring.Pontoons : TunnelMooring.Tethers;
            if (plan.MaxWaterDepth < tunnelRules.FloatingFromWaterDepth)
            {
                // TRANSLATORS: Why a floating tunnel (a tube hanging in the water) cannot be built
                Fail(ref plan.Estimates[4], Translations.Mark("A floating tunnel is for water too deep for the other methods."));
            }
            else if (landAbove)
            {
                Fail(ref plan.Estimates[4], Translations.Mark("Part of the route is above the ground."));
            }
            else if (nearSurface)
            {
                // TRANSLATORS: Why a floating tunnel (a tube hanging in the water) cannot be built
                Fail(ref plan.Estimates[4], Translations.Mark("Too near the surface: ships must pass over a floating tunnel."));
            }
            else if (afloat <= 0f)
            {
                // TRANSLATORS: Why a floating tunnel (a tube hanging in the water) cannot be built
                Fail(ref plan.Estimates[4], Translations.Mark("Nothing of this route floats: it runs in the bed."));
            }
            else if (longestLandfall > tunnelRules.FloatingMaxLandfall)
            {
                // TRANSLATORS: Why a floating tunnel (a tube hanging in the water) cannot be built. The bed is the sea floor
                Fail(ref plan.Estimates[4], Translations.Mark("Too long just over or in the bed; a floating tunnel needs a steeper shore."));
            }
            else if (plan.Mooring == TunnelMooring.Tethers && deepestAfloat > tunnelRules.FloatingTetherMaxWater)
            {
                // TRANSLATORS: Why a floating tunnel cannot be held by cables to the sea floor. Floats: pontoons at the surface
                Fail(ref plan.Estimates[4], Translations.Mark("The water is too deep for cables; hang it from floats."));
            }

            // Where the ground over it is thin every method digs a box from the surface (the cut and cover
            // box, an immersed tube's land approaches, a bored or blasted tunnel's shallow approaches), so
            // the route is out of the ground where that box's top is (#1096); a bore's crown above the
            // ground there is no matter, the box is dug instead.
            if (Math.Min(minCrown[0], minCrown[3]) < 0f)
            {
                for (int m = 0; m < M; m++)
                {
                    if (m == (int)DigMethod.Floating) continue;   // in the water it hangs over the bed; on land checked above
                    Fail(ref plan.Estimates[m], Translations.Mark("Part of the route is above the ground."));
                }
            }

            // One machine per bore, driven at the same time.
            cost[1] += rates.TunnelBoringSetupCents * (double)bore.Bores;
            days[1] += rates.TunnelBoringSetupDays;
            cost[2] += rates.DrillAndBlastSetupCents;
            days[2] += rates.DrillAndBlastSetupDays;
            cost[3] += rates.ImmersedSetupCents;
            days[3] += rates.ImmersedSetupDays;
            cost[4] += rates.FloatingSetupCents;
            days[4] += rates.FloatingSetupDays;

            for (int m = 0; m < M; m++)
            {
                ref DigEstimate e = ref plan.Estimates[m];
                e.CostCents = (long)Math.Round(cost[m]);
                e.Days = (int)Math.Ceiling(days[m] - 1e-3);
                e.ExcavatedVolume = (float)volume[m];
                if (m == 0)
                {
                    e.SurfaceClosedArea = boxWidth * plan.Length;
                }
            }

            plan.Recommend();
            if (float.IsPositiveInfinity(plan.MinCover))
            {
                plan.MinCover = plan.MaxCover = 0f;
            }

            return plan;
        }

        static void Fail(ref DigEstimate e, string reason)
        {
            if (e.Feasible)
            {
                e.Feasible = false;
                e.Reason = reason;
            }
        }

        /// <summary>Name of a method, in English (translated when shown).</summary>
        public static string Name(DigMethod m) => m switch
        {
            DigMethod.CutAndCover => Translations.Mark("Cut and cover"),
            DigMethod.TunnelBoring => Translations.Mark("Tunnel boring machine"),
            // TRANSLATORS: A name or label in the dig planner. Short text: keep the translation short too
            DigMethod.ImmersedTube => Translations.Mark("Immersed tube"),
            // TRANSLATORS: A name or label in the dig planner: a tube hanging in deep water. Short text: keep the translation short too
            DigMethod.Floating => Translations.Mark("Floating tunnel"),
            _ => Translations.Mark("Drill and blast"),
        };
    }
}
