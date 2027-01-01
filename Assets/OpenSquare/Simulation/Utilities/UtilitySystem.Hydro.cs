using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Hydropower at dams in the utility solve (issue #396, <see cref="HydroSession"/>):
    /// before the power is set up each hydro plant is linked to its dam (run-of-river
    /// plants read what the dam lets down the river; large hydro and pumped storage
    /// read the reservoir through their hooks); after the power solve what each gave
    /// and took sets the dam's turbine and pump draws for the dams' next step.
    /// </summary>
    public partial class UtilitySystem
    {
        /// <summary>
        /// Links the hydro plants to their dams for this solve; run-of-river plants at a dam get their share in
        /// <paramref name="riverAt"/>, and a plant that needs a dam and has none in reach gives nothing (issue #1813).
        /// </summary>
        static void PrepareHydro(List<FacilityRef> facilities, Dictionary<Entity, int> riverAt)
        {
            HydroSession.Begin();
            foreach (FacilityRef f in facilities)
            {
                if (!HydroPower.IsHydro(f.Type)) continue;
                if (!HydroSession.Link(f.Data.Position.x, f.Data.Position.z, f.Data.Position.y, f.Type, out Dam _, out HydroSite _) &&
                    MapSession.HasMap && HydroPower.NeedsDam(f.Type))
                {
                    HydroSession.StopWithoutDam(f.Data.Position.x, f.Data.Position.z);
                }
            }

            HydroSession.Share();
            foreach (FacilityRef f in facilities)
            {
                if (!HydroPower.IsHydro(f.Type) || f.Type.Output != OutputProfile.RiverFlow) continue;
                if (!HydroSession.TryGet(f.Data.Position.x, f.Data.Position.z, out Dam _, out HydroSite site)) continue;
                int permille = HydroPower.RunOfRiverPermille(site, f.Type, HydroSession.ShareAt(f.Data.Position.x, f.Data.Position.z));
                if (permille >= 0) riverAt[f.Entity] = permille;
            }
        }

        /// <summary>River waterworks with only sea water by them, which they cannot make drinkable, at this solve.</summary>
        readonly HashSet<Entity> m_OnSeaWater = new HashSet<Entity>();

        /// <summary>
        /// Finds the works for fresh water that stand by the sea and by no river, lake or reservoir (issue #1813): placed
        /// before such sites were refused. They stop. One with a river's line in reach (<paramref name="riverAt"/>) has fresh water.
        /// </summary>
        void FindWorksOnSeaWater(List<FacilityRef> facilities, Dictionary<Entity, int> riverAt)
        {
            m_OnSeaWater.Clear();
            if (!MapSession.HasMap) return;
            foreach (FacilityRef f in facilities)
            {
                if (f.Type.Kind != UtilityKind.Water || f.Type.Role != FacilityRole.Producer || f.Type.Site != SiteRequirement.FreshWater || riverAt.ContainsKey(f.Entity)) continue;
                float reach = f.Type.Size * 0.5f + UtilityEditor.WaterReach;
                if (!UtilityEditor.HasWaterNearby(f.Data.Position, reach, SiteRequirement.FreshWater) &&
                    UtilityEditor.HasWaterNearby(f.Data.Position, reach, SiteRequirement.Sea))
                {
                    m_OnSeaWater.Add(f.Entity);
                }
            }
        }

        /// <summary>Tells the player of each facility that stopped because of where it stands, once (issue #1813, <see cref="SiteStopSession"/>), also if a disaster has it <paramref name="away"/> for a while.</summary>
        void NotifySiteStops(long now, List<FacilityRef> facilities, List<string> away)
        {
            var stopped = new List<(string key, string why, FacilityRef f)>();
            var keys = new List<string>();
            foreach (FacilityRef f in facilities)
            {
                string why = null;
                if (HydroPower.NeedsDam(f.Type) && HydroSession.IsWithoutDam(f.Data.Position.x, f.Data.Position.z))
                {
                    // TRANSLATORS: The text of a notice. {0} is a distance, such as "800 m"
                    why = Translations.T("No dam stands near it, so it has no water to make electricity from. Build a dam within {0} of it, or pull it down.",
                        Core.Setup.DisplayUnits.Length(HydroPower.PowerhouseReachM));
                }
                else if (m_WithoutRiver.Contains(f.Entity))
                {
                    // TRANSLATORS: The text of a notice about a small hydroelectric plant
                    why = Translations.T("No river runs by it, so no water falls to its turbines. Pull it down, and build one by a river or at a dam.");
                }
                else if (m_OnSeaWater.Contains(f.Entity))
                {
                    why = Translations.T("It stands on sea water, which it cannot make fit to drink. Build a desalination plant here, or river works by a river or lake.");
                }

                if (why == null) continue;
                string key = HydroLedger.KeyOf(f.Data.Position.x, f.Data.Position.z);
                stopped.Add((key, why, f));
                keys.Add(key);
            }

            HashSet<string> fresh = SiteStopSession.Update(keys, away);
            stopped.Sort((a, b) => string.CompareOrdinal(a.key, b.key));
            foreach ((string key, string why, FacilityRef f) in stopped)
            {
                if (!fresh.Contains(key)) continue;
                // TRANSLATORS: The title of a notice. {0} is the name of a power station or waterworks, such as "Hydroelectric power station, 40 MW"
                NotificationFeed.Post(now, NotificationArea.Utilities, Importance.Warning, Translations.T("Stopped: {0}", f.Type.ShownName), why, f.Data.Position);
            }
        }

        /// <summary>What each linked hydro plant gave and took at this solve becomes its dam's draws (before the rivers' exchanges are set).</summary>
        static void KeepHydro(List<FacilityRef> facilities, Dictionary<Entity, int> powerSource, PowerResult pr, long nowMs, long elapsedMs)
        {
            foreach (FacilityRef f in facilities)
            {
                if (!HydroPower.IsHydro(f.Type)) continue;
                bool solved = powerSource.TryGetValue(f.Entity, out int ps);
                long output = solved ? pr.SourceOutput[ps] : 0;
                long charge = solved && pr.SourceCharge != null ? pr.SourceCharge[ps] : 0;
                HydroSession.Dispatched(f.Data.Position.x, f.Data.Position.z, output, charge, nowMs, elapsedMs);
            }

            HydroSession.End();
        }
    }
}
