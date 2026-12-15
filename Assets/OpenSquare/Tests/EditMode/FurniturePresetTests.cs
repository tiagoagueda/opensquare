using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Street lamp poles on every road preset, right- and left-hand (#1132): none in a traffic, cycle, bus or parking lane, none far off the road.</summary>
    public class FurniturePresetTests
    {
        static List<SitingStrip> StripsOf(CrossSection section)
        {
            var strips = new List<SitingStrip>();
            foreach (LaneSpec lane in section.Lanes) strips.Add(new SitingStrip(lane.Type, lane.Width));
            return strips;
        }

        [Test]
        public void NoPresetHasLampPolesInALane()
        {
            int checkedRoads = 0;
            foreach (string id in RoadPresets.Ids)
            {
                foreach (TrafficSide side in new[] { TrafficSide.Right, TrafficSide.Left })
                {
                    CrossSection section = RoadPresets.Get(id, side);
                    if (section == null || !section.Lit) continue;
                    checkedRoads++;
                    List<SitingStrip> strips = StripsOf(section);
                    float half = section.HalfWidth;
                    foreach (bool right in new[] { true, false })
                    {
                        float offset = FurnitureSiting.PoleOffset(strips, right);
                        Assert.That(FurnitureSiting.InTrafficStrip(strips, right ? offset : -offset), Is.False,
                            $"{id} ({side}-hand): a pole {offset:0.##} m {(right ? "right" : "left")} of the centre stands in a lane: {section}");
                        Assert.That(offset, Is.LessThanOrEqualTo(half + FurnitureSiting.Verge + 1e-3f),
                            $"{id}: a pole {offset:0.##} m out is far off a road {half * 2f:0.##} m wide");
                    }
                }
            }

            Assert.That(checkedRoads, Is.GreaterThan(10));
        }

        [Test]
        public void PolesOfPathsStandOnThePath()
        {
            foreach (string id in new[] { RoadPresets.Footpath, RoadPresets.CycleTrack, RoadPresets.SharedPath, RoadPresets.PedestrianStreet })
            {
                CrossSection section = RoadPresets.Get(id);
                if (section == null) continue;
                List<SitingStrip> strips = StripsOf(section);
                Assert.That(FurnitureSiting.PoleOffset(strips, true), Is.LessThanOrEqualTo(section.HalfWidth + FurnitureSiting.Verge + 1e-3f), id);
            }
        }
    }
}
