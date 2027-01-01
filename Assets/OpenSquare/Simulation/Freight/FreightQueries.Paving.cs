using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    // The ground of a terminal, for its paving and the lorries' way drawn on it (#2068). Reads only.
    public static partial class FreightQueries
    {
        /// <summary>How far round a terminal what stands there is asked for, metres: a little more than a way may go.</summary>
        const float PavingReach = 45f;

        /// <summary>Roads and tracks are followed in steps about this long, metres.</summary>
        const float LineStep = 4f;

        /// <summary>Changes with what may stand in a lorry way's place: roads, buildings, services, placed things, facilities, stations and airports.</summary>
        public static ulong PavingVersion(EntityManager em)
        {
            ulong v = WoodlandWorks.FacilitiesVersion(em);
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNetwork>()))
            {
                v = unchecked(v * 1_000_003UL ^ (q.TryGetSingleton(out RoadNetwork n) ? n.Version : 0u));
            }

            v = unchecked(v * 1_000_003UL ^ BuildingPlacement.Version(em));
            v = unchecked(v * 1_000_003UL ^ Services.ServiceBuildings.Version(em));
            v = unchecked(v * 1_000_003UL ^ PlacedAssets.Version(em));
            return unchecked(v * 1_000_003UL ^ (AirportSystem.Of(em.World)?.Book?.Revision ?? 0u));
        }

        /// <summary>A terminal's parts, and what stands round them, as <see cref="TerminalGround"/> needs them but for the ground (<see cref="GroundIn"/>); null for one with nothing to pave.</summary>
        public static TerminalSite PavingOf(EntityManager em, Entity terminal)
        {
            if (terminal == Entity.Null || !em.Exists(terminal) || !em.HasComponent<FreightTerminal>(terminal)) return null;
            var site = new TerminalSite();
            var ground = new List<Rect2>();
            foreach (Entity e in Of<LoadingPlace>(em, terminal))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                string surface = TerminalPaving.Under(p.Kind);
                if (surface == null || (p.Host != LoadingHost.Ground && p.Host != LoadingHost.Track)) continue;
                var part = new PavedPart { Surface = surface, Open = TerminalPaving.IsOpen(p.Kind), Served = TerminalPaving.IsServed(p.Kind), Doors = TerminalPaving.HasDoors(p.Kind) };
                if (p.Host == LoadingHost.Ground)
                {
                    part.Ground = GroundOf(p.Centre, p.Size, p.Yaw);
                    part.FacesRoad = p.Kind == LoadingPlaceKind.GoodsDockRoad;
                }
                else
                {
                    part.Track = StationQueries.Track(em, p.Segment);
                    if (part.Track == null || !(p.To > p.From)) continue;
                    part.From = p.From;
                    part.To = p.To;
                    part.Width = p.Width;
                    part.Ramp = p.Kind == LoadingPlaceKind.RollingRoadRamp;
                    part.Side = part.Ramp ? 0 : p.Side;   // as it is drawn: over its track
                    if (part.Side != 0) part.Edge = PlatformGeometry.EdgeOffset(part.Track.Section, part.Side);
                }

                site.Parts.Add(part);
                Footprint(em, e, ground);
            }

            foreach (Entity e in Of<FreightStorage>(em, terminal))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(e);
                string surface = TerminalPaving.Under(s.Kind);
                if (surface == null) continue;
                site.Parts.Add(new PavedPart
                {
                    Surface = surface, Ground = GroundOf(s.Centre, s.Size, s.Yaw), Open = TerminalPaving.IsOpen(s.Kind), Served = TerminalPaving.IsServed(s.Kind), Doors = TerminalPaving.HasDoors(s.Kind),
                });
                Footprint(em, e, ground);
            }

            foreach (Entity e in Of<TerminalPart>(em, terminal))
            {
                if (em.GetComponentData<TerminalPart>(e).Kind != TerminalPartKind.Gate) continue;
                int first = ground.Count;
                Footprint(em, e, ground);
                for (int i = first; i < ground.Count; i++) site.Gates.Add(ground[i]);
            }

            if (ground.Count == 0) return null;
            float4 box = ground[0].Bounds();
            foreach (Rect2 r in ground)
            {
                float4 b = r.Bounds();
                box = new float4(math.min(box.xy, b.xy), math.max(box.zw, b.zw));
            }

            site.Box = box += new float4(-PavingReach, -PavingReach, PavingReach, PavingReach);
            AddBlocks(em, terminal, box, site.Blocks);
            AddLines(em, box, site);
            return site;
        }

        /// <summary>A copy of the ground and water of a map in a box, to be taken (<see cref="GroundSnapshot.Take"/>) and then read off the main thread.</summary>
        public static GroundSnapshot GroundIn(TerrainMap map, float4 box)
        {
            float Spacing(float4 b)
            {
                int detail = map.Detail.FinestSpacingIn(b.x, b.y, b.z, b.w);
                return detail > 0 ? TerrainDetail.Metres(detail) : map.Definition.CellSize;
            }

            return new GroundSnapshot(box, map.Definition.Min, map.HeightAt, Spacing, p => !map.Definition.Contains(p) || map.IsWater(p));
        }

        /// <summary>Everything that stands in a box but roads, tracks and the terminal's own parts: the ground trees are kept off (<see cref="WoodlandWorks"/>).</summary>
        static void AddBlocks(EntityManager em, Entity terminal, float4 box, List<Rect2> into)
        {
            // Of the firm whose siding it is only the building is in the way, not its lot.
            Entity lot = LotOf(em, terminal);
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            using (NativeArray<Building> buildings = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    Rect2 r = entities[i] != lot && buildings[i].Plot.HalfSize.x > 0f && buildings[i].Plot.HalfSize.y > 0f ? buildings[i].Plot : buildings[i].Footprint;
                    if (r.HalfSize.x > 0f && r.HalfSize.y > 0f && PlatformGeometry.Gap(box, r.Bounds()) <= 0f) into.Add(r);
                }
            }

            var standing = new GroundClearing { Within = new LayerArea(box.x, box.y, box.z, box.w) };
            WoodlandWorks.AddStanding(em, standing, plants: true, YardConversion.ConvertedFacilities(em));
            WoodlandWorks.AddAirfields(em, standing);
            standing.CopyTo(into);

            void Others(List<Entity> parts)
            {
                foreach (Entity e in parts)
                {
                    if (TerminalOf(em, e) != terminal && !IsOnPlatform(em, e) && MayReach(em, e, box, 0f)) Footprint(em, e, into);
                }
            }

            Others(All<LoadingPlace>(em));
            Others(All<FreightStorage>(em));
            Others(All<TerminalPart>(em));
            foreach (Entity track in All<FreightTrack>(em))
            {
                if (TryTower(em, track, out float2 at, out float yaw)) into.Add(GroundOf(at, new float2(FreightPartModels.HumpTower.Width, FreightPartModels.HumpTower.Length), yaw));
            }
        }

        static void AddLines(EntityManager em, float4 box, TerminalSite site)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                RoadSegment s = segments[i];
                float half = SegmentCrossSection.HalfWidth(em, entities[i]);
                if (PlatformGeometry.Gap(box, s.Curve.BoundsXZ()) > half) continue;
                bool road = SegmentCrossSection.Read(em, entities[i]).Network == TrackNetwork.Road;
                float tunnel = UndergroundTunnels.TunnelFrom(em, entities[i]);
                int n = math.clamp((int)math.ceil(s.Length / LineStep), 1, 2_000);
                var points = new List<float3>();
                bool deck = false, whole = true;
                void End()
                {
                    // A bridge is no road to drive to, and its piers are in the way: as a track nobody may cross.
                    if (points.Count > 1) (road && !deck ? site.Roads : site.Tracks).Add(new SiteLine { Points = points.ToArray(), HalfWidth = half });
                    points.Clear();
                }

                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)n;
                    float3 p = s.Curve.Position(t);
                    bool over = OverheadStructures.OnDeck(em, entities[i], t);
                    if (!over && s.InTunnelAt(t, MapSession.GroundHeight(p.x, p.z), tunnel))
                    {
                        whole = false;
                        End();
                        continue;
                    }

                    if (over != deck && points.Count > 0)
                    {
                        points.Add(p);
                        End();
                    }

                    whole &= !over;
                    deck = over;
                    points.Add(p);
                }

                int before = site.Tracks.Count;
                End();
                if (!road && whole && site.Tracks.Count > before) Crossings(em, entities[i], site.Tracks[site.Tracks.Count - 1]);
            }
        }

        /// <summary>
        /// Whether and where lorries may cross a track on the level: a goods track trains stand or shunt on, on ballast and
        /// without a live rail; off its switches and its buffer stop. Never a running line, a hump or its sorting tracks.
        /// </summary>
        static void Crossings(EntityManager em, Entity segment, SiteLine line)
        {
            const float byJoint = 3f, byBufferStop = 8f, bySwitch = 10f;
            FreightTrackRole role = RoleOf(em, segment);
            if (role != FreightTrackRole.Loading && role != FreightTrackRole.Arrival && role != FreightTrackRole.Departure && role != FreightTrackRole.Holding &&
                role != FreightTrackRole.Siding && role != FreightTrackRole.Depot) return;
            PlatformTrack track = StationQueries.Track(em, segment);
            RailCrossSection rail = RailSections.RailOf(track?.Section);
            if (rail == null || rail.Electrification == Electrification.ThirdRail || RailRules.Current.LookOf(rail.Kind) != TrackLook.Ballasted) return;
            line.Crossable = true;
            line.CrossFrom = track.StartJunction ? track.StartClear + bySwitch : track.StartDeadEnd ? byBufferStop : byJoint;
            line.CrossTo = track.Length - (track.EndJunction ? track.EndClear + bySwitch : track.EndDeadEnd ? byBufferStop : byJoint);
        }
    }
}
