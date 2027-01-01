using System;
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

            /// <summary>The marks it gets: all its kind can have, dangerous goods too where its neighbours in the terminal allow (<see cref="PresetMarks"/>).</summary>
            public PlaceFlags Flags;

            /// <summary>What it is to its neighbours; no goods for a gate.</summary>
            public HazardSite Site;

            /// <summary>Why it may not stand there, or is warned about; English, translated when shown; empty when nothing is said.</summary>
            public LimitVerdict Verdict;
            public string Reason;

            /// <summary>It needs a road in front of it and has none.</summary>
            internal bool NoRoad;

            /// <summary>The ground it takes, in pieces, how high it is, and whether it spans tracks: what may be in its way is looked for together.</summary>
            internal List<Rect2> Footing;
            internal float Height;
            internal bool OverRails;
        }

        public YardOffer Tracks;
        public readonly List<Part> Parts = new List<Part>();
        public bool Allowed = true;

        /// <summary>The first reason it is refused, else the first warning; empty when nothing is said.</summary>
        public string Reason = string.Empty;

        /// <summary>The name of the part or track that is said of, English, translated when shown; empty when it is of the whole.</summary>
        public string About = string.Empty;

        /// <summary>The names of the parts that go without their mark for dangerous goods for what stands around them (#2128), each once; English, translated when shown.</summary>
        public readonly List<string> Unmarked = new List<string>();
        public long CostCents;

        /// <summary>The wood the tracks and the parts fell together (#1823), its fee, cents, and that of the parts alone: on top of <see cref="CostCents"/>, paid as it is felled.</summary>
        public Core.Forestry.ForestStands.Felling Wood, PartsWood;
        public long WoodCents;

        internal DeclaredGround Ground;
        internal List<DeclaredPart> DeclaredTracks;

        internal void Say(LimitVerdict verdict, string reason, string about = "")
        {
            if (string.IsNullOrEmpty(reason) || (Reason.Length > 0 && (!Allowed || verdict != LimitVerdict.Refuse))) return;
            Reason = reason;
            About = about;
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
            FreightPlaceRules rules = FreightPlaceRules.Current;
            List<HazardSite> sites = Sites(em);
            var own = new List<HazardSite>();
            List<DeclaredPart> drawn = Drawn(parts);
            drawn.RemoveAll(p => p.IsTrack);
            List<PlaceFlags> flags = PresetFlags(drawn, rules);
            // Read once for all its parts, and only if one of them has dangerous goods: it looks at every building.
            FreightSurroundings around = null;
            FreightSurroundings Around() => around ??= FreightSurroundings.Of(em, drawn.ConvertAll(p => offer.Ground.GroundOf(p)), null);
            for (int i = 0; i < drawn.Count; i++)
            {
                DeclaredPart p = drawn[i];
                PresetOffer.Part part = PresetPiece(em, offer, p, flags[i], sites, own, Around);
                if (part.Verdict == LimitVerdict.Refuse && (flags[i] & PlaceFlags.DangerousGoods) != 0)
                {
                    // Better without the mark than not at all (#2128); what refuses it still is then the reason.
                    part = PresetPiece(em, offer, p, flags[i] & ~PlaceFlags.DangerousGoods, sites, own, Around);
                    if (part.Verdict != LimitVerdict.Refuse && !offer.Unmarked.Contains(NameOf(p))) offer.Unmarked.Add(NameOf(p));
                }

                if (!p.IsGate) own.Add(part.Site);
                offer.Parts.Add(part);
                offer.CostCents += part.CostCents;
            }

            InTheWay(em, offer);
            // The gate first: without a road the rest does not matter. Then the tracks, and the parts as they are declared.
            foreach (PresetOffer.Part part in offer.Parts)
            {
                if (part.NoRoad) offer.Say(LimitVerdict.Refuse, PresetNeedsRoad);
            }

            YardOffer tracks = offer.Tracks;
            offer.Say(tracks.Allowed ? LimitVerdict.Warn : LimitVerdict.Refuse, tracks.Reason,
                tracks.Looked >= 0 && tracks.Looked < offer.DeclaredTracks.Count ? FreightTrackRoles.Name(offer.DeclaredTracks[tracks.Looked].Role) : string.Empty);
            foreach (PresetOffer.Part part in offer.Parts) offer.Say(part.Verdict, part.Reason, NameOf(part.Declared));

            offer.CostCents = context == TerraformContext.ScenarioEditor ? 0 : offer.CostCents + offer.Tracks.CostCents;
            offer.PartsWood = Zoning.WoodlandWorks.OfRects(offer.Parts.ConvertAll(part => part.Ground));
            offer.Wood = Zoning.WoodlandWorks.Together(new[] { offer.Tracks.Wood, offer.PartsWood });
            offer.WoodCents = context == TerraformContext.ScenarioEditor ? 0 : Zoning.WoodlandWorks.FeeCents(offer.Wood);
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

        // Measured where the terminal is declared, so they do not change with where it is put or how it is turned.
        static List<PlaceFlags> PresetFlags(List<DeclaredPart> parts, FreightPlaceRules rules)
        {
            var flags = new List<PlaceFlags>();
            var without = new List<HazardSite>();
            var with = new List<HazardSite>();
            var ground = new DeclaredGround(float2.zero, 0f);
            foreach (DeclaredPart p in parts)
            {
                PlaceFlags all = p.Place != LoadingPlaceKind.None ? rules.FlagsOf(p.Place) : p.Store != FreightStorageKind.None ? rules.FlagsOf(p.Store) : PlaceFlags.None;
                Rect2 at = ground.GroundOf(p);
                flags.Add(all);
                without.Add(PresetSite(p, all & ~PlaceFlags.DangerousGoods, at, rules));
                with.Add(PresetSite(p, all, at, rules));
            }

            bool[] marked = PresetMarks.Of(without, with);
            for (int i = 0; i < marked.Length; i++)
            {
                if (!marked[i]) flags[i] &= ~PlaceFlags.DangerousGoods;
            }

            return flags;
        }

        static HazardSite PresetSite(in DeclaredPart p, PlaceFlags flags, in Rect2 ground, FreightPlaceRules rules)
        {
            const long itself = -1;   // the terminal it will be: no other has that id
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            HazardSite site = p.Place != LoadingPlaceKind.None ? LikePlace(new LoadingPlace { Kind = p.Place, Product = p.Product }, itself, HandledBy(p.Place, flags, p.Product, goods, rules))
                : p.Store != FreightStorageKind.None ? LikeStore(new FreightStorage { Kind = p.Store, Product = p.Product }, itself, HandledBy(p.Store, flags, p.Product, goods, rules))
                : new HazardSite { Kind = HazardSiteKind.Other, Terminal = itself };
            site.Footprint = ground;
            return site;
        }

        static PresetOffer.Part PresetPlace(EntityManager em, PresetOffer offer, in DeclaredPart p, PlaceFlags flags, List<HazardSite> sites)
        {
            var r = new LoadingPlaceRequest { Kind = p.Place, Host = p.Track > 0 ? LoadingHost.Track : LoadingHost.Ground, Flags = flags, Product = p.Product };
            Rect2 whole = offer.Ground.GroundOf(p);
            var ground = new List<Rect2>();
            LoadingPlacePlan plan;
            bool faces = true;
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
                faces = FacesRoad(em, whole);
                plan = LoadingPlaceChecks.OnGround(r, faces, SlopeOf(whole), sites, null, null);
            }

            return new PresetOffer.Part
            {
                Declared = p, Ground = whole, CostCents = plan.CostCents, ValueCents = ValueOf(plan),
                Verdict = !plan.Allowed ? LimitVerdict.Refuse : string.IsNullOrEmpty(plan.Reason) ? LimitVerdict.Ok : LimitVerdict.Warn, Reason = plan.Reason,
                NoRoad = !faces, Footing = ground, Height = HeightOf(p.Place), OverRails = p.Place == LoadingPlaceKind.ContainerGantry,
            };
        }

        // A part with some marks: by itself, against the parts of it before, and against what stands around it if it has dangerous goods.
        static PresetOffer.Part PresetPiece(EntityManager em, PresetOffer offer, in DeclaredPart p, PlaceFlags flags, List<HazardSite> sites, List<HazardSite> own, Func<FreightSurroundings> around)
        {
            PresetOffer.Part part = p.Place != LoadingPlaceKind.None ? PresetPlace(em, offer, p, flags, sites) : PresetPart(em, offer, p, flags, sites);
            part.Flags = flags;
            if (p.IsGate) return part;
            HazardSite site = PresetSite(p, flags, part.Ground, FreightPlaceRules.Current);
            site.GroundY = MapSession.GroundHeight(part.Ground.Centre.x, part.Ground.Centre.y);
            part.Site = site;
            Judgement j = HazardZones.Site(site, own);
            if (site.Classes != 0) j = Judgement.Worst(j, around().Judge(part.Ground));
            if (j.Verdict > part.Verdict) (part.Verdict, part.Reason) = (j.Verdict, j.Reason);
            return part;
        }

        // What stands where its parts would: asked of all of them together, and one by one only if something does, for each time the whole city is looked through.
        static void InTheWay(EntityManager em, PresetOffer offer)
        {
            var all = new List<Rect2>();
            float height = 0f;
            bool spans = false;
            foreach (PresetOffer.Part part in offer.Parts)
            {
                if (part.Verdict == LimitVerdict.Refuse) continue;
                all.AddRange(part.Footing);
                height = math.max(height, part.Height);
                spans |= part.OverRails;
            }

            if (!spans && SiteRefusal(em, all, null, Entity.Null, Entity.Null, height, false) == null) return;
            for (int i = 0; i < offer.Parts.Count; i++)
            {
                PresetOffer.Part part = offer.Parts[i];
                if (part.Verdict == LimitVerdict.Refuse || !(SiteRefusal(em, part.Footing, null, Entity.Null, Entity.Null, part.Height, part.OverRails) is string site)) continue;
                (part.Verdict, part.Reason) = (LimitVerdict.Refuse, site);
                offer.Parts[i] = part;
            }
        }

        static string NameOf(in DeclaredPart p) => p.IsGate ? GateName : p.Place != LoadingPlaceKind.None ? LoadingPlaceKinds.Name(p.Place) : FreightStorageKinds.Name(p.Store);

        static PresetOffer.Part PresetPart(EntityManager em, PresetOffer offer, in DeclaredPart p, PlaceFlags flags, List<HazardSite> sites)
        {
            Rect2 whole = offer.Ground.GroundOf(p);
            FreightPartPlan plan;
            bool faces = true;
            if (p.IsGate)
            {
                faces = FacesRoad(em, whole);
                plan = FreightPartChecks.Gate(whole.Centre, whole.Forward, math.max(1, p.Count), faces, SlopeOf(whole), null, null);
            }
            else
            {
                (uint classes, bool food) = HandledBy(p.Store, flags, p.Product, EconomySession.Catalog?.Goods, FreightPlaceRules.Current);
                plan = FreightPartChecks.Storage(new StorageRequest
                {
                    Kind = p.Store, Flags = flags, Product = p.Product, Step = p.Size, Ground = whole, Classes = classes, Food = food,
                }, SlopeOf(whole), sites, null, null);
            }

            return new PresetOffer.Part
            {
                Declared = p, Ground = whole, CostCents = plan.CostCents, ValueCents = plan.ValueCents, Verdict = plan.Verdict, Reason = plan.Reason,
                NoRoad = !faces, Footing = new List<Rect2> { whole }, Height = p.IsGate ? 5f : HeightOf(p.Store),
            };
        }

        // TRANSLATORS: why a ready-made railway goods terminal cannot be put down: the game has none of the kind asked for.
        static readonly string NoPreset = Translations.Mark("There is no ready-made terminal of this kind");
        // TRANSLATORS: why a ready-made railway goods terminal cannot be put down where the player points: lorries could not reach it.
        public static readonly string PresetNeedsRoad = Translations.Mark("Its lorry gate must face a road: point nearer to one, or turn it");
        // TRANSLATORS: a part of a railway goods terminal: the gate lorries drive in by.
        static readonly string GateName = Translations.Mark("Lorry gate");
    }
}
