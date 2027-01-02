using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Core.Economy
{
    /// <summary>What a firm is short of (issue #753).</summary>
    public enum FirmNeedKind : byte
    {
        /// <summary>Fewer workers than it wants, at one skill level.</summary>
        Workers,

        /// <summary>Its shop, service or office sells far less than its workers could.</summary>
        Customers,

        /// <summary>A factory or farm whose stock piles up unsold.</summary>
        Buyers,

        /// <summary>Power, water or broadband holds its work back.</summary>
        Utilities,

        /// <summary>A factory or works with less than a day of one of the goods it makes from (issue #753).</summary>
        Inputs,

        /// <summary>Its building has gone and it has found no other (issue #1784).</summary>
        Premises,
    }

    /// <summary>What would help a firm in need; the panel puts it in words.</summary>
    public enum FirmHelp : byte
    {
        /// <summary>Nobody of that skill is looking for work: homes for such people, or schooling, bring them.</summary>
        NoOneLooking,

        /// <summary>People of that skill are looking but cannot reach it: roads or transit between their homes and the firm.</summary>
        OutOfReach,

        /// <summary>Homes, and better roads or transit, near it bring customers.</summary>
        MoreCustomers,

        /// <summary>Roads, rail, a port or an airport let its goods reach buyers.</summary>
        FreightLinks,

        /// <summary>Restore what it lacks.</summary>
        RestoreUtilities,

        /// <summary>Its supplier is out of reach or has none: a maker of the good, and roads, rail, a port or an airport between them.</summary>
        SupplierLinks,

        /// <summary>Premises of its kind standing empty, or land zoned for them.</summary>
        EmptyPremises,

        /// <summary>What it lacks is on the way and takes days (issue #1694): a maker nearer by, quicker roads or railways, more bays.</summary>
        SlowDeliveries,
    }

    /// <summary>One firm's need and what would help (issue #753).</summary>
    public readonly struct FirmNeed
    {
        public readonly Firm Firm;
        public readonly FirmNeedKind Kind;
        public readonly FirmHelp Help;

        /// <summary>For <see cref="FirmNeedKind.Workers"/>: the skill level short of workers.</summary>
        public readonly SkillLevel Skill;

        /// <summary>For <see cref="FirmNeedKind.Workers"/>: how many are missing. Otherwise 0.</summary>
        public readonly int Missing;

        /// <summary>For <see cref="FirmNeedKind.Inputs"/>: the good it is short of (an index into the catalogue). Otherwise -1.</summary>
        public readonly int Good;

        /// <summary>For <see cref="FirmHelp.SlowDeliveries"/>: the calendar days an order of the good is on the way. Otherwise 0.</summary>
        public readonly int Days;

        public FirmNeed(Firm firm, FirmNeedKind kind, FirmHelp help, SkillLevel skill, int missing, int good = -1, int days = 0)
        {
            Days = days;
            Good = good;
            Firm = firm;
            Kind = kind;
            Help = help;
            Skill = skill;
            Missing = missing;
        }
    }

    public sealed partial class EconomyWorld
    {
        /// <summary>Days a firm trades before it is judged on its custom: a new shop has not had time to sell.</summary>
        public const int NeedsGraceDays = 30;

        /// <summary>Days on the way from which a firm short of a good is told that its deliveries are slow.</summary>
        public const int SlowDeliveryDays = 2;

        /// <summary>
        /// The firms short of workers or customers, worst first, with what would
        /// help each: the most workers missing, then the others, then by firm id,
        /// so two machines list them alike. At most <paramref name="max"/>.
        /// A firm may appear more than once (workers at two skill levels).
        /// </summary>
        public List<FirmNeed> FirmsInNeed(int max = 200)
        {
            var needs = new List<FirmNeed>();
            foreach (Firm f in m_Firms)
            {
                if (f.State != FirmState.Active) continue;
                AddNeeds(f, needs);
            }

            needs.Sort(CompareNeeds);
            if (needs.Count > max) needs.RemoveRange(max, needs.Count - max);
            return needs;
        }

        /// <summary>The needs of one firm, appended to <paramref name="into"/>.</summary>
        public void AddNeeds(Firm f, List<FirmNeed> into)
        {
            if (f.State != FirmState.Active) return;
            if (!f.HasPremises)
            {
                into.Add(new FirmNeed(f, FirmNeedKind.Premises, FirmHelp.EmptyPremises, SkillLevel.Basic, 0));
                return; // nothing else helps before that
            }

            if (f.Hindered != null) into.Add(new FirmNeed(f, FirmNeedKind.Utilities, FirmHelp.RestoreUtilities, SkillLevel.Basic, 0));

            // Inputs: a works that has workers but under a day of something it makes from stands idle part of the day.
            if (f.Workers > 0 && f.Industry.Kind != IndustryKind.Retail)
            {
                foreach (GoodRate r in f.Industry.Inputs)
                {
                    if (Catalog.Goods[r.Good].IsService) continue;
                    long daily = r.MuKept(f.Workers);
                    if (daily <= 0 || f.Stock[r.Good] >= daily) continue;

                    // With a day's use or more on the way it has a supplier: what it lacks is a quicker one (#1694).
                    int days = f.DeliveryDays[r.Good];
                    bool slow = days >= SlowDeliveryDays && f.InTransit[r.Good] >= daily;
                    into.Add(new FirmNeed(f, FirmNeedKind.Inputs, slow ? FirmHelp.SlowDeliveries : FirmHelp.SupplierLinks, SkillLevel.Basic, 0, r.Good, slow ? days : 0));
                }
            }

            // Workers: a gap of a tenth of the posts or more, like the review's "staffed" test.
            if (f.Workers * 10 < f.TargetWorkers * 9)
            {
                for (int s = 0; s < GoodDef.SkillCount; s++)
                {
                    int missing = f.TargetAt((SkillLevel)s) - f.WorkersAt((SkillLevel)s);
                    if (missing <= 0) continue;
                    FirmHelp help = Labour[s].Seekers > 0 ? FirmHelp.OutOfReach : FirmHelp.NoOneLooking;
                    into.Add(new FirmNeed(f, FirmNeedKind.Workers, help, (SkillLevel)s, missing));
                }
            }

            // Customers: not for a firm still finding its feet, nor one nobody works in.
            bool settled = NowMs - f.FoundedMs >= NeedsGraceDays * GameCalendar.MsPerDay;
            if (settled && f.Workers > 0 && DemandIsWeak(f))
            {
                bool shop = f.Industry.Kind == IndustryKind.Retail || f.Industry.Kind == IndustryKind.Service || f.Industry.Kind == IndustryKind.Office;
                into.Add(shop
                    ? new FirmNeed(f, FirmNeedKind.Customers, FirmHelp.MoreCustomers, SkillLevel.Basic, 0)
                    : new FirmNeed(f, FirmNeedKind.Buyers, FirmHelp.FreightLinks, SkillLevel.Basic, 0));
            }
        }

        static int CompareNeeds(FirmNeed a, FirmNeed b)
        {
            int c = b.Missing.CompareTo(a.Missing);
            if (c != 0) return c;
            c = a.Kind.CompareTo(b.Kind);
            if (c != 0) return c;
            c = a.Firm.Id.CompareTo(b.Firm.Id);
            return c != 0 ? c : a.Skill.CompareTo(b.Skill);
        }

        /// <summary>
        /// Residents working in the regions, by region, the most first (issue #682): how many, their monthly pay
        /// together, and the region. Regions nobody works in are left out.
        /// </summary>
        public List<OutCommuterRegion> OutCommutersByRegion()
        {
            var counts = new Dictionary<int, OutCommuterRegion>();
            foreach (OutsideJob j in OutsideJobs.Workers)
            {
                counts.TryGetValue(j.RegionId, out OutCommuterRegion r);
                r.RegionId = j.RegionId;
                r.Workers++;
                r.MonthlyWagesCents += j.MonthlyWageCents;
                r.BySkill[(int)j.Skill]++;
                counts[j.RegionId] = r;
            }

            var list = new List<OutCommuterRegion>(counts.Values);
            list.Sort((a, b) =>
            {
                int c = b.Workers.CompareTo(a.Workers);
                return c != 0 ? c : a.RegionId.CompareTo(b.RegionId);
            });
            return list;
        }
    }

    /// <summary>The residents working in one region (issue #682).</summary>
    public struct OutCommuterRegion
    {
        public int RegionId;
        public int Workers;
        public long MonthlyWagesCents;

        int[] m_BySkill;

        /// <summary>Workers by <see cref="SkillLevel"/>.</summary>
        public int[] BySkill => m_BySkill ??= new int[GoodDef.SkillCount];
    }

    /// <summary>Counting and sorting the list of firms in need for the panel and the statistics window (issue #753).</summary>
    public static class FirmNeedLists
    {
        /// <summary>How many needs there are of each kind, indexed by <see cref="FirmNeedKind"/>.</summary>
        public static int[] CountByKind(IEnumerable<FirmNeed> needs)
        {
            var counts = new int[Enum.GetValues(typeof(FirmNeedKind)).Length];
            if (needs != null)
            {
                foreach (FirmNeed n in needs) counts[(int)n.Kind]++;
            }

            return counts;
        }

        /// <summary>The needs of one kind, in the order given; every kind when <paramref name="kind"/> is null.</summary>
        public static List<FirmNeed> OfKind(IEnumerable<FirmNeed> needs, FirmNeedKind? kind)
        {
            var list = new List<FirmNeed>();
            if (needs == null) return list;
            foreach (FirmNeed n in needs)
            {
                if (kind == null || n.Kind == kind.Value) list.Add(n);
            }

            return list;
        }
    }
}
