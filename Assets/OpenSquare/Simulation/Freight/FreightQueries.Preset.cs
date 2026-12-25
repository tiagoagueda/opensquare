using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// A ready-made terminal as it would be put down (#1363): its tracks, every place, store and gate as if drawn there, and
    /// the price of them all. The points to the line and joining it are not in it: the player draws those.
    /// </summary>
    public sealed class PresetOffer
    {
        /// <summary>A part that is not a track, with its own price and worth.</summary>
        public struct Part
        {
            public DeclaredPart Declared;
            public Rect2 Ground;
            public long CostCents, ValueCents;

            /// <summary>Why it may not stand there, or is warned about; English, translated when shown; empty when nothing is said.</summary>
            public LimitVerdict Verdict;
            public string Reason;
        }

        public YardOffer Tracks;
        public readonly List<Part> Parts = new List<Part>();
        public bool Allowed = true;

        /// <summary>The first reason it is refused, else the first warning; empty when nothing is said.</summary>
        public string Reason = string.Empty;
        public long CostCents;

        internal DeclaredGround Ground;
        internal List<DeclaredPart> DeclaredTracks;

        internal void Say(LimitVerdict verdict, string reason)
        {
            if (string.IsNullOrEmpty(reason) || (Reason.Length > 0 && (!Allowed || verdict != LimitVerdict.Refuse))) return;
            Reason = reason;
            Allowed = verdict != LimitVerdict.Refuse;
        }
    }

    public static partial class FreightQueries
    {
        /// <summary>
        /// The check of a facility type's ready-made terminal (<see cref="TerminalLayouts.Preset"/>) with its middle at a point
        /// and its front, the side of its tracks, looking along <paramref name="yaw"/> (degrees): each part as if drawn there,
        /// for the tool and the command alike. Parts of kinds that cannot be drawn yet are left out.
        /// </summary>
        public static PresetOffer CheckPreset(EntityManager em, string facilityType, float2 at, float yaw, TerraformContext context)
        {
            var offer = new PresetOffer { Ground = new DeclaredGround(at, yaw) };
            IReadOnlyList<DeclaredPart> parts = TerminalLayouts.Preset(TransportCatalog.Type(facilityType));
            offer.DeclaredTracks = DeclaredGround.TracksOf(parts);
            if (offer.DeclaredTracks.Count == 0)
            {
                offer.Say(LimitVerdict.Refuse, NoPreset);
                return offer;
            }

            offer.Say(LimitVerdict.Refuse, NumberRefusal(em));
            offer.Tracks = CheckTracks(em, offer.Ground.Yard(offer.DeclaredTracks, YardSection()), context, FreightTrackRules.Current.Spacing.Hard);
            offer.Say(offer.Tracks.Allowed ? LimitVerdict.Warn : LimitVerdict.Refuse, offer.Tracks.Reason);

            FreightPlaceRules rules = FreightPlaceRules.Current;
            List<HazardSite> sites = Sites(em);
            var own = new List<HazardSite>();
            foreach (DeclaredPart p in parts)
            {
                bool drawn = p.Place != LoadingPlaceKind.None ? rules.Of(p.Place)?.Enabled == true : p.Store != FreightStorageKind.None ? rules.Of(p.Store)?.Enabled == true : p.IsGate;
                if (!drawn) continue;
                PresetOffer.Part part = p.Place != LoadingPlaceKind.None ? PresetPlace(em, offer, p, sites) : PresetPart(em, offer, p, sites);
                KeepApart(em, p, ref part, own);
                offer.Parts.Add(part);
                offer.CostCents += part.CostCents;
                offer.Say(part.Verdict, part.Reason);
            }

            offer.CostCents = context == TerraformContext.ScenarioEditor ? 0 : offer.CostCents + offer.Tracks.CostCents;
            return offer;
        }

        /// <summary>The ends of a ready-made terminal's tracks and the middles of its parts, for the offices that may build only in their own area.</summary>
        public static List<float2> PresetPlaces(string facilityType, float2 at, float yaw)
        {
            var places = new List<float2> { at };
            var ground = new DeclaredGround(at, yaw);
            foreach (DeclaredPart p in TerminalLayouts.Preset(TransportCatalog.Type(facilityType)))
            {
                places.Add(ground.Point(p.X - (p.IsTrack ? p.Length / 2f : 0f), p.Z));
                if (p.IsTrack) places.Add(ground.Point(p.X + p.Length / 2f, p.Z));
            }

            return places;
        }

        static PresetOffer.Part PresetPlace(EntityManager em, PresetOffer offer, in DeclaredPart p, List<HazardSite> sites)
        {
            var r = new LoadingPlaceRequest { Kind = p.Place, Host = p.Track > 0 ? LoadingHost.Track : LoadingHost.Ground, Flags = ReadyMade(FreightPlaceRules.Current.FlagsOf(p.Place)), Product = p.Product };
            Rect2 whole = offer.Ground.GroundOf(p);
            var ground = new List<Rect2>();
            LoadingPlacePlan plan;
            if (p.Track > 0)
            {
                DeclaredPart on = offer.DeclaredTracks[p.Track - 1];
                Bezier3 curve = offer.Ground.Track(on);
                curve = Bezier3.Line(new float3(curve.A.x, offer.Tracks.StartY, curve.A.z), new float3(curve.D.x, offer.Tracks.EndY, curve.D.z));
                PlatformTrack track = PlatformTrack.Of(curve, offer.Tracks.Section);
                (r.From, r.To, r.Side) = TerminalLayouts.Stretch(p, on);
                r.Width = p.Width;
                Strip(track, r.From, r.To, r.Side, r.Width, ground);
                Sorts(em, Entity.Null, ref r);
                plan = LoadingPlaceChecks.OnTrack(r, track, on.Role, false, sites, null, null, null);
            }
            else
            {
                r.Ground = whole;
                ground.Add(whole);
                Sorts(em, Entity.Null, ref r);
                plan = LoadingPlaceChecks.OnGround(r, FacesRoad(em, whole), SlopeOf(whole), sites, null, null);
            }

            string site = plan.Allowed ? SiteRefusal(em, ground, null, Entity.Null, Entity.Null, HeightOf(p.Place), p.Place == LoadingPlaceKind.ContainerGantry) : null;
            return new PresetOffer.Part
            {
                Declared = p, Ground = whole, CostCents = plan.CostCents, ValueCents = ValueOf(plan),
                Verdict = site != null || !plan.Allowed ? LimitVerdict.Refuse : string.IsNullOrEmpty(plan.Reason) ? LimitVerdict.Ok : LimitVerdict.Warn, Reason = site ?? plan.Reason,
            };
        }

        // A part of a ready-made terminal against the parts of it before, and what stands around it, if it has dangerous goods.
        static void KeepApart(EntityManager em, in DeclaredPart p, ref PresetOffer.Part part, List<HazardSite> own)
        {
            if (p.IsGate) return;
            const long itself = -1;   // the terminal it will be: no other has that id
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            FreightPlaceRules rules = FreightPlaceRules.Current;
            HazardSite site = p.Place != LoadingPlaceKind.None
                ? LikePlace(new LoadingPlace { Kind = p.Place, Product = p.Product }, itself, HandledBy(p.Place, ReadyMade(rules.FlagsOf(p.Place)), p.Product, goods, rules))
                : LikeStore(new FreightStorage { Kind = p.Store, Product = p.Product }, itself, HandledBy(p.Store, ReadyMade(rules.FlagsOf(p.Store)), p.Product, goods, rules));
            site.Footprint = part.Ground;
            site.GroundY = MapSession.GroundHeight(part.Ground.Centre.x, part.Ground.Centre.y);
            Judgement j = HazardZones.Site(site, own);
            if (site.Classes != 0) j = Judgement.Worst(j, FreightSurroundings.Of(em, new List<Rect2> { part.Ground }, null).Judge(part.Ground));
            own.Add(site);
            if (j.Verdict > part.Verdict) (part.Verdict, part.Reason) = (j.Verdict, j.Reason);
        }

        static PresetOffer.Part PresetPart(EntityManager em, PresetOffer offer, in DeclaredPart p, List<HazardSite> sites)
        {
            Rect2 whole = offer.Ground.GroundOf(p);
            FreightPartPlan plan;
            if (p.IsGate)
            {
                plan = FreightPartChecks.Gate(whole.Centre, whole.Forward, math.max(1, p.Count), FacesRoad(em, whole), SlopeOf(whole), null, null);
            }
            else
            {
                PlaceFlags flags = ReadyMade(FreightPlaceRules.Current.FlagsOf(p.Store));
                (uint classes, bool food) = HandledBy(p.Store, flags, p.Product, EconomySession.Catalog?.Goods, FreightPlaceRules.Current);
                plan = FreightPartChecks.Storage(new StorageRequest
                {
                    Kind = p.Store, Flags = flags, Product = p.Product, Step = p.Size, Ground = whole, Classes = classes, Food = food,
                }, SlopeOf(whole), sites, null, null);
            }

            string site = plan.Allowed ? SiteRefusal(em, new List<Rect2> { whole }, null, Entity.Null, Entity.Null, p.IsGate ? 5f : HeightOf(p.Store), false) : null;
            return new PresetOffer.Part
            {
                Declared = p, Ground = whole, CostCents = plan.CostCents, ValueCents = plan.ValueCents, Verdict = site != null ? LimitVerdict.Refuse : plan.Verdict, Reason = site ?? plan.Reason,
            };
        }

        // TRANSLATORS: why a ready-made railway goods terminal cannot be put down: the game has none of the kind asked for.
        static readonly string NoPreset = Translations.Mark("There is no ready-made terminal of this kind");
    }
}
