using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    // The region's say on the town's proposals (issue #1408): an approval may ask its opinion
    // (region_opinion) and a decision may be left to it (by = "region", Approver.Region, in the
    // rule's own byte). Each proposal that asks for the region's opinion or has had it keeps both
    // here, saved from politics version 14 after everything else.

    public sealed partial class PoliticsWorld
    {
        void WriteRegionOpinions(BinaryWriter o)
        {
            List<Proposal> asked = m_Proposals.Concat(m_SettledHistory).Where(p => p.Rule.RegionOpinion || p.RegionOpinion != 0).ToList();
            o.Write(asked.Count);
            foreach (Proposal p in asked)
            {
                o.Write(p.Id);
                o.Write(p.Rule.RegionOpinion);
                o.Write(p.RegionOpinion);
            }
        }

        void ReadRegionOpinions(BinaryReader i)
        {
            int count = i.ReadInt32();
            int all = m_Proposals.Count + m_SettledHistory.Count;
            if (count < 0 || count > all)
            {
                throw new InvalidDataException($"politics save has the region's opinion on {count} of {all} proposals");
            }

            for (int k = 0; k < count; k++)
            {
                int id = i.ReadInt32();
                bool asked = i.ReadBoolean();
                int opinion = i.ReadInt32();
                Proposal p = m_Proposals.FirstOrDefault(x => x.Id == id) ?? m_SettledHistory.FirstOrDefault(x => x.Id == id);
                if (p == null || opinion < -1 || opinion > 1)
                {
                    throw new InvalidDataException($"politics save has the region's opinion {opinion} on proposal {id}, which it does not have");
                }

                ApprovalRule rule = p.Rule;
                rule.RegionOpinion = asked;
                p.Rule = rule;
                p.RegionOpinion = opinion;
            }
        }
    }
}
