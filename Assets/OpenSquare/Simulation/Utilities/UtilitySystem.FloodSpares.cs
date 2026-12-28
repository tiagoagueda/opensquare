using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// What floods used to spare (issue #1815): utility facilities, stopped
    /// and damaged by deep water (<see cref="FacilityFlood"/>), and crops
    /// (<see cref="CropFlood"/>). Both read the flood depth raster, so flood
    /// walls and raised ground keep them dry.
    /// </summary>
    public partial class UtilitySystem
    {
        /// <summary>Names a notice lists at most.</summary>
        const int FloodNames = 4;

        /// <summary>Stops the facilities under deep water, raises their damage by its depth and lets those that have dried out run again. Whether water stands in any.</summary>
        static bool FloodFacilities(EntityManager em, long now, NativeArray<Entity> entities, NativeArray<UtilityFacility> facilities, NumberLayer floodDepth,
            ref FloodLosses step, ref float3? where, ref bool changed)
        {
            Dictionary<Entity, FloodDamageRecord> records = FloodDamageSession.Facilities;
            List<int> stopped = null, back = null;
            bool wet = false;
            for (int i = 0; i < entities.Length; i++)
            {
                float3 at = facilities[i].Position;
                bool had = records.TryGetValue(entities[i], out FloodDamageRecord record);
                float surface = FloodDepthSession.SurfaceAt(floodDepth, at.x, at.z);
                float wave = DamSafetySession.WaveSurfaceAt(at.x, at.z);
                if (float.IsNaN(surface) || wave > surface) surface = wave;
                if (!had && float.IsNaN(surface)) continue;
                FacilityType type = UtilityCatalog.Facility(facilities[i].Type.ToString());
                bool harmed = FacilityFlood.Harms(type);
                long depthMm = float.IsNaN(surface) || !harmed ? 0 : math.max(0L, (long)math.round((surface - at.y) * 1000f));
                bool deeper = FacilityFlood.Step(ref record, harmed ? FacilityFlood.SiteOf(type) : default, depthMm, now, out bool off);
                if (deeper)
                {
                    DamageOutcome hit = DisasterDamage.Hit(em, entities[i], record.DamagePermille, DisasterHazard.Water, raise: true);
                    record.ChargedCents += hit.AddedCostCents;
                    step.CityCents += hit.AddedCostCents;
                    where ??= at;
                    changed = true;
                }

                wet |= record.Wet;
                if (off)
                {
                    records[entities[i]] = record;
                    if (!had) (stopped ??= new List<int>()).Add(i);
                }
                else if (had)
                {
                    records.Remove(entities[i]);
                    changed = true;
                    if (!DisasterDamage.IsCut(entities[i])) (back ??= new List<int>()).Add(i);
                }
            }

            if (records.Count > 0)
            {
                // Pulled down while stopped.
                List<Entity> gone = null;
                foreach (Entity e in records.Keys)
                {
                    if (!em.Exists(e)) (gone ??= new List<Entity>()).Add(e);
                }

                if (gone != null)
                {
                    foreach (Entity e in gone) records.Remove(e);
                    changed = true;
                }
            }

            if (stopped != null)
            {
                step.Facilities += stopped.Count;
                NotificationFeed.Post(now, NotificationArea.Utilities, Importance.Critical,
                    // TRANSLATORS: The title of a notice. {0} is how many power stations, substations or waterworks a flood stopped
                    Translations.N(stopped.Count, "Flood water stopped {0} utility site", "Flood water stopped {0} utility sites"),
                    // TRANSLATORS: The text of a notice. {0} is a list of names, such as "Substation, Water treatment works"
                    Translations.T("Off, because flood water stands in it: {0}. It runs again some days after the water has gone, once it is dried, cleaned and tested. Flood walls or higher ground keep a site dry.",
                        FloodedNames(stopped, facilities)), facilities[stopped[0]].Position);
            }

            if (back != null)
            {
                NotificationFeed.Post(now, NotificationArea.Utilities, Importance.Info,
                    // TRANSLATORS: The title of a notice. {0} is how many power stations, substations or waterworks run again after a flood
                    Translations.N(back.Count, "{0} utility site runs again after the flood", "{0} utility sites run again after the flood"),
                    FloodedNames(back, facilities), facilities[back[0]].Position);
            }

            return wet;
        }

        static string FloodedNames(List<int> which, NativeArray<UtilityFacility> facilities)
        {
            var names = new List<string>();
            for (int k = 0; k < which.Count && k < FloodNames; k++) names.Add(UtilityCatalog.Facility(facilities[which[k]].Type.ToString())?.ShownName);
            string list = string.Join(", ", names);
            int more = which.Count - names.Count;
            // TRANSLATORS: The end of a list of names. {0} is the list so far, {1} how many more there are
            return more > 0 ? Translations.T("{0} and {1} more", list, more) : list;
        }

        /// <summary>Spoils the crops under flood water by its depth, how long it stands and how warm it is. Whether any field is losing some.</summary>
        static bool FloodFields(long now, long elapsedMs, WeatherSample weather, NumberLayer floodDepth, ref FloodLosses step, ref float3? where)
        {
            FarmFields fields = FarmingSession.Current;
            if (floodDepth == null || floodDepth.IsEmpty || fields == null || fields.Count == 0) return false;
            // With no time gone by (a solve while the game is paused) nothing is lost, but fields under water still are.
            int fresh = 0;
            bool losing = false;
            float3? first = null;
            fields.Spoil(f =>
            {
                int drowned = Drowned(floodDepth, f);
                if (drowned <= 0) return 0;
                losing = true;
                int loss = CropFlood.LossPermille(f.Crop, drowned, weather.TemperatureDeci - (int)math.round(f.CoolerBy * 10f), now - elapsedMs, now);
                if (loss > 0 && FloodDamageSession.Fields.Add(f.Id))
                {
                    fresh++;
                    first ??= new float3(f.X, 0f, f.Z);
                }

                return loss;
            });
            step.Fields += fresh;
            where ??= first;
            return losing;
        }

        /// <summary>How hard the flood is on a field, thousandths: the mean at its middle and half way to each corner.</summary>
        static int Drowned(NumberLayer floodDepth, in FarmField f)
        {
            int sum = CropFlood.DepthPermille(FloodDepth.DepthMmAt(floodDepth, f.X, f.Z));
            for (int k = 0; k < 4; k++)
            {
                float across = f.HalfWidth * ((k & 1) == 0 ? -0.5f : 0.5f), along = f.HalfDepth * ((k & 2) == 0 ? -0.5f : 0.5f);
                sum += CropFlood.DepthPermille(FloodDepth.DepthMmAt(floodDepth,
                    f.X + f.ForwardZ * across + f.ForwardX * along, f.Z - f.ForwardX * across + f.ForwardZ * along));
            }

            return sum / 5;
        }

        /// <summary>The facilities and fields of a flood's report, after its buildings and streets; empty when it spared them.</summary>
        static string SparesText(in FloodLosses flood)
        {
            string text = string.Empty;
            // TRANSLATORS: A sentence in a flood's report. {0} is how many power stations, substations or waterworks it stopped
            if (flood.Facilities > 0) text += " " + Translations.N(flood.Facilities, "It stopped {0} utility site.", "It stopped {0} utility sites.");
            // TRANSLATORS: A sentence in a flood's report. {0} is how many farm fields lost crops
            if (flood.Fields > 0) text += " " + Translations.N(flood.Fields, "Crops were lost on {0} field.", "Crops were lost on {0} fields.");
            return text;
        }
    }
}
