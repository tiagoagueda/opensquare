using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Underground
{
    // Which designs a road, track or path can have in a new tunnel (#1763): what the menus show, grey with a reason, and
    // what of the player's choices is used. The reasons are the planner's own where it has one, so that a choice the
    // menus let the player make is not refused for the road's sake once it is drawn. What the ground says (soil or
    // rock, too shallow, too deep) is the plan's to say.
    public static partial class UndergroundTunnels
    {
        /// <summary>The methods a tunnel can be dug by on land, tried where the method is left to the ground.</summary>
        static readonly DigMethod[] s_OnLand = { DigMethod.TunnelBoring, DigMethod.CutAndCover, DigMethod.DrillAndBlast };

        /// <summary>Whether a section has two directions or tracks to give a bore each. Else there is no choice of bores.</summary>
        public static bool CanHaveTwinBores(CrossSection section)
        {
            if (section == null || UseOf(section) == TunnelUse.FootCycle) return false;
            if (!IsRailway(section)) return !IsOneWay(section) && NeedsOf(section).Lanes >= 2;
            int tracks = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail) tracks++;
            }

            return tracks > 1;
        }

        /// <summary>Whether a road can ever have one carriageway over the other: divided, for cars, without buses, trams or wires.</summary>
        public static bool CanHaveDecks(CrossSection section) =>
            section != null && !IsRailway(section) && HasDecks(section, NeedsOf(section), TunnelForm.DoubleDeck) && TunnelDecks.CarriagewaysProblem(section) == null;

        /// <summary>Whether what runs in a tunnel of this section could ever have a form, whatever else is chosen.</summary>
        public static bool CanHave(CrossSection section, TunnelForm form)
        {
            if (section == null) return form == TunnelForm.Auto || form == TunnelForm.Plain;
            switch (form)
            {
                case TunnelForm.Auto:
                case TunnelForm.Plain: return true;
                case TunnelForm.ServiceBore: return UseOf(section) != TunnelUse.FootCycle;
                case TunnelForm.DoubleDeck: return CanHaveDecks(section);
                case TunnelForm.FlatArch: return true;
                default: return false;   // a shared box is made by adding a line beside one
            }
        }

        /// <summary>
        /// Why a new tunnel cannot have a form with the method, the bores and the sidewalks chosen, in English (translated
        /// when shown), or null. With the method left to the ground, null when one method on land can.
        /// </summary>
        public static string FormRefusal(CrossSection section, TunnelForm form, DigMethod? dig, TunnelLayout layout, in TunnelWish wish)
        {
            if (section == null || form == TunnelForm.Auto || form == TunnelForm.Plain) return null;
            if (form == TunnelForm.DoubleDeck && TunnelDecks.CarriagewaysProblem(section) is string low) return low;
            if (form == TunnelForm.DoubleDeck && layout == TunnelLayout.TwinBore)
            {
                // TRANSLATORS: Why a tunnel cannot have two decks (one carriageway over the other): the player chose twin bores. Tooltip of a greyed button
                return Translations.Mark("Two decks lie in one bore; do not choose twin bores with them.");
            }

            string first = null;
            foreach (DigMethod method in dig.HasValue ? new[] { dig.Value } : form == TunnelForm.FlatArch ? new[] { DigMethod.DrillAndBlast } : s_OnLand)
            {
                string why = TunnelForms.Problem(form, SiteOf(section, form, method, layout, wish));
                if (why == null) return null;
                first ??= why;
            }

            return first;
        }

        static FormSite SiteOf(CrossSection section, TunnelForm form, DigMethod method, TunnelLayout layout, in TunnelWish wish)
        {
            RoadTunnelNeeds needs = NeedsOf(section, HasSidewalks(section) && !wish.NoSidewalks);
            TunnelSection bores = Bores(section, needs, TunnelForms.ShapeOf(method, form), layout, 0f, DigClass.Soil, form, OverheadOf(section, wish), wide: WideOf(section, wish));
            return new FormSite { Use = UseOf(section), Method = method, Section = bores, Divided = bores.Decks > 1 };
        }

        /// <summary>Whether what runs in a tunnel of this section could ever have an addition, whatever else is chosen.</summary>
        public static bool CanHave(CrossSection section, TunnelFittings fitting)
        {
            if (section == null) return false;
            TunnelUse use = UseOf(section);
            return fitting switch
            {
                TunnelFittings.ReliefDucts => TunnelRules.Current.For(use).PushesAir && CanHaveTwinBores(section),
                TunnelFittings.Cooling => TunnelTraffic.Trains(use) && use != TunnelUse.VacuumTube,
                TunnelFittings.WideShuttles => WideOf(section, TunnelFittings.WideShuttles),
                _ => false,
            };
        }

        /// <summary>Why a new tunnel cannot have an addition with the method, the bores and the form chosen, in English (translated when shown), or null.</summary>
        public static string FittingRefusal(CrossSection section, TunnelFittings fitting, DigMethod? dig, TunnelLayout layout, in TunnelWish wish)
        {
            if (section == null) return null;
            switch (fitting)
            {
                case TunnelFittings.ReliefDucts:
                    if (!CanHave(section, fitting)) return Translations.Mark("Relief ducts join the twin bores of a fast railway.");
                    if (dig == DigMethod.CutAndCover || dig == DigMethod.ImmersedTube)
                    {
                        // TRANSLATORS: Why a tunnel cannot have relief ducts, which let air pushed by trains across from one bore to the other: it is dug as one concrete box. Tooltip of a greyed button
                        return Translations.Mark("Relief ducts join two bores; a box has only a wall between its halves.");
                    }

                    // Left to the game a short line of two tracks gets one bore, and there is nothing to join; but one for car
                    // shuttles that cannot pass each other has a bore for each.
                    return Bores(section, NeedsOf(section), TunnelShape.Circular, layout, 0f, DigClass.Soil, wide: WideOf(section, wish)).Bores < 2
                        ? Translations.Mark("Relief ducts join the twin bores of a fast railway.") : null;

                case TunnelFittings.WideShuttles:
                    RailCrossSection rail = IsRailway(section) ? RailSections.RailOf(section) : null;
                    TunnelForm form = wish.Form == TunnelForm.FlatArch ? TunnelForm.FlatArch : TunnelForm.Plain;
                    DigMethod method = dig ?? (form == TunnelForm.FlatArch ? DigMethod.DrillAndBlast : DigMethod.TunnelBoring);
                    return TunnelProfiles.WideShuttlesProblem(rail, TunnelForms.ShapeOf(method, form), layout, 0f);

                case TunnelFittings.Cooling:
                    return CanHave(section, fitting) ? null : Translations.Mark("Cooling pipes are for railway tunnels.");

                default:
                    return null;
            }
        }

        /// <summary>
        /// What of the player's choices a new tunnel of this section is asked for (#1763): each choice it can have with the
        /// others, and the game's own pick for the rest. The choices themselves are kept by the tool, so a form chosen for
        /// an avenue waits while a path is drawn and does not refuse the path.
        /// </summary>
        public static TunnelWish Fitting(CrossSection section, DigMethod? dig, TunnelLayout layout, TunnelWish wish)
        {
            if (section == null) return wish;
            if (!CanHave(section, wish.Form) || FormRefusal(section, wish.Form, dig, layout, wish) != null) wish.Form = TunnelForm.Auto;
            if (wish.Fittings != TunnelFittings.None)
            {
                // The shuttles before the ducts, which may join the twin bores that shuttles ask for.
                foreach (TunnelFittings each in new[] { TunnelFittings.WideShuttles, TunnelFittings.ReliefDucts, TunnelFittings.Cooling })
                {
                    if ((wish.Fittings & each) != 0 && (!CanHave(section, each) || FittingRefusal(section, each, dig, layout, wish) != null)) wish.Fittings &= ~each;
                }
            }

            TunnelUse use = UseOf(section);
            if (!TunnelPortals.Allows(use, wish.PortalStart)) (wish.PortalStart, wish.HoodStart) = (TunnelPortalKind.Auto, 0f);
            if (!TunnelPortals.Allows(use, wish.PortalEnd)) (wish.PortalEnd, wish.HoodEnd) = (TunnelPortalKind.Auto, 0f);
            return wish;
        }

        /// <summary>The bores a new tunnel of this section is asked for: as chosen where there are two directions or tracks to part.</summary>
        public static TunnelLayout Fitting(CrossSection section, TunnelLayout layout) => section == null || CanHaveTwinBores(section) ? layout : TunnelLayout.Auto;

        /// <summary>
        /// Why a new tunnel of this section cannot carry one more utility line with the method, bores, form and sidewalks
        /// chosen, in English (translated when shown), or null: no room, or no place apart from what runs in it. With
        /// the method left to the ground, null when one method on land can.
        /// </summary>
        public static string LineRefusal(CrossSection section, BoreLineSet carried, BoreLine line, DigMethod? dig, TunnelLayout layout, in TunnelWish wish)
        {
            if (section == null || carried.Has(line)) return null;
            string first = null;
            foreach (DigMethod method in dig.HasValue ? new[] { dig.Value } : s_OnLand)
            {
                TunnelForm form = TunnelForms.Built(wish.Form);
                if (TunnelForms.Problem(form, SiteOf(section, form, method, layout, wish)) != null) continue;
                bool walks = HasSidewalks(section), kept = walks && !wish.NoSidewalks;
                TunnelSection bores = SectionOf(section, method, layout, 0f, DigClass.Soil, form, kept, OverheadOf(section, wish), wide: WideOf(section, wish));
                BoreLineSite site = LineSite(section, TunnelSidewalkRules.Built(walks, wish.NoSidewalks, bores.Decks > 1), bores);
                // All of them are judged, as the planner does: a big cable can take the place that another chosen line needs.
                string why = BoreLines.Refusal(carried.With(line), site, TunnelRules.Current.Lines);
                if (why == null) return null;
                first ??= why;
            }

            return first;
        }

        /// <summary>
        /// Why a tunnel cannot be sunk or floated here, in English (translated when shown), or null: no open water within
        /// <paramref name="reach"/> metres of a place, or none deep enough. The other methods have no such reason.
        /// </summary>
        public static string WaterRefusal(DigMethod? dig, TerrainMap map, float2 near, float reach)
        {
            if ((dig != DigMethod.ImmersedTube && dig != DigMethod.Floating) || map == null) return null;
            float deepest = 0f, step = math.max(20f, reach / 24f);
            for (float z = -reach; z <= reach; z += step)
            {
                for (float x = -reach; x <= reach; x += step)
                {
                    float2 at = near + new float2(x, z);
                    if (x * x + z * z <= reach * reach && math.all(at == map.Definition.Clamp(at))) deepest = math.max(deepest, map.WaterDepthAt(at));
                }
            }

            if (deepest <= 0f)
            {
                // TRANSLATORS: Why a tunnel sunk into the sea or a river, or floating in it, cannot be chosen now: there is none near the place the player looks at. Tooltip of a greyed button
                return Translations.Mark("There is no open water near here. Look at the river or the sea to cross.");
            }

            return dig == DigMethod.Floating && deepest < TunnelRules.Current.FloatingFromWaterDepth
                ? Translations.Mark("A floating tunnel is for water too deep for the other methods.") : null;
        }
    }
}
