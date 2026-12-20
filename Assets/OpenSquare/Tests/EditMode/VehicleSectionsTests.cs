using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The model format for articulated vehicles (#1330, <see cref="VehicleSections"/>): the
    /// [vehicle_sections] table read, refused and written back, the node names, what the glTF
    /// reader finds of them, and the checks that table and model agree.
    /// </summary>
    public class VehicleSectionsTests
    {
        const string Tram = "id = \"tram\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\nwidth_m = 2.65\ndepth_m = 32.0\nheight_m = 3.5\n" +
            "[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 70\npassengers = 200\nrole = \"tram\"\n";
        const string TramSections = "[vehicle_sections]\njoints_m = [10.0, 3.0, -3.0, -10.0]\ncarried_m = [[12.8], [], [0.0], [], [-12.8]]\n";
        const string Bus = "id = \"bendy\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\nwidth_m = 2.55\ndepth_m = 18.0\nheight_m = 3.05\n" +
            "[vehicle]\nmode = \"road\"\nmax_speed_kmh = 80\npassengers = 140\nrole = \"bus\"\n";
        const string BusSections = "[vehicle_sections]\njoints_m = [-2.3]\ncarried_m = [[6.3, 0.4], [-6.8]]\n";

        static string F(double v) => v.ToString(CultureInfo.InvariantCulture);

        /// <summary>A model of boxes: each node's name, the z range of its mesh, and the node it is in (-1: the scene).</summary>
        static GltfInfo Model(double width, double height, params (string name, double z0, double z1, int parent)[] nodes)
        {
            var accessors = new StringBuilder();
            var meshes = new StringBuilder();
            var list = new StringBuilder();
            for (int i = 0; i < nodes.Length; i++)
            {
                (string name, double z0, double z1, int _) = nodes[i];
                string comma = i > 0 ? "," : "";
                accessors.Append($"{comma}{{\"componentType\":5126,\"count\":3,\"type\":\"VEC3\",\"min\":[{F(-width / 2)},0,{F(z0)}],\"max\":[{F(width / 2)},{F(height)},{F(z1)}]}}");
                meshes.Append($"{comma}{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{i}}}}}]}}");
                string children = string.Join(",", Enumerable.Range(0, nodes.Length).Where(c => nodes[c].parent == i));
                list.Append($"{comma}{{\"name\":\"{name}\",\"mesh\":{i}{(children.Length > 0 ? $",\"children\":[{children}]" : "")}}}");
            }

            string roots = string.Join(",", Enumerable.Range(0, nodes.Length).Where(c => nodes[c].parent < 0));
            return GltfInfo.Read(Encoding.UTF8.GetBytes($"{{\"asset\":{{\"version\":\"2.0\"}},\"scene\":0,\"scenes\":[{{\"nodes\":[{roots}]}}],\"nodes\":[{list}],\"meshes\":[{meshes}],\"accessors\":[{accessors}]}}"));
        }

        static GltfInfo TramModel() => Model(2.65, 3.5,
            ("section-1", 10.1, 16, -1), ("section-2", 3.1, 9.9, -1), ("section-3", -2.9, 2.9, -1), ("section-4", -9.9, -3.1, -1), ("section-5", -16, -10.1, -1),
            ("bellows-1", 9.9, 10.1, -1), ("bellows-2", 2.9, 3.1, -1), ("bellows-3", -3.1, -2.9, -1), ("bellows-4", -10.1, -9.9, -1), ("wheel", 12.2, 13.4, 0));

        static string[] Problems(string toml, GltfInfo model) =>
            AssetChecks.Run(AssetDefinition.Parse(toml), model).Where(c => c.Code == "vehicle-sections").Select(c => c.Severity + " " + c.Message).ToArray();

        [Test]
        public void TheTableReadsAndRoundTrips()
        {
            AssetDefinition tram = AssetDefinition.Parse(Tram + TramSections);
            VehicleSections s = tram.Spec.Sections;
            Assert.That(s.Count, Is.EqualTo(5));
            Assert.That(s.Joints, Is.EqualTo(new[] { 10.0, 3.0, -3.0, -10.0 }));
            Assert.That(s.Carried[0], Is.EqualTo(new[] { 12.8 }));
            Assert.That(Enumerable.Range(0, 5).Select(s.IsHung), Is.EqualTo(new[] { false, true, false, true, false }));
            Assert.That(tram.ToToml(), Does.Contain(TramSections), "written as it was read");
            Assert.That(AssetDefinition.Parse(tram.ToToml()).ToToml(), Is.EqualTo(tram.ToToml()));

            AssetDefinition bus = AssetDefinition.Parse(Bus + BusSections);
            Assert.That(bus.Spec.Sections.Carried[0], Is.EqualTo(new[] { 6.3, 0.4 }));
            Assert.That(bus.ToToml(), Does.Contain(BusSections));
            Assert.That(AssetDefinition.Parse(Bus).Spec.Sections, Is.Null, "a vehicle in one piece has none");
            Assert.That(AssetDefinition.Parse(Bus).ToToml(), Does.Not.Contain("vehicle_sections"));
        }

        [Test]
        public void ASectionIsFoundByItsPlaceAndItsNode()
        {
            VehicleSections s = AssetDefinition.Parse(Tram + TramSections).Spec.Sections;
            Assert.That(new[] { 15.0, 5.0, 0.0, -5.0, -15.0 }.Select(s.SectionAt), Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));
            Assert.That(VehicleSections.SectionNumber("section-1"), Is.EqualTo(1));
            Assert.That(VehicleSections.SectionNumber("Section-12.001"), Is.EqualTo(12), "Blender's suffix");
            Assert.That(VehicleSections.BellowsNumber("bellows-2.3"), Is.EqualTo(2), "the third ring at joint 2");
            foreach (string other in new[] { null, "", "section", "section-", "section-one", "section-2b", "bellows-1", "intersection-1" })
            {
                Assert.That(VehicleSections.SectionNumber(other), Is.EqualTo(0), other);
            }

            Assert.That(ModelMotion.FromNodeName("section-1"), Is.EqualTo(PartMotion.None));
            Assert.That(ModelMotion.FromNodeName("bellows-1"), Is.EqualTo(PartMotion.None));
        }

        [TestCase("joints_m = [0.0]\ncarried_m = [[5.0]]", TestName = "SectionsRefused_JointTooMany")]
        [TestCase("joints_m = [-3.0, 3.0]\ncarried_m = [[5.0], [0.0], [-5.0]]", TestName = "SectionsRefused_BackToFront")]
        [TestCase("joints_m = [3.0]\ncarried_m = [[5.0], []]", TestName = "SectionsRefused_LastHung")]
        [TestCase("joints_m = [3.0]\ncarried_m = [[], [-5.0]]", TestName = "SectionsRefused_FirstHung")]
        [TestCase("joints_m = [6.0, 0.0, -6.0]\ncarried_m = [[9.0], [], [], [-9.0]]", TestName = "SectionsRefused_TwoHungTogether")]
        [TestCase("joints_m = [0.0]\ncarried_m = [[9.0, 0.0], [0.0]]", TestName = "SectionsRefused_OnlyTheSharedBogie")]
        [TestCase("carried_m = [[2.0]]", TestName = "SectionsRefused_OnePieceOnOneBogie")]
        [TestCase("joints_m = [0.0]", TestName = "SectionsRefused_NothingCarried")]
        [TestCase("joints_m = [0.0]\ncarried_m = [[\"5\"], [-5.0]]", TestName = "SectionsRefused_NotNumbers")]
        [TestCase("joints_m = [0.0]\ncarried_m = [[5.0], [-5.0]]\nhinge = 1.0", TestName = "SectionsRefused_UnknownKey")]
        public void ATableThatCannotStandIsRefused(string table) =>
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Tram + "[vehicle_sections]\n" + table + "\n"));

        [Test]
        public void ARoadVehicleNeedsAnAxleUnderEverySection()
        {
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Bus + "[vehicle_sections]\njoints_m = [-2.3]\ncarried_m = [[6.3], [-6.8]]\n"), "a front axle and one behind it");
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Bus + "[vehicle_sections]\njoints_m = [3.0, -3.0]\ncarried_m = [[8.0, 4.0], [], [-6.8]]\n"));
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Bus.Replace("\"road\"", "\"water\"").Replace("role = \"bus\"\n", "") + BusSections));
        }

        [Test]
        public void AShareOfABogieAtTheJointAndOnePieceAreFine()
        {
            // Two sections on three bogies, the middle one under the joint, listed for both.
            VehicleSections shared = AssetDefinition.Parse(Tram + "[vehicle_sections]\njoints_m = [0.0]\ncarried_m = [[11.0, 0.0], [0.0, -11.0]]\n").Spec.Sections;
            Assert.That(shared.Count, Is.EqualTo(2));
            // A tram in one piece whose two bogies are to be kept on the track.
            AssetDefinition rigid = AssetDefinition.Parse(Tram + "[vehicle_sections]\njoints_m = []\ncarried_m = [[4.0, -4.0]]\n");
            Assert.That(rigid.Spec.Sections.Count, Is.EqualTo(1));
            Assert.That(AssetDefinition.Parse(rigid.ToToml()).Spec.Sections.Carried[0], Is.EqualTo(new[] { 4.0, -4.0 }));
            Assert.That(Problems(rigid.ToToml(), Model(2.65, 3.5, ("tram", -16, 16, -1))), Is.Empty, "and it needs no section nodes");
        }

        [Test]
        public void TheReaderFindsTheSectionsOfAModel()
        {
            GltfInfo m = TramModel();
            Assert.That(m.Sections.Keys.OrderBy(k => k), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
            Assert.That(m.Sections[1].MaxZ, Is.EqualTo(16));
            Assert.That(m.Sections[1].MinZ, Is.EqualTo(10.1), "with the wheel nested in it");
            Assert.That(m.Bellows, Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(m.MeshesOutsideSections, Is.EqualTo(0));
            GltfInfo plain = Model(2, 3, ("bus", -9, 9, -1));
            Assert.That(plain.Sections, Is.Empty);
            Assert.That(plain.MeshesOutsideSections, Is.EqualTo(1));
        }

        [Test]
        public void TheChecksMatchTheTableToTheModel()
        {
            Assert.That(Problems(Tram + TramSections, TramModel()), Is.Empty);
            Assert.That(Problems(Tram, TramModel()).Single(), Does.StartWith("Warning"), "sections in the model and no table");
            Assert.That(Problems(Tram + TramSections, Model(2.65, 3.5, ("tram", -16, 16, -1))).Count(p => p.StartsWith("Error")), Is.EqualTo(5), "a table and no sections in the model");

            string two = Tram + "[vehicle_sections]\njoints_m = [0.0]\ncarried_m = [[11.0], [-11.0]]\n";
            Assert.That(Problems(two, Model(2.65, 3.5, ("section-1", 0.2, 16, -1), ("section-2", -16, -0.2, -1))), Is.Empty);
            Assert.That(Problems(two, Model(2.65, 3.5, ("section-2", 2, 16, -1), ("section-1", -16, -2, -1))).Length, Is.EqualTo(2), "numbered from the back");
            Assert.That(Problems(two, Model(2.65, 3.5, ("section-1", 0.2, 16, -1), ("section-2", -16, -0.2, -1), ("bellows-2", -1, 1, -1))).Single(), Does.StartWith("Error"));
            Assert.That(Problems(two, Model(2.65, 3.5, ("section-1", 0.2, 16, -1), ("section-2", -16, -0.2, -1), ("section-3", -1, 1, -1))).Single(), Does.StartWith("Error"));
            Assert.That(Problems(two, Model(2.65, 3.5, ("section-1", 0.2, 16, -1), ("section-2", -16, -0.2, -1), ("roof", -1, 1, -1))).Single(), Does.StartWith("Warning"));
            Assert.That(Problems(Tram + "[vehicle_sections]\njoints_m = [0.0]\ncarried_m = [[18.0], [-11.0]]\n",
                Model(2.65, 3.5, ("section-1", 0.2, 16, -1), ("section-2", -16, -0.2, -1))).Single(), Does.StartWith("Error"), "a bogie in front of the tram");
        }
    }
}
