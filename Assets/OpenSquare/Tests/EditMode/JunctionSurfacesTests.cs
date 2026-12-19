using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A junction's plate is laid in the best-made surface of its roads, and of asphalt and concrete in the one with
    /// the most carriageway (issue #1209): a concrete motorway is not patched dark where an asphalt slip road joins it.
    /// </summary>
    public class JunctionSurfacesTests
    {
        static Surface Plate(params (Surface, float)[] roads) => JunctionSurfaces.Plate(new List<(Surface, float)>(roads));

        [Test]
        public void AnAsphaltSlipRoadJoiningAConcreteMotorwayMeetsConcrete()
        {
            // Four lanes and a shoulder in, three out, one lane of slip road.
            Assert.That(Plate((Surface.Concrete, 17f), (Surface.Concrete, 13.5f), (Surface.Asphalt, 5f)), Is.EqualTo(Surface.Concrete));
        }

        [Test]
        public void AConcreteSlipRoadJoiningAnAsphaltMotorwayMeetsAsphalt()
        {
            Assert.That(Plate((Surface.Asphalt, 17f), (Surface.Asphalt, 13.5f), (Surface.Concrete, 5f)), Is.EqualTo(Surface.Asphalt));
        }

        [Test]
        public void ATieBetweenAsphaltAndConcreteIsAsphalt()
        {
            Assert.That(Plate((Surface.Concrete, 7f), (Surface.Concrete, 7f), (Surface.Asphalt, 7f), (Surface.Asphalt, 7f)), Is.EqualTo(Surface.Asphalt));
        }

        [Test]
        public void AGravelLaneJoiningAnAsphaltRoadMeetsAsphalt()
        {
            // However wide the gravel: the best-made surface wins first (the -ossurfacedemo streets, #589).
            Assert.That(Plate((Surface.Gravel, 20f), (Surface.Gravel, 20f), (Surface.Asphalt, 6f)), Is.EqualTo(Surface.Asphalt));
            Assert.That(Plate((Surface.Setts, 20f), (Surface.Concrete, 6f)), Is.EqualTo(Surface.Concrete));
        }

        [Test]
        public void RoadsOfOneSurfaceMeetOnIt()
        {
            Assert.That(Plate((Surface.Gravel, 5f), (Surface.Gravel, 5f)), Is.EqualTo(Surface.Gravel));
            Assert.That(Plate((Surface.Concrete, 5f), (Surface.Concrete, 5f), (Surface.Concrete, 5f)), Is.EqualTo(Surface.Concrete));
        }

        [Test]
        public void NoRoadsIsAsphalt()
        {
            Assert.That(Plate(), Is.EqualTo(Surface.Asphalt));
        }

        [Test]
        public void AsphaltAndConcreteAreMadeAlike()
        {
            Assert.That(JunctionSurfaces.PavedRank(Surface.Asphalt), Is.EqualTo(JunctionSurfaces.PavedRank(Surface.Concrete)));
            Assert.That(JunctionSurfaces.PavedRank(Surface.Concrete), Is.LessThan(JunctionSurfaces.PavedRank(Surface.Pavers)));
            Assert.That(JunctionSurfaces.PavedRank(Surface.Gravel), Is.LessThan(JunctionSurfaces.PavedRank(Surface.Dirt)));
        }
    }
}
