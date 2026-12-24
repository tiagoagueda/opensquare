using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Transit
{
    /// <summary>How a rider who needs step-free access boards a vehicle at a platform (#1391; heights decision A5, X9, X14).</summary>
    public enum BoardingAccess : byte
    {
        /// <summary>Level: the floor matches the platform within the region's step and gap.</summary>
        Level,
        /// <summary>Assisted: staff or the train's crew put out a ramp; the rider waits for them and the stop takes longer (X9, X14).</summary>
        Assisted,
        /// <summary>Not step-free.</summary>
        Steps,
    }

    /// <summary>A line's vehicles as the step-free boarding rule sees them (#1391): the floor a step-free rider boards at, the file's step-free answer and the aids on board.</summary>
    public readonly struct BoardingVehicle : IEquatable<BoardingVehicle>
    {
        /// <summary>The floor at the accessible door above rail or road, mm, the bus's kneel taken off; 0 when unknown.</summary>
        public readonly int FloorMm;

        /// <summary>The file's (or the role default's) step-free flag: what old stops keep (X18).</summary>
        public readonly bool StepFree;

        public readonly BoardingAids Aids;

        /// <summary>
        /// Somebody aboard can put out the ramp (X9): false for a driverless vehicle (no crew, as
        /// <see cref="StationStaffing.AssistAvailable"/> and the staff lane read <see cref="VehicleSpec.Crew"/> 0).
        /// </summary>
        public bool Crewed => !m_Crewless;

        readonly bool m_Crewless;

        public BoardingVehicle(int floorMm, bool stepFree, BoardingAids aids = BoardingAids.None, bool crewed = true)
        {
            FloorMm = Math.Max(0, floorMm);
            StepFree = stepFree;
            Aids = aids;
            m_Crewless = !crewed;
        }

        /// <summary>A vehicle type's: its spec's step-free floor less its kneel, its flag, its aids.</summary>
        public static BoardingVehicle Of(TransitVehicleType type)
        {
            if (type == null) return new BoardingVehicle(0, true);
            VehicleSpec s = type.Spec;
            int floor = s != null && s.BoardsAtPlatforms ? Math.Max(0, s.StepFreeFloorMm - s.KneelMm) : 0;
            return new BoardingVehicle(floor, type.StepFree, s?.Aids ?? BoardingAids.None, s == null || s.Crew > 0);
        }

        public bool Equals(BoardingVehicle other) => FloorMm == other.FloorMm && StepFree == other.StepFree && Aids == other.Aids && m_Crewless == other.m_Crewless;
        public override bool Equals(object obj) => obj is BoardingVehicle o && Equals(o);
        public override int GetHashCode() => (FloorMm * 397) ^ (StepFree ? 1 : 0) ^ ((int)Aids << 20) ^ (m_Crewless ? 1 << 30 : 0);
    }

    /// <summary>
    /// The step-free rule at a platform (#1391; heights decision §4.3, A5, X9, X14, X18), and the accessibility mark of a
    /// station's card. Level boarding: |platform − floor| within <see cref="StepFreeRules.VerticalMm"/> (plus
    /// <see cref="StepFreeRules.LegacyExtraMm"/> on legacy platforms), and the platform straight or no tighter than
    /// <see cref="StepFreeRules.LevelMinRadius"/> unless the vehicle closes the gap itself (gap filler, sliding step); a
    /// mini-high section is level for one door. Kinds that board by ramp (buses) are level when the vehicle is
    /// step-free and the kerb is at least <see cref="PlatformKindRules.RampMinKerbMm"/>; kinds that board by lift
    /// (coaches) only with a lift, assisted. Kinds whose heights come from the vehicle take its step-free flag.
    /// Otherwise boarding is assisted while the station is staffed or where the train's crew help
    /// (<see cref="StepFreeRules.OnboardAssist"/> on a vehicle with crew, X9: <see cref="StationStaffing.AssistAvailable"/>),
    /// else not step-free. An old platform (legacy, X18) keeps
    /// today's answer: the vehicle's step-free flag.
    /// </summary>
    public static class StepFreeBoarding
    {
        public static BoardingAccess At(in WalkPlatform platform, in BoardingVehicle vehicle, bool staffed, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            if (platform.Legacy) return vehicle.StepFree ? BoardingAccess.Level : BoardingAccess.Steps;
            PlatformKindRules kind = rules.Kind(platform.Kind);
            int height = StationWalk.HeightOf(platform, rules);
            bool level;
            switch (kind.Boarding)
            {
                case BoardingKind.Ramp:
                    level = vehicle.StepFree && height >= kind.RampMinKerbMm;
                    break;
                case BoardingKind.Lift:
                    return (vehicle.Aids & BoardingAids.Lift) != 0 ? BoardingAccess.Assisted : BoardingAccess.Steps;
                default:
                    if (kind.HeightsFromVehicle || vehicle.FloorMm <= 0)
                    {
                        level = vehicle.StepFree;
                        break;
                    }

                    level = platform.MiniHigh || rules.StepFree.StepLimit(platform.Legacy).VerdictOf(Math.Abs(height - vehicle.FloorMm)) != LimitVerdict.Refuse;
                    if (level && !platform.MiniHigh && platform.MinRadius < rules.StepFree.LevelMinRadius
                        && (vehicle.Aids & (BoardingAids.GapFiller | BoardingAids.SlidingStep)) == 0)
                    {
                        level = false;
                    }

                    break;
            }

            if (level) return BoardingAccess.Level;
            // Staff at the station, or the train's crew where the region lets them (X9; a driverless train has none).
            StationStaffState state = staffed ? StationStaffState.Staffed : StationStaffState.Unstaffed;
            return StationStaffing.AssistAvailable(state, vehicle.Crewed, rules.StepFree.OnboardAssist) ? BoardingAccess.Assisted : BoardingAccess.Steps;
        }

        /// <summary>The worse of two answers (a line of several vehicle types is as step-free as its worst, heights decision §4.3).</summary>
        public static BoardingAccess Worst(BoardingAccess a, BoardingAccess b) => b > a ? b : a;

        /// <summary>
        /// Extra seconds a rider who needs step-free access spends boarding (#1391): none for level boarding, the wait for
        /// the ramp (<see cref="StepFreeRules.AssistSeconds"/>, X14) when assisted, +∞ (not for them) otherwise.
        /// </summary>
        public static float ExtraSeconds(BoardingAccess access, PlatformRules rules = null)
        {
            switch (access)
            {
                case BoardingAccess.Level: return 0f;
                case BoardingAccess.Assisted: return Math.Max(0f, (rules ?? PlatformRules.Current).StepFree.AssistSeconds);
                default: return float.PositiveInfinity;
            }
        }

        /// <summary>
        /// Extra dwell seconds per person boarding at a stop whose boarding is <paramref name="access"/> (X14): the share
        /// of riders who need step-free access (<see cref="StepFreeRules.Share"/>) each adding
        /// <see cref="StepFreeRules.AssistSeconds"/> at their door when boarding is assisted; nothing otherwise.
        /// </summary>
        public static float AssistDwellPerBoarding(BoardingAccess access, PlatformRules rules = null)
        {
            if (access != BoardingAccess.Assisted) return 0f;
            StepFreeRules r = (rules ?? PlatformRules.Current).StepFree;
            return Math.Max(0f, r.Share) * Math.Max(0f, r.AssistSeconds);
        }

        /// <summary>
        /// The accessibility mark on a station's card (#1391, <see cref="StationAccess"/>): from each platform's step-free
        /// way from the street and its boarding (<paramref name="boarding"/>, by platform; null or a missing entry: no line
        /// calls there yet, so only the way counts). Every platform level and step-free: step-free; every one at least
        /// assisted: assisted; some: partly; none: steps. A station without platforms is not worked out.
        /// </summary>
        public static StationAccess Mark(StationWalk walk, IReadOnlyList<BoardingAccess?> boarding = null)
        {
            if (walk == null || walk.PlatformCount == 0) return StationAccess.Unknown;
            int full = 0, assisted = 0;
            for (int p = 0; p < walk.PlatformCount; p++)
            {
                if (!walk.StepFreeRoute(p)) continue;
                BoardingAccess b = boarding != null && p < boarding.Count && boarding[p].HasValue ? boarding[p].Value : BoardingAccess.Level;
                if (b == BoardingAccess.Level) full++;
                else if (b == BoardingAccess.Assisted) assisted++;
            }

            int n = walk.PlatformCount;
            if (full == n) return StationAccess.StepFree;
            if (full + assisted == n) return StationAccess.Assisted;
            return full + assisted > 0 ? StationAccess.Partial : StationAccess.Steps;
        }

        /// <summary>
        /// Whether a traveller needs step-free access (#1391, B2: a fixed share by region): the same answer for the same
        /// person every time, from a hash of their household and person ids, true for about <paramref name="share"/> of
        /// people.
        /// </summary>
        public static bool Needs(uint householdId, ulong personId, float share) => Drawn(0x9E3779B97F4A7C15UL, householdId, personId, share);

        /// <summary>Whether a traveller carries luggage or pushes a pram (#1520): as <see cref="Needs"/>, drawn apart from it.</summary>
        public static bool HasLuggage(uint householdId, ulong personId, float share) => Drawn(0xC2B2AE3D27D4EB4FUL, householdId, personId, share);

        static bool Drawn(ulong salt, uint householdId, ulong personId, float share)
        {
            if (!(share > 0f)) return false;
            if (share >= 1f) return true;
            ulong h = salt ^ householdId;
            h ^= personId + 0x632BE59BD9B4E019UL + (h << 6) + (h >> 2);
            h ^= h >> 33;
            h *= 0xFF51AFD7ED558CCDUL;
            h ^= h >> 33;
            h *= 0xC4CEB9FE1A85EC53UL;
            h ^= h >> 33;
            return (h % 1_000_000UL) < (ulong)Math.Round(share * 1_000_000.0);
        }
    }
}
