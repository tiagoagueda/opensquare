using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A transit operator's own terminal or tunnel (issue #1414, <see cref="InfrastructureOwners"/>): on a
    /// <see cref="TransportFacility"/>, or on each road segment of a railway tunnel. Without it, the
    /// thing is whoever's the rules say, as always (the town's, or the state's railway).
    /// </summary>
    public struct InfrastructureOwner : IComponentData
    {
        /// <summary><see cref="TransitOperator.Id"/>, as <see cref="BusLine.Operator"/>; never empty on the component.</summary>
        public FixedString32Bytes Operator;
    }

    /// <summary>
    /// Terminals and railway tunnels that belong to a transit operator's company (issue #1414,
    /// docs/TRANSIT.md "Private railway companies"): whose each is, what it costs the company a month, and
    /// what becomes of them when it goes insolvent. The owner key is the operator's
    /// (<see cref="Owners.TransitOperator"/>), so the organisation that owns the operator's lines and
    /// fleet owns these too. While nothing is owned, everything works as without this.
    /// </summary>
    public static class InfrastructureOwners
    {
        /// <summary>The longest operator id an <see cref="InfrastructureOwner"/> holds, in characters (plain ones: <see cref="Owners.IsWellFormed"/>).</summary>
        public const int MaxIdLength = 29;

        /// <summary>The transit operator that owns a facility or road segment, or null (whoever the rules say).</summary>
        public static string OwnerOf(EntityManager em, Entity thing) =>
            thing != Entity.Null && em.Exists(thing) && em.HasComponent<InfrastructureOwner>(thing) ? em.GetComponentData<InfrastructureOwner>(thing).Operator.ToString() : null;

        /// <summary>The transit operator that owns the first of these a company owns (a tunnel's pieces), or null.</summary>
        public static string OwnerOf(EntityManager em, IReadOnlyList<Entity> things)
        {
            foreach (Entity e in things)
            {
                if (OwnerOf(em, e) is string id) return id;
            }

            return null;
        }

        /// <summary>The company that owns a facility or road segment, or null.</summary>
        public static OrganisationDefinition CompanyOf(EntityManager em, Entity thing) => CompanyBooks.OfOperator(OwnerOf(em, thing));

        /// <summary>The facilities a company may own: car-shuttle terminals. Another kind of terminal is added here.</summary>
        public static bool CanBeOwned(TransportFacilityType type) => type != null && type.IsShuttleTerminal;

        /// <summary>The tunnels a company may own: of a main-line railway (<see cref="RailKindExtensions.IsMainLine"/>), with no road in it.</summary>
        public static bool CanBeOwned(CrossSection section) =>
            RailSections.RailOf(section) is RailCrossSection rail && rail.Kind.IsMainLine() && !TunnelOperationsSystem.CarriesRoadTraffic(section);

        /// <summary>The segments of the railway tunnel nearest <paramref name="point"/> on the map, whatever its depth, within <paramref name="radius"/>; empty for none.</summary>
        public static List<Entity> RailTunnelAt(EntityManager em, float3 point, float radius)
        {
            var found = new List<Entity>();
            Entity best = Entity.Null;
            float bestDistance = radius;
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                    float d = math.sqrt(Bezier3.DistanceSqXZ(curve.Position(curve.ClosestT(point)), point));
                    if (d > bestDistance || (d == bestDistance && best != Entity.Null && RoadNetworkEditor.CompareOrder(em, e, best) >= 0)) continue;
                    if (!CanBeOwned(SegmentCrossSection.Read(em, e))) continue;
                    bestDistance = d;
                    best = e;
                }
            }

            if (best == Entity.Null) return found;
            foreach (Entity e in TunnelOperationsSystem.TunnelOf(em, best).Segments)
            {
                if (CanBeOwned(SegmentCrossSection.Read(em, e))) found.Add(e);
            }

            return found;
        }

        /// <summary>Gives a facility or road segment to an operator, or (null) back to whoever the rules say. <see cref="Changed"/> after the last of them.</summary>
        public static void Give(EntityManager em, Entity thing, string operatorId)
        {
            if (string.IsNullOrEmpty(operatorId))
            {
                if (em.HasComponent<InfrastructureOwner>(thing)) em.RemoveComponent<InfrastructureOwner>(thing);
                return;
            }

            var owner = new InfrastructureOwner { Operator = new FixedString32Bytes(operatorId) };
            if (em.HasComponent<InfrastructureOwner>(thing)) em.SetComponentData(thing, owner);
            else em.AddComponentData(thing, owner);
        }

        /// <summary>After things changed hands: the town's upkeep of its facilities and railways is worked out again.</summary>
        public static void Changed(EntityManager em, IReadOnlyList<Entity> things)
        {
            var nodes = new HashSet<Entity>();
            bool facilities = false;
            foreach (Entity e in things)
            {
                if (em.HasComponent<RoadSegment>(e)) nodes.Add(em.GetComponentData<RoadSegment>(e).Start);
                else facilities = true;
            }

            if (nodes.Count > 0) RoadNetworkEditor.Touch(em, nodes);
            if (facilities) TransportEditor.Touch(em);
        }

        /// <summary>A road segment's pieces keep its owner when it is split.</summary>
        internal static void Carry(EntityManager em, string operatorId, Entity piece)
        {
            if (operatorId != null) Give(em, piece, operatorId);
        }

        /// <summary>What a facility or a tunnel's segment costs its owner a year, cents.</summary>
        public static long UpkeepPerYearCents(EntityManager em, Entity thing)
        {
            if (em.HasComponent<TransportFacility>(thing))
            {
                TransportFacility f = em.GetComponentData<TransportFacility>(thing);
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                return type == null ? 0 : TransportRules.Current.MonthlyUpkeepCents(type, f.Levels) * 12;
            }

            return em.HasComponent<RoadSegment>(thing) ? RoadUpkeepSystem.UpkeepPerYearCents(em, thing) : 0;
        }

        /// <summary>What each operator's terminals and tunnels cost it a year, cents, by operator id.</summary>
        public static SortedDictionary<string, long> UpkeepByOperator(EntityManager em)
        {
            var cents = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (Entity e in All(em))
            {
                string id = OwnerOf(em, e);
                cents.TryGetValue(id, out long sum);
                cents[id] = sum + UpkeepPerYearCents(em, e);
            }

            return cents;
        }

        /// <summary>Each track lane of the companies' tunnels, both ways of a two-way track, by the traffic lanes' <see cref="Core.Traffic.Lane.RoadId"/>: the operator that owns it.</summary>
        public static Dictionary<long, string> TunnelLanes(EntityManager em)
        {
            var lanes = new Dictionary<long, string>();
            foreach (Entity e in All(em))
            {
                if (!em.HasComponent<RoadSegment>(e)) continue;
                string id = OwnerOf(em, e);
                ulong segment = LaneNetworkSystem.SegmentKey(em, e);
                int count = SegmentCrossSection.Read(em, e)?.Lanes.Count ?? 0;
                for (int i = 0; i < count; i++)
                {
                    ulong lane = LaneNetworkBuilder.LaneKey(segment, i);
                    lanes[(long)lane] = id;
                    lanes[(long)(lane ^ TrafficNetworkAdapter.ReverseKeyBit)] = id;
                }
            }

            return lanes;
        }

        static List<Entity> All(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<InfrastructureOwner>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(entities.ToArray());
        }

        /// <summary>
        /// Books month <paramref name="ended"/>'s upkeep of its terminals and tunnels to each company that keeps books and
        /// is not settled for it yet, a twelfth of the year's as they stand when the month is settled.
        /// </summary>
        internal static void BookMonth(EntityManager em, GovernanceDefinition d, int ended)
        {
            foreach (KeyValuePair<string, long> o in UpkeepByOperator(em))
            {
                OrganisationDefinition org = CompanyRoutes.OfOperator(d, o.Key);
                CompanyBook book = org == null ? null : CompanyAccounts.Current.Of(org.Id);
                if (book == null || book.SettledMonth >= ended) continue;
                CompanyBooks.Book(org, ended, CompanyMoney.Upkeep, o.Value / 12);
            }
        }

        /// <summary>A company gone insolvent: its terminals and tunnels go back to whoever the rules say, so its lines, the town's now, still run.</summary>
        internal static void WindUp(EntityManager em, OrganisationDefinition org)
        {
            var gone = new List<Entity>();
            foreach (Entity e in All(em))
            {
                if (org.OwnsKey(Owners.TransitOperator(OwnerOf(em, e)))) gone.Add(e);
            }

            foreach (Entity e in gone) Give(em, e, null);
            Changed(em, gone);
        }

        /// <summary>Why nobody may pull down or rebuild this now, or null: it belongs to a company, which takes it over whole and gives it back whole.</summary>
        public static string ChangeRefusal(EntityManager em, Entity segment)
        {
            string id = OwnerOf(em, segment);
            return id == null ? null : BelongsTo(id);
        }

        /// <summary>Whose a company's tunnel is, for whoever may not touch it: no works in it, nor pulling it down.</summary>
        public static string BelongsTo(string operatorId) =>
            // TRANSLATORS: why a railway tunnel is not removed or rebuilt, or no works are ordered in it. {0} is the name of the company that owns it
            Translations.T("The tunnel belongs to {0}.", NameOf(operatorId));

        /// <summary>What the owner of something is called: its company's name, else the operator's.</summary>
        public static string NameOf(string operatorId) =>
            CompanyBooks.OfOperator(operatorId)?.Name ?? Translations.T(TransitRules.Current.Operator(operatorId)?.Name ?? operatorId); // i18n-ignore: the ruleset's names are translated by their package
    }

    /// <summary>
    /// Whose each owned terminal and tunnel segment is (issue #1414, <see cref="InfrastructureOwner"/>): a count, then each
    /// thing and its operator's id. Read after the roads, the tunnels and the facilities. A save without it opens with
    /// nothing owned.
    /// </summary>
    [SaveSection]
    public sealed class InfrastructureOwnersSaveSection : SaveSection
    {
        const int MaxOwned = 1_000_000;

        public override string Id => "transport.infrastructure-owners";
        public override int Version => 1;
        public override int Order => 519;

        public override void Write(SaveWriter w)
        {
            List<Entity> owned = w.Owned(ComponentType.ReadOnly<InfrastructureOwner>());
            w.Out.Write(owned.Count);
            foreach (Entity e in owned)
            {
                w.WriteEntity(e);
                w.Out.Write(InfrastructureOwners.OwnerOf(w.EntityManager, e));
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            if (count < 0 || count > MaxOwned) throw new InvalidDataException($"the save has {count} companies' terminals and tunnels");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                string owner = r.In.ReadString();
                if (string.IsNullOrEmpty(owner) || owner.Length > InfrastructureOwners.MaxIdLength) throw new InvalidDataException("The save is damaged (a terminal's or tunnel's owner).");
                if (e != Entity.Null && r.EntityManager.Exists(e)) InfrastructureOwners.Give(r.EntityManager, e, owner);
            }
        }
    }
}
