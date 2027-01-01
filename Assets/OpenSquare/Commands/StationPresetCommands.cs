using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Puts a station preset down in one go (#1381, #1362), as <see cref="PlaceHubCommand"/> puts several stops down
    /// as one and <see cref="PasteBlueprintCommand"/> a blueprint: first its other pieces (<see cref="Pieces"/>: the
    /// tracks a preset that brings its own lays, then lines, buildings and props, each priced and refused as by its own
    /// tool), then its transport facilities, then its stations, platforms and parts through <see cref="StationEditor"/>
    /// (<see cref="StationPresets"/>): every platform checked against its track and the region's rules (X1: only a
    /// landmark preset a package ships is exempt), the whole priced as the sum of its parts (X3) with no throat (X4),
    /// refused whole with <see cref="Reason"/> when a platform does not fit or the city cannot pay for all of it, the pieces
    /// laid by then taken back, so the city is as it was (#1595). What it built is
    /// undone as one (<see cref="StationPresetUndo"/>, <see cref="UndoPresetCommand"/>).
    /// </summary>
    public sealed class PlacePresetCommand : ISimCommand, IValidatedCommand, IMultiGovernedCommand, IIssuedCommand
    {
        public const int MaxStations = 16;

        /// <summary>The preset's catalogue key (<c>core.stations/presets/main</c>), for the exemption check; empty for one read from text.</summary>
        public readonly string PresetKey;

        /// <summary>Its other pieces as a paste (own track first), or null.</summary>
        public readonly PasteBlueprintCommand Pieces;

        public readonly PlaceTransportFacilityCommand[] Transport;
        public readonly PresetPlatformOrder[] Platforms;
        public readonly PresetPartOrder[] Parts;
        public readonly string[] StationNames;

        /// <summary>Asks for exempt platforms (a landmark preset, X1): granted only when <see cref="PresetKey"/> is a landmark a package ships.</summary>
        public readonly bool Exempt;

        [Net.RulesOnly] public readonly bool Editor;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>What the city paid for its stations, platforms and parts, cents (the pieces pay their own).</summary>
        public long CostCents { get; private set; }

        /// <summary>Why the station was not built, marked for translation; null when it was.</summary>
        public string Reason { get; private set; }

        /// <summary>What it made, by persistent id, for the undo (never sent).</summary>
        [Net.NotSent] public PresetBuilt Built { get; private set; }

        /// <summary>The transport facilities placed, for the undo (never sent).</summary>
        [Net.NotSent] public IReadOnlyList<ISimCommand> TransportDone { get; private set; } = System.Array.Empty<ISimCommand>();

        public PlacePresetCommand(string presetKey, PasteBlueprintCommand pieces, PlaceTransportFacilityCommand[] transport,
            PresetPlatformOrder[] platforms, PresetPartOrder[] parts, string[] stationNames, bool exempt)
            : this(presetKey, pieces, transport, platforms, parts, stationNames, exempt, GameSession.IsScenarioEditor)
        {
        }

        public PlacePresetCommand(string presetKey, PasteBlueprintCommand pieces, PlaceTransportFacilityCommand[] transport,
            PresetPlatformOrder[] platforms, PresetPartOrder[] parts, string[] stationNames, bool exempt, bool editor)
        {
            PresetKey = presetKey ?? string.Empty;
            Pieces = pieces;
            Transport = transport ?? System.Array.Empty<PlaceTransportFacilityCommand>();
            Platforms = platforms ?? System.Array.Empty<PresetPlatformOrder>();
            Parts = parts ?? System.Array.Empty<PresetPartOrder>();
            StationNames = stationNames ?? System.Array.Empty<string>();
            Exempt = exempt;
            Editor = editor;
        }

        /// <summary>The limits a peer's copy must keep to (issue #500): counts, links within the preset, places within reach, and each piece's own.</summary>
        public string Validate()
        {
            if (Transport == null || Platforms == null || Parts == null || StationNames == null) return "a list of parts is missing";
            string problem = CommandLimits.First(
                CommandLimits.Range("PresetKey length", PresetKey?.Length ?? 0, 0, Core.Blueprints.Blueprint.MaxText),
                Platforms.Length > Core.Blueprints.Blueprint.MaxPlatforms ? $"{Platforms.Length} platforms is more than {Core.Blueprints.Blueprint.MaxPlatforms}" : null,
                Parts.Length > Core.Blueprints.Blueprint.MaxParts ? $"{Parts.Length} parts is more than {Core.Blueprints.Blueprint.MaxParts}" : null,
                StationNames.Length > MaxStations ? $"{StationNames.Length} stations is more than {MaxStations}" : null,
                Transport.Length > PasteBlueprintCommand.MaxPieces ? $"{Transport.Length} transport facilities is more than {PasteBlueprintCommand.MaxPieces}" : null,
                Pieces == null ? null : Pieces.Validate());
            if (problem != null) return problem;
            foreach (string name in StationNames)
            {
                if (name == null || name.Length > Core.Blueprints.Blueprint.MaxText) return "a station name is missing or too long";
            }

            foreach (PresetPlatformOrder p in Platforms)
            {
                if (!Within(p.A) || !Within(p.B)) return "a platform is not a place";
                if (p.Side != 1 && p.Side != -1) return $"platform side {p.Side} is not 1 or -1";
                if (!(p.Width >= 0f && p.Width <= 100f) || !(p.EndWidth >= 0f && p.EndWidth <= 100f)) return "a platform's width is not between 0 and 100 m";
                if (p.Station < 0 || p.Station >= System.Math.Max(1, StationNames.Length)) return "a platform names a station the preset does not have";
            }

            foreach (PresetPartOrder p in Parts)
            {
                if (!StationPartKinds.IsKnown(p.Kind)) return $"part kind {(int)p.Kind} is not one the game knows";
                if (StationPricing.IsThroatItem(StationPartKinds.Key(p.Kind))) return "a preset holds no throat";
                if (p.Platform < -1 || p.Platform >= Platforms.Length) return "a part names a platform the preset does not have";
                if (p.Platform < 0 && (p.Relative || StationPartKinds.IsAlongPlatform(p.Kind))) return "a part placed by its platform names none";
                if (!Within(p.Position) || !math.isfinite(p.Yaw)) return "a part is not a place";
                if ((p.Unit?.Length ?? 0) > 60) return "a unit's asset id is too long";
                if (!Finite(p.Along, p.Out, p.Length, p.Width, p.Rise, p.From, p.To) || math.abs(p.Along) > 4000f || math.abs(p.Out) > 4000f) return "a part's size or place is out of reach";
                if ((p.LinkPlatforms?.Length ?? 0) + (p.LinkParts?.Length ?? 0) > Core.Blueprints.Blueprint.MaxLinks) return "a part has too many links";
                if (p.LinkPlatforms != null) foreach (int l in p.LinkPlatforms) if (l < 0 || l >= Platforms.Length) return "a part links a platform the preset does not have";
                if (p.LinkParts != null) foreach (int l in p.LinkParts) if (l < 0 || l >= Parts.Length) return "a part links a part the preset does not have";
            }

            foreach (PlaceTransportFacilityCommand t in Transport)
            {
                if (t == null) return "a transport facility is missing";
                if (CommandLimits.Problem(t) is string bad) return bad;
            }

            return null;
        }

        static bool Within(float3 p) => math.all(math.isfinite(p)) && math.all(math.abs(p) < 1e7f);

        static bool Finite(params float[] values)
        {
            foreach (float v in values)
            {
                if (!math.isfinite(v)) return false;
            }

            return true;
        }

        /// <summary>Every permission it needs: transport facilities for the station, and each piece's own.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string> { Permissions.TransportFacilities };
            yield return Permissions.TransportFacilities;
            if (Pieces != null)
            {
                foreach (string p in Pieces.PermissionsIn(em))
                {
                    if (seen.Add(p)) yield return p;
                }
            }

            foreach (PlaceTransportFacilityCommand t in Transport)
            {
                if (t == null) continue;
                foreach (string p in CommandPermissions.AllFor(t, em))
                {
                    if (seen.Add(p)) yield return p;
                }
            }
        }

        /// <summary>Where it builds, for the municipalities' check (<see cref="LandPlaces"/>).</summary>
        public IEnumerable<float2> Places()
        {
            if (Pieces != null)
            {
                foreach (float2 p in Pieces.Places()) yield return p;
            }

            foreach (PlaceTransportFacilityCommand t in Transport)
            {
                if (t != null) yield return t.Position.xz;
            }

            foreach (PresetPlatformOrder p in Platforms)
            {
                yield return p.A.xz;
                yield return p.B.xz;
            }

            foreach (PresetPartOrder p in Parts)
            {
                if (!p.Relative && p.Platform < 0) yield return p.Position.xz;
            }
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Built = new PresetBuilt();
            if (Validate() is string invalid)
            {
                Reason = invalid;
                return;
            }

            bool exempt = Exempt && StationPresets.MayBeExempt(PresetKey);
            PresetPlan plan = null;
            if (Platforms.Length > 0 && !BringsTrack)
            {
                // It fits onto track that is there: refused before anything of it is built or paid (#1595).
                plan = Checked(entityManager, exempt);
                if (plan == null) return;
            }

            // The whole station is one work: what its pieces, stops, platforms and parts fell counts together (#1823).
            var wood = new List<Core.Forestry.ForestStands.Felling>();
            if (!Editor)
            {
                foreach (PlaceTransportFacilityCommand t in Transport)
                {
                    if (!t.Editor) wood.Add(Simulation.Zoning.WoodlandWorks.OfTransport(Core.Transport.TransportCatalog.Type(t.Type), t.Position.xz, t.Yaw));
                }

                wood.Add(plan != null ? StationPresets.WoodOf(entityManager, plan) : StationPresets.WoodOf(Platforms, Parts));
            }

            if (Pieces == null && (Reason = FellingPermit.Refuse(Issuer, wood.ToArray())) != null) return;

            CityBefore before = Pieces != null || Transport.Length > 0 ? new CityBefore(entityManager, this) : null;
            if (Pieces != null)
            {
                Pieces.Issuer = Issuer;
                Pieces.WoodBesides = wood;
                Pieces.ApplyRoads(entityManager, tick);
                if (Pieces.NeedsPermit != null)
                {
                    Reason = Pieces.NeedsPermit; // nothing of it was built yet
                    return;
                }

                if (Pieces.ShortOfMoney)
                {
                    TakeBack(entityManager, tick, before);
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }

                if (Platforms.Length > 0 && Pieces.Roads.Length > 0)
                {
                    // Its platforms stand beside the track just laid, or beside one its streets now cross.
                    plan = Checked(entityManager, exempt);
                    if (plan == null)
                    {
                        TakeBack(entityManager, tick, before);
                        return;
                    }
                }

                Pieces.ApplyRest(entityManager, tick); // the pieces pay their own and are undone with it
            }

            var done = new List<ISimCommand>();
            TransportDone = done;
            bool shortOfMoney = Pieces != null && Pieces.ShortOfMoney;
            foreach (PlaceTransportFacilityCommand t in Transport)
            {
                t.Issuer = Issuer;
                t.Apply(entityManager, tick);
                if (t.Placed != Entity.Null)
                {
                    done.Add(t);
                    continue;
                }

                Reason ??= t.Reason;
                shortOfMoney |= WaysOut.IsMoneyRefusal(t.Reason);
            }

            // Put down whole or not at all when the money is short: the pieces are paid by now, so what is left must do for the station.
            if (shortOfMoney || (plan != null && !Affords(entityManager, plan)))
            {
                TakeBack(entityManager, tick, before);
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            if (plan == null) return;
            long cost = Editor ? 0 : plan.Cents;
            Core.Forestry.ForestStands.Felling under = StationPresets.WoodOf(entityManager, plan); // its pieces have felled theirs by now
            Built = StationPresets.Build(entityManager, plan, StationNames, exempt);
            Simulation.Zoning.WoodlandWorks.FellForCity(under, Editor);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (cost > 0 && budget != null) budget.Pay("construction:transport", cost);
            CostCents = cost;
        }

        /// <summary>Whether it lays rail or tram track of its own, so its platforms can be checked only once that is laid.</summary>
        bool BringsTrack
        {
            get
            {
                if (Pieces == null) return false;
                foreach (BuildRoadCommand r in Pieces.Roads)
                {
                    if (r?.Section != null && r.Section.Network != Core.Roads.Lanes.TrackNetwork.Road) return true;
                }

                return false;
            }
        }

        bool Affords(EntityManager em, PresetPlan plan)
        {
            long cost = Editor ? 0 : plan.Cents + Simulation.Zoning.WoodlandWorks.FeeCents(StationPresets.WoodOf(em, plan));
            MunicipalBudget budget = EconomySession.Current?.Budget;
            return cost <= 0 || budget == null || budget.CanAfford(cost);
        }

        /// <summary>The plan of its platforms and parts on the track as it is now; null, with <see cref="Reason"/>, when one does not fit or the city cannot pay.</summary>
        PresetPlan Checked(EntityManager em, bool exempt)
        {
            PresetPlan plan = StationPresets.Plan(em, Platforms, Parts, exempt);
            Reason = !plan.Allowed ? plan.Reason : !Affords(em, plan) ? Translations.Mark("The city cannot afford it.") : null;
            return Reason == null ? plan : null;
        }

        /// <summary>
        /// Takes back what it had built when it is refused after all (#1595): its transport facilities and pieces, newest
        /// first and each as its own undo would, then the money and the ground they moved, so the city is as it was.
        /// </summary>
        void TakeBack(EntityManager em, ulong tick, CityBefore before)
        {
            long ms = Now(em);
            var built = new List<ISimCommand>();
            if (Pieces != null) built.AddRange(Pieces.Done);
            built.AddRange(TransportDone);
            for (int i = built.Count - 1; i >= 0; i--)
            {
                UndoBuildCommand undo = BuildUndo.EntryFor(built[i], ms, tick, 0.0)?.Inverse;
                if (undo == null) continue;
                undo.Issuer = Issuer;
                bool proof = UndoLedger.NeedsProof(undo);
                if (proof) UndoLedger.Keep(em, Issuer, tick, undo);
                undo.Apply(em, tick);
                if (proof) UndoLedger.Take(em, Issuer, tick, undo); // refused, it would stay for another try (#2006): this one is not the player's
            }

            before?.RemoveNewRoads(em);
            TransportDone = System.Array.Empty<ISimCommand>();
            Pieces?.TakenBack();
            before?.PutBack();
        }

        static long Now(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
        }

        /// <summary>The roads, the money spent and the ground before a preset's pieces were laid, to put back if it is refused (#1595).</summary>
        sealed class CityBefore
        {
            /// <summary>How far past its pieces the ground kept reaches, m: the widest bed and its slope.</summary>
            const float Margin = 200f;

            readonly double m_Terraform = GameSession.TerraformSpent, m_Utility = GameSession.UtilitySpent, m_Concession = GameSession.ConcessionSpent;
            readonly double m_Structures = GameSession.RoadStructureSpent, m_Roads = GameSession.RoadSpent, m_State = GameSession.StateRoadSpent;
            readonly long m_Balance = EconomySession.Current?.Budget?.BalanceCents ?? 0;
            readonly Core.Terrain.GroundKept m_Ground;

            // The roads built at this very moment of the calendar (while the game is paused, say), to tell from the preset's.
            readonly HashSet<ulong> m_RoadIds = new HashSet<ulong>();
            readonly List<Bezier3> m_RoadLines = new List<Bezier3>();

            public CityBefore(EntityManager em, PlacePresetCommand preset)
            {
                if (preset.Pieces != null && preset.Pieces.Roads.Length > 0)
                {
                    foreach (Entity s in RoadsOfNow(em))
                    {
                        m_RoadIds.Add(PersistentIds.Of(em, s));
                        m_RoadLines.Add(em.GetComponentData<RoadSegment>(s).Curve);
                    }
                }

                if (!Core.Terrain.MapSession.HasMap) return;
                float2 min = new float2(float.PositiveInfinity), max = new float2(float.NegativeInfinity);
                void Reach(float2 p)
                {
                    min = math.min(min, p);
                    max = math.max(max, p);
                }

                foreach (float2 p in preset.Places()) Reach(p);
                if (preset.Pieces != null)
                {
                    foreach (BuildRoadCommand r in preset.Pieces.Roads)
                    {
                        Reach(r.Curve.A.xz);
                        Reach(r.Curve.B.xz);
                        Reach(r.Curve.C.xz);
                        Reach(r.Curve.D.xz);
                    }
                }

                if (math.all(min <= max)) m_Ground = new Core.Terrain.GroundKept(Core.Terrain.MapSession.Current, min - Margin, max + Margin);
            }

            static List<Entity> RoadsOfNow(EntityManager em)
            {
                var list = new List<Entity>();
                long now = Now(em);
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBuilt>());
                using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity s in all)
                {
                    if (em.GetComponentData<RoadBuilt>(s).CalendarMs == now) list.Add(s);
                }

                list.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b))); // the same on every machine
                return list;
            }

            /// <summary>
            /// Takes away what the undo of the preset's roads left of them, if anything: it finds every piece along their lines
            /// (#1604). A piece of a road that stood before stays.
            /// </summary>
            public void RemoveNewRoads(EntityManager em) => Simulation.Zoning.WoodlandWorks.TakeBackOpen(em, () => // with the wood they felled (#1823)
            {
                foreach (Entity s in RoadsOfNow(em))
                {
                    if (m_RoadIds.Contains(PersistentIds.Of(em, s))) continue;
                    float3 middle = em.GetComponentData<RoadSegment>(s).Curve.Position(0.5f);
                    if (m_RoadLines.Exists(line => line.DistanceXZ(middle) < UndoBuildCommand.SearchRadius)) continue;
                    RoadNetworkEditor.Bulldoze(em, s);
                }
            });

            public void PutBack()
            {
                GameSession.TerraformSpent = m_Terraform;
                GameSession.UtilitySpent = m_Utility;
                GameSession.ConcessionSpent = m_Concession;
                GameSession.RoadStructureSpent = m_Structures;
                GameSession.RoadSpent = m_Roads;
                GameSession.StateRoadSpent = m_State;
                MunicipalBudget budget = EconomySession.Current?.Budget;
                if (budget != null && m_Balance > budget.BalanceCents) budget.Refund("refund:roads", m_Balance - budget.BalanceCents, ProjectTags.ForRoad(true)); // bridges and tunnels, which a road's undo keeps
                m_Ground?.PutBack();
            }
        }
    }

    /// <summary>
    /// Takes back what one preset put down (#1381): its parts and platforms (a station left with none goes), what was paid
    /// for them, its transport facilities and its other pieces (each undo as it would be alone). Proved from the undo
    /// proof every machine noted as the preset was put down (<see cref="UndoLedger"/>, issue #1094): only its own player's,
    /// once, within the minute.
    /// </summary>
    public sealed class UndoPresetCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IIssuedCommand
    {
        public readonly ulong BuiltTick;
        public readonly ulong[] Platforms;
        public readonly ulong[] Parts;

        /// <summary>What was paid for the station, cents: what comes back.</summary>
        public readonly long PaidCents;

        public readonly UndoBuildCommand[] Transport;
        public readonly UndoBlueprintCommand Pieces;

        [Net.RulesOnly] public readonly bool Editor;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public int Undone { get; private set; }
        public long RefundCents { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        /// <summary>The number of the command it takes back, for the wood that one felled (<see cref="Simulation.Zoning.WoodlandWorks.LastFelling"/>, #1823).</summary>
        public long Felling { get; set; } = Simulation.Zoning.WoodlandWorks.LastFelling;

        public UndoPresetCommand(ulong builtTick, ulong[] platforms, ulong[] parts, long paidCents, UndoBuildCommand[] transport, UndoBlueprintCommand pieces)
            : this(builtTick, platforms, parts, paidCents, transport, pieces, GameSession.IsScenarioEditor)
        {
        }

        public UndoPresetCommand(ulong builtTick, ulong[] platforms, ulong[] parts, long paidCents, UndoBuildCommand[] transport, UndoBlueprintCommand pieces, bool editor)
        {
            BuiltTick = System.Math.Max(1UL, builtTick);
            Platforms = platforms ?? System.Array.Empty<ulong>();
            Parts = parts ?? System.Array.Empty<ulong>();
            PaidCents = paidCents;
            Transport = transport ?? System.Array.Empty<UndoBuildCommand>();
            Pieces = pieces;
            Editor = editor;
        }

        public string Validate()
        {
            if (Platforms == null || Parts == null || Transport == null) return "a list is missing";
            if (Platforms.Length > Core.Blueprints.Blueprint.MaxPlatforms) return "too many platforms";
            if (Parts.Length > Core.Blueprints.Blueprint.MaxParts) return "too many parts";
            if (Transport.Length > PasteBlueprintCommand.MaxPieces) return "too many transport facilities";
            if (PaidCents < 0) return "PaidCents is negative";
            foreach (UndoBuildCommand t in Transport)
            {
                if (t == null) return "a part is missing";
                if (t.Validate() is string bad) return bad;
            }

            return Pieces?.Validate();
        }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string> { Permissions.TransportRemove };
            yield return Permissions.TransportRemove;
            foreach (UndoBuildCommand t in Transport)
            {
                if (t == null) continue;
                foreach (string p in t.PermissionsIn(em))
                {
                    if (p != null && seen.Add(p)) yield return p;
                }
            }

            if (Pieces == null) yield break;
            foreach (string p in Pieces.PermissionsIn(em))
            {
                if (p != null && seen.Add(p)) yield return p;
            }
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            RefundCents = 0;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            if (!UndoLedger.Holds(entityManager, Issuer, tick, this, out UndoProof proof))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            // One command built it all, so its wood comes back at once (#1823).
            long wood = Simulation.Zoning.WoodlandWorks.TakeBack(entityManager, Issuer, Felling, () => TakeAway(entityManager, tick), () => Undone > 0);
            RefundCents += wood;
            if (Undone > 0) UndoLedger.Use(entityManager, proof);
        }

        void TakeAway(EntityManager entityManager, ulong tick)
        {
            int undone = StationPresets.Remove(entityManager, Platforms, Parts);
            long refund = 0;
            string refused = null;
            if (undone > 0)
            {
                refund = BuildRecords.Refund(PaidCents, Editor);
                if (refund > 0) EconomySession.Current?.Budget?.Receive("refund:transport", refund);
            }

            for (int i = Transport.Length - 1; i >= 0; i--)
            {
                UndoBuildCommand t = Transport[i];
                t.Issuer = Issuer;
                t.Apply(entityManager, tick);
                undone += t.Undone;
                refund += t.RefundCents;
                if (t.Answer == UndoAnswer.Refused) refused ??= t.Reason;
            }

            if (Pieces != null)
            {
                Pieces.Issuer = Issuer;
                Pieces.Apply(entityManager, tick);
                undone += Pieces.Undone;
                refund += Pieces.RefundCents;
                if (Pieces.Answer == UndoAnswer.Refused) refused ??= Pieces.Reason;
            }

            Undone = undone;
            RefundCents = refund;
            Reason = undone == 0 ? refused ?? Translations.Mark("Nothing of the station is left to undo.") : null;
            Answer = undone > 0 ? UndoAnswer.Applied : refused != null ? UndoAnswer.Refused : UndoAnswer.Gone;
        }
    }

    /// <summary>The undo of a preset put down (#1381), registered with <see cref="BuildUndo"/>: one entry for everything it built.</summary>
    public static class StationPresetUndo
    {
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            if (!(command is PlacePresetCommand preset)) return null;
            int count = preset.Built?.Count ?? 0;
            long cost = preset.CostCents;

            var transport = new List<UndoBuildCommand>();
            foreach (ISimCommand t in preset.TransportDone)
            {
                UndoEntry<UndoBuildCommand> e = BuildUndo.EntryFor(t, builtMs, builtTick, now);
                if (e == null) continue;
                transport.Add(e.Inverse);
                count += e.Count;
                cost += e.CostCents;
            }

            UndoBlueprintCommand pieces = null;
            if (preset.Pieces != null && BlueprintUndo.EntryFor(preset.Pieces, builtMs, builtTick, now) is UndoEntry<ISimCommand> paste)
            {
                pieces = paste.Inverse as UndoBlueprintCommand;
                count += paste.Count;
                cost += paste.CostCents;
            }

            if (count == 0) return null;
            var undo = new UndoPresetCommand(builtTick, preset.Built?.Platforms.ToArray(), preset.Built?.Parts.ToArray(), preset.CostCents, transport.ToArray(), pieces, preset.Editor);
            return new UndoEntry<ISimCommand>(UndoKind.StationPreset, count, now, cost, undo);
        }
    }
}
