using System;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Transport;

namespace OpenSquare.UI
{
    /// <summary>
    /// The freight tools in the build menu (#1363), in the Rail tab's Freight section: a yard's tracks, their roles, loading
    /// places, stores, the lorry gate, ready-made terminals and the remover. Each has its options in pictures, the names and
    /// prices on mouse-over; the card by the cursor prices what is drawn. A kind that cannot be drawn in this version, by the
    /// rules (<see cref="FreightPlaceRules"/>), has no button.
    /// </summary>
    public static class FreightHud
    {
        public const string YardId = "transport.rail.freight.yard", RoleId = "transport.rail.freight.role", PlaceId = "transport.rail.freight.place",
            StorageId = "transport.rail.freight.storage", GateId = "transport.rail.freight.gate", PresetId = "transport.rail.freight.preset", RemoveId = "transport.remove.freight";

        const string Group = "Tracks";

        /// <summary>How many sizes of silo or tank the row has room for.</summary>
        const int StepSlots = 4;

        public static void Register(FreightTool tool)
        {
            if (tool == null) return;
            FreightToolDraft draft = tool.Draft;
            Tools(tool, draft);
            Yard(tool, draft);
            Roles(tool, draft);
            Places(tool, draft);
            Stores(tool, draft);
            Gate(tool, draft);
            ReadyMade(tool, draft);
            Connection(tool);
        }

        /// <summary>Whether a facility type is built with the freight tools, as a ready-made terminal, and has no tile of its own.</summary>
        internal static bool Replaces(TransportFacilityType type) => type != null && type.IsFreightYard && TerminalLayouts.Preset(type).Count > 0;

        static FreightPlaceRules Rules => FreightPlaceRules.Current;

        static FreightPartCosts Costs => FreightPartCosts.Current;

        static HudPrice Each(long cents) => HudPrice.Each(FreightPartCosts.Marked(cents, false));

        static void Tool(FreightTool tool, FreightToolMode mode, HudTool button)
        {
            button.Group = Group;
            button.Feature = Features.Rail;
            button.IsActive = () => tool.Is(mode);
            button.Toggle = () => tool.SetMode(tool.Is(mode) ? FreightToolMode.None : mode);
            button.Hint = tool.Hint;
            TransportHud.List(TransportGroup.Rail, button);
        }

        static void FreightOption(FreightTool tool, string id, string row, int order, Func<bool> shown, HudMenuOption option)
        {
            option.Id = id;
            option.Group = Group;
            option.Row = row;
            option.Order = order;
            option.Shown = shown;
            option.Feature = Features.Rail;
            if (option.Select is Action select)
            {
                option.Select = () =>
                {
                    select();
                    tool.Again();
                };
            }

            HudRegistry.Register(option);
        }

        static void Tools(FreightTool tool, FreightToolDraft draft)
        {
            Tool(tool, FreightToolMode.Yard, new HudTool
            {
                Id = YardId, Order = 2, LucideIcon = FreightGlyphs.Of(FreightTrackRole.Arrival),
                // TRANSLATORS: Tooltip of the tool that lays several parallel tracks of a freight yard at once (#1363).
                Name = "Freight yard: lay parallel tracks",
                Price = () => HudPrice.PerKm(FreightPartCosts.Marked(Costs.YardTrackCents(1000f), false)),
            });
            Tool(tool, FreightToolMode.Role, new HudTool
            {
                Id = RoleId, Order = 3, LucideIcon = FreightGlyphs.Of(FreightTrackRole.Bowl),
                // TRANSLATORS: Tooltip of the tool that says what a railway track is for: arrivals, loading, sorting (#1363).
                Name = "What tracks are for: arrivals, loading, sorting",
            });
            Tool(tool, FreightToolMode.Place, new HudTool
            {
                Id = PlaceId, Order = 4, LucideIcon = FreightGlyphs.Of(LoadingPlaceKind.ContainerGantry),
                // TRANSLATORS: Tooltip of the tool that draws the places where goods are loaded between trains and lorries (#1363).
                Name = "Loading places for goods trains",
            });
            Tool(tool, FreightToolMode.Storage, new HudTool
            {
                Id = StorageId, Order = 5, LucideIcon = FreightGlyphs.Of(FreightStorageKind.ContainerStack),
                // TRANSLATORS: Tooltip of the tool that builds the places where goods wait at a railway goods terminal (#1363).
                Name = "Goods storage: stacks, piles, silos, tanks, sheds",
            });
            Tool(tool, FreightToolMode.Gate, new HudTool
            {
                Id = GateId, Order = 6, LucideIcon = FreightGlyphs.Gate,
                // TRANSLATORS: Tooltip of the tool that builds the gate where lorries enter a railway goods terminal (#1363).
                Name = "Lorry gate of a goods terminal",
                Price = () => Each(Costs.GateCents(draft.Lanes)),
            });
            Tool(tool, FreightToolMode.Preset, new HudTool
            {
                Id = PresetId, Order = 7, LucideIcon = "warehouse",
                // TRANSLATORS: Tooltip of the tool that builds a complete railway goods terminal in one click (#1363).
                Name = "Ready-made goods terminals",
            });
            Tool(tool, FreightToolMode.Remove, new HudTool
            {
                Id = RemoveId, Order = 8, LucideIcon = "trash-2",
                // TRANSLATORS: Tooltip of the tool that removes parts of a railway goods terminal (#1363).
                Name = "Remove a loading place, a store or a lorry gate",
            });
        }

        // ---------------------------------------------------------------- the yard's tracks

        static void Yard(FreightTool tool, FreightToolDraft draft)
        {
            bool On() => tool.Is(FreightToolMode.Yard);
            void Add(string id, string row, int order, HudMenuOption option) => FreightOption(tool, YardId + "." + id, row, order, On, option);

            // Three in a row, the value between: the card draws a stepper.
            const string count = "freight-yard", spacing = "freight-yard-spacing", shape = "freight-yard-shape", roles = "freight-yard-tracks";
            // TRANSLATORS: Tooltip of a button of the freight yard tool: one track less.
            Add("fewer", count, 500, new HudMenuOption { Name = "Fewer tracks", LucideIcon = "minus", Select = () => draft.SetTracks(draft.Tracks - 1) });
            // TRANSLATORS: Tooltip of the number of tracks the freight yard tool lays at once.
            Add("tracks", count, 501, new HudMenuOption { Name = "Tracks laid at once", LucideIcon = "rows-3", Value = () => DisplayUnits.Count(draft.Tracks) });
            // TRANSLATORS: Tooltip of a button of the freight yard tool: one track more.
            Add("more", count, 502, new HudMenuOption { Name = "More tracks", LucideIcon = "plus", Select = () => draft.SetTracks(draft.Tracks + 1) });

            // TRANSLATORS: Tooltip of a button of the freight yard tool: the tracks nearer to each other.
            Add("closer", spacing, 515, new HudMenuOption { Name = "Tracks closer together", LucideIcon = "minus", Select = () => draft.NudgeSpacing(-0.5f) });
            // TRANSLATORS: Tooltip of the distance between the tracks the freight yard tool lays.
            Add("spacing", spacing, 516, new HudMenuOption { Name = "From the middle of one track to the next", LucideIcon = "ruler", Value = () => DisplayUnits.StripWidth(draft.Spacing) });
            // TRANSLATORS: Tooltip of a button of the freight yard tool: the tracks further from each other.
            Add("apart", spacing, 517, new HudMenuOption { Name = "Tracks further apart", LucideIcon = "plus", Select = () => draft.NudgeSpacing(0.5f) });

            // TRANSLATORS: Tooltip of a switch of the freight yard tool: with it, a third click bends the tracks.
            Add("curved", shape, 518, new HudMenuOption { Name = "Bend the tracks with a third click", LucideIcon = "spline", IsSelected = () => draft.Curved, Select = () => draft.Curved = !draft.Curved });
            // TRANSLATORS: Tooltip of a button of the freight yard tool: the other tracks go to the other side of the first one.
            Add("side", shape, 519, new HudMenuOption { Name = "Other tracks on the other side of the first", LucideIcon = "flip-horizontal-2", Select = () => draft.Rotate(1) });
            // TRANSLATORS: Tooltip of a button of the freight yard tool: every track is for what is usual again.
            Add("usual", shape, 520, new HudMenuOption { Name = "The usual use for each track again", LucideIcon = "rotate-ccw", Select = draft.ResetRoles });

            for (int slot = 0; slot < YardPlanner.MaxTracks; slot++)
            {
                int i = slot;
                bool Has() => On() && i < draft.Tracks;
                FreightTrackRole Role() => i < draft.Tracks ? draft.YardRoles[i] : FreightTrackRole.None;
                // TRANSLATORS: Tooltip of a button for one of the tracks the freight yard tool lays; a click changes what the track is for.
                var option = new HudMenuOption { Name = "What this track is for", LucideIcon = FreightGlyphs.Of(Role()), Price = () => RolePrice(Role()), Select = () => draft.NextRole(i) };
                FreightOption(tool, YardId + ".track." + (i + 1), roles, 503 + i, () =>
                {
                    // The picture is the track's role; the dock draws the row again when one changes.
                    option.LucideIcon = FreightGlyphs.Of(Role());
                    return Has();
                }, option);
            }
        }

        static HudPrice RolePrice(FreightTrackRole role) => Costs.RoleCents(role) is long cents && cents > 0 ? Each(cents) : HudPrice.None;

        static void Roles(FreightTool tool, FreightToolDraft draft)
        {
            int order = 530;
            void Add(FreightTrackRole role) => FreightOption(tool, RoleId + "." + role.ToString().ToLowerInvariant(), "freight-role", order++, () => tool.Is(FreightToolMode.Role), new HudMenuOption
            {
                Name = FreightTrackRoles.Name(role), LucideIcon = FreightGlyphs.Of(role), Price = () => RolePrice(role), IsSelected = () => draft.Role == role, Select = () => draft.Role = role,
            });

            foreach (FreightTrackRole role in FreightTrackRoles.All) Add(role);
            Add(FreightTrackRole.None);
        }

        // ---------------------------------------------------------------- loading places and stores

        static void Places(FreightTool tool, FreightToolDraft draft)
        {
            bool On() => tool.Is(FreightToolMode.Place);
            int order = 540;
            foreach (LoadingPlaceKind drawn in LoadingPlaceKinds.Drawn)
            {
                LoadingPlaceKind kind = drawn;
                FreightOption(tool, PlaceId + "." + LoadingPlaceKinds.Key(kind).Replace('_', '-'), "freight-place", order++, () => On() && Rules.Of(kind)?.Enabled == true, new HudMenuOption
                {
                    Name = LoadingPlaceKinds.Name(kind), LucideIcon = FreightGlyphs.Of(kind), Price = () => PlacePrice(kind), IsSelected = () => draft.Kind == kind, Select = () => draft.Kind = kind,
                });
            }

            // A parcel place is as wide as its platform.
            bool Wide() => On() && LoadingPlaceKinds.Host(draft.Kind) != LoadingHost.Platform;
            const string width = "freight-width";
            // TRANSLATORS: Tooltip of a button of the tool that draws loading places at a goods terminal: narrower.
            FreightOption(tool, PlaceId + ".narrower", width, 560, Wide, new HudMenuOption { Name = "Narrower", LucideIcon = "minus", Select = () => draft.NudgeWidth(-FreightDrawing.WidthStep) });
            // TRANSLATORS: Tooltip of the width new loading places at a goods terminal are drawn at.
            FreightOption(tool, PlaceId + ".width", width, 561, Wide, new HudMenuOption { Name = "How wide new places are drawn", LucideIcon = "ruler", Value = () => DisplayUnits.StripWidth(draft.Width) });
            // TRANSLATORS: Tooltip of a button of the tool that draws loading places at a goods terminal: wider.
            FreightOption(tool, PlaceId + ".wider", width, 562, Wide, new HudMenuOption { Name = "Wider", LucideIcon = "plus", Select = () => draft.NudgeWidth(FreightDrawing.WidthStep) });

            // Places and stores both have these.
            bool Marks(PlaceFlags flag) => (On() || tool.Is(FreightToolMode.Storage)) && (draft.FlagsOnOffer & flag) != 0;
            void Mark(string id, PlaceFlags flag, int at, HudMenuOption option)
            {
                option.LucideIcon = FreightGlyphs.Of(flag);
                option.IsSelected = () => draft.Has(flag);
                option.Select = () => draft.Toggle(flag);
                FreightOption(tool, PlaceId + "." + id, "freight-flags", at, () => Marks(flag), option);
            }

            // TRANSLATORS: Tooltip of a switch for places and stores at a goods terminal: with sockets or cold rooms, chilled goods can go there.
            Mark("reefer", PlaceFlags.Reefer, 563, new HudMenuOption { Name = "Takes chilled goods" });
            // TRANSLATORS: Tooltip of a switch for places and stores at a goods terminal: dangerous goods can go there, and need room around them.
            Mark("dangerous", PlaceFlags.DangerousGoods, 564, new HudMenuOption { Name = "Takes dangerous goods" });
            // TRANSLATORS: Tooltip of a switch for places and stores at a goods terminal: only liquids that are food, such as milk.
            Mark("food", PlaceFlags.FoodGrade, 565, new HudMenuOption { Name = "For food only" });

            bool Tanks() => (On() && draft.Kind == LoadingPlaceKind.TankRack && Rules.Of(LoadingPlaceKind.TankRack)?.Enabled == true) ||
                            (tool.Is(FreightToolMode.Storage) && draft.Store == FreightStorageKind.Tank && Rules.Of(FreightStorageKind.Tank)?.Enabled == true);
            void Product(string id, TankProduct product, int at, HudMenuOption option)
            {
                option.IsSelected = () => draft.Tank == product;
                option.Select = () => draft.Tank = product;
                FreightOption(tool, StorageId + ".for-" + id, "freight-product", at, Tanks, option);
            }

            // TRANSLATORS: Tooltip of a choice of what a tank, or a rack for tank wagons, is for: oil and fuel.
            Product("oil", TankProduct.Oil, 566, new HudMenuOption { Name = "For oil and fuel", LucideIcon = "droplet" });
            // TRANSLATORS: Tooltip of a choice of what a tank, or a rack for tank wagons, is for: chemicals.
            Product("chemicals", TankProduct.Chemicals, 567, new HudMenuOption { Name = "For chemicals", LucideIcon = "flask-conical" });
            // TRANSLATORS: Tooltip of a choice of what a tank, or a rack for tank wagons, is for: liquids that are food, such as milk.
            Product("food", TankProduct.Food, 568, new HudMenuOption { Name = "For milk and other food", LucideIcon = "milk" });
        }

        // What one costs as it is before a drag; the points to the line, where it brings them, are the cursor's to add.
        static HudPrice PlacePrice(LoadingPlaceKind kind)
        {
            PlaceRule rule = Rules.Of(kind);
            if (rule == null) return HudPrice.None;
            float length = FreightDrawing.GhostLength(rule);
            return Each(Costs.PlaceCents(kind, length, FreightDrawing.StartWidth(rule), rule.Positions(length)));
        }

        static void Stores(FreightTool tool, FreightToolDraft draft)
        {
            bool On() => tool.Is(FreightToolMode.Storage);
            int order = 570;
            foreach (FreightStorageKind store in FreightPlaceRules.Stores)
            {
                FreightStorageKind kind = store;
                FreightOption(tool, StorageId + "." + FreightStorageKinds.Key(kind).Replace('_', '-'), "freight-storage", order++, () => On() && Rules.Of(kind)?.Enabled == true, new HudMenuOption
                {
                    Name = FreightStorageKinds.Name(kind), LucideIcon = FreightGlyphs.Of(kind), Price = () => StorePrice(kind, 0, draft.Tank), IsSelected = () => draft.Store == kind, Select = () => draft.Store = kind,
                });
            }

            for (int slot = 0; slot < StepSlots; slot++)
            {
                int i = slot;
                bool Has() => On() && i < draft.Steps.Count;
                FreightOption(tool, StorageId + ".size." + (i + 1), "freight-size", 585 + i, Has, new HudMenuOption
                {
                    // TRANSLATORS: Tooltip of a button with a size of silo or storage tank to build; the size is on the button.
                    Name = "How much it holds", LucideIcon = "ruler", Price = () => Has() ? StorePrice(draft.Store, draft.Steps[i], draft.Tank) : HudPrice.None,
                    Value = () => !Has() ? string.Empty : draft.Store == FreightStorageKind.Silo ? DisplayUnits.Mass(draft.Steps[i], "#,0") : DisplayUnits.Volume(draft.Steps[i]),
                    IsSelected = () => Has() && draft.Step == draft.Steps[i],
                    Select = () =>
                    {
                        if (Has()) draft.Step = draft.Steps[i];
                    },
                });
            }
        }

        static HudPrice StorePrice(FreightStorageKind kind, int step, TankProduct tank)
        {
            if (step == 0 && FreightStorageKinds.IsStepped(kind) && Rules.Of(kind)?.Steps is int[] steps && steps.Length > 0) step = steps[0];
            float side = step > 0 ? FreightPartChecks.StepSide(kind, step) : FreightDrawing.StoreSide;
            // A tank for food is of stainless steel, which is dearer.
            return Each(Costs.StorageCents(kind, side * side, step, kind == FreightStorageKind.Tank ? tank : TankProduct.None));
        }

        static void Gate(FreightTool tool, FreightToolDraft draft)
        {
            bool On() => tool.Is(FreightToolMode.Gate);
            const string row = "freight-gate";
            // TRANSLATORS: Tooltip of a button of the lorry gate tool: one lane less.
            FreightOption(tool, GateId + ".fewer", row, 590, On, new HudMenuOption { Name = "Fewer lanes at the gate", LucideIcon = "minus", Select = () => draft.Lanes-- });
            // TRANSLATORS: Tooltip of the number of lanes the lorry gate tool builds.
            FreightOption(tool, GateId + ".lanes", row, 591, On, new HudMenuOption { Name = "Lanes at the gate", LucideIcon = FreightGlyphs.Gate, Value = () => DisplayUnits.Count(draft.Lanes) });
            // TRANSLATORS: Tooltip of a button of the lorry gate tool: one lane more.
            FreightOption(tool, GateId + ".more", row, 592, On, new HudMenuOption { Name = "More lanes at the gate", LucideIcon = "plus", Select = () => draft.Lanes++ });
        }

        // ---------------------------------------------------------------- ready-made terminals and the points to the line

        static void ReadyMade(FreightTool tool, FreightToolDraft draft)
        {
            int order = 595;
            string first = null;
            foreach (TransportFacilityType declared in TransportCatalog.Types)
            {
                TransportFacilityType type = declared;
                if (!Replaces(type)) continue;
                first ??= type.Id;
                FreightOption(tool, PresetId + "." + type.Id, "freight-preset", order++, () => tool.Is(FreightToolMode.Preset), new HudMenuOption
                {
                    Name = type.Name, LucideIcon = PictureOf(type), Price = () => Each(ValueOf(type)),
                    Refusal = () => TransportHud.EraRefusal(type.FirstYear) ?? TransportHud.RegionRefusal(type.AssetId),
                    IsSelected = () => draft.Preset == type.Id, Select = () => draft.Preset = type.Id,
                });
            }

            // The first until one is picked, and when the packages in play no longer have that one.
            if (!Replaces(TransportCatalog.Type(draft.Preset))) draft.Preset = first;
        }

        // A terminal's picture is its first loading place's.
        static string PictureOf(TransportFacilityType type)
        {
            foreach (DeclaredPart part in TerminalLayouts.Preset(type))
            {
                string glyph = part.Place == LoadingPlaceKind.None ? string.Empty : FreightGlyphs.Of(part.Place);
                if (glyph.Length > 0) return glyph;
            }

            return "warehouse";
        }

        // The parts that can be drawn in this version, without the earthworks.
        static long ValueOf(TransportFacilityType type)
        {
            long cents = 0;
            foreach (DeclaredPart part in TerminalLayouts.Preset(type))
            {
                bool drawn = part.Place != LoadingPlaceKind.None ? Rules.Of(part.Place)?.Enabled == true : part.Store == FreightStorageKind.None || Rules.Of(part.Store)?.Enabled == true;
                if (drawn && part.Connection == YardConnection.None) cents += TerminalLayouts.ValueCents(part, Rules, Costs);
            }

            return cents;
        }

        static void Connection(FreightTool tool)
        {
            bool On() => (tool.Is(FreightToolMode.Preset) || tool.Is(FreightToolMode.Place)) && tool.HasTerminal;
            void Add(string id, YardConnection connection, int order, string icon) => FreightOption(tool, PresetId + "." + id, "freight-connection", order, On, new HudMenuOption
            {
                Name = FreightToolText.Name(connection), LucideIcon = icon, IsSelected = () => tool.Connection == connection, Select = () => tool.SetConnection(connection),
                Price = () => tool.ConnectionCents(connection) is long cents && cents > 0 ? HudPrice.Each(cents) : HudPrice.None,
            });

            Add("points-by-hand", YardConnection.GroundFrame, 598, "hand");
            Add("points-with-signals", YardConnection.Signalled, 599, "traffic-cone");
        }
    }
}
