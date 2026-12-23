using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Utilities;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Private telecom operators (issue #1412): the prices each set, and whose
    /// each mast and cable is. A section of its own, read after the utilities
    /// (150), so their layout is left alone. A save without it opens with
    /// customary prices and every mast and cable the layer owner's, as before.
    /// </summary>
    [SaveSection]
    public sealed class TelecomOperatorsSaveSection : SaveSection
    {
        public const string SectionId = "utilities.telecom-operators";

        const int MaxOwned = 10_000_000;

        public override string Id => SectionId;
        public override int Version => 1;

        /// <summary>After the companies' accounts (515).</summary>
        public override int Order => 517;

        public override void Write(SaveWriter w)
        {
            TelecomOperators.Current.Write(w.Out);
            EntityManager em = w.EntityManager;
            List<Entity> owned = Owned(w, ComponentType.ReadOnly<UtilityFacility>());
            owned.AddRange(Owned(w, ComponentType.ReadOnly<UtilityLine>()));
            w.Out.Write(owned.Count);
            foreach (Entity e in owned)
            {
                w.WriteEntity(e);
                w.Out.Write(TelecomCompanies.OwnerOf(em, e));
            }
        }

        static List<Entity> Owned(SaveWriter w, ComponentType kind)
        {
            List<Entity> all = w.Owned(kind);
            var owned = new List<Entity>();
            foreach (Entity e in all)
            {
                if (TelecomCompanies.OwnerOf(w.EntityManager, e) != null) owned.Add(e);
            }

            return owned;
        }

        public override void Read(SaveReader r)
        {
            TelecomOperators.Replace(TelecomOperators.Read(r.In));
            int count = r.In.ReadInt32();
            if (count < 0 || count > MaxOwned) throw new InvalidDataException($"the save has {count} telecom operators' masts and cables");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                string owner = r.In.ReadString();
                if (e != Entity.Null) TelecomCompanies.Give(r.EntityManager, e, owner);
            }
        }

        public override void ReadMissing(SaveReader r) => TelecomOperators.Reset();
    }
}
