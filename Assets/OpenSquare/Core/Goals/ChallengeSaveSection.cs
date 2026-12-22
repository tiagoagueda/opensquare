using System.IO;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Core.Goals
{
    /// <summary>The world's challenge book (issue #651), on one entity nothing refers to.</summary>
    public sealed class ChallengeBookState : IComponentData
    {
        public ChallengeBook Book = new ChallengeBook();

        /// <summary>This world's book, made empty on first use.</summary>
        public static ChallengeBook Of(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(ChallengeBookState));
            if (!q.IsEmpty) return em.GetComponentData<ChallengeBookState>(q.GetSingletonEntity()).Book;
            Entity e = em.CreateEntity();
            em.SetName(e, "Challenges"); // i18n-ignore: entity name for the debugger
            var state = new ChallengeBookState();
            em.AddComponentData(e, state);
            return state.Book;
        }

        /// <summary>This world's book, or null before it is made (readers outside the simulation never make it).</summary>
        public static ChallengeBook Find(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(ChallengeBookState));
            return q.IsEmpty ? null : em.GetComponentData<ChallengeBookState>(q.GetSingletonEntity()).Book;
        }

        /// <summary>Replaces the book (a load).</summary>
        public static void Set(EntityManager em, ChallengeBook book)
        {
            Of(em); // makes the entity when there is none
            using EntityQuery q = em.CreateEntityQuery(typeof(ChallengeBookState));
            em.GetComponentData<ChallengeBookState>(q.GetSingletonEntity()).Book = book ?? new ChallengeBook();
        }
    }

    /// <summary>
    /// Saves the challenges (issue #651): the book (<see cref="ChallengeBook.Write"/>)
    /// and the served shares of the last services assignment
    /// (<see cref="ServedShareState"/>), so a loaded game judges goals on the
    /// same figures. A save without it starts with an empty book and works the
    /// shares out on its first tick. Under 2 kB.
    /// </summary>
    [SaveSection]
    public sealed class ChallengeSaveSection : SaveSection
    {
        public override string Id => "goals.challenges";
        public override int Version => 1;
        public override int Order => 557; // after rules.state

        public override void Write(SaveWriter w)
        {
            BinaryWriter o = w.Out;
            EntityManager em = w.EntityManager;
            (ChallengeBookState.Find(em) ?? new ChallengeBook()).Write(o);
            ServedShareState shares = ServedShareState.Find(em);
            bool known = shares != null && shares.Known;
            o.Write(known);
            o.Write(ServedShares.Stats.Count);
            for (int k = 0; k < ServedShares.Stats.Count; k++)
            {
                o.Write(ServedShares.Stats[k].stat);
                o.Write(known ? shares.Bp[k] : 0);
            }
        }

        public override void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            EntityManager em = r.EntityManager;
            ChallengeBookState.Set(em, ChallengeBook.Read(i));
            bool known = i.ReadBoolean();
            int count = r.ReadCount(5, 256, "the served shares");
            ServedShareState shares = ServedShareState.Of(em);
            for (int k = 0; k < shares.Bp.Length; k++) shares.Bp[k] = 0;
            bool all = true;
            var seen = new bool[shares.Bp.Length];
            for (int n = 0; n < count; n++)
            {
                string stat = i.ReadString();
                int bp = i.ReadInt32();
                for (int k = 0; k < ServedShares.Stats.Count; k++)
                {
                    if (ServedShares.Stats[k].stat != stat) continue;
                    shares.Bp[k] = System.Math.Max(0, System.Math.Min(10_000, bp));
                    seen[k] = true;
                }
            }

            foreach (bool s in seen) all &= s;
            // A share this save did not have is worked out on the first tick, with the others.
            shares.Known = known && all;
        }

        public override void ReadMissing(SaveReader r)
        {
            ChallengeBookState.Set(r.EntityManager, new ChallengeBook());
            ServedShareState.Of(r.EntityManager).Known = false;
        }
    }
}
