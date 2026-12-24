using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A block of the lane editor (issues #923, #926), for new roads and built ones alike:
    /// with a lane vehicles move on selected, its own speed limit (lower, the limit,
    /// raise, back to the road's, and the same for every lane its way), and for a lane
    /// that carries road users, the ones it is signed for (motorcycles only, buses only,
    /// no lorries). Changes go through the editor's draft, so the upgrade tool and the
    /// Rebuild button carry them with the rest of the road (<c>SetCrossSectionCommand</c>):
    /// they are signs, so they cost nothing.
    /// </summary>
    public static class LaneEditorLaneRules
    {
        const string Id = "lanes.rules";

        /// <summary>The road users the toggles offer, in order, with their glyphs and names.</summary>
        static readonly (LaneVehicles vehicle, string icon, string name)[] Users =
        {
            (LaneVehicles.Car, "car", Translations.Mark("Cars and vans")),
            // TRANSLATORS: A name or label in the lane editor lane rules. Short text: keep the translation short too
            (LaneVehicles.Motorcycle, "motorbike", Translations.Mark("Motorcycles")),
            // TRANSLATORS: A name or label in the lane editor lane rules. Short text: keep the translation short too
            (LaneVehicles.Lorry, "truck", Translations.Mark("Lorries")),
            (LaneVehicles.Bus, "bus", Translations.Mark("Buses and coaches")),
            // TRANSLATORS: A name or label in the lane editor lane rules. Short text: keep the translation short too
            (LaneVehicles.Taxi, "car-taxi-front", Translations.Mark("Taxis")),
            // TRANSLATORS: A name or label in the lane editor lane rules. Short text: keep the translation short too
            (LaneVehicles.Bike, "bike", Translations.Mark("Bicycles")),
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            LaneEditorHud.RegisterSection(new LaneEditorSection { Id = Id, Order = 50, Build = Block });
        }

        static VisualElement Block(LaneEditorContext context)
        {
            CrossSection section = context.Section;
            int at = context.Selected;
            if (section == null || at < 0 || at >= section.Lanes.Count)
            {
                return null;
            }

            LaneSpec lane = section.Lanes[at];
            bool limit = LaneRules.TakesSpeedLimit(lane.Type) && lane.Type != LaneType.Biking;
            bool users = LaneRules.TakesVehicles(lane.Type);
            if (!limit && !users)
            {
                return null;
            }

            var block = Ui.Box("os-col");
            if (limit)
            {
                block.Add(SpeedRow(context, section, at, lane));
            }

            if (users)
            {
                block.Add(UsersRow(context, section, at, lane));
            }

            return block;
        }

        /// <summary>The lane's limit: its own, or the road's (its kind's on it), marked when it is its own.</summary>
        static VisualElement SpeedRow(LaneEditorContext context, CrossSection section, int at, LaneSpec lane)
        {
            var row = Ui.Box("os-row", "os-lane-row");
            float now = section.LaneSpeedLimit(at);
            bool own = lane.SpeedLimit > 0f;
            var lead = new Icon("gauge").Classes("os-lead");
            Ui.LocaliseTooltip(lead, "This lane's speed limit: its own, or the road's");
            row.Add(lead);

            UnitSystem units = DisplayUnits.System;
            float lower = RoadSpeedSteps.Step(now, false, units), higher = RoadSpeedSteps.Step(now, true, units);
            Button less = Ui.IconButton(IconKind.Minus, "Lower this lane's speed limit", () => context.Edit(s => s.WithLaneSpeedLimit(at, lower)));
            less.SetEnabled(lower < now - 0.01f);
            row.Add(less);
            var value = Ui.Raw(DisplayUnits.Speed(now * 3.6), "os-lane-value");
            value.SetSelected(own);
            row.Add(value);
            Button more = Ui.IconButton(IconKind.Plus, "Raise this lane's speed limit", () => context.Edit(s => s.WithLaneSpeedLimit(at, higher)));
            more.SetEnabled(higher > now + 0.01f);
            row.Add(more);

            row.Add(Ui.Box("os-lane-gap"));
            row.Add(LaneEditorHud.LaneButton("undo-2", Translations.Mark("Back to the road's speed limit"), false, own,
                () => context.Edit(s => s.WithLaneSpeedLimit(at, 0f))));
            if (lane.Direction != LaneDirection.Both)
            {
                LaneDirection way = lane.Direction;
                row.Add(LaneEditorHud.LaneButton("arrow-left-right", Translations.Mark("The same limit on every lane this way"), false, true,
                    () => context.Edit(s => s.WithDirectionSpeedLimit(way, own ? lane.SpeedLimit : 0f))));
            }

            return row;
        }

        /// <summary>A toggle for each road user the lane's kind carries; the lane is signed for those on.</summary>
        static VisualElement UsersRow(LaneEditorContext context, CrossSection section, int at, LaneSpec lane)
        {
            var row = Ui.Box("os-row", "os-lane-row");
            var lead = new Icon("signpost").Classes("os-lead");
            Ui.LocaliseTooltip(lead, "Who may use this lane");
            row.Add(lead);
            LaneVehicles kind = LaneRules.KindVehicles(lane.Type);
            LaneVehicles on = section.LaneVehiclesOf(at);
            foreach ((LaneVehicles vehicle, string icon, string name) in Users)
            {
                if ((kind & vehicle) == 0) continue;
                bool alone = !LaneRules.CanSign(lane.Type, on ^ vehicle);
                row.Add(LaneEditorHud.LaneButton(icon, name, (on & vehicle) != 0, !alone,
                    () => context.Edit(s => s.ToggleLaneVehicle(at, vehicle))));
            }

            row.Add(Ui.Box("os-lane-gap"));
            row.Add(LaneEditorHud.LaneButton("undo-2", Translations.Mark("Everyone this kind of lane carries"), false, LaneRules.HasOwnVehicles(lane.Type, lane.Vehicles),
                () => context.Edit(s => s.WithLaneVehicles(at, LaneVehicles.None))));
            return row;
        }
    }
}
