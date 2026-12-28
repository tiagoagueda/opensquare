using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;

namespace OpenSquare.UI
{
    /// <summary>
    /// The rows of the roads menu for a tunnel's form, what holds a floating one, its extra equipment and its entrances
    /// (#1679), shown while drawing in tunnel mode, and only the choices the road or track in hand can have.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Which ends of the tunnel the row of entrances sets: 0 both, 1 where drawing starts, 2 where it ends.</summary>
        static int s_TunnelEnd;

        /// <summary>The depths a roundabout may be placed at, metres below the ground.</summary>
        static readonly float[] s_RoundaboutDepths = { 0f, 12f, 16f, 20f, 30f, 40f };

        /// <summary>The glyph a kind of tunnel entrance is shown with; the card uses it too.</summary>
        internal static string EntranceIcon(TunnelPortalKind kind) => kind switch
        {
            TunnelPortalKind.Headwall => "brick-wall",
            TunnelPortalKind.Sloped => "trending-up",
            TunnelPortalKind.CliffFace => "mountain",
            TunnelPortalKind.OpenBox => "box",
            TunnelPortalKind.DaylightScreens => "sun-medium",
            TunnelPortalKind.Hood or TunnelPortalKind.VentedHood => "wind",
            TunnelPortalKind.StreetRamp => "tram-front",
            TunnelPortalKind.Arch => "landmark",
            TunnelPortalKind.TubeCollar => "cylinder",
            _ => "sparkles",
        };

        /// <summary>The glyph for how a line comes to a tunnel's mouth (#1763): down a cutting, or straight into the hillside; the card uses it too.</summary>
        internal static string ApproachIcon(MouthApproach approach) => approach switch
        {
            MouthApproach.Cutting => "trending-down",
            MouthApproach.Straight => "move-right",
            _ => "sparkles",
        };

        internal static string FittingIcon(TunnelFittings fitting) =>
            fitting == TunnelFittings.Cooling ? "thermometer" : fitting == TunnelFittings.WideShuttles ? "truck" : "arrow-left-right";

        /// <summary>The glyph for a tunnel with its road's sidewalks, or without any (#1744); the card uses it too.</summary>
        internal static string SidewalksIcon(bool kept) => kept ? "footprints" : "ban";

        /// <summary>The glyph for how a tunnel's overhead line is fixed to its roof (#1757); the card uses it too.</summary>
        internal static string OverheadIcon(TunnelOverhead design) => design switch
        {
            TunnelOverhead.ConductorRail => "minus",
            TunnelOverhead.Catenary => "spline",
            TunnelOverhead.SingleWire => "cable",
            _ => "sparkles",
        };

        /// <summary>What the road tool's tunnel is for, with the road or track in hand.</summary>
        static TunnelUse UseInHand() => RoadTool.Section == null ? TunnelUse.Road : UndergroundTunnels.UseOf(RoadTool.Section);

        /// <summary>How near the middle of the view open water must be for a tunnel sunk or floated in it, metres, and frames an answer is kept.</summary>
        const float WaterReach = 3_000f;
        const int KeptFrames = 20;

        static readonly System.Collections.Generic.Dictionary<string, (int frame, string why)> s_Kept = new System.Collections.Generic.Dictionary<string, (int, string)>();
        static Presentation.Cameras.RtsCameraController s_TunnelCamera;

        /// <summary>A reason worked out a few times a second, not each frame for each button.</summary>
        internal static string Kept(string key, System.Func<string> why)
        {
            int now = UnityEngine.Time.frameCount;
            if (s_Kept.TryGetValue(key, out (int frame, string why) kept) && now >= kept.frame && now - kept.frame < KeptFrames) return kept.why;
            string reason = why();
            s_Kept[key] = (now, reason);
            return reason;
        }

        /// <summary>Why a dig method cannot be chosen here (#1763): a tube sunk or floated needs open water near what the player looks at.</summary>
        internal static string DigRefusal(DigMethod? dig)
        {
            if (dig != DigMethod.ImmersedTube && dig != DigMethod.Floating) return null;
            return Kept("dig." + dig, () =>
            {
                if (s_TunnelCamera == null) s_TunnelCamera = FindAnyObjectByType<Presentation.Cameras.RtsCameraController>();
                return s_TunnelCamera == null ? null : UndergroundTunnels.WaterRefusal(dig, Core.Terrain.MapSession.Current, s_TunnelCamera.Focus.xz, WaterReach);
            });
        }

        static bool TunnelRowShown(RoadTool road, string row) => RoadRowShown(row, road.CurrentMode, RoadTool.Vertical, deckInHand: false);

        static void RegisterTunnelOptions(RoadTool road)
        {
            RegisterTunnelLines(road);   // what a tunnel carries, line by line (#1745)
            void Option(string id, string row, int order, [Localised] string name, string lucide, System.Func<bool> selected, System.Action select, System.Func<bool> fits = null,
                System.Func<string> refusal = null) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = row, Order = order, Name = name, LucideIcon = lucide,
                    IsSelected = selected, Select = select, Shown = () => TunnelRowShown(road, row) && (fits == null || fits()),
                    Refusal = refusal == null ? null : () => Kept(id, refusal),
                });

            // A form the road or track can never have is not there; one it cannot have with what else is chosen is grey, saying why (#1763).
            void Form(string id, [Localised] string name, string lucide, TunnelForm form, int order) =>
                Option(id, "tunnel-form", order, name, lucide, () => RoadTool.Tunnel.Form == form, () =>
                {
                    TunnelWish wish = RoadTool.Tunnel;
                    wish.Form = form;
                    RoadTool.Tunnel = wish;
                }, () => UndergroundTunnels.CanHave(RoadTool.Section, form),
                    () => UndergroundTunnels.FormRefusal(RoadTool.Section, form, RoadTool.Dig, RoadTool.Layout, RoadTool.Tunnel));
            Form("road.tunnel.form.auto", "Tunnel form: as the tunnel rules suggest", "sparkles", TunnelForm.Auto, 315);
            Form("road.tunnel.form.plain", "Tunnel form: bores for the road or track alone", "circle", TunnelForm.Plain, 315);
            Form("road.tunnel.form.service", "Tunnel form: a service bore beside the others, for rescue and maintenance", "circle-dot", TunnelForm.ServiceBore, 315);
            Form("road.tunnel.form.decks", "Tunnel form: one carriageway over the other, for a divided road", "layers", TunnelForm.DoubleDeck, 315);
            Form("road.tunnel.form.arch", "Tunnel form: one wide flat arch, blasted in rock", "unfold-horizontal", TunnelForm.FlatArch, 315);

            // How steep its ramps are (#1763); what each means depends on what runs there, so the hint gives the figures.
            void Ramps(string id, [Localised] string name, string icon, RampSlope slope) =>
                Option(id, "tunnel-ramps", 314, name, icon, () => RoadTool.Tunnel.Ramps == slope, () =>
                {
                    TunnelWish wish = RoadTool.Tunnel;
                    wish.Ramps = slope;
                    RoadTool.Tunnel = wish;
                }, slope == RampSlope.Steep ? () => RoadTool.Section != null && UndergroundTunnels.GradesOf(RoadTool.Section).HasShort : (System.Func<bool>)null);
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over: the game decides how steep the ramps down to it are
            Ramps("road.tunnel.ramps.auto", "Tunnel ramps: as gentle as the drawn length allows", "sparkles", RampSlope.Auto);
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over
            Ramps("road.tunnel.ramps.gentle", "Tunnel ramps: gentle and long, easy for bicycles, wheelchairs and heavy vehicles", GameIcons.RampGentle, RampSlope.Gentle);
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over
            Ramps("road.tunnel.ramps.normal", "Tunnel ramps: the steepest allowed at any length", GameIcons.RampNormal, RampSlope.Normal);
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over: short ramps may be steeper than long ones
            Ramps("road.tunnel.ramps.steep", "Tunnel ramps: steep and short", GameIcons.RampSteep, RampSlope.Steep);

            // Sidewalks through the tunnel (#1744): only for a road that has them, and not on two decks.
            void Sidewalks(string id, [Localised] string name, bool none) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = "tunnel-sidewalks", Order = 315, Name = name, LucideIcon = SidewalksIcon(!none),
                    IsSelected = () => RoadTool.Tunnel.NoSidewalks == none,
                    Select = () =>
                    {
                        TunnelWish wish = RoadTool.Tunnel;
                        wish.NoSidewalks = none;
                        RoadTool.Tunnel = wish;
                    },
                    Shown = () => TunnelRowShown(road, "tunnel-form") && RoadTool.Section != null && UndergroundTunnels.HasSidewalks(RoadTool.Section)
                        && RoadTool.Tunnel.Form != TunnelForm.DoubleDeck,
                });
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over: the tunnel is dug wide enough for the sidewalks the road has
            Sidewalks("road.tunnel.sidewalks.road", "Tunnel with the road's sidewalks: wider, and people walk through", false);
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over: the road's sidewalks end at the tunnel's entrances
            Sidewalks("road.tunnel.sidewalks.none", "Tunnel without sidewalks: narrower, and people on foot go another way", true);

            // The overhead line fixed to the roof (#1757): only for a line with wires, and only the designs it can have.
            void Overhead(string id, [Localised] string name, TunnelOverhead design) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = "tunnel-overhead", Order = 315, Name = name, LucideIcon = OverheadIcon(design),
                    IsSelected = () => RoadTool.Tunnel.Overhead == design,
                    Select = () =>
                    {
                        TunnelWish wish = RoadTool.Tunnel;
                        wish.Overhead = design;
                        RoadTool.Tunnel = wish;
                    },
                    Shown = () =>
                    {
                        if (!TunnelRowShown(road, "tunnel-form") || RoadTool.Section == null) return false;
                        OverheadLine line = TunnelOverheads.Line(RoadTool.Section);
                        return line.Wired && !line.Street && TunnelOverheads.Allowed(design, line);
                    },
                });
            // TRANSLATORS: A choice of the rail tool for a new tunnel, shown on mouse-over: the game decides how the overhead wires are fixed to the tunnel's roof
            Overhead("road.tunnel.overhead.auto", "Overhead line in the tunnel: as the tunnel rules suggest", TunnelOverhead.Unchosen);
            // TRANSLATORS: A choice of the rail tool for a new tunnel, shown on mouse-over: a rigid metal bar under the roof holds the contact wire; trains must not run fast under it
            Overhead("road.tunnel.overhead.rail", "Overhead line in the tunnel: a conductor rail under the roof, with a speed limit", TunnelOverhead.ConductorRail);
            // TRANSLATORS: A choice of the rail tool for a new tunnel, shown on mouse-over: wires as on the open line but lower, which need a taller tunnel
            Overhead("road.tunnel.overhead.catenary", "Overhead line in the tunnel: catenary for fast trains, in a taller and dearer bore", TunnelOverhead.Catenary);
            // TRANSLATORS: A choice of the rail tool for a new tunnel, shown on mouse-over: one wire hanging from the roof, as for trams
            Overhead("road.tunnel.overhead.wire", "Overhead line in the tunnel: a single wire on hangers, for trams and slow trains", TunnelOverhead.SingleWire);

            void Mooring(string id, [Localised] string name, string lucide, TunnelMooring mooring) =>
                Option(id, "tunnel-mooring", 316, name, lucide, () => RoadTool.Tunnel.Mooring == mooring, () =>
                {
                    TunnelWish wish = RoadTool.Tunnel;
                    wish.Mooring = mooring;
                    RoadTool.Tunnel = wish;
                }, () => RoadTool.Dig == DigMethod.Floating);
            Mooring("road.tunnel.mooring.auto", "Floating tunnel: held as the depth of the water suggests", "sparkles", TunnelMooring.None);
            Mooring("road.tunnel.mooring.cables", "Floating tunnel: held down by cables to the sea floor", "arrow-down-to-line", TunnelMooring.Tethers);
            Mooring("road.tunnel.mooring.floats", "Floating tunnel: hung from floats at the surface", "ship", TunnelMooring.Pontoons);

            void Fitting(string id, [Localised] string name, TunnelFittings fitting) =>
                Option(id, "tunnel-fittings", 317, name, FittingIcon(fitting), () => (RoadTool.Tunnel.Fittings & fitting) != 0, () =>
                {
                    TunnelWish wish = RoadTool.Tunnel;
                    wish.Fittings ^= fitting;
                    RoadTool.Tunnel = wish;
                }, () => UndergroundTunnels.CanHave(RoadTool.Section, fitting),
                    () => UndergroundTunnels.FittingRefusal(RoadTool.Section, fitting, RoadTool.Dig, RoadTool.Layout, RoadTool.Tunnel));
            Fitting("road.tunnel.fit.ducts", "Ducts between twin bores, so trains push less air and draw less power", TunnelFittings.ReliefDucts);
            Fitting("road.tunnel.fit.cooling", "Cooling, for long and busy railway tunnels", TunnelFittings.Cooling);
            // TRANSLATORS: A choice of the rail tool for a new tunnel, shown on mouse-over: its bores are dug wider and taller, for trains that carry cars and lorries, as under the English Channel
            Fitting("road.tunnel.fit.shuttles", "Wide bores for car shuttles and trains that carry lorries", TunnelFittings.WideShuttles);

            // How the line comes to each mouth (#1763), set for the ends chosen beside it, as the entrances are.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "road.tunnel.mouth.end", Group = "Roads", Row = "tunnel-mouth", Order = 317, LucideIcon = "arrow-left-right",
                Name = "Which entrances the choices beside set: both, the first or the last. Click for the next",
                // TRANSLATORS: Beside the choice of tunnel entrances: they are set at both ends. Short text: keep the translation short too
                Value = () => s_TunnelEnd == 0 ? Translations.T("both") : s_TunnelEnd.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Select = () => s_TunnelEnd = (s_TunnelEnd + 1) % 3, Shown = () => TunnelRowShown(road, "tunnel-entrance"),
            });
            void Mouth(string id, [Localised] string name, MouthApproach approach) =>
                HudRegistry.Register(new HudMenuOption
                {
                    Id = id, Group = "Roads", Row = "tunnel-mouth", Order = 317, Name = name, LucideIcon = ApproachIcon(approach),
                    IsSelected = () => (s_TunnelEnd == 2 || RoadTool.Tunnel.ApproachStart == approach) && (s_TunnelEnd == 1 || RoadTool.Tunnel.ApproachEnd == approach),
                    Select = () =>
                    {
                        TunnelWish wish = RoadTool.Tunnel;
                        if (s_TunnelEnd != 2) wish.ApproachStart = approach;
                        if (s_TunnelEnd != 1) wish.ApproachEnd = approach;
                        RoadTool.Tunnel = wish;
                    },
                    Shown = () => TunnelRowShown(road, "tunnel-entrance"),
                });
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over: the game picks a cutting or an entrance straight in the slope
            Mouth("road.tunnel.mouth.auto", "Way to the tunnel entrance: as the ground suggests", MouthApproach.Auto);
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over. A cutting is a trench dug into the ground for the road or track
            Mouth("road.tunnel.mouth.cutting", "Way to the tunnel entrance: down a cutting", MouthApproach.Cutting);
            // TRANSLATORS: A choice of the road tool for a new tunnel, shown on mouse-over: on the level into the slope of a hill or a cliff
            Mouth("road.tunnel.mouth.straight", "Way to the tunnel entrance: straight into the hillside, without a cutting", MouthApproach.Straight);

            HudRegistry.Register(new HudMenuOption
            {
                Id = "road.tunnel.end", Group = "Roads", Row = "tunnel-entrance", Order = 318, LucideIcon = "arrow-left-right",
                Name = "Which entrances the choices beside set: both, the first or the last. Click for the next",
                // TRANSLATORS: Beside the choice of tunnel entrances: they are set at both ends. Short text: keep the translation short too
                Value = () => s_TunnelEnd == 0 ? Translations.T("both") : s_TunnelEnd.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Select = () => s_TunnelEnd = (s_TunnelEnd + 1) % 3, Shown = () => TunnelRowShown(road, "tunnel-entrance"),
            });
            // The vented hood is not offered: a long hood is always built with vents.
            TunnelPortalKind[] kinds =
            {
                TunnelPortalKind.Auto, TunnelPortalKind.Headwall, TunnelPortalKind.Sloped, TunnelPortalKind.CliffFace, TunnelPortalKind.OpenBox,
                TunnelPortalKind.DaylightScreens, TunnelPortalKind.Hood, TunnelPortalKind.StreetRamp, TunnelPortalKind.Arch,
                TunnelPortalKind.TubeCollar,
            };
            foreach (TunnelPortalKind each in kinds)
            {
                TunnelPortalKind kind = each;
                Option("road.tunnel.entrance." + kind.ToString().ToLowerInvariant(), "tunnel-entrance", 319, TunnelPortals.Name(kind), EntranceIcon(kind),
                    () => (s_TunnelEnd == 2 || RoadTool.Tunnel.PortalStart == kind) && (s_TunnelEnd == 1 || RoadTool.Tunnel.PortalEnd == kind),
                    () =>
                    {
                        TunnelWish wish = RoadTool.Tunnel;
                        if (s_TunnelEnd != 2) (wish.PortalStart, wish.HoodStart) = (kind, 0f);
                        if (s_TunnelEnd != 1) (wish.PortalEnd, wish.HoodEnd) = (kind, 0f);
                        RoadTool.Tunnel = wish;
                    },
                    () => TunnelPortals.Allows(UseInHand(), kind));
            }
        }

        /// <summary>How deep roundabouts are placed (#1679), beside their sizes.</summary>
        static void RoundaboutDepthOption(RoadTool road) => HudRegistry.Register(new HudMenuOption
        {
            Id = "road.roundabout.depth", Group = "Roads", Row = "roundabout", Order = 315, LucideIcon = "arrow-down-to-line",
            Name = "Depth of the roundabout below the ground, to join tunnels: click for the next",
            Value = () => DisplayUnits.Length(RoadTool.RoundaboutDepth),
            IsSelected = () => RoadTool.RoundaboutDepth > 0f,
            Select = () =>
            {
                int i = System.Array.IndexOf(s_RoundaboutDepths, RoadTool.RoundaboutDepth);
                RoadTool.RoundaboutDepth = s_RoundaboutDepths[(i + 1) % s_RoundaboutDepths.Length];
                if (road.CurrentMode != RoadTool.Mode.Roundabout) road.SetMode(RoadTool.Mode.Roundabout);
            },
        });
    }
}
