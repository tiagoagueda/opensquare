using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Networks;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The limits of the area fill (#739) and connect (#697) commands: a hostile peer's bytes are refused.</summary>
    public class MainsCommandsTests
    {
        [Test]
        public void FillCommandChecksItsOwnLimits()
        {
            var ok = new FillAreaMainsCommand(0, 0, 50, 50, 0f, new[] { UtilityKind.Power }, new ushort[] { 4 }, true, false);
            Assert.That(ok.Validate(), Is.Null);
            var uneven = new FillAreaMainsCommand(0, 0, 50, 50, 0f, new[] { UtilityKind.Power, UtilityKind.Water }, new ushort[] { 4 }, true, false);
            Assert.That(uneven.Validate(), Is.Not.Null, "one size for each utility");
            var hostile = new FillAreaMainsCommand(float.NaN, 0, 50, 50, 0f, new[] { UtilityKind.Power }, new ushort[] { 4 }, true, false);
            Assert.That(hostile.Validate(), Is.Not.Null, "not a number");
            var many = new FillAreaMainsCommand(0, 0, 50, 50, 0f, new UtilityKind[100], new ushort[100], true, false);
            Assert.That(many.Validate(), Is.Not.Null);
        }

        [Test]
        public void ConnectCommandChecksItsOwnLimits()
        {
            Assert.That(new ConnectToNetworkCommand(new float3(1, 0, 1), new[] { UtilityKind.Water }, false).Validate(), Is.Null);
            Assert.That(new ConnectToNetworkCommand(new float3(float.NaN, 0, 1), new[] { UtilityKind.Water }, false).Validate(), Is.Not.Null);
            Assert.That(new ConnectToNetworkCommand(new float3(1, 0, 1), new UtilityKind[50], false).Validate(), Is.Not.Null);
        }

    }
}
