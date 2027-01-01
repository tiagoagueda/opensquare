using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>One drawn line a network edit changed (issue #435): where, from which type to which, and what the city paid for it.</summary>
    public sealed class LineEdit
    {
        public readonly float3 Point;
        public readonly string Was, Became;
        public readonly long PaidCents;

        public LineEdit(float3 point, string was, string became, long paidCents)
        {
            Point = point;
            Was = was;
            Became = became;
            PaidCents = paidCents;
        }
    }

    /// <summary>One stretch of road or track a network edit rebuilt (issue #435): where, its cross-section before and after, and what was paid for it, as road and as utility line.</summary>
    public sealed class SectionEdit
    {
        public readonly float3 Point;
        public readonly CrossSection Was, Became;
        public readonly long RoadPaidCents, UtilityPaidCents;

        public SectionEdit(float3 point, CrossSection was, CrossSection became, long roadPaidCents, long utilityPaidCents)
        {
            Point = point;
            Was = was;
            Became = became;
            RoadPaidCents = roadPaidCents;
            UtilityPaidCents = utilityPaidCents;
        }
    }

    /// <summary>
    /// The undo of the network edits made from a piece's card (issue #435):
    /// a line changed to another type or voltage, a railway electrified or
    /// its power taken off, noise walls or buried lines added or taken away,
    /// on a piece, a run or a dragged stretch. <see cref="BuildUndo"/> keeps
    /// it for the undo minute like a build (<see cref="EntryFor"/>).
    /// </summary>
    public static class NetworkEditUndo
    {
        /// <summary>The undo of an edit that applied, or null when the command is not a network edit or changed nothing.</summary>
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            switch (command)
            {
                case ChangeUtilityLineTypeCommand single when single.Changed && single.Edit != null:
                    return Lines(new[] { single.Edit }, builtTick, now);
                case ChangeUtilityLinesCommand lines when lines.Edits != null && lines.Edits.Count > 0:
                    return Lines(lines.Edits, builtTick, now);
                case SetTrackElectrificationCommand track when track.Edits != null && track.Edits.Count > 0:
                    return Sections(track.Edits, track.Context, builtTick, builtMs, now);
                case SetPieceFeatureCommand feature when feature.Edits != null && feature.Edits.Count > 0:
                    return Sections(feature.Edits, feature.Context, builtTick, builtMs, now);
                case SetLampChoiceCommand lamps when lamps.Edits != null && lamps.Edits.Count > 0:
                    return Sections(lamps.Edits, lamps.Context, builtTick, builtMs, now); // #1146
                case ReplaceRoadsCommand replaced when replaced.Edits != null && replaced.Edits.Count > 0:
                    return Sections(replaced.Edits, replaced.Context, builtTick, builtMs, now); // #692
                default:
                    return null;
            }
        }

        static UndoEntry<ISimCommand> Lines(IReadOnlyList<LineEdit> edits, ulong builtTick, double now)
        {
            long paid = 0;
            foreach (LineEdit e in edits) paid += e.PaidCents;
            return new UndoEntry<ISimCommand>(UndoKind.LineChange, edits.Count, now, paid, UndoNetworkEditCommand.ForLines(builtTick, edits));
        }

        static UndoEntry<ISimCommand> Sections(IReadOnlyList<SectionEdit> edits, TerraformContext context, ulong builtTick, long builtMs, double now)
        {
            long paid = 0;
            foreach (SectionEdit e in edits) paid += e.RoadPaidCents + e.UtilityPaidCents;
            return new UndoEntry<ISimCommand>(UndoKind.SectionChange, edits.Count, now, paid, UndoNetworkEditCommand.ForSections(builtTick, edits, context, builtMs));
        }
    }

    /// <summary>
    /// Takes back a network edit made from a piece's card (issue #435), within
    /// the undo minute (#484's rules, checked by <see cref="BuildUndo"/> on the
    /// player's machine; here only <see cref="UndoBuildCommand.MaxTicks"/>):
    /// each line goes back to its old type (and voltage, rejoining the joints
    /// it came loose from), each stretch to its old cross-section, and what
    /// the city paid comes back. A piece changed again since stays as it is.
    /// The refund is what was paid, never more than the change costs now, so
    /// a peer's copy cannot ask for more. Addressed by position, as the edits.
    /// It applies only for an edit its sender made, noted on every machine as
    /// it applied (issue #1070, <see cref="UndoLedger"/>): a peer cannot make
    /// one up for an edit never made, nor for another player's.
    /// </summary>
    public sealed class UndoNetworkEditCommand : ISimCommand, IValidatedCommand, IMultiGovernedCommand, IWorldGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        /// <summary>How far from a line's middle it is looked for, metres (<see cref="ChangeUtilityLineTypeCommand.Reach"/>).</summary>
        const float Reach = ChangeUtilityLineTypeCommand.Reach;

        public readonly UndoKind Kind;
        public readonly ulong BuiltTick;

        /// <summary>Stretches: the calendar time of the edit, whose works on a widened bridge end with it (#1765); 0 where it is not known.</summary>
        public readonly long BuiltMs;

        /// <summary>Where each piece is: a line's middle, a stretch's middle.</summary>
        public readonly float3[] Points;

        /// <summary>Lines: each one's type before and after.</summary>
        public readonly string[] WasTypes, BecameTypes;

        /// <summary>Stretches: each one's cross-section before and after.</summary>
        public readonly CrossSection[] WasSections, BecameSections;

        /// <summary>What was paid for each piece, cents: as road, and as utility line.</summary>
        public readonly long[] RoadPaid, UtilityPaid;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>Pieces put back.</summary>
        public int Undone { get; private set; }

        /// <summary>What came back to the city, cents.</summary>
        public long RefundCents { get; private set; }

        /// <summary>Why nothing was undone, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        /// <summary>Who sent it: only the player who made the edit may undo it (issue #1070).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The number of the command it takes back, for the wood that one felled (<see cref="Simulation.Zoning.WoodlandWorks.LastFelling"/>, #1823).</summary>
        public long Felling { get; set; } = Simulation.Zoning.WoodlandWorks.LastFelling;

        UndoNetworkEditCommand(UndoKind kind, ulong builtTick, long builtMs, float3[] points, string[] wasTypes, string[] becameTypes,
            CrossSection[] wasSections, CrossSection[] becameSections, long[] roadPaid, long[] utilityPaid, TerraformContext context)
        {
            Kind = kind;
            BuiltTick = builtTick;
            BuiltMs = builtMs;
            Points = points ?? System.Array.Empty<float3>();
            WasTypes = wasTypes ?? System.Array.Empty<string>();
            BecameTypes = becameTypes ?? System.Array.Empty<string>();
            WasSections = wasSections ?? System.Array.Empty<CrossSection>();
            BecameSections = becameSections ?? System.Array.Empty<CrossSection>();
            RoadPaid = roadPaid ?? System.Array.Empty<long>();
            UtilityPaid = utilityPaid ?? System.Array.Empty<long>();
            Context = context;
        }

        /// <summary>Undoes lines changed to another type or voltage.</summary>
        public static UndoNetworkEditCommand ForLines(ulong builtTick, IReadOnlyList<LineEdit> edits)
        {
            int n = edits.Count;
            var points = new float3[n];
            var was = new string[n];
            var became = new string[n];
            var paid = new long[n];
            for (int i = 0; i < n; i++)
            {
                points[i] = edits[i].Point;
                was[i] = edits[i].Was;
                became[i] = edits[i].Became;
                paid[i] = edits[i].PaidCents;
            }

            return new UndoNetworkEditCommand(UndoKind.LineChange, builtTick, 0, points, was, became, null, null, new long[n], paid, GameSession.TerraformContext);
        }

        /// <summary>Undoes stretches rebuilt with another cross-section (electrified, walled, a line laid under them).</summary>
        public static UndoNetworkEditCommand ForSections(ulong builtTick, IReadOnlyList<SectionEdit> edits, TerraformContext context, long builtMs = 0)
        {
            int n = edits.Count;
            var points = new float3[n];
            var was = new CrossSection[n];
            var became = new CrossSection[n];
            var road = new long[n];
            var utility = new long[n];
            for (int i = 0; i < n; i++)
            {
                points[i] = edits[i].Point;
                was[i] = edits[i].Was;
                became[i] = edits[i].Became;
                road[i] = edits[i].RoadPaidCents;
                utility[i] = edits[i].UtilityPaidCents;
            }

            return new UndoNetworkEditCommand(UndoKind.SectionChange, builtTick, builtMs, points, null, null, was, became, road, utility, context);
        }

        /// <summary>The limits a peer's copy must keep to (issue #500).</summary>
        public string Validate()
        {
            int n = Points?.Length ?? 0;
            bool lines = Kind == UndoKind.LineChange;
            return CommandLimits.First(
                lines || Kind == UndoKind.SectionChange ? null : $"Kind {(int)Kind} is not a network edit",
                // A run or a dragged stretch, or the roads an area held (#692).
                CommandLimits.Count("Points", Points, lines ? NetworkRuns.MaxPieces : System.Math.Max(NetworkRuns.MaxPieces, AreaSelection.MaxItems)),
                (lines ? WasTypes?.Length == n && BecameTypes?.Length == n : WasSections?.Length == n && BecameSections?.Length == n)
                    ? null
                    : "The pieces' before and after differ in length",
                RoadPaid?.Length == n && UtilityPaid?.Length == n ? null : "The pieces' prices differ in length");
        }

        public string PermissionIn(EntityManager em)
        {
            foreach (string permission in PermissionsIn(em)) return permission;
            return Permissions.UtilitiesBuild;
        }

        /// <summary>As the edit it undoes: a line of the state's needs <c>state.grid</c>, a road or railway its owner's permission, a line under it the utilities'.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string>();
            if (Kind == UndoKind.LineChange)
            {
                bool state = false;
                foreach (string id in Concat(WasTypes, BecameTypes))
                {
                    state |= Transmission.StateOwns(UtilityRules.Current, UtilityCatalog.Line(id));
                }

                seen.Add(state ? Permissions.StateGrid : Permissions.UtilitiesBuild);
            }
            else
            {
                for (int i = 0; i < (Points?.Length ?? 0); i++)
                {
                    // As the edit it undoes would ask: making a road the state's again is the state's (issue #1070).
                    CrossSection becomes = i < (WasSections?.Length ?? 0) ? WasSections[i] : null;
                    seen.Add(RoadCharges.PermissionAt(em, Points[i], RoadSpec.SnapRadius, Permissions.RoadsBuild, becomes));
                    if (i < (UtilityPaid?.Length ?? 0) && UtilityPaid[i] > 0) seen.Add(Permissions.UtilitiesBuild);
                }

                if (seen.Count == 0) seen.Add(Permissions.RoadsBuild);
            }

            var list = new List<string>(seen);
            list.Sort(System.StringComparer.Ordinal);
            return list;
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new List<float2>();
            foreach (float3 p in Points ?? System.Array.Empty<float3>()) places.Add(p.xz);
            return places;
        }

        static IEnumerable<string> Concat(string[] a, string[] b)
        {
            foreach (string s in a ?? System.Array.Empty<string>()) yield return s;
            foreach (string s in b ?? System.Array.Empty<string>()) yield return s;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            // The minute is the sender's to check (real time differs between machines); the tick is the same everywhere.
            if (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            if (Validate() != null) return;

            // The edit must be one its sender made, within the window, and is undone once (issue #1070).
            if (!UndoLedger.Take(entityManager, Issuer, tick, this))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            // A wider road's wood comes back with it (#1823).
            long wood = Simulation.Zoning.WoodlandWorks.TakeBack(entityManager, Issuer, Felling, () =>
            {
                if (Kind == UndoKind.LineChange) UndoLines(entityManager);
                else UndoSections(entityManager);
            });
            RefundCents += wood;

            if (Undone == 0 && Reason == null)
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
            }
        }

        bool Free => Context == TerraformContext.ScenarioEditor;

        void UndoLines(EntityManager em)
        {
            // Lines going back to the same type go together, so a run keeps the joints between its own lines.
            var order = new List<string>();
            var groups = new Dictionary<string, List<Entity>>();
            long refund = 0, water = 0;
            for (int i = 0; i < Points.Length; i++)
            {
                Entity line = UtilityEditor.FindLine(em, Points[i], Reach);
                if (line == Entity.Null || em.GetComponentData<UtilityLine>(line).Type.ToString() != BecameTypes[i]) continue; // changed since: it stays
                if (!(UtilityCatalog.Line(WasTypes[i]) is LineType was)) continue;
                if (!groups.TryGetValue(was.Id, out List<Entity> group))
                {
                    groups[was.Id] = group = new List<Entity>();
                    order.Add(was.Id);
                }

                if (group.Contains(line)) continue;
                group.Add(line);
                if (Free) continue;
                LineType became = UtilityCatalog.Line(BecameTypes[i]);
                long back = math.min(math.max(0L, UtilityPaid[i]), UtilityLineChange.CostCents(em, line, became));
                refund += back;
                if (became != null && IsWater(became.Layer)) water += back;
            }

            foreach (string id in order)
            {
                UtilityLineChange.ApplyAll(em, groups[id], UtilityCatalog.Line(id));
                Undone += groups[id].Count;
            }

            RefundUtilities(refund, water);
        }

        void UndoSections(EntityManager em)
        {
            long utilities = 0, waterworks = 0;
            bool lines = false;
            for (int i = 0; i < Points.Length; i++)
            {
                if (WasSections[i] == null || BecameSections[i] == null) continue;
                Entity segment = RoadNetworkEditor.FindSegment(em, Points[i], RoadSpec.SnapRadius, out _);
                if (segment == Entity.Null) continue;
                CrossSection now = SegmentCrossSection.Read(em, segment);
                if (!SameBuilt(now, BecameSections[i])) continue; // changed since: it stays
                float length = em.GetComponentData<RoadSegment>(segment).Length;
                long road = Free ? 0 : math.min(math.max(0L, RoadPaid[i]), RoadCosts.Upgrade(WasSections[i], now, length).Total + RoadNetworkEditor.WiderDeckCents(em, segment, WasSections[i], now)); // #1765: its bridge's wider deck too
                long allLines = AddedLinesCents(em, segment, WasSections[i], now, out long added);
                long utility = Free ? 0 : math.min(math.max(0L, UtilityPaid[i]), allLines);
                long lineWater = utility > 0 ? EconomyMath.MulDiv(utility, added, allLines) : 0;
                if (Simulation.Transport.TransportEditor.StopSectionRefusal(em, segment, WasSections[i]) is string stop)
                {
                    Reason ??= stop; // a street stop drawn since needs what the edit made (#1401)
                    continue;
                }

                bool widened = WasSections[i].HalfWidth < now.HalfWidth - 0.005f && BridgeOperations.IsBridged(em, segment);   // #1765
                RoadWorks works = widened && em.HasComponent<RoadWorks>(segment) ? em.GetComponentData<RoadWorks>(segment) : default;

                // Dangerous goods built since keep their distance to the wider road it was (#1363).
                bool set;
                Simulation.Freight.FreightZones.PuttingBack = true;
                try
                {
                    string zone = Simulation.Freight.FreightZones.WideningRefusal(em, segment, WasSections[i]) ?? RoadNetworkEditor.AirportWideningRefusal(em, segment, WasSections[i]) ??   // #1703
                                  RoadNetworkEditor.AsItStood(() => RoadNetworkEditor.BridgeSectionRefusal(em, segment, WasSections[i]));   // #1765
                    Reason ??= zone;
                    set = zone == null && RoadNetworkEditor.AsItStood(() => RoadNetworkEditor.SetCrossSection(em, segment, WasSections[i], Context, out _));   // on the slope it had (#1763)
                }
                finally
                {
                    Simulation.Freight.FreightZones.PuttingBack = false;
                }

                if (!set)
                {
                    // What a tunnel refuses is said, not skipped in silence (#1758).
                    Reason ??= Simulation.Underground.TunnelOperationsSystem.PlanLanes(em, segment, now, WasSections[i], Context).Problem;
                    continue;
                }

                if (widened)
                {
                    // #1765: the wider deck is as if it had never been built, and its works end, with the undo's own.
                    BridgeOperations.ForgetWidening(segment, now.HalfWidth * 2f);
                    if (works.Days > 0 && RoadWorksSystem.UndoWidening(em, segment, works, BuiltMs)) RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(segment).Start);
                }

                Undone++;
                lines |= !SameModules(WasSections[i], now);
                if (road > 0)
                {
                    long before = RoadCharges.PaidCents(em, segment);
                    if (before >= 0) RoadCharges.RecordPaid(em, segment, math.max(0L, before - road));
                    RoadCharges.Pay(RoadCosts.OwnerOf(now), -road, now);
                    RefundCents += road;
                }

                utilities += utility;
                waterworks += lineWater;
            }

            if (lines)
            {
                // The utility networks solve again with the lines under the roads as they were.
                Entity networks = UtilityEditor.GetOrCreateNetworks(em);
                UtilityNetworks n = em.GetComponentData<UtilityNetworks>(networks);
                n.Version++;
                em.SetComponentData(networks, n);
            }

            RefundUtilities(utilities, waterworks);
        }

        static bool IsWater(UtilityLayer layer) => System.Array.IndexOf(ProjectTags.ForUtility(layer), ProjectTags.Water) >= 0;

        // Of which waterCents for water and sewerage, which grants count apart (#1786).
        void RefundUtilities(long cents, long waterCents)
        {
            if (cents <= 0) return;
            GameSession.UtilitySpent -= cents / 100.0;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            budget?.Refund("refund:utilities", waterCents, ProjectTags.ForUtility(UtilityLayer.WaterDistribution));
            budget?.Refund("refund:utilities", cents - waterCents, ProjectTags.Utilities);
            RefundCents += cents;
        }

        /// <summary>What laying the lines <paramref name="now"/> has and <paramref name="was"/> had not cost along the segment, cents, and how much of it is for water and sewerage.</summary>
        static long AddedLinesCents(EntityManager em, Entity segment, CrossSection was, CrossSection now, out long waterCents)
        {
            waterCents = 0;
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            long cents = 0;
            foreach (UndergroundModule m in now.Modules)
            {
                if (was.Modules.Exists(o => o.Kind == m.Kind && o.Rating == m.Rating)) continue;
                LineType type = UtilityCatalog.ForModule(m.Kind, m.Rating);
                long line = UtilityEditor.LineCostCents(type, road.Curve, road.Length);
                cents += line;
                if (type != null && IsWater(type.Layer)) waterCents += line;
            }

            return cents;
        }

        /// <summary>Whether a stretch is still as the edit left it: its strips, wires, lines under it, noise walls and preset.</summary>
        internal static bool SameBuilt(CrossSection a, CrossSection b) =>
            LaneDraft.Same(a, b) && a.NoiseWalls == b.NoiseWalls && a.Lamps == b.Lamps && a.Id == b.Id;

        static bool SameModules(CrossSection a, CrossSection b)
        {
            if (a.Modules.Count != b.Modules.Count) return false;
            for (int i = 0; i < a.Modules.Count; i++)
            {
                if (!a.Modules[i].Equals(b.Modules[i])) return false;
            }

            return true;
        }
    }
}
