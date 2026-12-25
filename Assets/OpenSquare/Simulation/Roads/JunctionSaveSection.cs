using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transport;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What the player set on roads beyond their shape and lanes: junction control,
    /// right of way, crossings, signal timings and tolls per node, and the wires
    /// over each segment, the gauge of its tram track (version 2) and the layout
    /// and reserved bays of its kerb parking (version 3) and its noise walls
    /// (version 4, issue #111); per node (version 5, issue #162) the signals' mode
    /// (fixed time, actuated, adaptive) and the player's own signal stages; per node
    /// (version 6, issue #160) the player's lane rules (lane connections, turn bans); per node (version 7,
    /// #430) its transit priority setting, and per arm its turn-on-red sign (#563); per segment (version 8, #435)
    /// whether its street lamps are off (older saves load every road lit); per segment (version 9, #585) the left kerb's own
    /// parking layout when the two kerbs differ (older saves have one layout per road); per node (version 10, #1147) the size of
    /// railway switch the player chose (older saves: the game's); per segment (version 11, #1139, #1150) the centre line the player chose
    /// and whether its third-rail track has a return rail (older saves: the rules' line, no return rail); per segment (version 12, #1146) its
    /// street lamps as lit, dark or automatic, in the byte that held "lamps off" (older saves: lit or dark, as they were); per segment (version 13,
    /// #1244) whether it is a slip road, an OSM <c>*_link</c> way (older saves: none is). Version 14 (#1307) writes the track's gauge in real
    /// millimetres, 0 for a central guide rail; before it, 0 was standard gauge and 1 the guide rail (<see cref="Core.Rail.TrackGauges.FromSaved"/>). Whose movement
    /// a player's stage lets go (#1296) is in the byte of its "gives way", with no version of its own (older saves: cars and trams together). Kept apart from core.roads so each can change on its own;
    /// read after it, since it refers to its nodes and segments. Version 15 (#1177) adds per segment the side of its third-rail
    /// track's conductor rail and the shoes' contact as the player chose them (older saves: both as the kind's rules say, so outer and top).
    /// Version 16 (#935) adds, at each segment's end, its kerbs' bays for motorcycles (older saves: none).
    /// </summary>
    [SaveSection]
    public sealed class JunctionSaveSection : SaveSection
    {
        public override string Id => "core.junctions";
        public override int Version => MotorcycleBaysVersion;

        /// <summary>The version that adds each segment's conductor rail side and contact (#1177); the gauge in millimetres came the one before.</summary>
        public const int ThirdRailVersion = 15;

        /// <summary>The version that adds the kerbs' motorcycle bays (#935).</summary>
        public const int MotorcycleBaysVersion = 16;
        public override int Order => 101;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            var nodes = new List<Entity>();
            foreach (Entity node in w.Owned(ComponentType.ReadOnly<RoadNode>()))
            {
                if (em.HasComponent<RoadJunctionSettings>(node) || em.HasBuffer<JunctionArmSetting>(node) || em.HasBuffer<JunctionSignalStage>(node) ||
                    em.HasBuffer<JunctionLaneRule>(node))
                {
                    nodes.Add(node);
                }
            }

            var stages = new List<JunctionSignalStage>();
            var movements = new List<JunctionStageMovement>();
            var laneRules = new List<JunctionLaneRule>();
            w.Out.Write(nodes.Count);
            foreach (Entity node in nodes)
            {
                w.WriteEntity(node);
                JunctionSettings s = JunctionEditor.Get(em, node);
                w.Out.Write(s.Override);
                w.Out.Write((byte)s.Control);
                w.Out.Write(s.GreenMs);
                w.Out.Write(s.OffsetMs);
                w.Out.Write(s.TollCents);
                w.Out.Write(s.TollServiceMs);
                w.Out.Write((byte)s.Mode); // version 5
                w.Out.Write((byte)s.TransitPriority); // version 7 (#430)
                w.Out.Write(s.SwitchSize); // version 10 (#1147)

                var arms = new List<JunctionArmSetting>();
                if (em.HasBuffer<JunctionArmSetting>(node))
                {
                    foreach (JunctionArmSetting a in em.GetBuffer<JunctionArmSetting>(node, isReadOnly: true))
                    {
                        if (em.Exists(a.Segment) && em.HasComponent<RoadSegment>(a.Segment))
                        {
                            arms.Add(a);
                        }
                    }
                }

                w.Out.Write(arms.Count);
                foreach (JunctionArmSetting a in arms)
                {
                    w.WriteEntity(a.Segment);
                    w.Out.Write(a.Arm.OverrideRule);
                    w.Out.Write((byte)a.Arm.Rule);
                    w.Out.Write((byte)a.Arm.Crossing);
                    w.Out.Write((byte)a.Arm.TurnOnRed); // version 7 (#563)
                }

                // Version 5: the player's signal stages and their movements.
                JunctionEditor.GetStages(em, node, stages, movements);
                w.Out.Write(stages.Count);
                foreach (JunctionSignalStage stage in stages)
                {
                    w.Out.Write(stage.GreenMs);
                }

                w.Out.Write(movements.Count);
                foreach (JunctionStageMovement m in movements)
                {
                    w.Out.Write(m.Stage);
                    w.WriteEntity(m.From);
                    w.WriteEntity(m.To);
                    w.Out.Write(m.Crossing);
                    w.Out.Write((byte)((m.Yield ? 1 : 0) | (byte)m.Traffic << 1)); // giving way (a bool before #1296, so its 0 and 1 read the same), and above it whose movement
                }

                // Version 6: the player's lane rules (issue #160), on roads still there.
                LaneConnectionEditor.GetRules(em, node, laneRules);
                w.Out.Write(laneRules.Count);
                foreach (JunctionLaneRule rule in laneRules)
                {
                    w.WriteEntity(rule.FromSegment);
                    w.Out.Write(rule.FromLane);
                    w.WriteEntity(rule.ToSegment);
                    w.Out.Write(rule.ToLane);
                    w.Out.Write((byte)rule.Kind);
                    w.Out.Write((byte)rule.Vehicles);
                }
            }

            var wired = new List<Entity>();
            foreach (Entity segment in w.Owned(ComponentType.ReadOnly<RoadSegment>()))
            {
                if (em.HasComponent<RoadCrossSectionInfo>(segment))
                {
                    RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(segment);
                    if (info.Overhead != OverheadWires.None || Core.Rail.TrackGauges.NeedsSaving(info.TrackGaugeMm) || !info.Kerb.Equals(default(KerbParking)) ||
                        info.NoiseWalls != NoiseWallSides.None || info.Lamps != LampChoice.Lit || info.KerbPerSide ||
                        info.CentreLine != Core.Roads.Markings.CentreLineChoice.Auto || info.ReturnRail || info.Link ||
                        info.ThirdRailSide != 0 || info.ThirdRailContact != 0)
                    {
                        wired.Add(segment);
                    }
                }
            }

            w.Out.Write(wired.Count);
            foreach (Entity segment in wired)
            {
                w.WriteEntity(segment);
                RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(segment);
                w.Out.Write((byte)info.Overhead);
                w.Out.Write(Core.Rail.TrackGauges.ToSaved(info.TrackGaugeMm)); // version 14 (#1307): real millimetres
                WriteKerb(w, info.Kerb);
                w.Out.Write((byte)info.NoiseWalls);
                w.Out.Write(info.NoiseWallHeight);
                // Version 8 (#435) wrote "lamps off" as a bool here; version 12 (#1146) the choice, 0 lit and 1 dark as before, 2 automatic.
                w.Out.Write((byte)info.Lamps);
                // Version 9 (#585): the left kerb's own layout, when the two differ.
                w.Out.Write(info.KerbPerSide);
                if (info.KerbPerSide)
                {
                    WriteKerb(w, info.LeftKerb);
                }

                // Version 11 (#1139, #1150): the centre line the player chose, and a return rail.
                w.Out.Write((byte)info.CentreLine);
                w.Out.Write(info.ReturnRail);
                // Version 13 (#1244): a slip road.
                w.Out.Write(info.Link);
                // Version 15 (#1177): the conductor rail's side and contact, 0 for the kind's rules.
                w.Out.Write(info.ThirdRailSide);
                w.Out.Write(info.ThirdRailContact);
                // Version 16 (#935): the kerb's motorcycle bays, then the left kerb's own.
                w.Out.Write(info.Kerb.Motorcycle);
                w.Out.Write(info.KerbPerSide ? info.LeftKerb.Motorcycle : (byte)0);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int nodes = r.In.ReadInt32();
            for (int i = 0; i < nodes; i++)
            {
                Entity node = r.ReadEntity();
                var s = new JunctionSettings
                {
                    Override = r.In.ReadBoolean(),
                    Control = (IntersectionControl)r.In.ReadByte(),
                    GreenMs = r.In.ReadInt32(),
                    OffsetMs = r.In.ReadInt32(),
                    TollCents = r.In.ReadInt32(),
                    TollServiceMs = r.In.ReadInt32(),
                };

                if (r.Version >= 5)
                {
                    s.Mode = (Core.Traffic.SignalMode)r.In.ReadByte();
                }

                if (r.Version >= 7)
                {
                    var transit = (Core.Traffic.TransitPrioritySetting)r.In.ReadByte(); // #430; older saves: as the ruleset says
                    s.TransitPriority = transit <= Core.Traffic.TransitPrioritySetting.TramsAndBuses ? transit : Core.Traffic.TransitPrioritySetting.Auto;
                }

                if (r.Version >= 10)
                {
                    byte size = r.In.ReadByte(); // #1147; older saves: the game's switches
                    s.SwitchSize = size <= Core.Rail.RailSwitches.Sizes.Length ? size : (byte)0;
                }

                if (!s.IsAuto)
                {
                    em.AddComponentData(node, new RoadJunctionSettings { Settings = s });
                }

                int arms = r.In.ReadInt32();
                DynamicBuffer<JunctionArmSetting> buffer = arms > 0 ? em.AddBuffer<JunctionArmSetting>(node) : default;
                for (int k = 0; k < arms; k++)
                {
                    var a = new JunctionArmSetting
                    {
                        Segment = r.ReadEntity(),
                        Arm = new ArmSettings
                        {
                            OverrideRule = r.In.ReadBoolean(),
                            Rule = (ApproachRule)r.In.ReadByte(),
                            Crossing = (CrossingRule)r.In.ReadByte(),
                        },
                    };
                    if (r.Version >= 7)
                    {
                        var sign = (Core.Traffic.TurnOnRedSign)r.In.ReadByte(); // #563; older saves: no signs
                        a.Arm.TurnOnRed = sign <= Core.Traffic.TurnOnRedSign.Forbidden ? sign : Core.Traffic.TurnOnRedSign.None;
                    }

                    buffer.Add(a);
                }

                if (r.Version >= 5)
                {
                    int stageCount = r.In.ReadInt32();
                    DynamicBuffer<JunctionSignalStage> stages = stageCount > 0 ? em.AddBuffer<JunctionSignalStage>(node) : default;
                    for (int k = 0; k < stageCount; k++)
                    {
                        stages.Add(new JunctionSignalStage { GreenMs = r.In.ReadInt32() });
                    }

                    int movementCount = r.In.ReadInt32();
                    DynamicBuffer<JunctionStageMovement> movements = movementCount > 0 ? em.AddBuffer<JunctionStageMovement>(node) : default;
                    for (int k = 0; k < movementCount; k++)
                    {
                        var movement = new JunctionStageMovement
                        {
                            Stage = r.In.ReadByte(),
                            From = r.ReadEntity(),
                            To = r.ReadEntity(),
                            Crossing = r.In.ReadBoolean(),
                        };
                        byte how = r.In.ReadByte(); // before #1296 a bool: everyone's movement
                        movement.Yield = (how & 1) != 0;
                        movement.Traffic = StageTraffics.Known((byte)(how >> 1));
                        movements.Add(movement);
                    }
                }

                if (r.Version >= 6)
                {
                    int ruleCount = r.In.ReadInt32();
                    DynamicBuffer<JunctionLaneRule> rules = ruleCount > 0 ? em.AddBuffer<JunctionLaneRule>(node) : default;
                    for (int k = 0; k < ruleCount; k++)
                    {
                        rules.Add(new JunctionLaneRule
                        {
                            FromSegment = r.ReadEntity(),
                            FromLane = r.In.ReadByte(),
                            ToSegment = r.ReadEntity(),
                            ToLane = r.In.ReadByte(),
                            Kind = (LaneRuleKind)r.In.ReadByte(),
                            Vehicles = (VehicleMask)r.In.ReadByte(),
                        });
                    }
                }
            }

            int wired = r.In.ReadInt32();
            for (int i = 0; i < wired; i++)
            {
                Entity segment = r.ReadEntity();
                var wires = (OverheadWires)r.In.ReadByte();
                ushort gauge = r.Version >= 2 ? r.In.ReadUInt16() : (ushort)0;
                KerbParking kerb = r.Version >= 3 ? ReadKerb(r) : default;

                NoiseWallSides walls = NoiseWallSides.None;
                float wallHeight = 0f;
                if (r.Version >= 4)
                {
                    walls = (NoiseWallSides)r.In.ReadByte();
                    wallHeight = r.In.ReadSingle();
                }

                // Version 8 (#435): street lamps turned off; older saves have every road lit. Version 12 (#1146): lit, dark or automatic.
                LampChoice lamps = r.Version >= 12 ? LampChoices.Known(r.In.ReadByte())
                    : r.Version >= 8 && r.In.ReadBoolean() ? LampChoice.Dark : LampChoice.Lit;

                // Version 9 (#585): the left kerb's own layout; older saves have one layout per road.
                bool perSide = r.Version >= 9 && r.In.ReadBoolean();
                KerbParking leftKerb = perSide ? ReadKerb(r) : default;

                // Version 11 (#1139, #1150): the player's centre line and a return rail; older saves have the rules' line and none.
                var centreLine = Core.Roads.Markings.CentreLineChoice.Auto;
                bool returnRail = false;
                if (r.Version >= 11)
                {
                    centreLine = Core.Roads.Markings.CentreLineChoices.Known(r.In.ReadByte());
                    returnRail = r.In.ReadBoolean();
                }

                // Version 13 (#1244): a slip road; older saves have none.
                bool link = r.Version >= 13 && r.In.ReadBoolean();

                // Version 15 (#1177): the conductor rail's side and contact; older saves follow the kind's rules, as they did.
                byte railSide = 0, railContact = 0;
                if (r.Version >= ThirdRailVersion)
                {
                    railSide = Core.Roads.Lanes.ThirdRailChoices.Known(r.In.ReadByte());
                    railContact = Core.Roads.Lanes.ThirdRailChoices.KnownContact(r.In.ReadByte());
                }

                // Version 16 (#935): bays for motorcycles on the kerb and on a left kerb of its own; older saves have none.
                if (r.Version >= MotorcycleBaysVersion)
                {
                    kerb.Motorcycle = r.In.ReadByte();
                    byte left = r.In.ReadByte();
                    if (perSide) leftKerb.Motorcycle = left;
                }

                if (em.HasComponent<RoadCrossSectionInfo>(segment))
                {
                    RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(segment);
                    info.Overhead = wires;
                    info.Kerb = kerb;
                    info.KerbPerSide = perSide && !leftKerb.Equals(kerb);
                    info.LeftKerb = info.KerbPerSide ? leftKerb : default;
                    // core.roads, read first, gave the segment its lanes and so standard gauge, or none without track.
                    info.TrackGaugeMm = Core.Rail.TrackGauges.FromSaved(gauge, r.Version, info.TrackGaugeMm);
                    info.NoiseWalls = walls;
                    info.NoiseWallHeight = wallHeight;
                    info.Lamps = lamps;
                    info.CentreLine = centreLine;
                    info.ReturnRail = returnRail && (wires & OverheadWires.ThirdRail) != 0;
                    info.Link = link;
                    bool thirdRail = (wires & OverheadWires.ThirdRail) != 0;
                    info.ThirdRailSide = thirdRail ? railSide : (byte)0;
                    info.ThirdRailContact = thirdRail ? railContact : (byte)0;
                    em.SetComponentData(segment, info);
                }
            }

            // Lanes are derived: drop them so they rebuild from what was loaded. The road
            // version is saved state, so it must stay as core.roads read it. A piece read into the running
            // city (#1552, #1580) changes that version instead, and the lanes follow it.
            if (r.Piece) return;
            using EntityQuery lanes = em.CreateEntityQuery(typeof(LaneNetworkSingleton));
            em.DestroyEntity(lanes);
        }

        /// <summary>A kerb's layout, reserved bays and charger: 8 bytes (version 3). Its motorcycle bays come at the segment's end (version 16).</summary>
        static void WriteKerb(SaveWriter w, KerbParking kerb)
        {
            w.Out.Write((byte)kerb.Layout);
            w.Out.Write(kerb.Disabled);
            w.Out.Write(kerb.EvCharging);
            w.Out.Write(kerb.Loading);
            w.Out.Write(kerb.Taxi);
            w.Out.Write(kerb.Police);
            w.Out.Write(kerb.Ambulance);
            w.Out.Write((byte)kerb.Charger);
        }

        static KerbParking ReadKerb(SaveReader r) => new KerbParking
        {
            Layout = (ParkingLayout)r.In.ReadByte(),
            Disabled = r.In.ReadByte(),
            EvCharging = r.In.ReadByte(),
            Loading = r.In.ReadByte(),
            Taxi = r.In.ReadByte(),
            Police = r.In.ReadByte(),
            Ambulance = r.In.ReadByte(),
            Charger = (ChargerKind)r.In.ReadByte(),
        };
    }
}
