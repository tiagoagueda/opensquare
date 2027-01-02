using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Puts a copy or a saved blueprint down in one go (issue #688; the maintainer's choice of
    /// 15 December 2026): its roads first, so lines and buildings find them, then its utility
    /// lines, utility facilities and service buildings, then its props, each the ordinary
    /// command a tool sends, applied in order in one tick. Each is priced, refused or put to
    /// a vote as by its own tool; one refused is skipped and counted, and the first reason is
    /// said by the pointer (<see cref="Reason"/>). The issuer needs every permission the parts
    /// need, for the whole municipality (<see cref="PermissionsIn"/>). What was built is undone
    /// as one (<see cref="BlueprintUndo"/>, <see cref="UndoBlueprintCommand"/>).
    /// </summary>
    public sealed class PasteBlueprintCommand : ISimCommand, IValidatedCommand, IMultiGovernedCommand, IIssuedCommand
    {
        /// <summary>The most roads, lines, facilities and service buildings one paste holds (as a copy).</summary>
        public const int MaxPieces = PlacedGroup.MaxPieces;

        /// <summary>The most kinds of prop (one place command each) one paste holds.</summary>
        public const int MaxPropBatches = 256;

        public readonly BuildRoadCommand[] Roads;
        public readonly BuildUtilityLineCommand[] Lines;
        public readonly PlaceUtilityFacilityCommand[] Facilities;
        public readonly PlaceServiceBuildingCommand[] Services;
        public readonly PlaceAssetsCommand[] Props;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Pieces built (a road counts once, a prop each), or sent to a vote.</summary>
        public int Built { get; private set; }

        /// <summary>Pieces refused: in the way, not allowed, not affordable, or unknown to this game.</summary>
        public int Skipped { get; private set; }

        /// <summary>What was refused and the first reason, translated; null when everything was built.</summary>
        public string Reason { get; private set; }

        /// <summary>The parts that built something, in the order they applied, for the undo (never sent).</summary>
        public IReadOnlyList<ISimCommand> Done { get; private set; } = System.Array.Empty<ISimCommand>();

        public PasteBlueprintCommand(BuildRoadCommand[] roads, BuildUtilityLineCommand[] lines, PlaceUtilityFacilityCommand[] facilities,
            PlaceServiceBuildingCommand[] services, PlaceAssetsCommand[] props)
        {
            Roads = roads ?? System.Array.Empty<BuildRoadCommand>();
            Lines = lines ?? System.Array.Empty<BuildUtilityLineCommand>();
            Facilities = facilities ?? System.Array.Empty<PlaceUtilityFacilityCommand>();
            Services = services ?? System.Array.Empty<PlaceServiceBuildingCommand>();
            Props = props ?? System.Array.Empty<PlaceAssetsCommand>();
        }

        /// <summary>The limits a peer's copy must keep to (issue #500): the counts, no missing part, and each part's own.</summary>
        public string Validate()
        {
            if (Roads == null || Lines == null || Facilities == null || Services == null || Props == null) return "a list of parts is missing";
            int pieces = Roads.Length + Lines.Length + Facilities.Length + Services.Length;
            if (pieces > MaxPieces) return $"{pieces} roads, lines and buildings is more than {MaxPieces}";
            if (Props.Length > MaxPropBatches) return $"{Props.Length} kinds of prop is more than {MaxPropBatches}";
            int copies = 0;
            foreach (ISimCommand part in Parts())
            {
                if (part == null) return "a part is missing";
                if (CommandLimits.Problem(part) is string problem) return $"{part.GetType().Name}: {problem}";
                if (part is PlaceAssetsCommand props) copies += props.Positions?.Length ?? 0;
            }

            return copies > PlacedGroup.MaxItems ? $"{copies} props is more than {PlacedGroup.MaxItems}" : null;
        }

        /// <summary>Every part, in the order they apply: roads, lines, facilities, service buildings, props.</summary>
        public IEnumerable<ISimCommand> Parts()
        {
            foreach (BuildRoadCommand c in Roads) yield return c;
            foreach (BuildUtilityLineCommand c in Lines) yield return c;
            foreach (PlaceUtilityFacilityCommand c in Facilities) yield return c;
            foreach (PlaceServiceBuildingCommand c in Services) yield return c;
            foreach (PlaceAssetsCommand c in Props) yield return c;
        }

        /// <summary>Every permission any part needs, once each.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string>();
            foreach (ISimCommand part in Parts())
            {
                if (part == null) continue;
                foreach (string p in CommandPermissions.AllFor(part, em))
                {
                    if (seen.Add(p)) yield return p;
                }
            }
        }

        /// <summary>Where the parts build, for the municipalities' check (<see cref="LandPlaces"/>).</summary>
        public IEnumerable<float2> Places()
        {
            foreach (BuildRoadCommand r in Roads)
            {
                IEnumerable<float2> on = r == null ? null : LandPlaces.Of(r);
                if (on == null) continue;
                foreach (float2 p in on) yield return p;
            }

            foreach (BuildUtilityLineCommand l in Lines)
            {
                if (l == null) continue;
                yield return l.From.xz;
                yield return l.To.xz;
            }

            foreach (PlaceUtilityFacilityCommand f in Facilities)
            {
                if (f != null) yield return f.Position.xz;
            }

            foreach (PlaceServiceBuildingCommand s in Services)
            {
                if (s != null) yield return s.Position;
            }

            foreach (PlaceAssetsCommand a in Props)
            {
                if (a?.Positions == null) continue;
                foreach (float2 p in a.Positions) yield return p;
            }
        }

        // What the parts applied so far did, while the paste applies.
        [Net.NotSent] List<ISimCommand> m_Done = new List<ISimCommand>();
        [Net.NotSent] string m_First;

        /// <summary>Whether a part was refused because the city cannot pay for it (a preset is then not put down at all, #1595; never sent).</summary>
        [Net.NotSent] public bool ShortOfMoney { get; private set; }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            ApplyRoads(entityManager, tick);
            ApplyRest(entityManager, tick);
        }

        /// <summary>The first half of <see cref="Apply"/>: the roads and tracks. A preset checks its platforms against them before the rest (#1595).</summary>
        internal void ApplyRoads(EntityManager entityManager, ulong tick)
        {
            m_Done = new List<ISimCommand>();
            m_First = null;
            Built = Skipped = 0;
            ShortOfMoney = false;
            Reason = null;
            Done = m_Done;
            NeedsPermit = FellingRefusal(entityManager);
            if (NeedsPermit != null)
            {
                foreach (ISimCommand part in Parts()) Skipped += Pieces(part);
                m_First = Reason = NeedsPermit;
                return;
            }

            foreach (ISimCommand part in Parts())
            {
                if (part is BuildRoadCommand) ApplyPart(entityManager, tick, part);
            }
        }

        /// <summary>
        /// Why none of it may be built: the roads, tracks and utility facilities of a paste are one work, so the wood they fell
        /// counts together against the hectare that needs the state's permit (issue #1823). Marked for translation; null when it may (never sent).
        /// </summary>
        [Net.NotSent] public string NeedsPermit { get; private set; }

        /// <summary>What a preset fells besides its pieces, counted with them: it is one work too. Set before it applies (never sent).</summary>
        [Net.NotSent] internal IReadOnlyList<Core.Forestry.ForestStands.Felling> WoodBesides { get; set; }

        /// <summary>The same before it is sent, for the tool: marked for translation, null when <paramref name="issuer"/> may build it.</summary>
        public string PermitRefusal(EntityManager em, int issuer) => FellingPermit.Refusal(issuer, WoodOf(em));

        string FellingRefusal(EntityManager em) => FellingPermit.Refuse(Issuer, WoodOf(em));

        Core.Forestry.ForestStands.Felling[] WoodOf(EntityManager em)
        {
            var wood = new List<Core.Forestry.ForestStands.Felling>(WoodBesides ?? System.Array.Empty<Core.Forestry.ForestStands.Felling>());
            foreach (BuildRoadCommand r in Roads)
            {
                if (r == null || CommandLimits.Problem(r) != null || r.Context == Core.Terrain.TerraformContext.ScenarioEditor) continue;
                Core.Roads.Lanes.CrossSection section = r.Section ?? Simulation.Roads.RoadNetworkEditor.DefaultCrossSection();
                if (Core.Roads.RoadCosts.OwnerOf(section) != Core.Transport.TransportOwner.Municipal) continue; // the state's need none, as one by one
                wood.Add(Simulation.Roads.RoadNetworkEditor.Plan(em, r.Curve, section, r.Vertical, r.Context, r.Dig, r.Layout, r.Shape).Wood);
            }

            foreach (PlaceUtilityFacilityCommand f in Facilities)
            {
                Core.Utilities.FacilityType type = f == null ? null : Core.Utilities.UtilityCatalog.Facility(f.Type);
                if (type == null || f.Editor || PlaceUtilityFacilityCommand.StateWork(f.AsState, f.Editor, type)) continue;
                Core.Forestry.ForestStands.Felling on = Simulation.Zoning.WoodlandWorks.OfUtility(type, f.Position.xz, f.Yaw);
                if (PlaceUtilityFacilityCommand.WoodCost(em, type, on) > 0) wood.Add(on); // a concessionaire fells its own
            }

            return wood.ToArray();
        }

        /// <summary>The second half of <see cref="Apply"/>: lines, buildings and props, and what the paste says.</summary>
        internal void ApplyRest(EntityManager entityManager, ulong tick)
        {
            if (NeedsPermit != null) return;
            foreach (ISimCommand part in Parts())
            {
                if (part != null && !(part is BuildRoadCommand)) ApplyPart(entityManager, tick, part);
            }

            if (Skipped > 0)
            {
                // TRANSLATORS: A message after a blueprint is put down (#688). {0} is the count of pieces left out
                string pieces = Translations.N(Skipped, "{0} piece of the blueprint was not built", "{0} pieces of the blueprint were not built", Skipped);
                Reason = string.IsNullOrEmpty(m_First) ? pieces : pieces + ": " + Translations.T(m_First);
            }
        }

        /// <summary>Forgets what was built, once the caller has taken it back (#1595), so no undo is offered for it.</summary>
        internal void TakenBack()
        {
            Built = 0;
            Done = System.Array.Empty<ISimCommand>();
        }

        void ApplyPart(EntityManager entityManager, ulong tick, ISimCommand part)
        {
            if (part is IIssuedCommand issued) issued.Issuer = Issuer;
            if (part is BuildRoadCommand whole) whole.KeepWhole = true;   // #1345: its platforms and buildings were placed on it as drawn
            if (CommandLimits.Problem(part) is string problem)
            {
                Skipped += Pieces(part);
                m_First ??= problem;
                return;
            }

            try
            {
                part.Apply(entityManager, tick);
            }
            catch (System.Exception e)
            {
                // As a command alone would be (issue #500): logged and passed over, the same on every machine.
                UnityEngine.Debug.LogException(e);
                Skipped += Pieces(part);
                return;
            }

            (int made, int refused) = Outcome(part);
            Built += made;
            Skipped += refused;
            if (made > 0) m_Done.Add(part);
            if (refused == 0) return;
            string why = CommandRefusalText.Of(part);
            m_First ??= why;
            ShortOfMoney |= Core.Economy.WaysOut.IsMoneyRefusal(why);
        }

        /// <summary>How many pieces a part stands for: a prop each, the rest one.</summary>
        static int Pieces(ISimCommand part) => part is PlaceAssetsCommand props ? props.Positions?.Length ?? 0 : 1;

        /// <summary>What a part that applied built (or sent to a vote) and what it refused.</summary>
        static (int built, int refused) Outcome(ISimCommand part)
        {
            switch (part)
            {
                case BuildRoadCommand road:
                    return road.SegmentsCreated > 0 ? (1, 0) : (0, 1);
                case BuildUtilityLineCommand line:
                    return line.Built != Entity.Null ? (1, 0) : (0, 1);
                case PlaceUtilityFacilityCommand facility:
                    return facility.Placed != Entity.Null || facility.Proposed ? (1, 0) : (0, 1);
                case PlaceServiceBuildingCommand service:
                    return service.Placed > 0 || service.Proposed ? (1, 0) : (0, 1);
                case PlaceAssetsCommand props:
                    // Placed is negative when the whole batch was refused (an unknown asset, one not offered...): none placed.
                    int all = props.Positions?.Length ?? 0, placed = math.max(0, props.Placed);
                    return (placed, math.max(0, all - placed));
                default:
                    return (0, 0);
            }
        }
    }

    /// <summary>
    /// Takes back what one paste built (issue #688): the undo of each part that built
    /// something (<see cref="UndoBuildCommand"/>), newest first, each checked as it would be
    /// alone (a service building's only with its sender's proof, <see cref="UndoLedger"/>).
    /// </summary>
    public sealed class UndoBlueprintCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IIssuedCommand
    {
        /// <summary>The most parts: every piece of a paste and a place command per kind of prop.</summary>
        public const int MaxParts = PasteBlueprintCommand.MaxPieces + PasteBlueprintCommand.MaxPropBatches;

        /// <summary>The undo of each part, in the order the parts applied.</summary>
        public readonly UndoBuildCommand[] Parts;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Pieces taken back.</summary>
        public int Undone { get; private set; }

        /// <summary>What came back to the city, cents.</summary>
        public long RefundCents { get; private set; }

        /// <summary>Why nothing was undone, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public UndoBlueprintCommand(UndoBuildCommand[] parts) => Parts = parts ?? System.Array.Empty<UndoBuildCommand>();

        public string Validate()
        {
            if (Parts == null) return "Parts is missing";
            if (Parts.Length > MaxParts) return $"{Parts.Length} parts is more than {MaxParts}";
            foreach (UndoBuildCommand part in Parts)
            {
                if (part == null) return "a part is missing";
                if (part.Validate() is string problem) return problem;
            }

            return null;
        }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string>();
            foreach (UndoBuildCommand part in Parts)
            {
                if (part == null) continue;
                foreach (string p in part.PermissionsIn(em))
                {
                    if (p != null && seen.Add(p)) yield return p;
                }
            }
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            int undone = 0;
            long refund = 0;
            string first = null, refused = null;
            UndoBuildCommand named = System.Array.Find(Parts, p => p != null);
            if (named == null)
            {
                Undone = 0;
                RefundCents = 0;
                Answer = UndoAnswer.Gone;
                Reason = Translations.Mark("Nothing of the blueprint is left to undo.");
                return;
            }

            // One command built it all, so its wood comes back at once (#1823).
            long wood = Simulation.Zoning.WoodlandWorks.TakeBack(entityManager, Issuer, named.Felling, () =>
            {
                for (int i = Parts.Length - 1; i >= 0; i--)
                {
                    UndoBuildCommand part = Parts[i];
                    if (part == null) continue;
                    part.Issuer = Issuer;
                    part.Apply(entityManager, tick);
                    undone += part.Undone;
                    refund += part.RefundCents;
                    first ??= part.Reason;
                    if (part.Answer == UndoAnswer.Refused) refused ??= part.Reason;
                }
            }, () => undone > 0);
            refund += wood;

            Undone = undone;
            RefundCents = refund;
            Reason = undone == 0 ? refused ?? first ?? Translations.Mark("Nothing of the blueprint is left to undo.") : null;
            Answer = undone > 0 ? UndoAnswer.Applied : refused != null ? UndoAnswer.Refused : UndoAnswer.Gone;
        }
    }

    /// <summary>The undo of a paste (issue #688), registered with <see cref="BuildUndo"/>: one entry for everything it built.</summary>
    public static class BlueprintUndo
    {
        /// <summary>The undo of <paramref name="command"/> when it is a paste that built something; null otherwise.</summary>
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            if (!(command is PasteBlueprintCommand paste) || paste.Done == null || paste.Done.Count == 0) return null;
            var parts = new List<UndoBuildCommand>();
            int count = 0;
            long cost = 0;
            foreach (ISimCommand done in paste.Done)
            {
                UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(done, builtMs, builtTick, now);
                if (entry == null) continue;
                parts.Add(entry.Inverse);
                count += entry.Count;
                cost += entry.CostCents;
            }

            return parts.Count == 0 ? null : new UndoEntry<ISimCommand>(UndoKind.Blueprint, count, now, cost, new UndoBlueprintCommand(parts.ToArray()));
        }
    }
}
