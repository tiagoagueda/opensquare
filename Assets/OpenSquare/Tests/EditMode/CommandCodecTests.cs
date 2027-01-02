using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core.Air;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The game's real commands on the wire (CommandCodec): every ISimCommand
    /// found by reflection is known, its fields supported, and sample values
    /// round-trip to identical bytes. CommandWireTests covers the format itself.
    /// </summary>
    public class CommandCodecTests
    {
        /// <summary>Every concrete ISimCommand class in the game's assemblies, found independently of the codec.</summary>
        static List<Type> GameCommands()
        {
            var list = new List<Type>();
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.IsDynamic || !CommandCodec.IsGameAssembly(a.GetName().Name))
                {
                    continue;
                }

                Type[] types;
                try
                {
                    types = a.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }

                list.AddRange(types.Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters && typeof(ISimCommand).IsAssignableFrom(t)));
            }

            return list.Distinct().OrderBy(t => t.FullName, StringComparer.Ordinal).ToList();
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EveryGameCommandIsKnownToTheCodec()
        {
            List<Type> commands = GameCommands();
            Assert.That(commands.Count, Is.GreaterThan(50), "the reflection search found the game's commands");
            IReadOnlyList<Type> known = CommandCodec.Schema.CommandTypes;
            foreach (Type t in commands)
            {
                Assert.That(known, Has.Member(t), t.FullName);
            }
        }

        /// <summary>
        /// Lists the fields the codec cannot send, in commands and in every
        /// type they reach (they must be empty when a command is encoded), and
        /// fails for any that is a command's input: a readonly field or a
        /// get-only auto-property, which a constructor fills.
        /// </summary>
        [Test]
        public void EveryInputFieldOfEveryCommandIsSupported()
        {
            var report = new StringBuilder();
            var inputs = new List<string>();
            var seen = new HashSet<WireShape>();
            var queue = new Queue<WireShape>();
            var commands = new HashSet<Type>(CommandCodec.Schema.CommandTypes);
            foreach (Type t in commands)
            {
                queue.Enqueue(CommandCodec.Schema.LayoutOf(t));
            }

            while (queue.Count > 0)
            {
                WireShape shape = queue.Dequeue();
                if (shape == null || !seen.Add(shape))
                {
                    continue;
                }

                queue.Enqueue(shape.Element);
                queue.Enqueue(shape.Key);
                foreach (Type t in shape.Allowed)
                {
                    queue.Enqueue(CommandCodec.Schema.LayoutOf(t));
                }

                foreach (WireField f in shape.Fields)
                {
                    if (f.Sent)
                    {
                        queue.Enqueue(f.Shape);
                        continue;
                    }

                    if (f.Shape == null || f.Shape.Kind != WireKind.Unsupported)
                    {
                        continue;
                    }

                    string line = $"{shape.Type.FullName}.{f.Name}: {f.SkipReason}";
                    report.AppendLine(line);
                    if (commands.Contains(shape.Type) && f.Field.IsInitOnly)
                    {
                        inputs.Add(line);
                    }
                }
            }

            TestContext.WriteLine($"{seen.Count} shapes reachable from {commands.Count} commands. Fields the codec does not send (must be empty when encoded):");
            TestContext.WriteLine(report.Length == 0 ? "(none)" : report.ToString());
            Assert.That(inputs, Is.Empty, "inputs the codec cannot send:\n" + string.Join("\n", inputs));
        }

        [Test]
        public void SampleValuesOfEveryCommandRoundTripToTheSameBytes()
        {
            var failures = new List<string>();
            int checkedCount = 0;
            // The wire alone: the game's layout and limits (finite numbers), not the commands' own bounds
            // (IValidatedCommand, issue #500), which arbitrary sample values need not keep; CommandTrustTests checks those.
            var wire = new WireCodec(CommandCodec.Schema, CommandCodec.Limits);
            foreach (Type t in CommandCodec.Schema.CommandTypes)
            {
                for (int seed = 0; seed < 2; seed++)
                {
                    try
                    {
                        object command = WireSamples.Make(CommandCodec.Schema, t, seed);
                        byte[] bytes = wire.Encode(command);
                        var back = (ISimCommand)wire.Decode(bytes);
                        Assert.That(back.GetType(), Is.EqualTo(t));
                        byte[] again = wire.Encode(back);
                        if (!again.SequenceEqual(bytes))
                        {
                            failures.Add($"{t.FullName} seed {seed}: re-encoded bytes differ");
                        }

                        checkedCount++;
                    }
                    catch (CommandCodecException e)
                    {
                        failures.Add($"{t.FullName} seed {seed}: {e.Message}");
                    }
                }
            }

            Assert.That(checkedCount, Is.EqualTo(2 * CommandCodec.Schema.CommandTypes.Count));
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }

        [Test]
        public void ARoadCommandTravelsWithItsCurveAndSection()
        {
            var curve = Bezier3.Line(new float3(10f, 2f, -4f), new float3(110f, 3f, 60f));
            var section = new CrossSection("road.test", "Test road", RoadClass.Local, 50f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Backward, 3.5f),
                new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.25f),
            });
            var shape = new RoadShape(default, 1.5f, 4f)
            {
                Walls = true,
                Tunnel = new TunnelWish { Form = TunnelForm.FlatArch, Mooring = TunnelMooring.Pontoons, PortalEnd = TunnelPortalKind.Hood, HoodEnd = 40f, InStreetStart = true },
            };
            var command = new BuildRoadCommand(curve, TerraformContext.Game, section, RoadVerticalMode.ConstantSlopeGraded, DigMethod.CutAndCover, TunnelLayout.Auto, shape)
            {
                Issuer = 5, // not sent: ApplyCommandsSystem sets it from the frame for every issuer but the rules
            };
            byte[] bytes = CommandCodec.Encode(command);
            Assert.That(bytes[0], Is.EqualTo(CommandCodec.Format));

            var back = (BuildRoadCommand)CommandCodec.Decode(bytes);
            Assert.That(back.Curve.A, Is.EqualTo(curve.A));
            Assert.That(back.Curve.D, Is.EqualTo(curve.D));
            Assert.That(back.Section.Id, Is.EqualTo("road.test"));
            Assert.That(back.Section.Lanes.Count, Is.EqualTo(2));
            Assert.That(back.Section.Lanes[1].Width, Is.EqualTo(3.25f));
            Assert.That(back.Section.Lanes[1].Direction, Is.EqualTo(LaneDirection.Forward));
            Assert.That(back.Vertical, Is.EqualTo(RoadVerticalMode.ConstantSlopeGraded));
            Assert.That(back.Shape.EndElevation, Is.EqualTo(4f));
            Assert.That(back.Shape.Walls, Is.True, "retaining walls instead of slopes travel with the road (#571)");
            Assert.That(back.Shape.Tunnel.Same(shape.Tunnel), Is.True, "what the player asks of its tunnels too (#1679)");
            Assert.That(back.Dig, Is.EqualTo(DigMethod.CutAndCover));
            Assert.That(back.Context, Is.EqualTo(TerraformContext.Game));
            Assert.That(back.Reason, Is.Null);
            Assert.That(back.Issuer, Is.EqualTo(OpenSquare.Core.Politics.GovernanceActors.LocalPlayer), "the issuer is the frame's, never the bytes' (issue #546)");
            Assert.That(CommandCodec.Encode(back), Is.EqualTo(bytes));
        }

        [Test]
        public void ADecodedCommandIsReadyToApply()
        {
            // HubCommands keeps what it placed in a readonly List<Entity>: not sent, but a fresh empty list after decoding.
            // The wire alone, as above: sample values need not keep a command's own bounds (a real line's minutes, #500).
            var wire = new WireCodec(CommandCodec.Schema, CommandCodec.Limits);
            foreach (Type t in CommandCodec.Schema.CommandTypes)
            {
                foreach (WireField f in CommandCodec.Schema.LayoutOf(t).Fields)
                {
                    Type ft = f.Field.FieldType;
                    if (f.Sent || !ft.IsGenericType || ft.GetGenericTypeDefinition() != typeof(List<>))
                    {
                        continue;
                    }

                    object command = WireSamples.Make(CommandCodec.Schema, t, 0);
                    var back = (ISimCommand)wire.Decode(wire.Encode(command));
                    Assert.That(f.Field.GetValue(back), Is.Not.Null, $"{t.Name}.{f.Name}");
                }
            }
        }

        [Test]
        public void APresenceCommandKeepsItsRulesIssuer()
        {
            // Issued by the rules, so ApplyCommandsSystem leaves its Issuer alone: it must arrive as the rules'.
            var command = new PlayerDroppedCommand(2);
            var back = (PlayerDroppedCommand)CommandCodec.Decode(CommandCodec.Encode(command));
            Assert.That(back.Player, Is.EqualTo(2));
            Assert.That(back.Issuer, Is.EqualTo(OpenSquare.Core.Politics.GovernanceActors.Rules));
            Assert.That(back.Changed, Is.False);
        }

        // ---- issue #1458: the airports' commands ----

        static T Sent<T>(T command) where T : ISimCommand => (T)CommandCodec.Decode(CommandCodec.Encode(command));

        /// <summary>The bytes a modified client sends: the wire layout without the command's own bounds.</summary>
        static void AssertRefusedOnTheWire(ISimCommand command, string what)
        {
            byte[] bytes = new WireCodec(CommandCodec.Schema, CommandCodec.Limits).Encode(command);
            Assert.That(() => CommandCodec.Decode(bytes), Throws.TypeOf<CommandCodecException>(), what);
            Assert.That(() => CommandCodec.Encode(command), Throws.TypeOf<CommandCodecException>(), what + ": not sent either");
        }

        static AirportPart Yard(int points = 1)
        {
            var part = new AirportPart
            {
                Kind = AirportPartKind.GseYard, Letter = CodeLetter.E, HeadingDeg = 37.5f, SizeX = 60f, SizeZ = 40f, WidthM = 3f, Value = 12, Count = 4,
                Stand = StandKind.Remote, Bridges = 2,
            };
            for (int i = 0; i < points; i++) part.Points.Add((-1200.5f + i, 830.25f));
            return part;
        }

        [Test]
        public void AYardCommandTravelsWithThePartItCarries()
        {
            var command = new AddAirportYardCommand(3, Yard(), new YardSetting { HandlerId = 2, ElectricPct = 65, FleetPct = 120 });
            AddAirportYardCommand back = Sent(command);
            Assert.That((back.HandlerId, back.ElectricPct, back.FleetPct), Is.EqualTo((2, 65, 120)));
            Assert.That(back.Permission, Is.EqualTo(command.Permission));
            Assert.That(back.Part, Is.Not.Null);
            Assert.That(back.Part.Number, Is.EqualTo(3));
            Assert.That(back.Part.Points, Is.EqualTo(new[] { new float2(-1200.5f, 830.25f) }));
            AirportPart part = back.Part.Part(), sent = Yard();
            Assert.That((part.Kind, part.Letter, part.Stand, part.Bridges, part.Flags), Is.EqualTo((sent.Kind, sent.Letter, sent.Stand, sent.Bridges, sent.Flags)));
            Assert.That((part.Value, part.Count, part.HeadingDeg), Is.EqualTo((sent.Value, sent.Count, sent.HeadingDeg)));
            Assert.That((part.SizeX, part.SizeZ, part.WidthM), Is.EqualTo((sent.SizeX, sent.SizeZ, sent.WidthM)));

            // What Apply works out is worked out on each machine's own copy.
            Assert.That((back.Added, back.Reason, back.Part.Reason, back.Part.CostCents), Is.EqualTo((0, (string)null, (string)null, 0L)));
        }

        [Test]
        public void TheAirCargoCommandsTravelAndKeepToTheirLimits()
        {
            SetAirportCargoRoomCommand room = Sent(new SetAirportCargoRoomCommand(3, 12, AirportPartKind.Vault, 500, true));
            Assert.That((room.Number, room.ShedId, room.Kind, room.M2, room.Editor), Is.EqualTo((3, 12, (int)AirportPartKind.Vault, 500, false)));
            SetAirportCargoCommand grade = Sent(new SetAirportCargoCommand(3, 12, CargoGrade.Automated, true));
            Assert.That((grade.Number, grade.ShedId, grade.Grade, grade.Editor), Is.EqualTo((3, 12, 2, false)));
            AssertRefusedOnTheWire(new SetAirportCargoRoomCommand(3, 12, AirportPartKind.CargoShed, 500, false), "a shed is no room");
            AssertRefusedOnTheWire(new SetAirportCargoRoomCommand(3, 12, AirportPartKind.Vault, 2_000_000_000, false), "a vault as large as a city");
            AssertRefusedOnTheWire(new SetAirportCargoCommand(3, 12, (CargoGrade)7, false), "no such grade");
        }

        [Test]
        public void ThePartInsideAYardCommandDoesNotCarryTheEditorsRight()
        {
            var part = new AddAirportPartCommand(3, Yard(), editor: true);
            Assert.That(Sent(part).Editor, Is.False);

            var command = new AddAirportYardCommand(3, Yard(), new YardSetting { FleetPct = 100 });
            typeof(AddAirportYardCommand).GetField(nameof(AddAirportYardCommand.Part)).SetValue(command, part);
            Assert.That(command.Part.Editor, Is.True);
            Assert.That(Sent(command).Part.Editor, Is.False, "nor does the part of a yard");
        }

        [Test]
        public void ThePartInsideAYardCommandKeepsToItsLimits()
        {
            AddAirportYardCommand With(AirportPart yard) => new AddAirportYardCommand(3, yard, new YardSetting { FleetPct = 100 });

            Assert.That(With(Yard(64)).Validate(), Is.Null, "as many points as a tool draws");
            AssertRefusedOnTheWire(new AddAirportPartCommand(3, Yard(5000), false), "a part of five thousand points");
            AssertRefusedOnTheWire(With(Yard(5000)), "and the same part in a yard command");

            AirportPart absurd = Yard();
            absurd.Count = int.MaxValue;
            AssertRefusedOnTheWire(With(absurd), "two billion charging bays");
            absurd = Yard();
            absurd.Value = 10_000_000;
            AssertRefusedOnTheWire(With(absurd), "a yard for ten million stands");
            absurd = Yard();
            absurd.SizeX = 1e20f;
            AssertRefusedOnTheWire(With(absurd), "a yard larger than the planet");
            absurd = Yard();
            absurd.Points[0] = (1e20f, 0f);
            AssertRefusedOnTheWire(With(absurd), "a yard off any map");

            AddAirportYardCommand none = With(Yard());
            typeof(AddAirportYardCommand).GetField(nameof(AddAirportYardCommand.Part)).SetValue(none, null);
            Assert.That(none.Added, Is.EqualTo(0));
            AssertRefusedOnTheWire(none, "a yard command without its part");
        }

        [Test]
        public void APartKeepsToWhatItsKindCanHold()
        {
            AirportPart Part(AirportPartKind kind, int value = 0, int count = 0, byte flags = 0)
            {
                var p = new AirportPart { Kind = kind, Value = value, Count = count, Flags = flags };
                p.Points.Add((10f, 20f));
                return p;
            }

            AddAirportPartCommand back = Sent(new AddAirportPartCommand(3, Part(AirportPartKind.FuelFarm, 24_000, 8, AirportPart.Bunded), false));
            Assert.That((back.Value, back.Count, back.Flags), Is.EqualTo((24_000, 8, (int)AirportPart.Bunded)));
            AssertRefusedOnTheWire(new AddAirportPartCommand(3, Part(AirportPartKind.Stand, flags: AirportPart.LegacySize), false), "a stand of an old airport");
            AssertRefusedOnTheWire(new AddAirportPartCommand(3, Part(AirportPartKind.FuelFarm, 0, 10_000_000, AirportPart.Bunded), false), "ten million tanks");
        }

        [Test]
        public void AskingTheStateForAnAirportKeepsToItsLimits()
        {
            var at = new float2(100f, -200f);
            LobbyForAirportCommand back = Sent(new LobbyForAirportCommand("airport", at, 270f, 2400f, 1, 45_000_000_000, 2_500));
            Assert.That((back.Type, back.Centre, back.EstimateCents, back.CityShareBp), Is.EqualTo(("airport", at, 45_000_000_000L, 2_500)));
            var far = new float2(1e20f, 0f);
            AssertRefusedOnTheWire(new LobbyForAirportCommand("airport", far, 0f, 2400f, 1, 1), "an airport off any map");
            AssertRefusedOnTheWire(new LobbyForAirportCommand("airport", at, 0f, 2400f, 1, long.MaxValue, 9_000), "a cost whose share overflows");
            AssertRefusedOnTheWire(new LobbyForAirportCommand("airport", at, 0f, 2400f, 1, 1, int.MaxValue), "a share beyond the whole");
            Assert.That(new StateAirportCommand("airport", far, 0f, 2400f, 1).Validate(), Is.Not.Null);
            Assert.That(new StateAirportCommand("airport", at, 0f, 2400f, 1).Validate(), Is.Null);
        }

        [Test]
        public void TheOtherHandlingCommandsTravelWhole()
        {
            SetAirportYardCommand yard = Sent(new SetAirportYardCommand(4, 17, new YardSetting { HandlerId = 3, ElectricPct = 80, FleetPct = 150 }));
            Assert.That((yard.Number, yard.PartId, yard.HandlerId, yard.ElectricPct, yard.FleetPct), Is.EqualTo((4, 17, 3, 80, 150)));

            AddAirportHandlerCommand add = Sent(new AddAirportHandlerCommand(4, HandlerKind.SelfHandling, "Compa\u00f1\u00eda \u4e2d", 0x3070C0));
            Assert.That((add.Number, add.Kind, add.Name, add.Colour, add.Added), Is.EqualTo((4, (int)HandlerKind.SelfHandling, "Compa\u00f1\u00eda \u4e2d", 0x3070C0u, 0)));

            RemoveAirportHandlerCommand remove = Sent(new RemoveAirportHandlerCommand(4, 6));
            Assert.That((remove.Number, remove.HandlerId), Is.EqualTo((4, 6)));

            SetAirportHandlerColourCommand colour = Sent(new SetAirportHandlerColourCommand(4, 6, 0xFFEE01));
            Assert.That((colour.Number, colour.HandlerId, colour.Colour), Is.EqualTo((4, 6, 0xFFEE01u)));

            AssertRefusedOnTheWire(new AddAirportHandlerCommand(4, HandlerKind.Licensed, new string('x', 100_000), 0), "a name as long as a book");
        }

        [Test]
        public void AnAirportFuelDisruptionTravelsWholeAndKeepsToItsLimits()
        {
            DisruptAirportFuelCommand strike = Sent(new DisruptAirportFuelCommand(4, FuelReceiptMode.Road, 5));
            Assert.That((strike.Number, strike.Mode, strike.Days, strike.Applied), Is.EqualTo((4, (int)FuelReceiptMode.Road, 5, false)));
            AssertRefusedOnTheWire(new DisruptAirportFuelCommand(4, FuelReceiptMode.Rail, 5), "a way of supply there is not");
            AssertRefusedOnTheWire(new DisruptAirportFuelCommand(4, FuelReceiptMode.Pipeline, 366), "longer than a year");
            AssertRefusedOnTheWire(new DisruptAirportFuelCommand(4, FuelReceiptMode.Pipeline, -1), "less than no days");
        }

        [Test]
        public void TheEditorsFreeRadarMitigationIsNotAPeersToClaim()
        {
            // Apply once read whether this machine is in the scenario editor: the command says it now, and it does not travel.
            var command = new MitigateAirportRadarCommand(2, 9, editor: true);
            Assert.That(command.Editor, Is.True);
            MitigateAirportRadarCommand back = Sent(command);
            Assert.That((back.Number, back.PartId, back.Editor), Is.EqualTo((2, 9, false)));
        }

        static OpenSquare.Core.Air.AirportPart HeliPad(float2 at, float length)
        {
            var pad = new OpenSquare.Core.Air.AirportPart { Kind = OpenSquare.Core.Air.AirportPartKind.HeliPad, SizeX = length };
            pad.Points.Add((at.x, at.y));
            return pad;
        }

        static AirportPart Water(AirportPartKind kind, params (float x, float z)[] points)
        {
            var p = new AirportPart { Kind = kind };
            p.Points.AddRange(points);
            return p;
        }

        [Test]
        public void LevellingTheGroundForAnAirportCrossesTheWire()
        {
            // Issue #1429: every machine must level the same ground.
            foreach (bool level in new[] { true, false })
            {
                Assert.That(Sent(new PlaceAirportPresetCommand("airport", new float2(100f, -200f), 90f, 2500f, -1, false, level)).Level, Is.EqualTo(level));
                Assert.That(Sent(new AddAirportPartCommand(3, Yard(), false, level)).Level, Is.EqualTo(level));
            }
        }

        [Test]
        public void TheAirportsPlacingCommandsKeepToTheirLimits()
        {
            var at = new float2(100f, -200f);
            var fair = new ISimCommand[]
            {
                new PlaceAirportCommand("airport", at, 270f, 0f, 1, false), new PlaceAirportPresetCommand("airport", at, -90f, 2500f, -1, false),
                new PlaceSeaplaneBaseCommand("base", at, 45f, 900f, 1, false), new PlaceHeliportCommand("pad", at, 0f, false),
                new RemoveAirportCommand(at), new RemoveHeliportCommand(at),
                new AddSeaplanePartCommand(0, Water(AirportPartKind.Waterlane, (0f, 0f), (900f, 0f)), "core.europe-vehicles/floatplane", false),
                new AddSeaplanePartCommand(3, Water(AirportPartKind.FloatingBerth, (0f, 0f)), null, false),
                new RemoveSeaplanePartCommand(3, 4), new SetSeaplaneBaseCommand(3, "Lagoon", true, null), new SetSeaplaneLineColourCommand(2, 0x26B3BF),
                new AddHeliportPartCommand(1, 0, HeliPad(at, 13f), 2, false), new RemoveHeliportPartCommand(1, 0, 3),
                new AddRestrictedAreaCommand(RestrictedAreaKind.Danger, 1f, 2f, 3000f, 0f, 1500f, null),
            };
            foreach (ISimCommand c in fair) Assert.That(() => Sent(c), Throws.Nothing, c.GetType().Name);

            var far = new float2(1e20f, 0f);
            AssertRefusedOnTheWire(new PlaceAirportCommand("airport", far, 0f, 0f, 1, false), "an airport off any map");
            AssertRefusedOnTheWire(new PlaceAirportPresetCommand("airport", at, 0f, 1e20f, 1, false), "a runway round the planet");
            AssertRefusedOnTheWire(new PlaceSeaplaneBaseCommand(null, at, 0f, 0f, 1, false), "a seaplane base of no kind");
            AssertRefusedOnTheWire(new AddSeaplanePartCommand(0, Water(AirportPartKind.Waterlane, (0f, 0f), (1e20f, 0f)), null, false), "a waterlane round the planet");
            AssertRefusedOnTheWire(new AddSeaplanePartCommand(0, Water(AirportPartKind.Runway, (0f, 0f), (900f, 0f)), null, false), "a runway at a seaplane base");
            AssertRefusedOnTheWire(new PlaceHeliportCommand("pad", far, 0f, false), "a heliport off any map");
            AssertRefusedOnTheWire(new RemoveAirportCommand(at, 1e20f), "whatever airport there is");
            AssertRefusedOnTheWire(new RemoveHeliportCommand(at, 1e20f), "whatever heliport there is");
            AssertRefusedOnTheWire(new AddHeliportPartCommand(0, 0, HeliPad(far, 13f), 2, false), "a pad off any map");
            AssertRefusedOnTheWire(new AddHeliportPartCommand(0, 0, HeliPad(at, 4_000f), 2, false), "a pad for a helicopter of 4 km");
            AssertRefusedOnTheWire(new AddHeliportPartCommand(0, 0, HeliPad(at, 13f), 2_000_000, false), "two million approach paths");
            AssertRefusedOnTheWire(new AddAirportPartCommand(3, HeliPad(at, 13f), false), "a pad without its approach paths and checks");
            AssertRefusedOnTheWire(new AddAirportPartCommand(3, Water(AirportPartKind.Waterlane, (0f, 0f), (900f, 0f)), false), "a waterlane at an airport");
            Assert.That(AirportPartLimits.Problem(HeliPad(at, 13f)), Is.Null, "a saved airport may hold one");
            AssertRefusedOnTheWire(new RemoveHeliportPartCommand(-1, 0, 3), "a heliport below 1");

            var side = new PlaceAirportCommand("airport", at, 0f, 0f, 1, false);
            typeof(PlaceAirportCommand).GetField(nameof(PlaceAirportCommand.Side)).SetValue(side, 5000);
            AssertRefusedOnTheWire(side, "a terminal five thousand widths away");
            var unnamed = new AddRestrictedAreaCommand(RestrictedAreaKind.Danger, 1f, 2f, 3000f, 0f, 1500f, "x");
            typeof(AddRestrictedAreaCommand).GetField(nameof(AddRestrictedAreaCommand.Name)).SetValue(unnamed, null);
            AssertRefusedOnTheWire(unnamed, "an area whose name is missing");
        }

        [Test]
        public void AnUnknownCommandNameIsRefused()
        {
            byte[] name = Encoding.UTF8.GetBytes("OpenSquare.Commands.NoSuchCommand");
            var bytes = new List<byte> { CommandCodec.Format, (byte)name.Length };
            bytes.AddRange(name);
            Assert.That(() => CommandCodec.Decode(bytes.ToArray()), Throws.TypeOf<CommandCodecException>().With.Message.Contains("Unknown command type"));
        }

        [Test]
        public void TheEditorHasNoBuildProblem()
        {
            // The check runs in players only; the manifest a build would write agrees with the editor's own.
            Assert.That(CommandCodec.BuildProblem, Is.Null);
            Assert.That(WireSchema.CompareManifests(CommandCodec.GameManifest(), CommandCodec.GameManifest()), Is.Empty);
            Assert.That(CommandCodec.GameManifest(), Does.Contain("command " + CommandCodec.NameOf(typeof(BuildRoadCommand)) + " "));
        }

        [Test]
        public void TheFingerprintIsStable()
        {
            Assert.That(CommandCodec.Schema.Fingerprint(), Is.EqualTo(CommandCodec.Schema.Fingerprint()));
            Assert.That(CommandCodec.Schema.Fingerprint().Length, Is.EqualTo(16));
        }
    }
}
