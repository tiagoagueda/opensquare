using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Rebuilds the roads (or tracks) named as one preset, "Replace in an area"
    /// (issue #692; docs/ROADS.md). The points name the very roads the player
    /// saw lit, so nothing depends on how a machine sorts them into rows. Each
    /// is rebuilt as by the upgrade tool (<see cref="SetCrossSectionCommand"/>:
    /// its price, earthworks, works and rules), keeping what is the place's
    /// (<see cref="AreaReplace.Keeping"/>). The city's whole bill is checked
    /// first: it pays for all of them or for none. A road of another network,
    /// or one refused, stays as it is and <see cref="Reason"/> tells the first
    /// refusal. Undone within the undo minute (<see cref="NetworkEditUndo"/>).
    /// </summary>
    public sealed class ReplaceRoadsCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand, IIssuedCommand, IValidatedCommand
    {
        public readonly float3[] Points;

        /// <summary>What they become: a preset laid out for the game's traffic sides.</summary>
        public readonly CrossSection To;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Roads rebuilt.</summary>
        public int Changed { get; private set; }

        /// <summary>Roads left as they were because they were refused.</summary>
        public int Skipped { get; private set; }

        /// <summary>What rebuilding them cost their owners (paving and supplements), cents.</summary>
        public long CostCents { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What it rebuilt, road by road, for its undo (<see cref="NetworkEditUndo"/>).</summary>
        [Net.NotSent] public List<SectionEdit> Edits { get; private set; } = new List<SectionEdit>();

        public ReplaceRoadsCommand(float3[] points, CrossSection to) : this(points, to, GameSession.TerraformContext)
        {
        }

        public ReplaceRoadsCommand(float3[] points, CrossSection to, TerraformContext context)
        {
            Points = points ?? Array.Empty<float3>();
            To = to?.Clone();
            Context = context;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Given("To", To),
            CommandLimits.Count("Points", Points, AreaSelection.MaxItems, nullable: false));

        public string PermissionIn(EntityManager em)
        {
            foreach (string permission in PermissionsIn(em)) return permission;
            return Permissions.RoadsBuild;
        }

        /// <summary>Each road's own permission, and the new type's: the state's roads, and roads that become the state's, need the state's.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new List<string>();
            // Indexed: up to 500 points would each read every road of the city otherwise.
            RoadNetworkEditor.WithSpatialIndex(em, () =>
            {
                foreach (float3 p in Points ?? Array.Empty<float3>())
                {
                    string permission = PermissionAt(em, p, To);
                    if (!seen.Contains(permission)) seen.Add(permission);
                }

                return true;
            });

            if (seen.Count == 0) seen.Add(Permissions.RoadsBuild);
            return seen;
        }

        /// <summary>The permission replacing the road at a point with <paramref name="to"/> needs.</summary>
        public static string PermissionAt(EntityManager em, float3 point, CrossSection to) =>
            RoadCharges.PermissionAt(em, point, RoadSpec.SnapRadius, Permissions.RoadsBuild, to);

        /// <summary>
        /// What the city would pay for replacing the road at a point, earthworks and structures included, cents; 0 when it is that already or not the city's.
        /// With <paramref name="tunnels"/>, as one of the roads replaced together, in their order: pieces of one tunnel that
        /// must be made wider pay the set-up of its works once, as the command charges it (#1758).
        /// </summary>
        public static long BillCents(EntityManager em, Entity segment, CrossSection old, CrossSection to, TerraformContext context, RoadBills.TunnelRebuild tunnels = null)
        {
            CrossSection next = AreaReplace.Keeping(old, RoadNetworkEditor.ForSegment(em, segment, to));   // #1729: as this road's traffic keeps to its side
            return UndoNetworkEditCommand.SameBuilt(old, next) ? 0 : RoadBills.PieceCents(em, segment, next, context, asState: false, closeRoad: false, tunnels);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Edits = new List<SectionEdit>();
            if (Validate() != null) return;
            RoadNetworkEditor.WithSpatialIndex(entityManager, () =>
            {
                Rebuild(entityManager, tick);
                return true;
            });
        }

        void Rebuild(EntityManager em, ulong tick)
        {
            var chosen = new List<(float3 point, CrossSection was, CrossSection next)>();
            var seen = new HashSet<Entity>();
            var tunnels = new RoadBills.TunnelRebuild();   // the set-up of a tunnel's works is charged once in each tunnel (#1758)
            long bill = 0;
            foreach (float3 p in Points)
            {
                Entity segment = RoadNetworkEditor.FindSegment(em, p, RoadSpec.SnapRadius, out _);
                if (segment == Entity.Null)
                {
                    Refuse(Translations.Mark("There is no road there."));
                    continue;
                }

                if (!seen.Add(segment)) continue;
                CrossSection was = SegmentCrossSection.Read(em, segment);
                if (!AreaReplace.MayBecome(was, edited: true, To) || RoadNetworkEditor.IsLandmarkDeck(em, segment))
                {
                    Refuse(Translations.Mark("That cannot take the place of what is there."));
                    continue;
                }

                CrossSection next = AreaReplace.Keeping(was, RoadNetworkEditor.ForSegment(em, segment, To));   // #1729
                if (UndoNetworkEditCommand.SameBuilt(was, next)) continue; // it is that already
                chosen.Add((p, was, next));
                bill += RoadBills.PieceCents(em, segment, next, Context, asState: false, closeRoad: false, tunnels);
            }

            if (chosen.Count > 0 && !RoadCharges.CanAfford(RoadCosts.OwnerOf(To), bill))
            {
                Skipped += chosen.Count;
                Reason = RoadCharges.Refuse(em, Issuer, Translations.Mark("The city cannot afford to replace all of these roads."));
                return;
            }

            // One work: the wood all of them fell counts together for the state's permit (#1823).
            var works = new List<SetCrossSectionCommand>();
            foreach ((float3 p, CrossSection was, CrossSection next) in chosen) works.Add(new SetCrossSectionCommand(p, next, Context) { Issuer = Issuer });
            if (FellingPermit.Refuse(Issuer, RebuildStreetCommand.WoodOf(em, works)) is string permit)
            {
                Skipped += chosen.Count;
                Reason = permit;
                return;
            }

            for (int i = 0; i < chosen.Count; i++)
            {
                (float3 p, CrossSection was, CrossSection _) = chosen[i];
                SetCrossSectionCommand rebuild = works[i];
                rebuild.Apply(em, tick);
                if (!rebuild.Applied)
                {
                    Refuse(rebuild.Reason);
                    continue;
                }

                Changed++;
                CostCents += rebuild.CostCents;
                Entity after = RoadNetworkEditor.FindSegment(em, p, RoadSpec.SnapRadius, out _);
                Edits.Add(new SectionEdit(p, was, after != Entity.Null ? SegmentCrossSection.Read(em, after) : rebuild.Section, rebuild.CostCents, 0));
            }

            if (Changed == 0) Reason ??= Translations.Mark("It has that already.");
        }

        void Refuse(string reason)
        {
            Skipped++;
            Reason ??= reason;
        }
    }

    /// <summary>
    /// Puts one placed asset in the place of others of its kind, "Replace in an
    /// area" (issue #692): a tree for a tree, a prop for a prop
    /// (<see cref="AreaReplace.MayBecome(AssetDefinition, AssetDefinition)"/>).
    /// Free, as placing them by hand. Each keeps its place, heading and size;
    /// where the new one may not stand (<see cref="PropSiting"/>, or under a
    /// bridge) the old one stays, counted in <see cref="Skipped"/> with the
    /// first <see cref="Reason"/>. One gone or changed meanwhile is left out.
    /// </summary>
    public sealed class ReplacePlacedAssetsCommand : ISimCommand, IGovernedCommand, IPlacedCommand, IValidatedCommand
    {
        /// <summary>The placed assets, by <see cref="PlacedAsset.Id"/>.</summary>
        public readonly int[] Ids;

        /// <summary>What they are and what they become, by full id.</summary>
        public readonly string FromId, ToId;

        /// <summary>Those changed, by id, for the undo.</summary>
        [Net.NotSent] public int[] SwappedIds { get; private set; } = Array.Empty<int>();

        /// <summary>Those left as they were because the new one may not stand there.</summary>
        public int Skipped { get; private set; }

        public string Reason { get; private set; }

        public ReplacePlacedAssetsCommand(int[] ids, string fromId, string toId)
        {
            Ids = ids ?? Array.Empty<int>();
            FromId = fromId;
            ToId = toId;
        }

        public string Permission => Permissions.PropsPlace;

        public string Validate() => CommandLimits.First(
            CommandLimits.Given("FromId", FromId), CommandLimits.Given("ToId", ToId),
            CommandLimits.Count("Ids", Ids, AreaSelection.MaxItems, nullable: false));

        /// <summary>Where each stands: a territorial office replaces them only inside its district (issue #327).</summary>
        public IEnumerable<float2> PlacesIn(EntityManager em) => PlacedPlaces.Of(em, Ids);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            SwappedIds = Array.Empty<int>();
            if (Validate() != null) return;
            CatalogAsset from = AssetCatalog.Current.Find(FromId), to = AssetCatalog.Current.Find(ToId);
            if (from == null || to == null || !AreaReplace.MayBecome(from.Definition, to.Definition) || !PlaceAssetsCommand.CanPlace(to.Definition))
            {
                Reason = Translations.Mark("That cannot take the place of what is there.");
                return;
            }

            if (!PlaceAssetsCommand.OfferedNow(entityManager, to))
            {
                Reason = Translations.Mark("That is not to be had at this date.");
                return;
            }

            var wanted = new HashSet<int>(Ids);
            // A unit of a landmark placed as one blueprint is not changed alone (#1623): left out, as one gone meanwhile.
            HashSet<int> units = PlacedBlueprints.UnitIds(entityManager);
            var standing = new List<PlacedAsset>();
            foreach (PlacedAsset a in PlacedAssets.All(entityManager))
            {
                if (wanted.Contains(a.Id) && !units.Contains(a.Id) && AssetCatalog.Current.Find(a.AssetKey)?.FullId == from.FullId) standing.Add(a);
            }

            if (standing.Count == 0)
            {
                Reason = Translations.Mark("There is nothing of it left to replace.");
                return;
            }

            var positions = new float2[standing.Count];
            var yaws = new float[standing.Count];
            for (int i = 0; i < standing.Count; i++)
            {
                positions[i] = standing[i].Position;
                yaws[i] = standing[i].Yaw;
            }

            string[] blocked = PropSiting.Refusals(entityManager, to.Definition, positions, yaws);
            var swap = new List<int>();
            for (int i = 0; i < standing.Count; i++)
            {
                string refused = blocked?[i] ?? PlaceAssetsCommand.UnderStructure(entityManager, to.Definition, positions[i], yaws[i], standing[i].MapFrame);
                if (refused != null)
                {
                    Skipped++;
                    Reason ??= refused;
                    continue;
                }

                swap.Add(standing[i].Id);
            }

            PlacedAssets.Swap(entityManager, swap, to.Key);
            SwappedIds = swap.ToArray();
        }
    }

    /// <summary>Where placed assets stand, for the commands that name them by id.</summary>
    static class PlacedPlaces
    {
        public static List<float2> Of(EntityManager em, int[] ids)
        {
            var wanted = new HashSet<int>(ids ?? Array.Empty<int>());
            var places = new List<float2>();
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (wanted.Contains(a.Id)) places.Add(a.Position);
            }

            return places;
        }
    }

    /// <summary>
    /// The undos of "Replace in an area" (issue #692) that are not a road's:
    /// the trees and props get their old asset back, the woodland its old kind.
    /// <see cref="BuildUndo"/> keeps them for the undo minute; the roads' is
    /// <see cref="NetworkEditUndo"/>'s. Woodland the state swapped for the city
    /// is the state's doing and is not undone.
    /// </summary>
    public static class AreaReplaceUndo
    {
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            switch (command)
            {
                case ReplacePlacedAssetsCommand assets when assets.SwappedIds != null && assets.SwappedIds.Length > 0:
                    return new UndoEntry<ISimCommand>(UndoKind.AreaReplace, assets.SwappedIds.Length, now, 0,
                        new UndoReplacedAssetsCommand(builtTick, assets.SwappedIds, assets.FromId, assets.ToId));
                case SwapWoodlandCommand woods when woods.Stands != null && woods.Stands.Length > 0:
                    return new UndoEntry<ISimCommand>(UndoKind.AreaReplace, woods.Stands.Length, now, 0,
                        new UndoWoodlandSwapCommand(builtTick, woods.Stands, AreaReplace.Other(woods.To)));
                default:
                    return null;
            }
        }
    }

    /// <summary>
    /// Gives trees and props replaced over an area their old asset back (issue
    /// #692), within the undo minute and only to the player who replaced them
    /// (<see cref="UndoLedger"/>). One removed or changed again since is left.
    /// </summary>
    public sealed class UndoReplacedAssetsCommand : IUndoCommand, IGovernedCommand, IPlacedCommand, IValidatedCommand, IIssuedCommand
    {
        public readonly ulong BuiltTick;
        public readonly int[] Ids;

        /// <summary>What they were and what they became, by full id.</summary>
        public readonly string WasId, BecameId;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Those put back.</summary>
        public int Undone { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public UndoReplacedAssetsCommand(ulong builtTick, int[] ids, string wasId, string becameId)
        {
            BuiltTick = builtTick;
            Ids = ids ?? Array.Empty<int>();
            WasId = wasId;
            BecameId = becameId;
        }

        public string Permission => Permissions.PropsPlace;

        public string Validate() => CommandLimits.First(
            CommandLimits.Given("WasId", WasId), CommandLimits.Given("BecameId", BecameId),
            CommandLimits.Count("Ids", Ids, AreaSelection.MaxItems, nullable: false));

        public IEnumerable<float2> PlacesIn(EntityManager em) => PlacedPlaces.Of(em, Ids);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            if (Validate() != null) return;
            if (!UndoLedger.Holds(entityManager, Issuer, tick, this, out UndoProof proof))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            CatalogAsset was = AssetCatalog.Current.Find(WasId), became = AssetCatalog.Current.Find(BecameId);
            if (was != null && became != null)
            {
                var wanted = new HashSet<int>(Ids);
                var back = new List<int>();
                foreach (PlacedAsset a in PlacedAssets.All(entityManager))
                {
                    if (wanted.Contains(a.Id) && AssetCatalog.Current.Find(a.AssetKey)?.FullId == became.FullId) back.Add(a.Id);
                }

                Undone = PlacedAssets.Swap(entityManager, back, was.Key);
            }

            if (Undone > 0)
            {
                Answer = UndoAnswer.Applied;
                UndoLedger.Use(entityManager, proof);
            }
            else
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
            }
        }
    }
}
