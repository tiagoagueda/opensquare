using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads.Lanes;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// What kind of road a segment is. Its strips are in its <see cref="SegmentLane"/>
    /// buffer and its utility lines in its <see cref="SegmentUndergroundModule"/>
    /// buffer. Part of the save format.
    /// </summary>
    public struct RoadCrossSectionInfo : IComponentData
    {
        /// <summary>Preset the road was built from, such as "core.local-street".</summary>
        public FixedString64Bytes PresetId;

        public RoadClass Class;

        /// <summary>Speed limit in m/s.</summary>
        public float SpeedLimit;

        /// <summary>Half the total width (the centre line is the middle of the road), in metres. Cached from the lanes.</summary>
        public float HalfWidth;

        /// <summary>Wires over the road for trolleybuses or trams (saved by the core.junctions section).</summary>
        public OverheadWires Overhead;

        /// <summary>Layout and reserved bays of the parking strips, or of those right of the middle when <see cref="KerbPerSide"/> (saved by the core.junctions section).</summary>
        public OpenSquare.Core.Transport.KerbParking Kerb;

        /// <summary>The two kerbs differ (#585): <see cref="LeftKerb"/> is the left one's (saved by the core.junctions section, version 9).</summary>
        public bool KerbPerSide;

        /// <summary>The left kerb's layout when <see cref="KerbPerSide"/>; default otherwise.</summary>
        public OpenSquare.Core.Transport.KerbParking LeftKerb;

        // Packed (TrackGauges.Pack), so a component that starts as zeros has no gauge, not a central guide rail.
        ushort m_TrackGauge;

        /// <summary>Gauge of its track, millimetres, 0 for a central guide rail, <see cref="Rail.TrackGauges.Unset"/> for a road with no track (#1307; saved by the core.junctions section).</summary>
        public int TrackGaugeMm
        {
            readonly get => Rail.TrackGauges.Unpack(m_TrackGauge);
            set => m_TrackGauge = Rail.TrackGauges.Pack(value);
        }

        /// <summary>Noise walls along its edges and their height in metres, 0 for the default (saved by the core.junctions section).</summary>
        public NoiseWallSides NoiseWalls;
        public float NoiseWallHeight;

        /// <summary>Its street lamps (issues #435, #1146): Lit, the default, Dark or Auto (saved by the core.junctions section; Auto from version 12).</summary>
        public LampChoice Lamps;

        /// <summary>The centre line the player chose (issue #1139); Auto, the default, follows the region's rules (saved by the core.junctions section, version 11).</summary>
        public OpenSquare.Core.Roads.Markings.CentreLineChoice CentreLine;

        /// <summary>The edge lines the player chose (issue #1406); Auto, the default, follows the region's rules (saved by the core.road-paint section).</summary>
        public OpenSquare.Core.Roads.Markings.EdgeLineChoice EdgeLine;

        /// <summary>A fourth rail between the running rails of its third-rail track (issue #1150; saved by the core.junctions section, version 11).</summary>
        public bool ReturnRail;

        /// <summary>
        /// Its third-rail track's conductor rail side and contact as the player chose them (issue #1177,
        /// <see cref="CrossSection.ThirdRailSideChoice"/>; saved by the core.junctions section, version 15): 0 for the kind's rule.
        /// </summary>
        public byte ThirdRailSide, ThirdRailContact;

        /// <summary>A slip road, an OSM <c>*_link</c> way (issue #1244, <see cref="CrossSection.Link"/>; saved by the core.junctions section, version 13).</summary>
        public bool Link;
    }

    /// <summary>One strip of a segment's cross-section, left to right looking from Start to End.</summary>
    [InternalBufferCapacity(6)]
    public struct SegmentLane : IBufferElementData
    {
        public LaneSpec Lane;
    }

    /// <summary>Outline of the junction at a node on XZ, counter-clockwise, from the widths of the roads that meet.</summary>
    [InternalBufferCapacity(8)]
    public struct JunctionOutline : IBufferElementData
    {
        public float2 Point;
    }

    /// <summary>Reads and writes a segment's cross-section as one <see cref="CrossSection"/>.</summary>
    public static class SegmentCrossSection
    {
        /// <summary>The segment's cross-section, or the default preset for a segment saved before roads had lanes.</summary>
        public static CrossSection Read(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<RoadCrossSectionInfo>(segment) || !em.HasBuffer<SegmentLane>(segment))
            {
                return RoadPresets.Get(RoadPresets.Default);
            }

            RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(segment);
            var section = new CrossSection
            {
                Id = info.PresetId.ToString(),
                Class = info.Class,
                SpeedLimit = info.SpeedLimit,
                Overhead = info.Overhead,
                Kerb = info.Kerb,
                KerbPerSide = info.KerbPerSide,
                LeftKerb = info.KerbPerSide ? info.LeftKerb : default,
                TrackGaugeMm = info.TrackGaugeMm,
                NoiseWalls = info.NoiseWalls,
                NoiseWallHeight = info.NoiseWallHeight,
                Lamps = info.Lamps,
                CentreLine = info.CentreLine,
                EdgeLine = info.EdgeLine, // #1406
                ReturnRail = info.ReturnRail,
                ThirdRailSideChoice = info.ThirdRailSide, // #1177
                ThirdRailContactChoice = info.ThirdRailContact,
                Link = info.Link,
            };

            DynamicBuffer<SegmentLane> lanes = em.GetBuffer<SegmentLane>(segment, isReadOnly: true);
            for (int i = 0; i < lanes.Length; i++)
            {
                section.Lanes.Add(lanes[i].Lane);
            }

            if (em.HasBuffer<SegmentUndergroundModule>(segment))
            {
                DynamicBuffer<SegmentUndergroundModule> modules = em.GetBuffer<SegmentUndergroundModule>(segment, isReadOnly: true);
                for (int i = 0; i < modules.Length; i++)
                {
                    section.Modules.Add(modules[i].Module);
                }
            }

            CrossSection preset = string.IsNullOrEmpty(section.Id) ? null : RoadPresets.Get(section.Id);
            section.Name = preset?.Name ?? section.Id;
            section.Steps = preset?.Steps ?? false; // stairs (#701)
            return section;
        }

        /// <summary>
        /// The kerb layout of a segment's strip <paramref name="index"/>: the left
        /// kerb's for a strip left of the middle when the kerbs differ (#585), the
        /// road's otherwise. Reads the strips' widths from the buffer.
        /// </summary>
        public static OpenSquare.Core.Transport.KerbParking KerbOf(in RoadCrossSectionInfo info, DynamicBuffer<SegmentLane> lanes, int index)
        {
            if (!info.KerbPerSide)
            {
                return info.Kerb;
            }

            float total = 0f, before = 0f;
            for (int i = 0; i < lanes.Length; i++)
            {
                if (i < index) before += lanes[i].Lane.Width;
                total += lanes[i].Lane.Width;
            }

            float middle = before + lanes[index].Lane.Width * 0.5f - total * 0.5f;
            return middle >= 0f ? info.Kerb : info.LeftKerb;
        }

        /// <summary>Whether a segment has charging bays on either kerb.</summary>
        public static bool HasCharging(in RoadCrossSectionInfo info) => info.Kerb.EvCharging > 0 || (info.KerbPerSide && info.LeftKerb.EvCharging > 0);

        /// <summary>Half the segment's width in metres (the original 6 m for a segment with no cross-section).</summary>
        public static float HalfWidth(EntityManager em, Entity segment) =>
            em.HasComponent<RoadCrossSectionInfo>(segment)
                ? em.GetComponentData<RoadCrossSectionInfo>(segment).HalfWidth
                : RoadSpec.HalfWidth;

        /// <summary>Writes the cross-section onto the segment. The caller bumps the network version.</summary>
        public static void Write(EntityManager em, Entity segment, CrossSection section)
        {
            var info = new RoadCrossSectionInfo
            {
                PresetId = new FixedString64Bytes(section.Id ?? string.Empty),
                Class = section.Class,
                SpeedLimit = section.SpeedLimit,
                HalfWidth = section.HalfWidth,
                Overhead = section.Overhead,
                Kerb = section.Kerb,
                KerbPerSide = section.KerbPerSide,
                LeftKerb = section.KerbPerSide ? section.LeftKerb : default,
                TrackGaugeMm = section.TrackGaugeMm,
                NoiseWalls = section.NoiseWalls,
                NoiseWallHeight = section.NoiseWalls == NoiseWallSides.None ? 0f : section.NoiseWallHeight,
                Lamps = section.Lamps,
                CentreLine = section.CentreLine,
                EdgeLine = section.EdgeLine, // #1406
                ReturnRail = section.HasReturnRail,
                ThirdRailSide = (section.Overhead & OverheadWires.ThirdRail) != 0 ? section.ThirdRailSideChoice : (byte)0, // #1177
                ThirdRailContact = (section.Overhead & OverheadWires.ThirdRail) != 0 ? section.ThirdRailContactChoice : (byte)0,
                Link = section.Link,
            };

            if (em.HasComponent<RoadCrossSectionInfo>(segment))
            {
                em.SetComponentData(segment, info);
            }
            else
            {
                em.AddComponentData(segment, info);
            }

            DynamicBuffer<SegmentLane> lanes = em.HasBuffer<SegmentLane>(segment)
                ? em.GetBuffer<SegmentLane>(segment)
                : em.AddBuffer<SegmentLane>(segment);
            lanes.Clear();
            foreach (LaneSpec lane in section.Lanes)
            {
                lanes.Add(new SegmentLane { Lane = lane });
            }

            // Utilities read this buffer; keep it present (even empty) on every road segment.
            DynamicBuffer<SegmentUndergroundModule> modules = em.HasBuffer<SegmentUndergroundModule>(segment)
                ? em.GetBuffer<SegmentUndergroundModule>(segment)
                : em.AddBuffer<SegmentUndergroundModule>(segment);
            modules.Clear();
            foreach (UndergroundModule module in section.Modules)
            {
                modules.Add(new SegmentUndergroundModule(module));
            }
        }
    }
}
