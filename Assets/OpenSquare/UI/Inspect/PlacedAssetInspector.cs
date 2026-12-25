using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a placed asset with roles (#418): a section per role it
    /// declares. Structure: the road and rail it carries and their speeds,
    /// and whether works close it. Broadcast: what it transmits and how far.
    /// Attraction: its terms, who runs it, today's visitors and the tickets
    /// so far. Commerce: each business unit, the firm in it or vacant, and
    /// who lets it. Decks: what each carries, and the upgrades its asset offers
    /// (#823, <see cref="DeckUpgradeCard"/>). An asset without roles shows its name only.
    /// </summary>
    public sealed class PlacedAssetInspector : IInspector
    {
        public static readonly PlacedAssetInspector Instance = new PlacedAssetInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return false;
            Vector3 ground = ray.GetPoint(groundDistance);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PlacedAsset> assets = q.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            float best = float.MaxValue;
            for (int i = 0; i < assets.Length; i++)
            {
                AssetDefinition def = catalog.Find(assets[i].AssetKey)?.Definition;
                if (def == null || !HasRoles(def)) continue;
                if (!AssetAttraction.OnFootprint(assets[i].Position.x, assets[i].Position.y, def.WidthMetres, def.DepthMetres, assets[i].Yaw, ground.x, ground.z)) continue;
                float d = math.distance(assets[i].Position, new float2(ground.x, ground.z));
                if (d >= best) continue;
                best = d;
                target = new InspectTarget(entities[i]);
            }

            if (best == float.MaxValue) return false;
            distance = groundDistance;
            return true;
        }

        static bool HasRoles(AssetDefinition d) =>
            d.Type == BuildingType.Landmark || d.Attraction != null || d.Commerce != null || (d.Broadcast != null && d.Broadcast.IsSet) || (d.Structure != null && d.Structure.IsSet) || DeckUpgradeCard.HasChoices(d);

        public bool Exists(EntityManager em, in InspectTarget target) => em.Exists(target.Entity) && em.HasComponent<PlacedAsset>(target.Entity);

        static string OwnerName(AttractionOwner owner) => owner switch
        {
            // TRANSLATORS: A text in the placed asset inspector. Short text: keep the translation short too
            AttractionOwner.State => Translations.T("the state"),
            AttractionOwner.Private => Translations.T("a private owner"),
            // TRANSLATORS: A text in the placed asset inspector. Short text: keep the translation short too
            _ => Translations.T("the city"),
        };

        static string KindName(CommerceKind kind) => kind switch
        {
            // TRANSLATORS: A text in the placed asset inspector. Short text: keep the translation short too
            CommerceKind.Restaurant => Translations.T("Restaurant"),
            // TRANSLATORS: A text in the placed asset inspector. Short text: keep the translation short too
            CommerceKind.Cafe => Translations.T("Café"),
            // TRANSLATORS: A text in the placed asset inspector. Short text: keep the translation short too
            CommerceKind.Bar => Translations.T("Bar"),
            // TRANSLATORS: A text in the placed asset inspector. Short text: keep the translation short too
            _ => Translations.T("Shop"),
        };

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            PlacedAsset placed = em.GetComponentData<PlacedAsset>(target.Entity);
            AssetDefinition def = AssetCatalog.Current?.Find(placed.AssetKey)?.Definition;
            if (def == null)
            {
                // TRANSLATORS: A heading in the placed asset inspector, beside the notable icon. Short text: keep the translation short too
                view.Title(IconKind.Notable, Translations.T("Placed asset"));
                return;
            }

            // A unit of a landmark placed as one blueprint shows the whole's name, and its visitors where they are counted (#1623).
            PlacedBlueprints.Record whole = PlacedBlueprints.OfAsset(em, placed.Id);
            AssetDefinition visited = def;
            int visitedId = placed.Id;
            if (whole != null)
            {
                string real = whole.Entry?.Blueprint?.Landmark?.RealName;
                view.Title(IconKind.Notable, Translations.T(whole.Name), string.IsNullOrEmpty(real) ? null : real);
                // TRANSLATORS: A row in the card of a landmark that stands in several pieces (#1623). {0} is this piece's name; {1} is how many pieces the landmark has
                if (!whole.OnePiece) view.Row(IconKind.Notable, Translations.T("{0}, one of its {1} pieces", Translations.T(def.Name), DisplayUnits.Number(whole.Units.Count)),
                    Translations.T("Its pieces stand as one: none is moved or removed alone."));
                List<PlacedAsset> all = PlacedAssets.All(em);
                int lead = TourismSystem.LeadUnit(AssetCatalog.Current, whole, all);
                foreach (PlacedAsset a in all)
                {
                    if (a.Id != lead) continue;
                    visitedId = lead;
                    visited = AssetCatalog.Current?.Find(a.AssetKey)?.Definition ?? def;
                }
            }
            else
            {
                view.Title(IconKind.Notable, Translations.T(def.Name), string.IsNullOrEmpty(def.RealName) ? null : def.RealName);
            }

            if (def.Structure != null && def.Structure.IsSet)
            {
                view.Section(IconKind.Road, Translations.T("Networks it carries"));
                // TRANSLATORS: A row in a panel in the placed asset inspector, beside the road icon. {0} is a speed
                if (def.Structure.RoadSpeedKmh > 0) view.Row(IconKind.Road, Translations.T("Road: {0}", DisplayUnits.Speed(def.Structure.RoadSpeedKmh)));
                // TRANSLATORS: A row in a panel in the placed asset inspector, beside the train icon. {0} is a speed
                if (def.Structure.RailSpeedKmh > 0) view.Row(IconKind.Train, Translations.T("Railway: {0}", DisplayUnits.Speed(def.Structure.RailSpeedKmh)));
            }

            // What its decks carry, changed as a priced upgrade (#823).
            DeckUpgradeCard.Fill(em, placed, def, view);

            if (def.Broadcast != null && def.Broadcast.IsSet)
            {
                // TRANSLATORS: A text in the placed asset inspector, beside the radio tower icon. Short text: keep the translation short too
                view.Section(IconKind.RadioTower, Translations.T("Transmitter"));
                foreach (BroadcastService s in def.Broadcast.Services.Where(s => s.IsSet))
                {
                    // TRANSLATORS: "Television": A text in the placed asset inspector. Short text: keep the translation short too | "Radio": A text in the placed asset inspector. Short text: keep the translation short too | "Mobile phones": A text in the placed asset inspector. Short text: keep the translation short too
                    string what = s.Kind == BroadcastKind.Tv ? Translations.T("Television") : s.Kind == BroadcastKind.Radio ? Translations.T("Radio") : Translations.T("Mobile phones");
                    // TRANSLATORS: A row in a panel in the placed asset inspector, beside the radio tower icon. {0} is the what; {1} is the kilometres
                    view.Row(IconKind.RadioTower, Translations.T("{0}: {1}", what, DisplayUnits.Kilometres(s.RangeKm * 1000.0)),
                        Translations.T("It covers its area whether visitors come or not."));
                }
            }

            AttractionSpec spec = AssetAttraction.Of(visited);
            if (spec != null)
            {
                // TRANSLATORS: A text in the placed asset inspector, beside the ticket icon. Short text: keep the translation short too
                view.Section(IconKind.Ticket, Translations.T("Visitors"));
                // TRANSLATORS: A row in a panel in the placed asset inspector, beside the clock icon. {0} is the to string
                view.Row(IconKind.Clock, Translations.T("Open {0}", spec.Hours.ToString()));
                view.Row(IconKind.Ticket, spec.TicketCents > 0
                    // TRANSLATORS: A row in a panel in the placed asset inspector, beside the ticket icon. {0} is an amount of money; {1} is the owner name
                    ? Translations.T("Ticket {0}, run by {1}", DisplayUnits.Money(spec.TicketCents / 100.0), OwnerName(spec.Owner))
                    // TRANSLATORS: A row in a panel in the placed asset inspector, beside the ticket icon. {0} is the owner name
                    : Translations.T("Free, run by {0}", OwnerName(spec.Owner)),
                    spec.Owner == AttractionOwner.Municipal ? Translations.T("Its tickets come in on the city's budget.") : Translations.T("Its tickets are its owner's, not the city's."));
                AttractionTotals totals = TourismSystem.Log(em).Of(-(long)visitedId - 1);
                // TRANSLATORS: A row in a panel in the placed asset inspector, beside the residents icon. {0} is a number; {1} is an amount of money
                view.Row(IconKind.Residents, Translations.T("{0} visitors so far, {1} in tickets", DisplayUnits.Number(totals.Visitors), DisplayUnits.Money(totals.TicketCents / 100.0)));
                if (spec.ClosesInStorms) view.Note(Translations.T("It closes on days of storms."));
                if (def.Structure != null && def.Structure.IsSet) view.Note(Translations.T("Works that close its roads close its visits too."));
            }
            else if (def.Attraction != null && def.Attraction.None)
            {
                // TRANSLATORS: A text in the placed asset inspector, beside the ticket icon. Short text: keep the translation short too
                view.Section(IconKind.Ticket, Translations.T("Visitors"));
                view.Row(IconKind.EyeOff, Translations.T("Not open to visitors"));
            }

            if (def.Commerce != null)
            {
                // TRANSLATORS: A text in the placed asset inspector, beside the shop icon. {0} is the owner name
                view.Section(IconKind.Shop, Translations.T("Businesses inside, let by {0}", OwnerName(def.Commerce.Owner)));
                EconomyWorld economy = EconomySession.Current;
                List<CommerceUnit> units = AssetCommerceUnits.Of(em, target.Entity);
                if (units.Count == 0) view.Note(Translations.T("Its premises open on the next tick."));
                foreach (CommerceUnit u in units)
                {
                    Firm firm = u.FirmId >= 0 ? economy?.FirmById(u.FirmId) : null;
                    view.Row(IconKind.Shop, firm != null
                        // TRANSLATORS: A row in a panel in the placed asset inspector, beside the shop icon. {0} is the kind name; {1} is an area; {2} is the t
                        ? Translations.T("{0}, {1}: {2}", KindName(u.Kind), DisplayUnits.Area(u.FloorAreaM2), Translations.T(firm.Industry.Name))
                        // TRANSLATORS: A row in a panel in the placed asset inspector, beside the shop icon. {0} is the kind name; {1} is an area
                        : Translations.T("{0}, {1}: vacant", KindName(u.Kind), DisplayUnits.Area(u.FloorAreaM2)));
                }
            }
        }
    }
}
