using System;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Audio;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The background sounds on a real map and with real buildings (#1932); the rules alone are in Audio/.</summary>
    public class AmbiencePlaceTests
    {
        /// <summary>Ground drawn by a rule.</summary>
        sealed class Drawn : IHeightSource
        {
            readonly Func<float2, float> m_Height;
            public Drawn(Func<float2, float> height) => m_Height = height;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int j = 0; j < HeightTile.Size; j++)
                {
                    for (int i = 0; i < HeightTile.Size; i++)
                    {
                        int2 s = new int2(key.X * HeightTile.Size + i, key.Z * HeightTile.Size + j) << key.Level;
                        s = math.min(s, new int2(map.SamplesX - 1, map.SamplesZ - 1));
                        heights[j * HeightTile.Size + i] = m_Height(map.Min + (float2)s * map.CellSize);
                    }
                }
            }

            public void Dispose()
            {
            }
        }

        static TerrainMap Map(Func<float2, float> height) => new TerrainMap(MapDefinition.Create(8192f, 8192f, 8f), new Drawn(height));

        static readonly IAmbienceSource[] s_Nature = { TerrainAmbience.Instance, LandUseAmbience.Instance };

        static float[] Hear(TerrainMap map, float2 at, float height, float wind = float.NaN, float rain = 0f, bool inTunnel = false)
        {
            var listener = new AmbienceListener();
            TerrainAmbience.Instance.BeginPass(map, 0.0);
            listener.Listen(s_Nature, new AmbienceContext(map, 12f, rain, wind, 1f, inTunnel), new float3(at.x, map.HeightAt(at), at.y), 0f, height);
            return listener.Volume;
        }

        [TearDown]
        public void ForgetTheMap()
        {
            TerrainAmbience.Instance.BeginPass(null, 0.0);
            IndustryAmbience.Instance.Clear();
        }

        [Test]
        public void AWarningSirenInAMountainTownIsMeasuredFromItsGround()
        {
            MapSession.Open(Map(_ => 1500f), "mountain");
            try
            {
                var siren = new WarningSiren { Id = 1, X = 0f, Z = 0f, Metres = 1500f };
                // 100 m beside it, 40 m above its ground.
                Assert.That(AlertSoundPlayer.HearWarning(siren, new float3(100f, 1540f, 0f), new float2(1f, 0f), out HeardVehicle heard), Is.True);
                Assert.That(heard.Volume, Is.GreaterThan(0.4f));
            }
            finally
            {
                MapSession.Close();
            }
        }

        [Test]
        public void AnOpenCoastHasSurfAndMoreInAStorm()
        {
            using TerrainMap map = Map(p => p.x > 0f ? -10f : 3f);
            float calm = Hear(map, new float2(30f, 0f), 30f, wind: 1f)[(int)AmbienceLayer.Sea];
            float storm = Hear(map, new float2(30f, 0f), 30f, wind: 18f)[(int)AmbienceLayer.Sea];
            Assert.That(calm, Is.GreaterThan(0.2f));
            Assert.That(storm, Is.GreaterThan(calm * 1.5f));
            Assert.That(Hear(map, new float2(30f, 0f), 30f)[(int)AmbienceLayer.CalmWater], Is.EqualTo(0f));
        }

        [Test]
        public void ALagoonLevelWithTheSeaIsCalmWater()
        {
            using TerrainMap map = Map(p => math.length(p) < 400f ? -3f : 3f);
            float[] heard = Hear(map, float2.zero, 30f);
            Assert.That(heard[(int)AmbienceLayer.Sea], Is.EqualTo(0f));
            Assert.That(heard[(int)AmbienceLayer.Water], Is.EqualTo(0f));
            Assert.That(heard[(int)AmbienceLayer.CalmWater], Is.GreaterThan(0.5f));
            Assert.That(heard[(int)AmbienceLayer.Birds], Is.EqualTo(0f));
        }

        [Test]
        public void ALowFlatViewOverAShoreHearsTheSea()
        {
            // The water begins 100 m to the east: beyond the 40 m listened around a low camera.
            using TerrainMap map = Map(p => p.x > 100f ? -10f : 3f);
            Assert.That(AmbienceRules.ListenShare(2f, 3000f) * 3000f, Is.LessThan(5f), "near the camera, not on the hill");
            Assert.That(Hear(map, float2.zero, 2f)[(int)AmbienceLayer.Sea], Is.GreaterThan(0.1f));
            Assert.That(Hear(map, new float2(-2000f, 0f), 2f)[(int)AmbienceLayer.Sea], Is.EqualTo(0f));
        }

        [Test]
        public void InATunnelNothingOfTheOpenAirIsHeard()
        {
            using TerrainMap map = Map(_ => 30f);
            float[] open = Hear(map, float2.zero, 30f, wind: 15f, rain: 3f);
            Assert.That(open[(int)AmbienceLayer.Rain], Is.GreaterThan(0.1f));
            Assert.That(open[(int)AmbienceLayer.Birds], Is.GreaterThan(0.1f));
            Assert.That(Hear(map, float2.zero, 30f, wind: 15f, rain: 3f, inTunnel: true), Is.All.EqualTo(0f));
        }

        [Test]
        public void StreetsOnDryLandLeaveTheCoastsAsTheyAreAndALandfillDoesNot()
        {
            using TerrainMap map = Map(p => p.x > 0f ? -10f : 3f);
            var at = new float2(40f, 0f);
            TerrainAmbience.Instance.BeginPass(map, 0.0);
            Assert.That(TerrainAmbience.Instance.Surf(at, map), Is.EqualTo(1f));

            // A dam all round, without a word about it in the area given: the kept answer stands.
            for (int i = 0; i < map.Definition.SamplesZ; i++) map.SetDelta(map.Definition.SamplesX / 2 + 20, i, 20f);
            map.CommitDeltas(new float4(-1000f, 0f, -900f, 50f));
            TerrainAmbience.Instance.BeginPass(map, 0.0);
            Assert.That(TerrainAmbience.Instance.Surf(at, map), Is.EqualTo(1f));

            map.CommitDeltas(new float4(150f, -4000f, 170f, 4000f));
            TerrainAmbience.Instance.BeginPass(map, 0.0);
            Assert.That(TerrainAmbience.Instance.Surf(at, map), Is.EqualTo(0f), "shut off from the sea");
        }

        [Test]
        public void LandPaintedForIndustryIsSilentUntilAWorksRunsThere()
        {
            using TerrainMap map = Map(_ => 30f);
            map.LandUsePlan.Paint(float2.zero, 500f, (byte)LandUse.IndustrialHeavy);
            using var world = new World("works");
            EntityManager em = world.EntityManager;
            em.AddComponentData(em.CreateEntity(), new BuildingRegistry { Version = 1 });
            var steel = new IndustryDef { Id = "steel", Name = "steel", Kind = IndustryKind.Producer, PollutionClass = 3, Hours = OpeningHours.Always };
            var firm = new Firm { Id = 7, Industry = steel, SiteId = 1 };
            firm.Employees.Add(new Employee { PersonId = 1 });
            IndustryAmbience works = IndustryAmbience.Instance;
            double now = 0.0;

            float Heard(float hour = 12f)
            {
                now += 10.0;
                works.Look(world, float2.zero, 100f, hour, now, id => id == firm.Id ? firm : null);
                var listener = new AmbienceListener();
                TerrainAmbience.Instance.BeginPass(map, now);
                listener.Listen(new IAmbienceSource[] { TerrainAmbience.Instance, LandUseAmbience.Instance, works }, new AmbienceContext(map, hour), new float3(0f, 30f, 0f), 0f, 60f);
                return listener.Volume[(int)AmbienceLayer.Industry];
            }

            Assert.That(Heard(), Is.EqualTo(0f), "painted, nothing built");

            Entity e = em.CreateEntity();
            em.AddComponentData(e, new Building { Plot = new Rect2 { HalfSize = new float2(60f, 60f), Forward = new float2(0f, 1f) }, IndustryArea = 4000f });
            em.AddComponentData(e, new FirmSiteSlot { Id = 1, FirmId = -1 });
            em.AddComponentData(e, new UnderConstruction());
            Version(em, 2);
            Assert.That(Heard(), Is.EqualTo(0f), "a building site");

            em.RemoveComponent<UnderConstruction>(e);
            Version(em, 3);
            Assert.That(Heard(), Is.EqualTo(0f), "no firm in it yet");

            em.SetComponentData(e, new FirmSiteSlot { Id = 1, FirmId = 7 });
            float day = Heard();
            Assert.That(day, Is.GreaterThan(0.5f));
            Assert.That(Heard(2f), Is.EqualTo(day).Within(0.001f), "it works round the clock");

            steel.Hours = new OpeningHours(7 * 60, 19 * 60, OpeningHours.Weekdays);
            Assert.That(Heard(2f), Is.InRange(0.01f, day * 0.8f), "shut for the night");

            em.AddComponentData(e, new UtilityService { Power = PowerService.Shed });
            Assert.That(Heard(), Is.EqualTo(0f), "no electricity");
            em.SetComponentData(e, new UtilityService { Power = PowerService.On });
            Assert.That(Heard(), Is.EqualTo(day).Within(0.001f));

            firm.Employees.Clear();
            Assert.That(Heard(), Is.EqualTo(0f), "no workers");
            firm.Employees.Add(new Employee { PersonId = 1 });
            firm.State = FirmState.Closed;
            Assert.That(Heard(), Is.EqualTo(0f), "bankrupt");
            firm.State = FirmState.Active;
            em.AddComponentData(e, new BuildingCondition { Abandoned = true });
            Assert.That(Heard(), Is.EqualTo(0f), "abandoned");
            em.DestroyEntity(e);
            Assert.That(Heard(), Is.EqualTo(0f), "gone before the list is made again");
        }

        [Test]
        public void ManyWorksKeepHummingWhenTheCityChanges()
        {
            using var world = new World("many works");
            EntityManager em = world.EntityManager;
            em.AddComponentData(em.CreateEntity(), new BuildingRegistry { Version = 1 });
            var steel = new IndustryDef { Id = "steel", Name = "steel", Kind = IndustryKind.Producer, PollutionClass = 3, Hours = OpeningHours.Always };
            var firm = new Firm { Id = 7, Industry = steel, SiteId = 1 };
            firm.Employees.Add(new Employee { PersonId = 1 });
            const int Count = IndustryAmbience.MostRead * 2 + 100;
            for (int i = 0; i < Count; i++)
            {
                Entity e = em.CreateEntity();
                em.AddComponentData(e, new Building { Plot = new Rect2 { HalfSize = new float2(5f, 5f), Forward = new float2(0f, 1f) }, IndustryArea = 4000f });
                em.AddComponentData(e, new FirmSiteSlot { Id = 1, FirmId = 7 });
            }

            IndustryAmbience works = IndustryAmbience.Instance;
            double now = 0.0;
            void Look() => works.Look(world, float2.zero, 100f, 12f, now += 10.0, _ => firm);

            for (int i = 0; i < 3; i++) Look();
            Assert.That(works.Heard, Is.EqualTo(Count), "all read in turn");
            Version(em, 2);
            Look();
            Assert.That(works.Heard, Is.EqualTo(Count), "the list made again");
        }

        static void Version(EntityManager em, uint version)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(BuildingRegistry));
            em.SetComponentData(query.GetSingletonEntity(), new BuildingRegistry { Version = version });
        }
    }
}
