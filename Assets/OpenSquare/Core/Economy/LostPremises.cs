using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Economy
{
    /// <summary>
    /// Premises that can go: optional, for an <see cref="IFirmSites"/> whose
    /// buildings are pulled down, burn or fall into ruin. Stand-ins that keep
    /// their sites for ever leave it out, and no firm loses its place there.
    /// </summary>
    public interface IPremisesRegister
    {
        /// <summary>Adds the id of every site that still stands, taken or not.</summary>
        void GetSiteIds(HashSet<int> into);
    }

    /// <summary>
    /// Firms whose building has gone (issue #1784). Each morning a firm whose
    /// site no longer stands leaves it, and looks for other premises of its
    /// kind: for all the workers it wants, else for those it has, else for the
    /// fewest it can work with, laying off who does not fit. Until it finds
    /// some it makes, orders, sells and hires nothing, and pays its staff. After a whole
    /// month without, the review closes it (<see cref="ClosureReason.LostPremises"/>).
    /// Only one that owned its building is paid for it, when the municipality pulls it down (<see cref="CompensateFirm"/>). A firm without premises is saved with site -1; in a
    /// save from before, it is found out the first morning.
    /// </summary>
    public sealed partial class EconomyWorld
    {
        readonly HashSet<int> m_SitesStanding = new HashSet<int>();

        // This morning's hopeless searches: by land use, pollution class and resource, the smallest floor area nothing was found for.
        readonly Dictionary<(string, int, string), int> m_NoneFrom = new Dictionary<(string, int, string), int>();

        void CheckPremises()
        {
            if (Services.Sites is IPremisesRegister register)
            {
                m_SitesStanding.Clear();
                register.GetSiteIds(m_SitesStanding);
                foreach (Firm f in m_Firms)
                {
                    if (f.State != FirmState.Active || !f.HasPremises || m_SitesStanding.Contains(f.SiteId)) continue;
                    f.SiteId = Firm.NoSite;
                    f.IdleMonths = 0; // counts the month ends without premises from here
                    Budget.Programmes.EndLease(f.Id);
                    m_OfferingDirty = true;
                }
            }

            m_NoneFrom.Clear();
            foreach (Firm f in m_Firms)
            {
                if (f.State == FirmState.Active && !f.HasPremises) FindNewPremises(f);
            }
        }

        void FindNewPremises(Firm f)
        {
            // Each search looks at every building: what found nothing for one firm this morning finds nothing for the next of its kind.
            var kind = (f.Industry.LandUse, f.Industry.PollutionClass, ResourceNeeded(f.Industry));
            foreach (int workers in new[] { f.TargetWorkers, f.Workers, f.Industry.MinWorkers })
            {
                int area = Math.Max(workers, f.Industry.MinWorkers) * f.Industry.FloorAreaPerWorkerM2;
                if (m_NoneFrom.TryGetValue(kind, out int none) && area >= none) continue;
                if (!Services.Sites.TryFindSite(f.Industry.LandUse, f.Industry.PollutionClass, area, ResourceNeeded(f.Industry), f.Position, out FirmSite site))
                {
                    m_NoneFrom[kind] = area;
                    continue;
                }

                MoveInto(f, site, forced: true);
                f.IdleMonths = 0;
                if (f.TargetWorkers > f.Capacity) f.TargetWorkers = f.Capacity;
                LayOff(f, f.Capacity);
                // TRANSLATORS: News in the economy. {0} is the kind of firm, such as "Bakery"; its old building has gone
                m_Events.Add(new EconomyEvent(0, Translations.Mark("{0} lost its premises and moves to others"), null, f.Position, f.Industry.Name));
                return;
            }
        }

        /// <summary>At the month's review of a firm without premises: it closes at the second month end since it lost them, so after a whole month of looking.</summary>
        void ReviewWithoutPremises(Firm f)
        {
            WantPremises(f.Industry, f.TargetWorkers * f.Industry.FloorAreaPerWorkerM2);
            if (++f.IdleMonths < 2) return;
            // TRANSLATORS: News in the economy. {0} is the kind of firm, such as "Bakery"; its building has gone and it found no other
            CloseFirm(f, Translations.Mark("{0} closed: it lost its premises"));
        }
    }
}
