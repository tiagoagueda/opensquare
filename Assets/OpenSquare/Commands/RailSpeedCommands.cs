using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Signs a speed restriction on railway track (#1002), as over a bridge,
    /// through a station or past a junction: the stretch nearest a point, or
    /// with a <see cref="Radius"/> every stretch the brush takes (the speed zone
    /// brush on track). Every track of a stretch at <see cref="Kmh"/>, or at
    /// <see cref="Mph"/> where the region's units are imperial, in whole steps
    /// of those units and below the line speed its track and curves allow
    /// (<see cref="TrackRestrictions"/>); 0, or the line speed or more, lifts
    /// it. Free: only signs change. The roads office decides
    /// (<see cref="Permissions.RoadsTraffic"/>), and the state on its own
    /// railways; a brush leaves the state's railways alone. Addressed by
    /// position so replays do not depend on entity ids.
    /// </summary>
    public sealed class SetTrackRestrictionCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand, IOwnedCommand, IIssuedCommand
    {
        /// <summary>The company whose tunnel the one stretch is in (issue #1414), if one's; a brush leaves companies' tunnels alone.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => Radius > 0f
            ? System.Array.Empty<string>()
            : CommandOwners.Infrastructure(em, StretchIn(em));

        Entity StretchIn(EntityManager em) => RoadNetworkEditor.FindSegment(em, Point, RoadSpec.SnapRadius, out _, TrackNetwork.Rail);

        /// <summary>Who signs it: in a company's tunnel only the company's team does (<see cref="TunnelOwner"/>).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly float3 Point;

        /// <summary>The restriction, km/h; 0 for none. Not read when <see cref="Mph"/> is given.</summary>
        public readonly int Kmh;

        /// <summary>The restriction in mph, in steps of 5 mph (#1002: where the region's units are imperial); 0 for a restriction in km/h.</summary>
        public readonly int Mph;

        /// <summary>The brush's radius, metres; 0 for the one stretch nearest <see cref="Point"/>.</summary>
        public readonly float Radius;

        /// <summary>The restriction the track got, km/h (0: none); -1 when nothing changed. With a brush, the last stretch's.</summary>
        public float Applied { get; private set; } = -1f;

        /// <summary>Stretches signed anew.</summary>
        public int Changed { get; private set; }

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetTrackRestrictionCommand(float3 point, int kmh, float radius = 0f, int mph = 0)
        {
            Point = point;
            Kmh = math.clamp(kmh, 0, RailSpeedLimits.MaxTopSpeedKmh);
            Mph = math.clamp(mph, 0, RailSpeedLimits.MaxTopSpeedKmh);
            Radius = radius > 0f ? math.min(radius, SpeedZones.MaxRadius) : 0f;
        }

        /// <summary>The command for a restriction of <paramref name="kmh"/> asked for in the player's <paramref name="units"/>: carried in mph where they are imperial.</summary>
        public static SetTrackRestrictionCommand InUnits(float3 point, float kmh, UnitSystem units, float radius = 0f) =>
            units == UnitSystem.Imperial
                ? new SetTrackRestrictionCommand(point, 0, radius, RailSpeedLimits.Whole(kmh, units))
                : new SetTrackRestrictionCommand(point, RailSpeedLimits.Whole(kmh, units), radius);

        /// <summary>The units the restriction is asked in.</summary>
        public UnitSystem Units => Mph > 0 ? UnitSystem.Imperial : UnitSystem.Metric;

        /// <summary>The restriction asked for, km/h; 0 for none.</summary>
        public float AskedKmh => Mph > 0 ? RailSpeedLimits.FromShown(Mph, UnitSystem.Imperial) : Kmh;

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Kmh", Kmh, 0, RailSpeedLimits.MaxTopSpeedKmh),
            CommandLimits.Range("Mph", Mph, 0, RailSpeedLimits.MaxTopSpeedKmh),
            CommandLimits.Range("Radius", Radius, 0f, SpeedZones.MaxRadius),
            CommandLimits.Range("Point.x", Point.x, -1e6f, 1e6f), CommandLimits.Range("Point.z", Point.z, -1e6f, 1e6f));

        public string PermissionIn(EntityManager em)
        {
            string needed = RoadCharges.PermissionAt(em, Point, RoadSpec.SnapRadius, Permissions.RoadsTraffic);
            return Radius > 0f ? needed : TunnelOwner.PermissionOn(em, StretchIn(em), needed);
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = -1f;
            Changed = 0;
            Reason = Radius > 0f ? null : TunnelOwner.Of(em, StretchIn(em)).Refusal(Issuer);
            if (Reason != null) return;
            var changes = new List<(Entity segment, float kmh)>();
            Find(em, Point, Radius, AskedKmh, Units, changes, out int railways, out int kept, out int unrestricted);
            if (changes.Count == 0)
            {
                Reason = railways > 0
                    ? unrestricted == railways
                        ? Translations.Mark("The track already runs at its line speed: a restriction is below it.")
                        : Translations.Mark("The track is already restricted to that speed.")
                    : kept > 0 ? Translations.Mark("Railways that are not the town's keep their own speed restrictions.") : Translations.Mark("There is no railway there.");
                return;
            }

            RoadNetworkEditor.SetTrackRestrictions(em, changes);
            Changed = changes.Count;
            Applied = changes[changes.Count - 1].kmh;
        }

        /// <summary>
        /// The railway stretches the command would sign anew and the restriction
        /// each would get, km/h, in the order the network lists them: the one
        /// nearest <paramref name="point"/> for no <paramref name="radius"/>, else
        /// every one the brush takes (<see cref="SpeedZones.Covers"/>) but the
        /// state's and companies' tunnels (#1414), which <paramref name="kept"/> counts. <paramref name="railways"/>
        /// counts those it may sign, changed or not, <paramref name="unrestricted"/>
        /// those of them it would leave at their line speed. The command applies it and
        /// the tool previews it.
        /// </summary>
        public static void Find(EntityManager em, float3 point, float radius, float askedKmh, UnitSystem units,
            List<(Entity segment, float kmh)> changes, out int railways, out int kept, out int unrestricted)
        {
            changes.Clear();
            railways = kept = unrestricted = 0;
            int none = 0;
            if (radius <= 0f)
            {
                Entity segment = RoadNetworkEditor.FindSegment(em, point, RoadSpec.SnapRadius, out _, TrackNetwork.Rail);
                CrossSection section = segment == Entity.Null ? null : SegmentCrossSection.Read(em, segment);
                if (section == null || section.Network != TrackNetwork.Rail) return;
                railways = 1;
                Consider(segment, section);
                unrestricted = none;
                return;
            }

            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment));
            using Unity.Collections.NativeArray<Entity> entities = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            float2 centre = point.xz;
            foreach (Entity segment in entities)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float halfWidth = SegmentCrossSection.HalfWidth(em, segment);
                // The curve lies within its control points: far track costs four comparisons.
                float reach = radius + halfWidth;
                float2 lo = math.min(math.min(data.Curve.A.xz, data.Curve.B.xz), math.min(data.Curve.C.xz, data.Curve.D.xz)) - reach;
                float2 hi = math.max(math.max(data.Curve.A.xz, data.Curve.B.xz), math.max(data.Curve.C.xz, data.Curve.D.xz)) + reach;
                if (math.any(centre < lo) || math.any(centre > hi)) continue;
                CrossSection section = SegmentCrossSection.Read(em, segment);
                if (section == null || section.Network != TrackNetwork.Rail) continue;

                int pieces = math.clamp((int)math.ceil(data.Length / 4f), 2, 2000);
                float toTrack = float.MaxValue;
                float2 previous = data.Curve.Position(0f).xz;
                for (int k = 1; k <= pieces; k++)
                {
                    float2 next = data.Curve.Position(k / (float)pieces).xz;
                    float2 along = next - previous;
                    float t = math.saturate(math.dot(centre - previous, along) / math.max(1e-6f, math.lengthsq(along)));
                    toTrack = math.min(toTrack, math.distance(centre, previous + along * t));
                    previous = next;
                }

                if (!SpeedZones.Covers(radius, math.distance(centre, data.Curve.Position(0.5f).xz), toTrack, halfWidth)) continue;
                if (RoadCosts.IsState(section) || InfrastructureOwners.OwnerOf(em, segment) != null)
                {
                    kept++;
                    continue;
                }

                railways++;
                Consider(segment, section);
            }

            unrestricted = none;

            void Consider(Entity segment, CrossSection section)
            {
                float restricted = RailSpeedLimits.Restriction(TrackRestrictions.LineKmh(section), askedKmh, units);
                if (restricted <= 0f) none++;
                if (!TrackRestrictions.Same(restricted, TrackRestrictions.OfKmh(section))) changes.Add((segment, restricted));
            }
        }
    }

    /// <summary>
    /// Sets a train line's top speed, by its number (#1002): its trains run no
    /// faster, wherever track and stock would let them, in steps of
    /// <see cref="RailSpeedLimits.StepKmh"/> below their own top speed; 0, or as
    /// fast as they go, takes it away (<see cref="TransportEditor.SetLineTopSpeed"/>).
    /// A line the state runs is the state's.
    /// </summary>
    public sealed class SetLineTopSpeedCommand : ISimCommand, IValidatedCommand, IOwnedCommand
    {
        /// <summary>The line's operator (issue #1410): a company's offices run their own lines.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Line(em, Number);

        public readonly int Number;

        /// <summary>The top speed, km/h; 0 for none. Not read when <see cref="Mph"/> is given.</summary>
        public readonly int Kmh;

        /// <summary>The top speed in mph, in steps of 5 mph (#1002: where the region's units are imperial); 0 for one in km/h.</summary>
        public readonly int Mph;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetLineTopSpeedCommand(int number, int kmh, int mph = 0)
        {
            Number = number;
            Kmh = math.clamp(kmh, 0, RailSpeedLimits.MaxTopSpeedKmh);
            Mph = math.clamp(mph, 0, RailSpeedLimits.MaxTopSpeedKmh);
        }

        /// <summary>The command for a top speed of <paramref name="kmh"/> asked for in the player's <paramref name="units"/>: carried in mph where they are imperial.</summary>
        public static SetLineTopSpeedCommand InUnits(int number, float kmh, UnitSystem units) =>
            units == UnitSystem.Imperial
                ? new SetLineTopSpeedCommand(number, 0, RailSpeedLimits.Whole(kmh, units))
                : new SetLineTopSpeedCommand(number, RailSpeedLimits.Whole(kmh, units));

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Kmh", Kmh, 0, RailSpeedLimits.MaxTopSpeedKmh), CommandLimits.Range("Mph", Mph, 0, RailSpeedLimits.MaxTopSpeedKmh));

        public void Apply(EntityManager em, ulong tick) =>
            Reason = TransportEditor.StateLineReason(em, Number) ?? (Mph > 0
                ? TransportEditor.SetLineTopSpeed(em, Number, RailSpeedLimits.FromShown(Mph, UnitSystem.Imperial), UnitSystem.Imperial)
                : TransportEditor.SetLineTopSpeed(em, Number, Kmh));
    }
}
