using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// References to entities in a save (#1348): a trip's household that moved
    /// away while the trip was on its way is dropped without a warning; a
    /// living entity no section owns still warns, and says which section and
    /// what the entity is. Unity only.
    /// </summary>
    public class SaveWriterTests
    {
        struct Probe : IComponentData
        {
            public int Value;
        }

        sealed class Refs : SaveSection
        {
            public Entity Target;
            public bool MayBeGone;
            public override string Id => "test.refs";
            public override int Version => 1;

            public override void Write(SaveWriter w)
            {
                if (MayBeGone) w.WriteEntityOrGone(Target);
                else w.WriteEntity(Target);
            }

            public override void Read(SaveReader r) => r.In.ReadUInt64();
        }

        World m_World;

        [SetUp]
        public void SetUp() => m_World = new World("save writer test");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        (List<string> warnings, ulong written) Save(Entity target, bool mayBeGone)
        {
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(m_World.EntityManager, new SaveSection[] { new Refs { Target = target, MayBeGone = mayBeGone } }, warnings);
            SaveChunk refs = chunks.Find(c => c.Id == "test.refs");
            using var r = new BinaryReader(new MemoryStream(refs.Data));
            return (warnings, r.ReadUInt64());
        }

        [Test]
        public void AHouseholdThatMovedAwayIsDroppedWithoutAWarning()
        {
            EntityManager em = m_World.EntityManager;
            Entity household = em.CreateEntity(typeof(Probe));
            em.DestroyEntity(household);

            (List<string> warnings, ulong written) = Save(household, mayBeGone: true);
            Assert.That(written, Is.EqualTo(0UL));
            Assert.That(warnings, Is.Empty);
        }

        [Test]
        public void ALivingEntityNoSectionOwnsStillWarnsAndSaysWhatItIs()
        {
            EntityManager em = m_World.EntityManager;
            Entity loose = em.CreateEntity(typeof(Probe));

            foreach (bool mayBeGone in new[] { false, true })
            {
                (List<string> warnings, ulong written) = Save(loose, mayBeGone);
                Assert.That(written, Is.EqualTo(0UL));
                Assert.That(warnings.Count, Is.EqualTo(1), "may be gone: " + mayBeGone);
                Assert.That(warnings[0], Does.Contain("test.refs writing"));
                Assert.That(warnings[0], Does.Contain("Probe"));
            }
        }

        [Test]
        public void AGoneEntityAPlainReferencePointsAtStillWarns()
        {
            EntityManager em = m_World.EntityManager;
            Entity gone = em.CreateEntity(typeof(Probe));
            em.DestroyEntity(gone);

            (List<string> warnings, ulong _) = Save(gone, mayBeGone: false);
            Assert.That(warnings.Count, Is.EqualTo(1));
            Assert.That(warnings[0], Does.Contain("no longer exists"));
        }
    }
}
