using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Who orders works in a tunnel and who pays for them: the one rule of every tunnel command (issue #1414,
    /// docs/TUNNELS.md "Works in a company's tunnel"). In a tunnel that belongs to a company
    /// (<see cref="InfrastructureOwners"/>) only the company's offices with <see cref="Permissions.CompanyTunnels"/> order
    /// works, wherever the tunnel lies, and they are paid out of the company's books (<see cref="CompanyMoney.Works"/>);
    /// the municipality and the state are refused, and told whose it is. Any other tunnel is as its road or
    /// railway: the municipality's or the state's (<see cref="RoadCosts.OwnerOf"/>). A command
    /// <list type="bullet">
    /// <item>is an <see cref="IOwnedCommand"/> with <see cref="OwnersAt"/> (or <see cref="CommandOwners.Infrastructure"/>), and an <see cref="IIssuedCommand"/>;</item>
    /// <item>needs <see cref="PermissionAt"/> (or <see cref="PermissionOn"/>);</item>
    /// <item>asks <see cref="Refusal"/> and then <see cref="CannotPay"/> before it changes anything, and calls <see cref="Pay"/>.</item>
    /// </list>
    /// The tunnel's card and the console ask <see cref="Refusal"/> too.
    /// </summary>
    public readonly struct TunnelOwner
    {
        readonly string m_Operator;
        readonly CrossSection m_Section;

        TunnelOwner(string operatorId, CrossSection section)
        {
            m_Operator = operatorId;
            m_Section = section;
        }

        /// <summary>The owner of a tunnel: of its first piece that a company owns, if any is.</summary>
        public static TunnelOwner Of(EntityManager em, TunnelOperationsSystem.Tunnel tunnel) => new TunnelOwner(InfrastructureOwners.OwnerOf(em, tunnel.Segments), tunnel.Section);

        /// <summary>The owner of one piece of a tunnel.</summary>
        public static TunnelOwner Of(EntityManager em, Entity segment) =>
            new TunnelOwner(InfrastructureOwners.OwnerOf(em, segment), segment == Entity.Null ? null : SegmentCrossSection.Read(em, segment));

        /// <summary>It belongs to a company.</summary>
        public bool IsCompanys => m_Operator != null;

        /// <summary>The company that owns it, or null: nobody's company, or no company of this game's.</summary>
        public OrganisationDefinition Company => CompanyBooks.OfOperator(m_Operator);

        /// <summary>Whether works asked of the state are the state's here: in a company's tunnel it does none, and pays for none. The card and the console ask too.</summary>
        public bool AsState(bool asked) => asked && !IsCompanys;

        TransportOwner Public => RoadCosts.OwnerOf(m_Section);

        // ------------------------------------------------------------------ before the command applies

        /// <summary>The owner keys of the tunnel nearest a point: its company's, or none (<see cref="IOwnedCommand.OwnersIn"/>).</summary>
        public static IReadOnlyList<string> OwnersAt(EntityManager em, float3 point, float radius = TunnelCommandRules.Radius)
        {
            string company = CompanyAt(em, point, radius);
            return company == null ? Array.Empty<string>() : CommandOwners.Operator(company);
        }

        /// <summary>The permission works in the tunnel nearest a point need: its company's own, else what its road or railway needs (<see cref="RoadCharges.PermissionAt"/>).</summary>
        public static string PermissionAt(EntityManager em, float3 point, string municipal, float radius = TunnelCommandRules.Radius) =>
            CompanyAt(em, point, radius) != null ? Permissions.CompanyTunnels : RoadCharges.PermissionAt(em, point, radius, municipal);

        /// <summary>As <see cref="PermissionAt"/> for one piece of a tunnel; <paramref name="otherwise"/> where no company owns it.</summary>
        public static string PermissionOn(EntityManager em, Entity segment, string otherwise) =>
            InfrastructureOwners.OwnerOf(em, segment) != null ? Permissions.CompanyTunnels : otherwise;

        /// <summary>Where works on a piece of a tunnel act (<see cref="IPlacedCommand.PlacesIn"/>): at the point, but nowhere in particular in a company's, which is the company's under every town.</summary>
        public static IEnumerable<float2> PlacesOn(EntityManager em, Entity segment, float3 point) =>
            InfrastructureOwners.OwnerOf(em, segment) != null ? Array.Empty<float2>() : new[] { point.xz };

        /// <summary>For an order refused before it applied: whose the tunnel is, translated, from its owner keys; null for nobody's company.</summary>
        public static string Whose(IReadOnlyList<string> owners)
        {
            const string kind = Owners.TransitOperatorKind + ":";
            if (owners == null) return null;
            foreach (string key in owners)
            {
                if (key != null && key.StartsWith(kind, StringComparison.Ordinal)) return InfrastructureOwners.BelongsTo(key.Substring(kind.Length));
            }

            return null;
        }

        static string CompanyAt(EntityManager em, float3 point, float radius) =>
            TunnelOperationsSystem.FindTunnel(em, point, radius) is { } tunnel ? InfrastructureOwners.OwnerOf(em, tunnel.Segments) : null;

        // ------------------------------------------------------------------ while it applies

        /// <summary>
        /// Why <paramref name="issuer"/> may not order works in it, or null: it is a company's, and they do not run its tunnels.
        /// Nobody is refused in the scenario editor. Already translated (it names the company).
        /// </summary>
        public string Refusal(int issuer)
        {
            if (m_Operator == null || GameSession.IsScenarioEditor || issuer == GovernanceActors.Rules) return null;
            OrganisationDefinition company = Company;
            return company != null && GovernanceSession.GovernmentOf(issuer)?.PermissionsOn(issuer, company.Id).Contains(Permissions.CompanyTunnels) == true
                ? null
                : InfrastructureOwners.BelongsTo(m_Operator);
        }

        /// <summary>Why its owner cannot pay this now, in English for the UI to translate, or null. <paramref name="city"/>: what to say of the municipality.</summary>
        public string CannotPay(long cents, string city = null)
        {
            if (cents <= 0) return null;
            if (Company is { } company) return CompanyBooks.CannotAfford(company, cents);
            return RoadCharges.CanAfford(Public, cents) ? null : city ?? Translations.Mark("The city cannot pay for that.");
        }

        /// <summary>Its owner pays <paramref name="cents"/> for works, or gets them back when negative (an undo).</summary>
        public void Pay(EntityManager em, long cents, ProjectSite site = default)
        {
            if (cents == 0) return;
            if (!(Company is { } company)) RoadCharges.Pay(Public, cents, cents > 0 ? m_Section : null, site);
            else if (cents > 0) CompanyBooks.Book(company, CompanyBooks.Month(em), CompanyMoney.Works, cents);
            else CompanyAccounts.Current.Refund(company.Id, CompanyBooks.Month(em), CompanyMoney.Works, -cents);
        }
    }
}
