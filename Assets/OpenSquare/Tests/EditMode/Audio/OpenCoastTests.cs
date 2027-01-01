using System;
using NUnit.Framework;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class OpenCoastTests
    {
        /// <summary>A map drawn by a rule, 40 km wide.</summary>
        sealed class Drawn : IWaterProbe
        {
            public Func<float, float, WaterHere> Water;
            public bool Lake;
            public int Asked;

            public WaterHere At(float x, float z, float step)
            {
                Asked++;
                return Math.Abs(x) > 20000f || Math.Abs(z) > 20000f ? WaterHere.Outside : Water(x, z);
            }

            public bool KnownStill(float x, float z) => Lake;
        }

        static float Open(Func<float, float, WaterHere> water, float x, float z)
        {
            var coast = new OpenCoast();
            coast.BeginPass();
            return coast.Openness(new Drawn { Water = water }, x, z);
        }

        static float Still(Func<float, float, WaterHere> water, float x, float z, bool lake = false)
        {
            var coast = new OpenCoast();
            coast.BeginPass();
            return coast.Stillness(new Drawn { Water = water, Lake = lake }, x, z);
        }

        static WaterHere Sea(bool wet) => wet ? WaterHere.Sea : WaterHere.Dry;
        static WaterHere Inland(bool wet) => wet ? WaterHere.Inland : WaterHere.Dry;

        [Test]
        public void AStraightCoastAndTheOpenSeaAreOpen()
        {
            Assert.That(Open((x, z) => Sea(x > 0f), 20f, 0f), Is.EqualTo(1f));
            Assert.That(Open((x, z) => Sea(z > 0f), 0f, 20f), Is.EqualTo(1f), "the arc over north is one");
            Assert.That(Open((x, z) => WaterHere.Sea, 0f, 0f), Is.EqualTo(1f));
        }

        [Test]
        public void AHarbourBasinIsNotOpen()
        {
            // 400 m by 400 m behind a mole 20 m wide, with an entrance of 80 m.
            WaterHere Harbour(float x, float z)
            {
                if (x > 420f) return WaterHere.Sea;
                if (x > 400f) return Sea(Math.Abs(z) < 40f);
                return Sea(x > 0f && Math.Abs(z) < 200f);
            }

            Assert.That(Open(Harbour, 200f, 0f), Is.EqualTo(0f));
            Assert.That(Open(Harbour, 440f, 300f), Is.EqualTo(1f), "outside the mole");
        }

        [Test]
        public void ALagoonAndARiverMouthAreNotOpen()
        {
            // 30 km long and 4 km wide behind a spit of 200 m.
            WaterHere Lagoon(float x, float z) => Sea(x > 4200f || (x > 0f && x < 4000f && Math.Abs(z) < 15000f));
            Assert.That(Open(Lagoon, 2000f, 0f), Is.EqualTo(0f));

            // A flat river 300 m wide, level with the sea it runs into.
            WaterHere River(float x, float z) => Sea(x > 0f || Math.Abs(z) < 150f);
            Assert.That(Open(River, -600f, 0f), Is.EqualTo(0f));
            Assert.That(Open(River, 100f, 0f), Is.EqualTo(1f), "on the coast itself");
        }

        [Test]
        public void ALakeLiesStillAndARiverRuns()
        {
            Assert.That(Still((x, z) => Inland(x * x + z * z < 300f * 300f), 0f, 100f), Is.EqualTo(1f));
            Assert.That(Still((x, z) => Inland(x * x + z * z < 15f * 15f), 0f, 0f), Is.EqualTo(1f), "a pond");
            Assert.That(Still((x, z) => Inland(Math.Abs(x) < 30f), 0f, 0f), Is.EqualTo(0f));
            Assert.That(Still((x, z) => Inland(Math.Abs(x) < 30f), 0f, 0f, lake: true), Is.EqualTo(1f), "the map says it is a lake");
        }

        [Test]
        public void EachPlaceIsJudgedOnceUntilTheWaterChanges()
        {
            var coast = new OpenCoast();
            bool filled = false;
            var map = new Drawn { Water = (x, z) => Sea(x > 0f && !filled) };
            coast.BeginPass();
            Assert.That(coast.Openness(map, 20f, 0f), Is.EqualTo(1f));
            int asked = map.Asked;
            coast.BeginPass();
            Assert.That(coast.Openness(map, 30f, 5f), Is.EqualTo(1f));
            Assert.That(map.Asked, Is.EqualTo(asked), "remembered");

            filled = true;
            coast.BeginPass();
            Assert.That(coast.Openness(map, 20f, 0f), Is.EqualTo(1f), "nobody said the water changed");
            coast.WaterChanged();
            Assert.That(coast.Openness(map, 20f, 0f), Is.EqualTo(0f));
        }

        [Test]
        public void OnlyAFewPlacesAreJudgedAtATime()
        {
            var coast = new OpenCoast();
            var map = new Drawn { Water = (x, z) => WaterHere.Sea };
            coast.BeginPass();
            for (int i = 0; i < 50; i++) Assert.That(coast.Openness(map, i * 100f, 0f), Is.EqualTo(1f), "until its turn a place answers as the last one judged");
            Assert.That(coast.Judged, Is.EqualTo(OpenCoast.Budget));
            coast.BeginPass();
            for (int i = 0; i < 50; i++) coast.Openness(map, i * 100f, 0f);
            Assert.That(coast.Judged, Is.EqualTo(2 * OpenCoast.Budget));
        }
    }
}
