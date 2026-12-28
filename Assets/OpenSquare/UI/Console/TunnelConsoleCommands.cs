using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>tunnel</c> console command: the city's road tunnels, and the size
    /// of a bore for a road or a railway (see docs/COMMANDS.md and docs/TUNNELS.md).
    /// </summary>
    static class TunnelConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "tunnel",
                Usage = "[road <lanes> [oneway] [tbm|box|blast] [one|twin] | rail <kind> <1-4> [overhead|third|none] [gauge] [tbm|box|blast] [one|twin] | rules"
                    + " | adr [A-E|auto] | close <days> [half] | fire [car|lorry|major|train|leak|breakdown] | hours <from> <to>|always | crossover [build]"
                    + " | renew [now|<days>|cancel] | hoods | entrance [<kind> [metres]] | mouth [auto|cutting|straight] | fit <ducts|cooling> | lines [<line> [on|off]]"
                    + " | sidewalks [road|none] | overhead [auto|rail|catenary|wire]"
                    + " | stop [lanes|bays] [metres] [build] | rescue [build]]",
                Help = "Lists the city's road tunnels, or sizes a tunnel's bores for a road or a railway by the tunnel rules. "
                    + "adr, close and fire act on the road tunnel where the camera looks: its dangerous-goods category, a closure for works, a fire. "
                    + "hours sets when the foot or cycle tunnel there is shut at night. "
                    + "crossover shows where trains can change tracks in the railway tunnel where the camera looks, or what a crossover there would cost, and builds it. "
                    + "renew, entrance and fit act on the tunnel of any use there: renewing its equipment, building another entrance, fitting ducts or cooling. hoods lists the entrances trains slow down at. "
                    + "mouth shows how the road or track comes to the tunnel's entrance there, and what the other way would cost; with cutting, straight or auto (what the ground suggests) it changes it. "
                    + "sidewalks shows whether people walk through the tunnel there on its road's sidewalks, and what changing that would cost; with road or none it changes it. "
                    + "overhead shows how the overhead line is fixed to the roof of the tunnel there, what that holds trains to, and what fitting each other design would cost; with a design it fits it, and auto is what the game picks for the line. "
                    + "lines lists the utility lines that run through the tunnel there; with a line it shows what laying it or taking it out would cost, how many days of works it takes and what they do to the traffic, and with on or off it does it. "
                    + "stop shows what a bus station or tram stop in the road or tram tunnel there would cost, rescue what rescue platforms in the railway tunnel there would, and with build they build it.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            string word = args.Length > 0 ? args[0].ToLowerInvariant() : null;
            return word switch
            {
                null => List(),
                "road" => Road(args),
                "rail" => Rail(args),
                "rules" => RulesText(),
                "adr" => Adr(args),
                "close" => Close(args),
                "fire" => Fire(args),
                "hours" => Hours(args),
                "crossover" => Crossover(args),
                "renew" => Renew(args),
                "hoods" => Hoods(),
                "entrance" => EntranceHere(args),
                "mouth" => MouthHere(args),
                "fit" => Fit(args),
                "sidewalks" => Sidewalks(args),
                "overhead" => Overhead(args),
                "lines" => Lines(args),
                "stop" => Platforms(args, false),
                "rescue" => Platforms(args, true),
                _ => Translations.T("Use: tunnel, tunnel road <lanes> [oneway] [tbm|box|blast] [one|twin], tunnel rail <kind> <1-4> [overhead|third|none] [gauge], tunnel rules, tunnel adr [A-E|auto], tunnel close <days> [half], tunnel fire [car|lorry|major|train|leak|breakdown], tunnel hours <from> <to>|always, tunnel crossover [build], tunnel renew [now|<days>|cancel], tunnel hoods, tunnel entrance [<kind> [metres]], tunnel fit <ducts|cooling>, tunnel lines [<line> [on|off]], tunnel stop [lanes|bays] [metres] [build] or tunnel rescue [build]."),
            };
        }

        /// <summary>Where the camera looks, on the ground.</summary>
        static float3 ViewCentre()
        {
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (camera == null)
            {
                return float3.zero;
            }

            var ray = new UnityEngine.Ray(camera.transform.position, camera.transform.forward);
            if (Core.Terrain.MapSession.HasMap && Core.Terrain.MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                return new float3(hit.x, 0f, hit.z);
            }

            var ground = new UnityEngine.Plane(UnityEngine.Vector3.up, UnityEngine.Vector3.zero);
            return ground.Raycast(ray, out float distance) ? (float3)ray.GetPoint(distance) : new float3(camera.transform.position.x, 0f, camera.transform.position.z);
        }

        /// <summary>The road tunnel where the camera looks, or null.</summary>
        static TunnelOperationsSystem.Tunnel TunnelHere(out EntityManager em)
        {
            em = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return null;
            }

            em = world.EntityManager;
            return TunnelOperationsSystem.FindRoadTunnel(em, ViewCentre(), 60f);
        }

        /// <summary>Shows or sets the dangerous-goods category of the road tunnel where the camera looks (issue #235).</summary>
        static string Adr(string[] args)
        {
            TunnelOperationsSystem.Tunnel tunnel = TunnelHere(out _);
            if (tunnel == null)
            {
                return Translations.T("Look at a road tunnel first.");
            }

            if (args.Length < 2)
            {
                TunnelAdr now = TunnelOperationsSystem.CategoryOf(tunnel);
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the letter; {1} is the auto; {2} is the t
                return Translations.T("Dangerous goods category {0} ({1}): {2}.", TunnelDangerousGoods.Letter(now),
                    tunnel.Built.Adr == TunnelAdr.Auto ? Translations.T("as the tunnel rules suggest") : Translations.T("set by the traffic office"),
                    Translations.T(TunnelDangerousGoods.Meaning(now)));
            }

            if (!TunnelDangerousGoods.TryParse(args[1], out TunnelAdr adr))
            {
                return Translations.T("Give a category A to E, or auto.");
            }

            CommandQueue.Enqueue(new SetTunnelDangerousGoodsCommand(tunnel.At, adr));
            // TRANSLATORS: Console output in the tunnel console commands. {0} is the letter; {1} is the t
            return Translations.T("Dangerous goods category {0} asked for: {1}.", TunnelDangerousGoods.Letter(adr), Translations.T(TunnelDangerousGoods.Meaning(adr)));
        }

        /// <summary>Closes the road tunnel where the camera looks for works (issue #235).</summary>
        static string Close(string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days < 1 || days > CloseTunnelForWorksCommand.MaxDays)
            {
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the max days
                return Translations.T("Give the days of works, 1 to {0}.", CloseTunnelForWorksCommand.MaxDays);
            }

            TunnelOperationsSystem.Tunnel tunnel = TunnelHere(out _);
            if (tunnel == null)
            {
                return Translations.T("Look at a road tunnel first.");
            }

            bool half = args.Length > 2 && args[2].ToLowerInvariant() == "half";
            CommandQueue.Enqueue(new CloseTunnelForWorksCommand(tunnel.At, days, half));
            // TRANSLATORS: "Closing half the tunnel's lane": Console output in the tunnel console commands. {0} is the days | "Closing the tunnel for {0} day": Console output in the tunnel console commands. {0} is the days
            return half ? Translations.T("Closing half the tunnel's lanes for {0} days of works.", days) : Translations.T("Closing the tunnel for {0} days of works.", days);
        }

        /// <summary>When the foot or cycle tunnel where the camera looks is shut at night (#1679): "hours 22:00 6:00", or "hours always" for open day and night.</summary>
        static string Hours(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            TunnelOperationsSystem.Tunnel tunnel = world != null && world.IsCreated ? PathTunnelHoursSystem.Find(world.EntityManager, ViewCentre(), 60f) : null;
            if (tunnel == null)
            {
                // TRANSLATORS: Console output: no tunnel for walking or cycling is where the camera looks.
                return Translations.T("Look at a foot or cycle tunnel first.");
            }

            if (args.Length == 2 && args[1].ToLowerInvariant() == "always")
            {
                CommandQueue.Enqueue(new SetPathTunnelHoursCommand(tunnel.At, 0, 0));
                // TRANSLATORS: Console output: the foot or cycle tunnel is no longer shut at night.
                return Translations.T("Open day and night.");
            }

            if (args.Length < 3 || !NightClosing.TryParse(args[1], out int from) || !NightClosing.TryParse(args[2], out int to))
            {
                // TRANSLATORS: Console output: how to say when a foot tunnel is shut. Keep the words "always" and the times as they are.
                return Translations.T("Give the times it shuts and opens, such as 22:00 6:00, or always.");
            }

            CommandQueue.Enqueue(new SetPathTunnelHoursCommand(tunnel.At, from, to));
            // TRANSLATORS: Console output. {0} is the time a foot tunnel shuts in the evening, {1} the time it opens
            return Translations.T("Shut from {0} to {1}.", args[1], args[2]);
        }

        /// <summary>Sets off a fire in the road tunnel where the camera looks (issue #235): a scenario's or a tester's event.</summary>
        static string Fire(string[] args)
        {
            TunnelFireKind kind = (args.Length > 1 ? args[1].ToLowerInvariant() : "car") switch
            {
                "car" => TunnelFireKind.Car,
                "lorry" or "truck" => TunnelFireKind.Lorry,
                "major" => TunnelFireKind.Major,
                "train" => TunnelFireKind.Train,
                "leak" => TunnelFireKind.PressureLoss,
                "breakdown" => TunnelFireKind.Breakdown,
                _ => TunnelFireKind.None,
            };
            if (kind == TunnelFireKind.None)
            {
                return Translations.T("Incidents: car, lorry, major, train, leak, breakdown.");
            }

            TunnelOperationsSystem.Tunnel tunnel = (kind < TunnelFireKind.Major ? TunnelHere(out _) : AnyHere(out _));
            if (tunnel == null)
            {
                return kind < TunnelFireKind.Major ? Translations.T("Look at a road tunnel first.") : Translations.T("Look at a tunnel first.");
            }

            CommandQueue.Enqueue(new StartTunnelFireCommand(tunnel.At, kind));
            // TRANSLATORS: Console output in the tunnel console commands. {0} is the t
            return Translations.T("{0} in the tunnel.", Translations.T(TunnelFires.Name(kind)));
        }

        /// <summary>The crossovers of the railway tunnel where the camera looks, and what one more there would cost; with "build", builds it (#1679).</summary>
        static string Crossover(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return string.Empty;
            EntityManager em = world.EntityManager;
            float3 at = ViewCentre();
            TunnelCrossoverPlan plan = RoadNetworkEditor.PlanTunnelCrossover(em, at);
            if (plan.Segment == Entity.Null) return Translations.T(plan.Problem);
            if (args.Length > 1 && args[1].ToLowerInvariant() == "build")
            {
                if (!plan.Valid) return Translations.T(plan.Problem);
                if (Whose(TunnelOwner.Of(em, plan.Segment)) is { } whose) return whose;
                CommandQueue.Enqueue(new BuildTunnelCrossoverCommand(at));
                // TRANSLATORS: Console output of "tunnel crossover build": switches between the two tracks of a railway tunnel
                return Translations.T("Building a crossover where the camera looks.");
            }

            var text = new System.Text.StringBuilder();
            foreach (TunnelOperationsSystem.Tunnel tunnel in TunnelOperationsSystem.Tunnels(em))
            {
                if (!tunnel.Segments.Contains(plan.Segment)) continue;
                TunnelLine line = TunnelLine.Of(em, tunnel.Segments);
                foreach (TunnelCrossover c in line.Crossovers)
                {
                    // TRANSLATORS: Console output of "tunnel crossover": one place where trains can change tracks. {0} is its distance from the tunnel's first entrance
                    text.AppendLine(Translations.T("Crossover at {0}.", DisplayUnits.Length(c.At)));
                }
            }

            // TRANSLATORS: Console output of "tunnel crossover": a crossover that could be built. {0} is its length, {1} its price, {2} the days of works
            text.Append(plan.Valid ? Translations.T("A crossover here: {0} long, {1}, {2} days of works.", DisplayUnits.Length(plan.Length), DisplayUnits.Money(plan.TotalCents / 100.0), plan.Days) : Translations.T(plan.Problem));
            return text.ToString();
        }

        /// <summary>The tunnel of any use where the camera looks (a town railway's stretch), or null.</summary>
        static TunnelOperationsSystem.Tunnel AnyHere(out EntityManager em)
        {
            em = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return null;
            em = world.EntityManager;
            return TunnelOperationsSystem.FindTunnel(em, ViewCentre(), 60f);
        }

        /// <summary>Why the local player orders no works in a tunnel: it is a company's (#1414); or null.</summary>
        static string Whose(TunnelOwner owner) => owner.Refusal(Core.Politics.GovernanceSession.LocalPlayer);

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        /// <summary>The calendar time now; 0 before the clock runs.</summary>
        static long NowMs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            return q.IsEmpty ? 0 : q.GetSingleton<Core.SimClock>().CalendarMs;
        }

        /// <summary>The age of the equipment of the tunnel where the camera looks and what renewing it costs; plans or cancels it (#1679).</summary>
        static string Renew(string[] args)
        {
            TunnelOperationsSystem.Tunnel tunnel = AnyHere(out EntityManager em);
            if (tunnel == null) return Translations.T("Look at a tunnel first.");
            if (args.Length > 1)
            {
                string when = args[1].ToLowerInvariant();
                int days;
                if (when == "cancel") days = PlanTunnelRenewalCommand.Cancel;
                else if (when == "now") days = 0;
                else if (!int.TryParse(when, NumberStyles.None, CultureInfo.InvariantCulture, out days) || days > PlanTunnelRenewalCommand.MaxDays)
                {
                    return Translations.T("Use: tunnel renew [now|<days>|cancel].");
                }

                if (Whose(TunnelOwner.Of(em, tunnel)) is { } whose) return whose;
                CommandQueue.Enqueue(new PlanTunnelRenewalCommand(tunnel.At, days));
                return days < 0 ? Translations.T("Cancelling the renewal.")
                    // TRANSLATORS: Console output. {0} is a number of days
                    : Translations.T("Renewing the tunnel's equipment in {0} days.", days);
            }

            using EntityQuery clock = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            long today = Core.Calendar.GameCalendar.DayNumber(clock.IsEmpty ? 0 : clock.GetSingleton<Core.SimClock>().CalendarMs);
            TunnelRules rules = TunnelRules.Current;
            TunnelOperationsSystem.Equipment(em, tunnel, rules, out long oldest, out long cents);
            bool half = TunnelOperationsSystem.HalfOpen(em, tunnel);
            // TRANSLATORS: Console output about a tunnel's equipment (lights, fans, signals). {0} is its age in years; {1} is how many years it lasts; {2} is an amount of money; {3} is a number of days
            string text = Translations.T("Its equipment is {0} years old and lasts {1}. Renewing it costs {2} and takes {3} days.",
                TunnelRenewal.AgeYears(oldest, today).ToString("0.0", CultureInfo.InvariantCulture), rules.For(tunnel.Use).RenewalYears, Money(cents),
                TunnelRenewal.Days(rules, tunnel.Length, half));
            text += " " + (half ? Translations.T("Half of it stays open.") : Translations.T("It is closed meanwhile."));
            long planned = TunnelOperationsSystem.PlannedRenewal(em, tunnel);
            // TRANSLATORS: Console output. {0} is a number of days
            if (planned != 0) text += " " + Translations.T("Planned in {0} days.", System.Math.Max(0, planned - today));
            return text;
        }

        /// <summary>The entrances trains slow down at, and the hoods they would need (#1679).</summary>
        static string Hoods()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
            EntityManager em = world.EntityManager;
            List<TunnelOperationsSystem.Entrance> slow = TunnelOperationsSystem.Entrances(em, TunnelOperationsSystem.Tunnels(em), TunnelRules.Current, slowOnly: true);
            if (slow.Count == 0) return Translations.T("Trains slow down at no tunnel entrance.");
            var lines = new List<string>();
            foreach (TunnelOperationsSystem.Entrance e in slow)
            {
                // TRANSLATORS: Console output, one tunnel entrance. A hood is a long roof before the entrance. {0} and {1} are map coordinates; {2} is the line's speed; {3} the speed at the entrance; {4} is a length; {5} is an amount of money
                lines.Add(Translations.T("{0}, {1}: trains slow from {2} to {3}. A hood of {4} costs {5}.", e.At.x.ToString("0", CultureInfo.InvariantCulture), e.At.z.ToString("0", CultureInfo.InvariantCulture),
                    DisplayUnits.Speed(e.LineKmh), DisplayUnits.Speed(e.SlowKmh), DisplayUnits.Length(e.NeedsHood), Money(e.HoodCents)));
            }

            return string.Join("\n", lines);
        }

        /// <summary>The entrance where the camera looks: what it is, or another built there (#1679).</summary>
        static string EntranceHere(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
            EntityManager em = world.EntityManager;
            TunnelRules rules = TunnelRules.Current;
            if (!TunnelOperationsSystem.FindEntrance(em, ViewCentre(), 100f, rules, out TunnelOperationsSystem.Entrance e)) return NoEntrance(em);
            TunnelPortalKind kind = TunnelPortalKind.Hood;
            float hood = 0f;
            if (args.Length > 1)
            {
                kind = args[1].ToLowerInvariant() switch
                {
                    "headwall" => TunnelPortalKind.Headwall,
                    "sloped" => TunnelPortalKind.Sloped,
                    "cliff" => TunnelPortalKind.CliffFace,
                    "box" => TunnelPortalKind.OpenBox,
                    "screens" => TunnelPortalKind.DaylightScreens,
                    "hood" => TunnelPortalKind.Hood,
                    "ramp" => TunnelPortalKind.StreetRamp,
                    "arch" => TunnelPortalKind.Arch,
                    "collar" => TunnelPortalKind.TubeCollar,
                    _ => TunnelPortalKind.Auto,
                };
                if (kind == TunnelPortalKind.Auto || args.Length > 2 && !float.TryParse(args[2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out hood))
                {
                    return Translations.T("Entrances: headwall, sloped, cliff, box, screens, hood [metres], ramp, arch, collar.");
                }
            }

            string problem = TunnelOperationsSystem.PriceEntrance(em, e, rules, ref kind, ref hood, out long cents, out int days);
            if (args.Length < 2)
            {
                string now = e.SlowKmh > 0f
                    // TRANSLATORS: Console output about a tunnel entrance. {0} and {1} are speeds
                    ? Translations.T("Trains slow from {0} to {1} at this entrance.", DisplayUnits.Speed(e.LineKmh), DisplayUnits.Speed(e.SlowKmh))
                    : Translations.T("Trains do not slow down at this entrance.");
                if (problem != null) return now + " " + Translations.T(problem);
                // TRANSLATORS: Console output about a tunnel entrance's hood. {0} is a length; {1} is an amount of money; {2} is a number of days
                return now + " " + Translations.T("A hood of {0} costs {1} and takes {2} days.", DisplayUnits.Length(hood), Money(cents), days);
            }

            if (problem != null) return Translations.T(problem);
            if (Whose(TunnelOwner.Of(em, e.Segment)) is { } whose) return whose;
            CommandQueue.Enqueue(new SetTunnelEntranceCommand(e.At, kind, hood));
            // TRANSLATORS: Console output. {0} is an amount of money; {1} is a number of days
            return Translations.T("Building the entrance for {0}, in {1} days.", Money(cents), days);
        }

        /// <summary>Why there is no entrance where the camera looks: none stands there, or its tunnel is still being dug (#1763).</summary>
        static string NoEntrance(EntityManager em) => TunnelOperationsSystem.BeingDugNear(em, ViewCentre(), 100f)
            ? Translations.T("The tunnel is still being built.")
            : Translations.T("Look at a tunnel's entrance first.");

        /// <summary>How the line comes to the entrance where the camera looks, or the works that change it (#1763).</summary>
        static string MouthHere(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
            EntityManager em = world.EntityManager;
            TunnelRules rules = TunnelRules.Current;
            if (!TunnelOperationsSystem.FindEntrance(em, ViewCentre(), 100f, rules, out TunnelOperationsSystem.Entrance e)) return NoEntrance(em);
            MouthApproach now = TunnelOperationsSystem.ApproachOf(em, e), asked = now == MouthApproach.Straight ? MouthApproach.Cutting : MouthApproach.Straight;
            if (args.Length > 1 && (!System.Enum.TryParse(args[1], true, out asked) || !System.Enum.IsDefined(typeof(MouthApproach), asked)))
            {
                // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
                return Translations.T("Ways to a tunnel's entrance: auto, cutting, straight.");
            }

            TunnelMouthChange change = RoadNetworkEditor.PlanMouthChange(em, e.Segment, e.AtEnd, asked, rules);
            if (args.Length < 2)
            {
                string built = Translations.T(TunnelMouthPlacing.Name(now)) + ". ";
                return built + (change.Problem != null ? Translations.T(change.Problem)
                    : Translations.T("{0}: {1}, {2} days.", Translations.T(TunnelMouthPlacing.Name(change.To)), Money(change.Cents), change.Days));
            }

            if (change.Problem != null) return Translations.T(change.Problem);
            if (Whose(TunnelOwner.Of(em, e.Segment)) is { } whose) return whose;
            CommandQueue.Enqueue(new SetTunnelMouthCommand(e.At, asked));
            // TRANSLATORS: Console output. {0} is an amount of money; {1} is a number of days
            return Translations.T("Building the entrance for {0}, in {1} days.", Money(change.Cents), change.Days);
        }

        /// <summary>What platforms in the tunnel where the camera looks would take; with "build", builds them (#1679).</summary>
        static string Platforms(string[] args, bool rescue)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return string.Empty;
            TunnelHallKind kind = rescue ? TunnelHallKind.Rescue : TunnelHallKind.StopLanes;
            float length = 0f;
            bool build = false;
            for (int i = 1; i < args.Length; i++)
            {
                string word = args[i].ToLowerInvariant();
                if (word == "build") build = true;
                else if (!rescue && word == "bays") kind = TunnelHallKind.StopBays;
                else if (!rescue && word == "lanes") kind = TunnelHallKind.StopLanes;
                else if (rescue || !float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out length)) return Translations.T("Use: tunnel stop [lanes|bays] [metres] [build] or tunnel rescue [build].");
            }

            float3 at = ViewCentre();
            TunnelHallEditor.Site site = BuildTunnelPlatformsCommand.PlanAt(world.EntityManager, at, kind, length, null, Core.GameSession.TerraformContext);
            if (!site.Valid) return Translations.T(site.Problem);
            if (build && rescue && Whose(TunnelOwner.Of(world.EntityManager, site.Segment)) is { } whose) return whose;
            if (build) CommandQueue.Enqueue(new BuildTunnelPlatformsCommand(at, kind, length));
            return build
                // TRANSLATORS: Console output about platforms in a tunnel. {0} is a length; {1} is an amount of money; {2} is a number of days
                ? Translations.T("Building platforms {0} long for {1}, in {2} days.", DisplayUnits.Length(site.Plan.Shape.Length), Money(site.TotalCents), site.Plan.Days)
                // TRANSLATORS: Console output about platforms that could be built in a tunnel. {0} is a length; {1} and {3} are amounts of money, {3} a year; {2} is a number of days
                : Translations.T("Platforms here: {0} long, {1}, {2} days of works, {3} a year to keep.", DisplayUnits.Length(site.Plan.Shape.Length), Money(site.TotalCents), site.Plan.Days, Money(site.Plan.UpkeepPerYearCents));
        }

        /// <summary>Fits relief ducts or cooling to the railway tunnel where the camera looks (#1679).</summary>
        static string Fit(string[] args)
        {
            TunnelFittings wanted = (args.Length > 1 ? args[1].ToLowerInvariant() : null) switch
            {
                "ducts" => TunnelFittings.ReliefDucts,
                "cooling" => TunnelFittings.Cooling,
                _ => TunnelFittings.None,
            };
            if (wanted == TunnelFittings.None) return Translations.T("Use: tunnel fit <ducts|cooling>.");
            TunnelOperationsSystem.Tunnel tunnel = AnyHere(out EntityManager em);
            if (tunnel == null) return Translations.T("Look at a tunnel first.");
            string problem = TunnelOperationsSystem.PriceFittings(em, tunnel, wanted, TunnelRules.Current, out long cents, out int days);
            if (problem != null) return Translations.T(problem);
            if (Whose(TunnelOwner.Of(em, tunnel)) is { } whose) return whose;
            CommandQueue.Enqueue(new FitTunnelCommand(tunnel.At, wanted));
            // TRANSLATORS: Console output about ducts or cooling in a railway tunnel. {0} is an amount of money; {1} is a number of days
            return Translations.T("Fitting them for {0}, in {1} days.", Money(cents), days);
        }

        /// <summary>Whether the tunnel where the camera looks has its road's sidewalks and what changing that costs; changes it (#1744).</summary>
        static string Sidewalks(string[] args)
        {
            TunnelOperationsSystem.Tunnel tunnel = AnyHere(out EntityManager em);
            if (tunnel == null) return Translations.T("Look at a tunnel first.");
            if (!TunnelOperationsSystem.HasSidewalks(em, tunnel)) return Translations.T("This road has no sidewalks.");
            bool kept = TunnelOperationsSystem.SidewalksKept(em, tunnel);
            string word = args.Length > 1 ? args[1].ToLowerInvariant() : null;
            if (word != null && word != "road" && word != "none") return Translations.T("Use: tunnel sidewalks [road|none].");
            bool keep = word == null ? !kept : word == "road";
            string problem = TunnelOperationsSystem.PriceSidewalks(em, tunnel, keep, TunnelRules.Current, out long cents, out int days);
            string now = Translations.T(TunnelSidewalkRules.Name(kept)) + ".";
            if (word == null)
            {
                // TRANSLATORS: Console output about a tunnel's sidewalks, after what it has now. {0} is the other choice, such as "No sidewalks"; {1} is an amount of money; {2} is a number of days
                return now + " " + (problem != null ? Translations.T(problem) : Translations.T("{0}: {1}, {2} days.", Translations.T(TunnelSidewalkRules.Name(keep)), Money(cents), days));
            }

            if (problem != null) return Translations.T(problem);
            if (Whose(TunnelOwner.Of(em, tunnel)) is { } whose) return whose;
            CommandQueue.Enqueue(new SetTunnelSidewalksCommand(tunnel.At, keep));
            return Translations.T("{0}: {1}, {2} days.", Translations.T(TunnelSidewalkRules.Name(keep)), Money(cents), days);
        }

        /// <summary>How the overhead line of the tunnel where the camera looks is fixed to its roof and what another design costs; fits one (#1757).</summary>
        static string Overhead(string[] args)
        {
            TunnelOperationsSystem.Tunnel tunnel = AnyHere(out EntityManager em);
            if (tunnel == null) return Translations.T("Look at a tunnel first.");
            tunnel = tunnel.Whole ?? tunnel;
            if (!TunnelOperationsSystem.OverheadOf(em, tunnel, out TunnelOverhead fitted, out TunnelOverhead drawn, out TunnelOverhead bore, out OverheadLine line))
            {
                return Translations.T("This line has no overhead wires.");
            }

            string word = args.Length > 1 ? args[1].ToLowerInvariant() : null;
            TunnelOverhead? asked = word switch
            {
                "auto" => TunnelOverhead.Unchosen,
                "rail" => TunnelOverhead.ConductorRail,
                "catenary" => TunnelOverhead.Catenary,
                "wire" => TunnelOverhead.SingleWire,
                _ => null,
            };
            // TRANSLATORS: Console output: how to use "tunnel overhead". The words in brackets are typed as they are: do not translate them
            if (word != null && asked == null) return Translations.T("Use: tunnel overhead [auto|rail|catenary|wire].");
            TunnelRules rules = TunnelRules.Current;
            if (asked == null)
            {
                var text = new System.Text.StringBuilder(Translations.T(TunnelOverheads.Name(drawn))).Append('.');
                // TRANSLATORS: Console output about the overhead line of a tunnel from an older saved city: the game draws one, but the player never chose it, so it has no speed limit
                if (fitted == TunnelOverhead.Unchosen) text.Append(' ').Append(Translations.T("No choice was kept for this tunnel: trains keep their speed."));
                float slows = TunnelOverheads.Slows(fitted, line.Kmh, rules);
                if (slows > 0f) text.Append(' ').Append(Translations.T(TunnelOverheads.SlowsText, Translations.T(TunnelOverheads.Name(fitted)), DisplayUnits.Speed(slows)));
                if (!line.Street)
                {
                    // TRANSLATORS: Console output about a railway tunnel's height. {0} is the clear height of the tunnel above the rails; {1} the height its overhead line needs
                    text.Append(' ').Append(Translations.T("The bore is {0} high above the rails; this needs {1}.",
                        DisplayUnits.Height(TunnelOverheads.ClearHeight(bore, line, rules)), DisplayUnits.Height(TunnelOverheads.Need(drawn, line, rules))));
                    if (TunnelOperationsSystem.WireOf(em, tunnel, out float wire, out float tallest, out bool tooLow))
                    {
                        // TRANSLATORS: Console output about a railway tunnel. {0} is how high the contact wire (the wire electric trains take power from) hangs above the rails, with its unit
                        string hangs = Translations.T("The contact wire hangs at {0}.", DisplayUnits.Elevation(wire));
                        text.Append(' ').Append(tooLow ? Translations.T(TunnelOverheads.WireTooLow, DisplayUnits.Elevation(wire), DisplayUnits.Elevation(tallest)) : hangs);
                    }
                }

                foreach (TunnelOverhead each in TunnelOverheads.All)
                {
                    if (each == fitted || (each == drawn && fitted != TunnelOverhead.Unchosen)) continue;
                    string why = TunnelOperationsSystem.PriceOverhead(em, tunnel, each, rules, out long price, out int closed);
                    string name = Translations.T(TunnelOverheads.Name(each));
                    text.Append('\n').Append(why != null ? Translations.T("{0}. {1}", name, Translations.T(why)) : Translations.T("{0}: {1}, {2} days.", name, Money(price), closed));
                }

                return text.ToString();
            }

            string problem = TunnelOperationsSystem.PriceOverhead(em, tunnel, asked.Value, rules, out long cents, out int days);
            if (problem != null) return Translations.T(problem);
            if (Whose(TunnelOwner.Of(em, tunnel)) is { } whose) return whose;
            CommandQueue.Enqueue(new SetTunnelOverheadCommand(tunnel.At, asked.Value));
            TunnelOverhead to = asked.Value == TunnelOverhead.Unchosen ? TunnelOverheads.Pick(line, rules) : asked.Value;
            return Translations.T("{0}: {1}, {2} days.", Translations.T(TunnelOverheads.Name(to)), Money(cents), days);
        }

        /// <summary>What the tunnel where the camera looks carries besides its traffic; lays a utility line through it or takes one out (#1745).</summary>
        static string Lines(string[] args)
        {
            TunnelOperationsSystem.Tunnel tunnel = AnyHere(out EntityManager em);
            if (tunnel == null) return Translations.T("Look at a tunnel first.");
            if (args.Length == 1)
            {
                var names = new System.Collections.Generic.List<string>();
                foreach (BoreLine each in BoreLines.In(TunnelOperationsSystem.LinesOf(em, tunnel))) names.Add(Translations.T(BoreLines.Name(each)));
                string carries = names.Count == 0
                    // TRANSLATORS: Console output about the tunnel where the camera looks: no water main, cable or other utility line runs through it
                    ? Translations.T("The tunnel carries no utility lines.")
                    // TRANSLATORS: Console output about the tunnel where the camera looks. {0} is a list of utility lines, such as "Water main, Fibre"
                    : Translations.T("The tunnel carries: {0}.", string.Join(", ", names));
                names.Clear();
                foreach (BoreLine each in BoreLines.In(TunnelOperationsSystem.LinesUnderSidewalk(em, tunnel))) names.Add(Translations.T(BoreLines.Name(each)));
                // TRANSLATORS: Console output about the tunnel where the camera looks, after the list of what it carries. {0} is a list of utility lines that lie in a trench under a sidewalk, such as "Gas main, Transmission cable"
                if (names.Count > 0) carries += " " + Translations.T("Under the sidewalks: {0}.", string.Join(", ", names));
                names.Clear();
                long nowMs = NowMs(em);
                foreach (BoreLine each in BoreLines.In(TunnelOperationsSystem.LinesBeingLaid(em, tunnel)))
                {
                    // TRANSLATORS: Console output, one utility line that works are laying through a tunnel. {0} is the line, such as "Water main"; {1} is a number of days
                    names.Add(Translations.T("{0} ({1} days left)", Translations.T(BoreLines.Name(each)), TunnelOperationsSystem.LineDaysLeft(em, tunnel, each, nowMs)));
                }

                // TRANSLATORS: Console output about the tunnel where the camera looks, after the list of what it carries. {0} is a list of utility lines that works are laying now, each with its days left, such as "Water main (3 days left), Fibre (3 days left)"; they carry nothing until the works are done
                if (names.Count > 0) carries += " " + Translations.T("Being laid: {0}.", string.Join(", ", names));
                return carries;
            }

            string state = args.Length > 2 ? args[2].ToLowerInvariant() : null;
            if (!BoreLines.TryParse(args[1], out BoreLine line) || (state != null && state != "on" && state != "off"))
            {
                // TRANSLATORS: Console output: how to use "tunnel lines". The words in the list are typed as they are: do not translate them
                return Translations.T("Use: tunnel lines [<line> [on|off]]. Lines: water, sewer, storm, lv, mv, hv, transmission, dc, dc2, gas, heating, fibre, telephone, cable-tv.");
            }

            // Without on or off: what changing it would cost and how long the tunnel would be closed, changing nothing.
            bool has = TunnelOperationsSystem.LinesOf(em, tunnel).Has(line);
            bool on = state == null ? !has : state == "on";
            bool asState = TunnelOwner.Of(em, tunnel).AsState(Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid));
            string name = Translations.T(BoreLines.Name(line));
            string problem = SetTunnelLineCommand.Check(em, tunnel, line, on, Core.GameSession.IsScenarioEditor, asState, out long cents, out int days, out BoreLineWorks works);
            // TRANSLATORS: Console output about a utility line that cannot be laid through a tunnel or taken out of it. {0} is the line, such as "Water main"; {1} is the reason, a sentence
            if (problem != null) return state == null ? Translations.T("{0}. {1}", name, Translations.T(problem)) : Translations.T(problem);
            string where = TunnelOperationsSystem.LineUnderSidewalk(em, tunnel, line) ? " " + Translations.T(BoreLines.UnderSidewalkNote(line)) : string.Empty;
            // Its price is 0 where it is the state's own work: said, so the 0 is not read as free for all.
            if (BoreLines.StatePays(line, asState, Core.GameSession.IsScenarioEditor)) where = " " + Translations.T(BoreLines.StatePaysNote) + where;
            // Works that take no time (the scenario editor) are done at once and close nothing.
            string closed = days <= 0 ? string.Empty : " " + Translations.T(BoreLines.WorksNote(works, TunnelOperationsSystem.HalfOpen(em, tunnel.Whole ?? tunnel)));
            if (state == null)
            {
                return (days <= 0
                    ? has ? Translations.T("{0}: runs through the tunnel. Take it out for {1}.", name, Money(cents)) : Translations.T("{0}: lay it through the tunnel for {1}.", name, Money(cents))
                    : has ? Translations.T("{0}: runs through the tunnel. Take it out for {1}, {2} days.", name, Money(cents), days)
                    : Translations.T("{0}: lay it through the tunnel for {1}, {2} days.", name, Money(cents), days)) + closed + where;
            }

            if (Whose(TunnelOwner.Of(em, tunnel)) is { } whose) return whose;
            CommandQueue.Enqueue(new SetTunnelLineCommand(tunnel.At, line, on) { AsState = asState });
            if (days <= 0)
            {
                return (on
                    // TRANSLATORS: Console output about a utility line laid through a tunnel. {0} is the line, such as "Water main"; {1} is an amount of money
                    ? Translations.T("Laying it through the tunnel: {0}, for {1}.", name, Money(cents))
                    // TRANSLATORS: Console output about a utility line taken out of a tunnel. {0} is the line, such as "Water main"; {1} is an amount of money
                    : Translations.T("Taking it out of the tunnel: {0}, for {1}.", name, Money(cents))) + where;
            }

            return (on
                // TRANSLATORS: Console output about a utility line laid through a tunnel, which is works. {0} is the line, such as "Water main"; {1} is an amount of money; {2} is a number of days
                ? Translations.T("Laying it through the tunnel: {0}, for {1}, {2} days.", name, Money(cents), days)
                // TRANSLATORS: Console output about a utility line taken out of a tunnel, which is works. {0} is the line, such as "Water main"; {1} is an amount of money; {2} is a number of days
                : Translations.T("Taking it out of the tunnel: {0}, for {1}, {2} days.", name, Money(cents), days)) + closed + where;
        }

        static bool Shape(string word, ref TunnelShape shape)
        {
            switch (word)
            {
                case "tbm" or "bore" or "round":
                    shape = TunnelShape.Circular;
                    return true;
                case "box" or "cut" or "immersed":
                    shape = TunnelShape.Box;
                    return true;
                case "blast" or "horseshoe":
                    shape = TunnelShape.Horseshoe;
                    return true;
                default:
                    return false;
            }
        }

        static bool Layout(string word, ref TunnelLayout layout)
        {
            switch (word)
            {
                case "one" or "single":
                    layout = TunnelLayout.SingleBore;
                    return true;
                case "twin" or "two":
                    layout = TunnelLayout.TwinBore;
                    return true;
                case "auto":
                    layout = TunnelLayout.Auto;
                    return true;
                default:
                    return false;
            }
        }

        static string Road(string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int lanes) || lanes < 1 || lanes > 8)
            {
                return Translations.T("Give the number of lanes, 1 to 8.");
            }

            var needs = new RoadTunnelNeeds { Lanes = lanes, LaneWidth = 3.5f, Clearance = RoadEngineering.MinClearance(Core.Roads.Lanes.RoadClass.Local) };
            TunnelShape shape = TunnelShape.Circular;
            TunnelLayout layout = TunnelLayout.Auto;
            for (int i = 2; i < args.Length; i++)
            {
                string w = args[i].ToLowerInvariant();
                if (w == "oneway" || w == "one-way")
                {
                    needs.OneWay = true;
                }
                else if (!Shape(w, ref shape) && !Layout(w, ref layout))
                {
                    // TRANSLATORS: Console output in the tunnel console commands. {0} is the args
                    return Translations.T("Unknown word '{0}'.", args[i]);
                }
            }

            return Describe(TunnelProfiles.Road(needs, shape, layout, 1000f, DigClass.Soil), shape);
        }

        static string Rail(string[] args)
        {
            if (args.Length < 3 || !RailKindExtensions.TryParse(args[1], out RailKind kind)
                || !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int tracks) || tracks < 1 || tracks > 4)
            {
                return Translations.T("Give a kind of railway (light, metro, commuter, heavy, hs) and 1 to 4 tracks.");
            }

            Electrification e = kind == RailKind.Metro ? Electrification.ThirdRail : Electrification.Overhead;
            int gauge = TrackGauges.Unset;
            TunnelShape shape = TunnelShape.Circular;
            TunnelLayout layout = TunnelLayout.SingleBore;
            for (int i = 3; i < args.Length; i++)
            {
                string w = args[i].ToLowerInvariant();
                if (ElectrificationExtensions.TryParse(w, out Electrification parsed))
                {
                    e = parsed;
                }
                else if (RailRules.Current.TryParseGauge(w, out int mm))
                {
                    gauge = mm;
                }
                else if (!Shape(w, ref shape) && !Layout(w, ref layout))
                {
                    // TRANSLATORS: Console output in the tunnel console commands. {0} is the args
                    return Translations.T("Unknown word '{0}'.", args[i]);
                }
            }

            // As the game would dig it: for the overhead line it picks, at the kind's first voltage (#1763).
            RailKindRules k = RailRules.Current.Kind(kind);
            TunnelOverhead overhead = TunnelOverheads.Pick(new OverheadLine { Wired = e == Electrification.Overhead, Light = kind == RailKind.LightRail, Kmh = k.DesignSpeed * 3.6f });
            return Describe(TunnelProfiles.Rail(kind, tracks, e, gauge, shape, layout, 2000f, DigClass.Soil, overhead: overhead, volts: k.OverheadSystem.Volts), shape);
        }

        static string Describe(in TunnelSection s, TunnelShape shape)
        {
            string size = shape == TunnelShape.Circular
                // TRANSLATORS: Console output in the tunnel console commands. {0} is a length; {1} is a length
                ? Translations.T("{0} inside, {1} dug", DisplayUnits.Length(s.InnerWidth), DisplayUnits.Length(s.OuterWidth))
                // TRANSLATORS: Console output in the tunnel console commands. {0} is a length; {1} is a length; {2} is a length; {3} is a length
                : Translations.T("{0} by {1} inside, {2} by {3} outside", DisplayUnits.Length(s.InnerWidth), DisplayUnits.Length(s.InnerHeight),
                    DisplayUnits.Length(s.OuterWidth), DisplayUnits.Length(s.OuterHeight));
            string bores = s.Bores >= 2
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the per bore; {1} is a length; {2} is a length
                ? Translations.T("Twin bores, {0} each, centres {1} apart, {2} wide in all.", s.PerBore, DisplayUnits.Length(s.BoreSpacing), DisplayUnits.Length(s.TotalWidth))
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the per bore
                : Translations.T("One bore, {0} in it.", s.PerBore);
            // TRANSLATORS: Console output in the tunnel console commands. {0} is the to string
            return size + ". " + bores + " " + Translations.T("Free area {0} m².", s.FreeArea.ToString("0", CultureInfo.InvariantCulture));
        }

        static string List()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return Translations.T("No city is open.");
            }

            EntityManager em = world.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);
            if (segments.Length == 0)
            {
                return Translations.T("No road tunnels.");
            }

            var methods = new Dictionary<DigMethod, int>();
            float length = 0f, kw = 0f;
            long upkeep = 0;
            int dark = 0, building = 0;
            using EntityQuery clockQuery = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            long now = clockQuery.IsEmpty ? 0 : clockQuery.GetSingleton<Core.SimClock>().CalendarMs;
            var works = new List<string>();
            foreach (Entity e in segments)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                length += s.Length;
                RoadTunnel t = em.GetComponentData<RoadTunnel>(e);
                if (t.UnderConstruction)
                {
                    building++;
                    if (works.Count < 8)
                    {
                        works.Add(WorksText(em, e, t, now));
                    }
                }

                kw += t.LoadKw;
                upkeep += t.UpkeepPerYearCents;
                if (!TunnelPower.IsPowered(e)) dark++;
                methods.TryGetValue(t.Method, out int n);
                methods[t.Method] = n + 1;
            }

            var parts = new List<string>();
            foreach (KeyValuePair<DigMethod, int> m in methods)
            {
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the t; {1} is the value
                parts.Add(Translations.T("{0}: {1}", Translations.T(DigPlanner.Name(m.Key)), m.Value));
            }

            parts.Sort(System.StringComparer.Ordinal);
            // TRANSLATORS: Console output in the tunnel console commands. {0} is the length; {1} is a length
            string text = Translations.T("{0} tunnelled road segments, {1} of road.", segments.Length, DisplayUnits.Length(length)) + " " + string.Join(", ", parts) + ". "
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the to string; {1} is an amount of money
                + Translations.T("They draw {0} kW (lighting, fans, pumps, safety systems) and cost {1} a year to keep.", kw.ToString("0", CultureInfo.InvariantCulture), DisplayUnits.Money(upkeep / 100.0));
            if (dark > 0)
            {
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the dark
                text += " " + Translations.T("{0} without power: dark, fans and pumps stopped.", dark);
            }

            if (building > 0)
            {
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the building
                text += " " + Translations.T("{0} under construction, closed to traffic:", building) + "\n" + string.Join("\n", works);
            }

            return text + Operations(em, now);
        }

        /// <summary>Each road tunnel's dangerous-goods category, closures and next maintenance; the fires so far (issue #235).</summary>
        static string Operations(EntityManager em, long now)
        {
            var lines = new List<string>();
            long today = Core.Calendar.GameCalendar.DayNumber(now);
            foreach (TunnelOperationsSystem.Tunnel t in TunnelOperationsSystem.Tunnels(em))
            {
                if (t.UnderConstruction || lines.Count >= 12) continue;
                RoadTunnel first = em.GetComponentData<RoadTunnel>(t.Segments[0]);
                // TRANSLATORS: Console output in the tunnel console commands. {0} is a length; {1} is the letter
                string line = t.Road ? Translations.T("Tunnel of {0}: dangerous goods category {1}.", DisplayUnits.Length(t.Length), TunnelDangerousGoods.Letter(TunnelOperationsSystem.CategoryOf(t)))
                    // TRANSLATORS: Console output, one tunnel without cars. {0} is a length
                    : Translations.T("Tunnel of {0}.", DisplayUnits.Length(t.Length));
                string height = TunnelDecks.HeightLine(UndergroundTunnels.HeightLimitOf(em, t.Segments[0])); // #1679
                if (height != null) line += " " + height;
                if (first.ClosedByFire)
                {
                    // TRANSLATORS: Console output in the tunnel console commands. {0} is a value
                    line += " " + Translations.T("Closed by a fire for {0} more hours.", ((first.ClosedUntilMs - now) / (double)Core.Calendar.GameCalendar.MsPerHour).ToString("0.#", CultureInfo.InvariantCulture));
                }
                else if (em.HasComponent<RoadWorks>(t.Segments[0]))
                {
                    RoadWorks w = em.GetComponentData<RoadWorks>(t.Segments[0]);
                    line += " " + (w.Night && now >= w.DayUntilMs
                        // TRANSLATORS: Console output, one tunnel: works are done in it at night, when it is closed or half closed; by day it is open. {0} is the days left
                        ? Translations.T("Night works, {0} days to go.", w.DaysLeft(now))
                        : w.Kind == Core.Roads.RoadWorksKind.TunnelFireRepair
                        // TRANSLATORS: Console output in the tunnel console commands. {0} is the days left
                        ? Translations.T("Closed for repairs after a fire, {0} days to go.", w.DaysLeft(now))
                        // TRANSLATORS: Console output in the tunnel console commands. {0} is the days left
                        : Translations.T("Closed for works, {0} days to go.", w.DaysLeft(now)));
                }
                else if (first.NextMaintenanceDay > today)
                {
                    // TRANSLATORS: Console output in the tunnel console commands. {0} is the today
                    line += " " + Translations.T("Next maintenance in {0} days.", first.NextMaintenanceDay - today);
                }

                lines.Add(line);
            }

            int[] fires = TunnelOperationsSession.Fires;
            string text = lines.Count > 0 ? "\n" + string.Join("\n", lines) : string.Empty;
            if (fires[(int)TunnelFireKind.Car] + fires[(int)TunnelFireKind.Lorry] + fires[(int)TunnelFireKind.Major] > 0)
            {
                // TRANSLATORS: Console output in the tunnel console commands. {0} is the fires; {1} is the fires; {2} is the fires; {3} is an amount of money
                text += "\n" + Translations.T("Fires so far: {0} cars, {1} lorries, {2} major; repairs have cost {3}.", fires[(int)TunnelFireKind.Car],
                    fires[(int)TunnelFireKind.Lorry], fires[(int)TunnelFireKind.Major], DisplayUnits.Money(TunnelOperationsSession.RepairsPaidCents / 100.0));
            }

            if (fires[(int)TunnelFireKind.Train] + fires[(int)TunnelFireKind.PressureLoss] + fires[(int)TunnelFireKind.Breakdown] > 0)
            {
                // TRANSLATORS: Console output, counts of what went wrong in tunnels. {0}, {1} and {2} are numbers
                text += "\n" + Translations.T("Train fires: {0}. Air leaks: {1}. Equipment failures: {2}.", fires[(int)TunnelFireKind.Train], fires[(int)TunnelFireKind.PressureLoss], fires[(int)TunnelFireKind.Breakdown]);
            }

            return text;
        }

        /// <summary>One tunnel segment's works: phase, share done, what is dug and when it opens.</summary>
        static string WorksText(EntityManager em, Entity segment, in RoadTunnel t, long now)
        {
            TunnelConstructionState state = TunnelConstructionSystem.State(em, segment, now);
            // TRANSLATORS: Console output in the tunnel console commands. {0} is the t; {1} is the t; {2} is a percentage; {3} is the days left
            string text = Translations.T("{0}, {1}: {2} done, {3} days to go.", Translations.T(DigPlanner.Name(t.Method)),
                Translations.T(TunnelConstruction.PhaseName(state.Phase)), DisplayUnits.Permille((int)math.round(state.Progress * 1000f)), state.DaysLeft);
            if (state.Phase == TunnelConstructionPhase.Digging)
            {
                text += " " + (TunnelConstruction.Faces(t.Method) == 2
                    // TRANSLATORS: Console output in the tunnel console commands. {0} is a percentage; {1} is a length
                    ? Translations.T("{0} dug from both portals, {1} a day at each face.", DisplayUnits.Permille((int)math.round(state.Dug * 1000f)), DisplayUnits.Length(state.MetresPerDay))
                    // TRANSLATORS: Console output in the tunnel console commands. {0} is a percentage; {1} is a length
                    : Translations.T("{0} dug from the start portal, {1} a day.", DisplayUnits.Permille((int)math.round(state.Dug * 1000f)), DisplayUnits.Length(state.MetresPerDay)));
            }

            if (TunnelConstruction.ClosesSurface(t.Method))
            {
                text += " " + Translations.T("The roads over it are closed while it is dug.");
            }

            return text;
        }

        static string RulesText()
        {
            TunnelRules r = TunnelRules.Current;
            // TRANSLATORS: Console output in the tunnel console commands. {0} is a percentage; {1} is a length; {2} is a length; {3} is a length; {4} is a length; {5} is a length; {6} is a speed; {7} is a speed
            return Translations.T("Road tunnels: grade up to {0}, two-way in one bore up to {1}, lit from {2}, jet fans from {3}, shafts beyond {4}, exits every {5}, speed {6} one-way and {7} two-way.",
                DisplayUnits.Permille((int)math.round(r.RoadMaxGrade * 1000f)), DisplayUnits.Length(r.SingleBoreTwoWayMaxLength),
                DisplayUnits.Length(r.LightingFrom), DisplayUnits.Length(r.MechanicalVentilationFrom), DisplayUnits.Length(r.VentilationShaftFrom),
                DisplayUnits.Length(r.EmergencyExitSpacing), DisplayUnits.Speed(r.OneWaySpeedLimitKmh), DisplayUnits.Speed(r.TwoWaySpeedLimitKmh));
        }
    }
}
