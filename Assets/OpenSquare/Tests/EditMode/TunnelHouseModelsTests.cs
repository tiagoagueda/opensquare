using NUnit.Framework;
using OpenSquare.Presentation.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The road tunnel's surface buildings are drawn with the base game's models
    /// (core.europe-underground; docs/TUNNELS.md). Unity only: TunnelPresenter is
    /// presentation code, so the Unity-free test project does not build this file.
    /// </summary>
    public class TunnelHouseModelsTests
    {
        [Test]
        public void TheHousesUseTheirOwnModels()
        {
            Assert.That(TunnelPresenter.FanHouseModel, Is.EqualTo("core.europe-underground/tunnel-fan-house"));
            Assert.That(TunnelPresenter.ExitHouseModel, Is.EqualTo("core.europe-underground/tunnel-exit-house"));
        }
    }
}
