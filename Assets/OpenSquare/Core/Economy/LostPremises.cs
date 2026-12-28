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
    /// Nobody compensates it. A firm without premises is saved with site -1; in a
    /// save from before, it is found out the first morning.
    /// </summary>
    public sealed partial class EconomyWorld
    {
        readonly HashSet<int> m_SitesStanding = new HashSet<int>();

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
                    Budget.Programmes.EndLease(f.Id);
                    m_OfferingDirty = true;
                }
            }

            foreach (Firm f in m_Firms)
            {
                if (f.State == FirmState.Active && !f.HasPremises) FindNewPremises(f);
            }
        }

        void FindNewPremises(Firm f)
        {
            int tried = -1;
            foreach (int workers in new[] { f.TargetWorkers, f.Workers, f.Industry.MinWorkers })
            {
                int area = Math.Max(workers, f.Industry.MinWorkers) * f.Industry.FloorAreaPerWorkerM2;
                if (tried >= 0 && area >= tried) continue;
                tried = area;
                if (!Services.Sites.TryFindSite(f.Industry.LandUse, f.Industry.PollutionClass, area, ResourceNeeded(f.Industry), f.Position, out FirmSite site)) continue;
                MoveInto(f, site);
                if (f.TargetWorkers > f.Capacity) f.TargetWorkers = f.Capacity;
                LayOff(f, f.Capacity);
                // TRANSLATORS: News in the economy. {0} is the kind of firm, such as "Bakery"; its old building has gone
                m_Events.Add(new EconomyEvent(0, Translations.Mark("{0} lost its premises and moves to others"), null, f.Position, f.Industry.Name));
                return;
            }
        }

        /// <summary>At the month's review of a firm without premises: it closes after a whole month in which it could sell nothing.</summary>
        void ReviewWithoutPremises(Firm f)
        {
            WantPremises(f.Industry, f.TargetWorkers * f.Industry.FloorAreaPerWorkerM2);
            if (f.LastMonth.Revenue > 0) return;
            // TRANSLATORS: News in the economy. {0} is the kind of firm, such as "Bakery"; its building has gone and it found no other
            CloseFirm(f, Translations.Mark("{0} closed: it lost its premises"));
        }
    }
}
