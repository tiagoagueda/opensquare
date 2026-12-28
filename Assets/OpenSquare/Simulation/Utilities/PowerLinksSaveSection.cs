using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Utilities;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Whose each converter station and direct-current cable is, where a private company owns it (issue #1756). A section
    /// of its own, read after the utilities (150). A save without it opens with none, as before.
    /// </summary>
    [SaveSection]
    public sealed class PowerLinksSaveSection : SaveSection
    {
        public const string SectionId = "utilities.power-links";

        const int MaxOwned = 1_000_000;

        public override string Id => SectionId;
        public override int Version => 1;

        public override int Order => 526;

        public override void Write(SaveWriter w)
        {
            var owned = new List<Entity>();
            foreach (ComponentType kind in new[] { ComponentType.ReadOnly<UtilityFacility>(), ComponentType.ReadOnly<UtilityLine>() })
            {
                foreach (Entity e in w.Owned(kind))
                {
                    if (PowerLinkCompanies.OwnerOf(w.EntityManager, e) != null) owned.Add(e);
                }
            }

            w.Out.Write(owned.Count);
            foreach (Entity e in owned)
            {
                w.WriteEntity(e);
                w.Out.Write(PowerLinkCompanies.OwnerOf(w.EntityManager, e));
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            if (count < 0 || count > MaxOwned) throw new InvalidDataException($"the save has {count} parts of companies' direct-current links");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                string owner = r.In.ReadString();
                if (e != Entity.Null) PowerLinkCompanies.Give(r.EntityManager, e, owner);
            }
        }

        public override void ReadMissing(SaveReader r)
        {
        }
    }
}
