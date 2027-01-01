using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>How a part of a model moves (see <see cref="ModelMotion"/>).</summary>
    public enum PartMotion : byte
    {
        /// <summary>Fixed to the model.</summary>
        None,

        /// <summary>A wheel: turns about its own X axis (the axle) as the vehicle travels.</summary>
        Wheel,

        /// <summary>A door leaf that slides its own width towards -Z (towards the back) to open.</summary>
        DoorMinusZ,

        /// <summary>A door leaf that slides its own width towards +Z (towards the front) to open.</summary>
        DoorPlusZ,

        /// <summary>A walker's left leg (+X): swings about X at the hip as they walk.</summary>
        LegLeft,

        /// <summary>A walker's right leg (-X), in the opposite phase to the left.</summary>
        LegRight,

        /// <summary>A walker's left arm: swings about X at the shoulder, against the left leg.</summary>
        ArmLeft,

        /// <summary>A walker's right arm, against the right leg.</summary>
        ArmRight,

        /// <summary>A cyclist's left leg: rises and falls a little about the hip with the pedal stroke.</summary>
        PedalLeft,

        /// <summary>A cyclist's right leg, half a turn of the cranks from the left.</summary>
        PedalRight,

        /// <summary>A door that rises its own height (a fire station's sectional bay door).</summary>
        DoorPlusY,

        /// <summary>A playground swing: a pendulum about its X axis through its origin (the top bar), while the park is open.</summary>
        Swing,

        /// <summary>A playground roundabout: turns about its Y axis while the park is open.</summary>
        Spin,

        /// <summary>A gate leaf hinged at its origin: turns up to 90° about Y while the place is open.</summary>
        GateLeft,

        /// <summary>The other leaf of a pair, turning the other way.</summary>
        GateRight,

        /// <summary>Sails or blades turning about their Z axis (the shaft) through the hub.</summary>
        Rotor,

        /// <summary>
        /// The walking beam of a beam pump (an oil well's nodding donkey): nods
        /// about its X axis through its origin (the bearing on the samson post),
        /// the horse's head at its -Z end going down as the +Z end goes up, a
        /// few strokes a minute, day and night.
        /// </summary>
        BeamPump,

        /// <summary>The cranks and counterweights of a beam pump: turn about their X axis (the gearbox shaft), one turn a stroke, in step with the beam.</summary>
        PumpCrank,

        /// <summary>
        /// A pantograph (#919): its frame on the roof, which stays put, holding
        /// its arms (<see cref="PantographLower"/>, <see cref="PantographUpper"/>,
        /// <see cref="PantographHead"/>), modelled raised, which fold down away
        /// from wires (<see cref="ModelMotion.FoldPantograph"/>).
        /// </summary>
        Pantograph,

        /// <summary>The pantograph nearer the front (+Z) of a vehicle with two: up only under wires when the vehicle goes backwards, so it trails.</summary>
        PantographPlusZ,

        /// <summary>The pantograph nearer the back (-Z) of a vehicle with two: up only under wires when the vehicle goes forwards, so it trails.</summary>
        PantographMinusZ,

        /// <summary>A pantograph's lower arm (<c>pan-lower</c>): hinged at its origin on the frame, turns about X.</summary>
        PantographLower,

        /// <summary>A pantograph's upper arm (<c>pan-upper</c>): hinged at its origin, the knee, to the lower arm's end; turns about X and goes with the knee.</summary>
        PantographUpper,

        /// <summary>A pantograph's head (<c>pan-head</c>), its origin where the upper arm holds it: rises and falls straight, level.</summary>
        PantographHead,

        /// <summary>
        /// A rail vehicle's bogie (<c>bogie</c>), frame and wheels: it stays level on
        /// the track while a tilting train's body leans into a curve (#932,
        /// <see cref="ModelMotion.LeansWithBody"/>); otherwise fixed to the model.
        /// </summary>
        Bogie,

        /// <summary>A headlight at the vehicle's +Z end (<c>headlight+z</c>): drawn, lit, only while that end leads the train (<see cref="ModelMotion.LampLit"/>).</summary>
        HeadlightPlusZ,

        /// <summary>A headlight at its -Z end (<c>headlight-z</c>).</summary>
        HeadlightMinusZ,

        /// <summary>A red tail light at its +Z end (<c>taillight+z</c>): drawn, lit, only while that end is the back of the train.</summary>
        TaillightPlusZ,

        /// <summary>A tail light at its -Z end (<c>taillight-z</c>).</summary>
        TaillightMinusZ,

        /// <summary>
        /// A rear-view mirror on a cab at the vehicle's +Z end (<c>mirror+z</c>, #941):
        /// hinged at its origin, modelled folded along the body towards the
        /// vehicle's middle; swings out about Y while that end leads the train
        /// (<see cref="ModelMotion.MirrorDegrees"/>).
        /// </summary>
        MirrorPlusZ,

        /// <summary>A rear-view mirror on a cab at its -Z end (<c>mirror-z</c>), modelled folded towards +Z.</summary>
        MirrorMinusZ,

        /// <summary>
        /// Part of a vehicle's load (#939): <c>load-25</c>, <c>load-50</c>, <c>load-half</c>,
        /// <c>load-full</c>... drawn only while the vehicle is at least that full
        /// (<see cref="ModelMotion.LoadShare"/>, <see cref="ModelMotion.LoadShown"/>), so a wagon
        /// shows empty, part loaded or full, and its load grows layer by layer as it is loaded.
        /// </summary>
        Load,

        /// <summary>
        /// A part hinged across the vehicle (<c>hinge-x+90</c>, <c>hinge-x-75</c>, #1196): turns
        /// about its X axis through its origin, the hinge line, by the degrees its name gives
        /// (<see cref="ModelMotion.HingeDegrees"/>) times how open the vehicle's doors are, while
        /// it loads at a stop: an end plate, a canopy or an inner ramp. Positive by the right-hand
        /// rule about +X in the glTF file, so +90 lays a plate standing up (+Y) down along +Z.
        /// Turns whichever side the platform is on (<see cref="ModelMotion.HingeTurn"/>).
        /// </summary>
        HingeX,

        /// <summary>
        /// A flap hinged along the vehicle (<c>hinge-z90</c>, #1196): turns about its Z axis through
        /// its origin by the degrees its name gives times how open the doors are, its top (+Y)
        /// swinging out away from the vehicle's centre line on whichever side it is, so a plate
        /// standing up on its hinge lies down to bridge the gap to the platform. Only on the
        /// platform side, as door leaves (<see cref="ModelMotion.HingeTurn"/>).
        /// </summary>
        HingeZ,

        /// <summary>A part that lowers its own height (<c>door-y</c>, #1196) while the doors are open, both sides: the props under a loading wagon, the mirror of <see cref="DoorPlusY"/>.</summary>
        DoorMinusY,
    }

    /// <summary>What the lamps at one end of a vehicle show (#932): none, white headlights (the end that leads the train) or red tail lights (its back end).</summary>
    public enum LampEnd : byte
    {
        Off,
        Head,
        Tail,
    }

    /// <summary>
    /// Where a pantograph's hinges are in its model, metres, as modelled
    /// (raised): the lower arm's hinge on the frame (B), the knee (K) and the
    /// head's joint (H), each as height (Y) and along the vehicle (Z), and the
    /// pantograph they belong to (<see cref="PartMotion.Pantograph"/> or one end's).
    /// </summary>
    public readonly struct PantographRig
    {
        public readonly float By, Bz, Ky, Kz, Hy, Hz;
        public readonly PartMotion End;

        public PantographRig(float by, float bz, float ky, float kz, float hy, float hz, PartMotion end)
        {
            By = by;
            Bz = bz;
            Ky = ky;
            Kz = kz;
            Hy = hy;
            Hz = hz;
            End = end;
        }

        /// <summary>Whether the rig was found: a pantograph with both arms of some length.</summary>
        public bool IsValid => ModelMotion.IsPantograph(End) && Length(Ky - By, Kz - Bz) > 1e-3f && Length(Hy - Ky, Hz - Kz) > 1e-3f;

        internal static float Length(float y, float z) => (float)Math.Sqrt(y * y + z * z);
    }

    /// <summary>
    /// A pantograph's arms at some height (<see cref="ModelMotion.FoldPantograph"/>):
    /// how far each arm has turned about X from where it was modelled, degrees
    /// (positive turns +Y towards +Z), where the knee is now, and how far the head has come down.
    /// </summary>
    public readonly struct PantographFold
    {
        public readonly float LowerDegrees, UpperDegrees;
        public readonly float KneeY, KneeZ;
        public readonly float HeadDrop;

        public PantographFold(float lowerDegrees, float upperDegrees, float kneeY, float kneeZ, float headDrop)
        {
            LowerDegrees = lowerDegrees;
            UpperDegrees = upperDegrees;
            KneeY = kneeY;
            KneeZ = kneeZ;
            HeadDrop = headDrop;
        }
    }

    /// <summary>
    /// Moving parts of models, by the name of their glTF node: a node called
    /// <c>wheel</c> (or <c>wheel.1</c>, <c>wheel_front</c>...) turns about its
    /// X axis through its origin as the vehicle travels; <c>door+z</c> and
    /// <c>door-z</c> slide by their own depth along Z while the vehicle stands
    /// at a stop with its doors open; <c>door-y</c> lowers and <c>hinge-x±NN</c>,
    /// <c>hinge-zNN</c> turn about a hinge there too (#1196). People walk:<c>leg-l</c>, <c>leg-r</c>
    /// swing about X at the hip and <c>arm-l</c>, <c>arm-r</c> at the shoulder,
    /// one stride for every <see cref="StrideMetres"/> walked; a cyclist's
    /// <c>pedal-l</c>, <c>pedal-r</c> legs rise and fall with the pedals. Driven
    /// only by simulation state (how far a vehicle or person has gone, how
    /// fast, when it pulled in and when it leaves), so every player sees the
    /// same. Pure maths for the views; see docs/ASSETS.md.
    /// </summary>
    public static class ModelMotion
    {
        /// <summary>Seconds a door takes to open or to close.</summary>
        public const float DoorSeconds = 1.5f;

        /// <summary>Seconds a pantograph takes to rise or to fold down (#919).</summary>
        public const float PantographSeconds = 3f;

        /// <summary>How high a folded pantograph's head stays above its lower hinge, metres, at the least (#919).</summary>
        public const float PantographFoldedMetres = 0.12f;

        /// <summary>Metres walked in one full stride (a step with each foot).</summary>
        public const float StrideMetres = 1.5f;

        /// <summary>How far legs and arms swing forwards and back at a full walking pace, degrees.</summary>
        public const float LegSwingDegrees = 30f, ArmSwingDegrees = 20f;

        /// <summary>Metres a town bicycle goes for one turn of the pedals, and how far a cyclist's legs rise and fall, degrees.</summary>
        public const float PedalStrokeMetres = 4.4f, PedalSwingDegrees = 14f;

        /// <summary>Walking at this speed or faster swings the limbs fully; standing still, not at all (metres a second).</summary>
        public const float FullGaitSpeed = 1.0f;

        /// <summary>The motion a node's name asks for.</summary>
        public static PartMotion FromNodeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return PartMotion.None;
            string n = name.Trim().ToLowerInvariant();
            // Before the bare stem: "pantograph-z" is also "pantograph" and a suffix.
            if (Named(n, "pantograph+z")) return PartMotion.PantographPlusZ;
            if (Named(n, "pantograph-z")) return PartMotion.PantographMinusZ;
            if (Named(n, "pantograph")) return PartMotion.Pantograph;
            if (Named(n, "pan-lower")) return PartMotion.PantographLower;
            if (Named(n, "pan-upper")) return PartMotion.PantographUpper;
            if (Named(n, "pan-head")) return PartMotion.PantographHead;
            if (Named(n, "door+z")) return PartMotion.DoorPlusZ;
            if (Named(n, "door-z")) return PartMotion.DoorMinusZ;
            if (Named(n, "wheel")) return PartMotion.Wheel;
            if (Named(n, "leg-l")) return PartMotion.LegLeft;
            if (Named(n, "leg-r")) return PartMotion.LegRight;
            if (Named(n, "arm-l")) return PartMotion.ArmLeft;
            if (Named(n, "arm-r")) return PartMotion.ArmRight;
            if (Named(n, "pedal-l")) return PartMotion.PedalLeft;
            if (Named(n, "pedal-r")) return PartMotion.PedalRight;
            if (Named(n, "door+y")) return PartMotion.DoorPlusY;
            if (Named(n, "door-y")) return PartMotion.DoorMinusY;
            if (Hinge(n, out PartMotion hinge, out _)) return hinge;
            if (Named(n, "swing")) return PartMotion.Swing;
            if (Named(n, "spin")) return PartMotion.Spin;
            if (Named(n, "gate-left")) return PartMotion.GateLeft;
            if (Named(n, "gate-right")) return PartMotion.GateRight;
            if (Named(n, "rotor")) return PartMotion.Rotor;
            if (Named(n, "bogie")) return PartMotion.Bogie;
            if (Named(n, "headlight+z")) return PartMotion.HeadlightPlusZ;
            if (Named(n, "headlight-z")) return PartMotion.HeadlightMinusZ;
            if (Named(n, "taillight+z")) return PartMotion.TaillightPlusZ;
            if (Named(n, "taillight-z")) return PartMotion.TaillightMinusZ;
            if (Named(n, "mirror+z")) return PartMotion.MirrorPlusZ;
            if (Named(n, "mirror-z")) return PartMotion.MirrorMinusZ;
            if (Named(n, "beam-pump")) return PartMotion.BeamPump;
            if (Named(n, "pump-crank")) return PartMotion.PumpCrank;
            if (Named(n, "load")) return PartMotion.Load;
            return PartMotion.None;
        }

        /// <summary>
        /// How full a vehicle must be for a load part to show, 0 to 1 (#939), from its
        /// node's name: the percentage after <c>load-</c> (<c>load-25</c> from a quarter,
        /// <c>load-100</c> only full), or <c>load-half</c>, <c>load-full</c>; any other
        /// load node only when full. Blender's suffixes (<c>load-25.001</c>) are ignored.
        /// </summary>
        public static float LoadShare(string name)
        {
            if (FromNodeName(name) != PartMotion.Load) return 1f;
            string n = name.Trim().ToLowerInvariant();
            string rest = n.Length > 5 ? n.Substring(5) : string.Empty;
            if (rest.StartsWith("half", StringComparison.Ordinal)) return 0.5f;
            int digits = 0, value = 0;
            while (digits < rest.Length && digits < 3 && rest[digits] >= '0' && rest[digits] <= '9')
            {
                value = value * 10 + (rest[digits] - '0');
                digits++;
            }

            return digits == 0 || value <= 0 || value > 100 ? 1f : value / 100f;
        }

        /// <summary>Whether a load part needing <paramref name="share"/> (<see cref="LoadShare"/>) shows on a vehicle <paramref name="load"/> full (0 to 1).</summary>
        public static bool LoadShown(float share, float load) => load + 1e-4f >= share;

        /// <summary>
        /// How far a hinged part turns when the doors are fully open, degrees (#1196), from its
        /// node's name: <c>hinge-x</c> or <c>hinge-z</c>, then an optional sign and a whole number
        /// of degrees from 1 to 360 (<c>hinge-x+90</c>, <c>hinge-x-75</c>, <c>hinge-z90</c>), then
        /// nothing or a suffix after '.', '-', '_' or ' ' (Blender's <c>hinge-x+90.001</c>). 0 for
        /// any other name, a missing angle or one out of range: such a node does not move.
        /// </summary>
        public static float HingeDegrees(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0f;
            return Hinge(name.Trim().ToLowerInvariant(), out _, out float degrees) ? degrees : 0f;
        }

        /// <summary>Reads a hinge's name (<see cref="HingeDegrees"/>), already trimmed and lower case: its motion and its signed degrees.</summary>
        static bool Hinge(string n, out PartMotion motion, out float degrees)
        {
            motion = PartMotion.None;
            degrees = 0f;
            const string stem = "hinge-";
            if (!n.StartsWith(stem, StringComparison.Ordinal) || n.Length <= stem.Length + 1) return false;
            char axis = n[stem.Length];
            if (axis != 'x' && axis != 'z') return false;
            int i = stem.Length + 1;
            int sign = 1;
            if (i < n.Length && (n[i] == '+' || n[i] == '-'))
            {
                sign = n[i] == '-' ? -1 : 1;
                i++;
            }

            int start = i, value = 0;
            while (i < n.Length && i - start < 3 && n[i] >= '0' && n[i] <= '9')
            {
                value = value * 10 + (n[i] - '0');
                i++;
            }

            // A number, whole, then the end of the name or a suffix; no more than 360 degrees.
            if (i == start || value <= 0 || value > 360) return false;
            if (i < n.Length && ".-_ ".IndexOf(n[i]) < 0) return false;
            motion = axis == 'x' ? PartMotion.HingeX : PartMotion.HingeZ;
            degrees = sign * value;
            return true;
        }

        /// <summary>
        /// How far a part that rises or lowers with the doors has moved along its Y axis, in its
        /// own units: a <c>door+y</c> bay door up by its <paramref name="height"/> times
        /// <paramref name="doorsOpen"/> (0 to 1), a <c>door-y</c> prop down by its height the same
        /// way (#1196), both whichever side the platform is on. Anything else: 0.
        /// </summary>
        public static float LiftBy(PartMotion motion, float height, float doorsOpen)
        {
            float open = Math.Max(0f, Math.Min(1f, doorsOpen));
            return motion == PartMotion.DoorPlusY ? height * open
                : motion == PartMotion.DoorMinusY ? -height * open
                : 0f;
        }

        /// <summary>
        /// How far a hinged part is turned, degrees, as the game draws it (#1196): a part named
        /// for <paramref name="degrees"/> (<see cref="HingeDegrees"/>) turns by them times
        /// <paramref name="doorsOpen"/> (0 to 1, <see cref="DoorOpening"/>). A <c>hinge-x</c> part
        /// turns about its X axis whichever side the platform is on: positive turns +Y towards +Z,
        /// the same in the game as in the glTF file, since negating X leaves a turn about X as it
        /// is. A <c>hinge-z</c> flap turns about its Z axis only on the platform side
        /// (<paramref name="doorSide"/>: +1 the vehicle's right, -1 its left, 0 both), its +Y
        /// outward from the vehicle for positive degrees: <paramref name="nodeX"/> is where its
        /// hinge is across the model as the game draws it (+X the vehicle's right, 0 or more
        /// counted as the right), and Unity turns +X towards +Y for a positive angle about Z, so a
        /// flap on the right turns by a negative angle and one on the left by a positive one.
        /// Which side comes from where the hinge is, so the X the importer negates does not
        /// matter. Anything not hinged: 0.
        /// </summary>
        public static float HingeTurn(PartMotion motion, float degrees, float nodeX, float doorsOpen, sbyte doorSide)
        {
            float open = Math.Max(0f, Math.Min(1f, doorsOpen));
            if (open <= 0f) return 0f;
            switch (motion)
            {
                case PartMotion.HingeX:
                    return degrees * open;
                case PartMotion.HingeZ:
                    sbyte side = nodeX >= 0f ? (sbyte)1 : (sbyte)-1;
                    if (doorSide != 0 && doorSide != side) return 0f;
                    return -side * degrees * open;
                default:
                    return 0f;
            }
        }

        /// <summary>The name itself, or the name and a suffix after '.', '_', '-' or ' ' (Blender's wheel.001, wheel_front).</summary>
        static bool Named(string n, string stem) =>
            n == stem || (n.StartsWith(stem, StringComparison.Ordinal) && n.Length > stem.Length && ".-_ ".IndexOf(n[stem.Length]) >= 0);

        /// <summary>
        /// How far a wheel of this radius has turned after rolling this far,
        /// radians in [0, 2π): forward travel turns it forwards.
        /// </summary>
        public static float WheelAngle(double distanceMetres, float radiusMetres)
        {
            if (radiusMetres <= 1e-4f) return 0f;
            double turns = distanceMetres / (2.0 * Math.PI * radiusMetres);
            turns -= Math.Floor(turns);
            return (float)(turns * 2.0 * Math.PI);
        }

        /// <summary>Whether a part moves with how open its vehicle's doors are (<see cref="ModelPose.DoorsOpen"/>): a door leaf, a hinged ramp, lid or flap, props, a crane's booms.</summary>
        public static bool FollowsDoors(PartMotion motion) => motion is PartMotion.DoorPlusZ or PartMotion.DoorMinusZ or PartMotion.DoorPlusY or PartMotion.DoorMinusY
            or PartMotion.HingeX or PartMotion.HingeZ;

        /// <summary>Whether a part swings with walking or pedalling (<see cref="SwingDegrees"/>).</summary>
        public static bool Swings(PartMotion motion) => motion >= PartMotion.LegLeft && motion <= PartMotion.PedalRight;

        /// <summary>How fully a person's limbs swing at this speed, 0 (standing) to 1.</summary>
        public static float Gait(float speedMetresPerSecond) =>
            Math.Max(0f, Math.Min(1f, speedMetresPerSecond / FullGaitSpeed));

        /// <summary>
        /// How far a swinging limb is turned about X, degrees, after walking or
        /// riding <paramref name="travelledMetres"/> at <paramref name="gait"/>
        /// (0 to 1): positive turns the bottom of a hanging limb back. Left and
        /// right are in opposite phase, and each arm swings against the leg on
        /// its side, as people walk.
        /// </summary>
        public static float SwingDegrees(PartMotion motion, double travelledMetres, float gait)
        {
            if (!Swings(motion) || gait <= 0f) return 0f;
            bool pedal = motion == PartMotion.PedalLeft || motion == PartMotion.PedalRight;
            double cycle = travelledMetres / (pedal ? PedalStrokeMetres : StrideMetres);
            cycle -= Math.Floor(cycle);
            float wave = (float)Math.Sin(cycle * 2.0 * Math.PI);
            float amplitude = motion switch
            {
                PartMotion.LegLeft => LegSwingDegrees,
                PartMotion.LegRight => -LegSwingDegrees,
                PartMotion.ArmLeft => -ArmSwingDegrees,
                PartMotion.ArmRight => ArmSwingDegrees,
                PartMotion.PedalLeft => PedalSwingDegrees,
                _ => -PedalSwingDegrees,
            };
            return amplitude * wave * Math.Min(1f, gait);
        }

        /// <summary>Hours a park and its gates are open, local time: from 7:00 until 21:00.</summary>
        public const int OpensAt = 7, ClosesAt = 21;

        /// <summary>A swing's arc either way, degrees, and how long one there-and-back takes, seconds.</summary>
        public const float SwingDegreesMax = 25f, SwingPeriod = 2.6f;

        /// <summary>Seconds a playground roundabout takes for a turn, and a windmill's turns a minute.</summary>
        public const float SpinSeconds = 3.5f, RotorRpm = 12f;

        /// <summary>How far a gate opens, degrees.</summary>
        public const float GateDegrees = 90f;

        /// <summary>A beam pump's strokes a minute, and how far its walking beam nods either way, degrees.</summary>
        public const float PumpStrokesPerMinute = 8f, PumpBeamDegrees = 18f;

        /// <summary>
        /// A beam pump's own phase, 0 to 1, from where its parts stand across
        /// the model (<paramref name="nodeX"/>, metres): the pumps of a wellsite
        /// stand side by side and do not nod in step, while a pump's beam and
        /// cranks, whose nodes share their X, stay together. Rounded to a
        /// quarter metre so float noise in the node's matrix does not change it.
        /// </summary>
        public static double PumpPhase(float nodeX) => LivingMotion.Jitter(Math.Round(nodeX * 4.0) / 4.0 + 0.1, 0.1);

        /// <summary>
        /// A beam pump's part, degrees about its X axis, after
        /// <paramref name="seconds"/> of the movement clock at its own
        /// <paramref name="phase"/> (turns, <see cref="PumpPhase"/>). The beam
        /// nods <see cref="PumpBeamDegrees"/> either way: positive lifts its -Z
        /// end, the horse's head, and lowers the other. The cranks turn a full
        /// turn a stroke; a crank modelled pointing up (+Y) from its shaft
        /// stands level towards +Z when the beam is level and is at the top as
        /// the beam's +Z end is, so the counterweights rise as the head goes
        /// down. Runs day and night; 0 for other parts.
        /// </summary>
        public static float PumpDegrees(PartMotion motion, double seconds, double phase = 0)
        {
            if (motion != PartMotion.BeamPump && motion != PartMotion.PumpCrank) return 0f;
            double turns = seconds * PumpStrokesPerMinute / 60.0 + phase;
            turns -= Math.Floor(turns);
            if (motion == PartMotion.BeamPump) return PumpBeamDegrees * (float)Math.Sin(turns * 2.0 * Math.PI);
            double crank = turns * 360.0 + 90.0;
            return (float)(crank - Math.Floor(crank / 360.0) * 360.0);
        }

        /// <summary>
        /// How open a public place is, 0 to 1, at this calendar time: open from
        /// <see cref="OpensAt"/> to <see cref="ClosesAt"/>, its gates taking a
        /// minute of the calendar to swing.
        /// </summary>
        public static float PlaceOpen(long calendarMs)
        {
            const long minute = 60_000, day = 24 * 60 * minute;
            long ms = ((calendarMs % day) + day) % day;
            float minutes = ms / (float)minute;
            float sinceOpening = minutes - OpensAt * 60f, untilClosing = ClosesAt * 60f - minutes;
            return Math.Max(0f, Math.Min(1f, Math.Min(sinceOpening, untilClosing)));
        }

        /// <summary>
        /// How far a part that turns with time (swings, roundabouts, gates,
        /// sails) is turned, degrees, after <paramref name="seconds"/> of the
        /// movement clock, with the place <paramref name="open"/> (0 to 1).
        /// Swings and roundabouts rest while the place is shut; sails and beam
        /// pumps (at no phase of their own, <see cref="PumpDegrees"/>) turn all
        /// the time; gates follow the opening.
        /// </summary>
        public static float TurnDegrees(PartMotion motion, double seconds, float open)
        {
            switch (motion)
            {
                case PartMotion.Swing:
                {
                    double phase = seconds / SwingPeriod;
                    phase -= Math.Floor(phase);
                    return SwingDegreesMax * (float)Math.Sin(phase * 2.0 * Math.PI) * Math.Max(0f, Math.Min(1f, open));
                }
                case PartMotion.Spin:
                {
                    if (open <= 0f) return 0f;
                    double turns = seconds / SpinSeconds;
                    return (float)((turns - Math.Floor(turns)) * 360.0);
                }
                case PartMotion.Rotor:
                {
                    double turns = seconds * RotorRpm / 60.0;
                    return (float)((turns - Math.Floor(turns)) * 360.0);
                }
                case PartMotion.GateLeft:
                    return GateDegrees * Math.Max(0f, Math.Min(1f, open));
                case PartMotion.GateRight:
                    return -GateDegrees * Math.Max(0f, Math.Min(1f, open));
                case PartMotion.BeamPump:
                case PartMotion.PumpCrank:
                    return PumpDegrees(motion, seconds);
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Which side of a vehicle a point lies on, as its doors see it: +1 on
        /// its right, -1 on its left, 0 straight ahead or behind. The vehicle
        /// stands at (fx, fz) facing (dx, dz) on the ground; the model's right
        /// is +X in the game (-X in glTF, where a bus's kerb doors are).
        /// </summary>
        public static sbyte SideOf(float fx, float fz, float dx, float dz, float px, float pz)
        {
            // Facing +Z, right is +X: the right of (dx, dz) is (dz, -dx).
            float d = (px - fx) * dz - (pz - fz) * dx;
            return d > 1e-3f ? (sbyte)1 : d < -1e-3f ? (sbyte)-1 : (sbyte)0;
        }

        /// <summary>
        /// The side a train's doors open at a station: its platform is on the
        /// outer side of a double track, away from the other track beside it
        /// (<paramref name="hasOther"/> and the nearest point of that track); a
        /// single track with platforms on both sides opens both (0).
        /// </summary>
        public static sbyte PlatformSide(float fx, float fz, float dx, float dz, bool hasOther, float ox, float oz) =>
            hasOther ? (sbyte)-SideOf(fx, fz, dx, dz, ox, oz) : (sbyte)0;

        /// <summary>How near to the train's middle line a platform's middle may be and still be a platform of its own, and how far, metres (#1192).</summary>
        public const float PlatformNearMetres = 1f, PlatformFarMetres = 8f;

        /// <summary>How far past a platform section's middle (half of one 20 m section) a train's end may reach and still stand at it, metres.</summary>
        public const float PlatformHalfSection = 10f;

        /// <summary>
        /// The side a train's doors open at a station, from the platforms really laid
        /// beside it (#1192): a platform whose middle lies within
        /// <see cref="PlatformFarMetres"/> across the train, along its length (a train
        /// standing with its front at (<paramref name="fx"/>, <paramref name="fz"/>) facing
        /// (<paramref name="dx"/>, <paramref name="dz"/>), <paramref name="trainMetres"/> long).
        /// Platforms on its right only: +1; on its left only: -1; on both sides (the
        /// Spanish solution, or a twin platform across a single track): 0, both sides.
        /// With no platform known beside it, <paramref name="fallback"/> (the guess from
        /// the next track, <see cref="PlatformSide"/>). An island platform is a platform
        /// beside each of its two tracks, so each train sees it on its own inner side.
        /// </summary>
        public static sbyte PlatformSideAt(float fx, float fz, float dx, float dz, float trainMetres,
            System.Collections.Generic.IReadOnlyList<(float x, float z)> platforms, sbyte fallback)
        {
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (platforms == null || platforms.Count == 0 || !(length > 1e-6f)) return fallback;
            dx /= length;
            dz /= length;
            float behind = -Math.Max(0f, trainMetres) - PlatformHalfSection;
            bool right = false, left = false;
            for (int i = 0; i < platforms.Count; i++)
            {
                float rx = platforms[i].x - fx, rz = platforms[i].z - fz;
                float along = rx * dx + rz * dz;
                if (along < behind || along > PlatformHalfSection) continue;
                float across = rx * dz - rz * dx; // positive: on the train's right
                float away = Math.Abs(across);
                if (away < PlatformNearMetres || away > PlatformFarMetres) continue;
                if (across > 0f) right = true;
                else left = true;
            }

            return right && left ? (sbyte)0 : right ? (sbyte)1 : left ? (sbyte)-1 : fallback;
        }

        /// <summary>
        /// How open the doors are, 0 to 1, for a vehicle that pulled in at
        /// <paramref name="arrivedTick"/> and leaves at <paramref name="leavesTick"/>:
        /// they open over <see cref="DoorSeconds"/> after it stops and are shut
        /// again by the time it leaves. A stop too short for both still opens
        /// them part way.
        /// </summary>
        public static float DoorOpening(ulong nowTick, ulong arrivedTick, ulong leavesTick, int ticksPerSecond)
        {
            if (nowTick < arrivedTick || nowTick >= leavesTick || ticksPerSecond <= 0) return 0f;
            float since = (nowTick - arrivedTick) / (float)ticksPerSecond;
            float until = (leavesTick - nowTick) / (float)ticksPerSecond;
            return Math.Min(1f, Math.Min(since, until) / DoorSeconds);
        }
    
        /// <summary>Whether a part is a pantograph's frame, for one end or the only one (<see cref="PantographRaised"/>).</summary>
        public static bool IsPantograph(PartMotion motion) => motion >= PartMotion.Pantograph && motion <= PartMotion.PantographMinusZ;

        /// <summary>
        /// Whether a part leans with a tilting train's body (#932, <see cref="BodyTilt"/>):
        /// everything but the running gear (wheels and <c>bogie</c> nodes), which stays
        /// on the track, and the pantographs, which stay upright under the wire as the
        /// Pendolino's do, their frames held by the bogies through the body.
        /// </summary>
        public static bool LeansWithBody(PartMotion motion) =>
            motion != PartMotion.Wheel && motion != PartMotion.Bogie && !IsPantograph(motion) && !IsPantographArm(motion);

        /// <summary>Whether a part is a headlight or a tail light at one end (#932, <see cref="LampLit"/>).</summary>
        public static bool IsLamp(PartMotion motion) => motion >= PartMotion.HeadlightPlusZ && motion <= PartMotion.TaillightMinusZ;

        /// <summary>
        /// Whether a glowing material (<c>light_*</c>) is a vehicle's headlight or tail
        /// light, <c>light_head*</c> or <c>light_tail*</c>: these shine day and night,
        /// as real trains run with them on (#932), where a street lamp's head lights
        /// up only after dusk.
        /// </summary>
        public static bool LitDayAndNight(string materialName) =>
            materialName != null && (materialName.StartsWith("light_head", StringComparison.Ordinal) || materialName.StartsWith("light_tail", StringComparison.Ordinal));

        /// <summary>
        /// How strongly a <c>light_*</c> material glows, a multiple of its colour, at
        /// <paramref name="night"/> (the street lamps' level, 0 by day to 1 at night):
        /// a lamp 3 at night and dark by day; a vehicle's lamps
        /// (<see cref="LitDayAndNight"/>) 1 by day, so they read as lit, rising to 3.
        /// </summary>
        public static float LampGlow(float night, bool dayAndNight)
        {
            float n = night < 0f ? 0f : night > 1f ? 1f : night;
            return dayAndNight ? 1f + 2f * n : 3f * n;
        }

        /// <summary>
        /// Whether a lamp part is lit, so drawn (#932): a headlight when its end
        /// leads the train, a tail light when its end is the train's back, from
        /// what the vehicle's +Z and -Z ends show (<see cref="CarLamps"/>).
        /// Anything not a lamp: true.
        /// </summary>
        public static bool LampLit(PartMotion motion, LampEnd plusZ, LampEnd minusZ) => motion switch
        {
            PartMotion.HeadlightPlusZ => plusZ == LampEnd.Head,
            PartMotion.HeadlightMinusZ => minusZ == LampEnd.Head,
            PartMotion.TaillightPlusZ => plusZ == LampEnd.Tail,
            PartMotion.TaillightMinusZ => minusZ == LampEnd.Tail,
            _ => true,
        };

        /// <summary>
        /// What the ends of the car drawn <paramref name="k"/>th from the front of a
        /// train of <paramref name="cars"/> show (#932): the first car's leading end
        /// its headlights, the last car's back end its tail lights, every other end
        /// nothing, so the noses where coupled units meet stay dark and a train that
        /// reverses swaps them. <paramref name="drawnTurned"/>: the car is drawn
        /// with its +Z towards the back of the train. One vehicle alone is both.
        /// </summary>
        public static void CarLamps(int k, int cars, bool drawnTurned, out LampEnd plusZ, out LampEnd minusZ)
        {
            LampEnd ahead = k == 0 ? LampEnd.Head : LampEnd.Off;
            LampEnd behind = k == Math.Max(1, cars) - 1 ? LampEnd.Tail : LampEnd.Off;
            plusZ = drawnTurned ? behind : ahead;
            minusZ = drawnTurned ? ahead : behind;
        }

        /// <summary>How far a cab's rear-view mirror swings out from its body, degrees, and how long it takes to swing out or fold, seconds of game time (#941).</summary>
        public const float MirrorSwingDegrees = 80f, MirrorSeconds = 2f;

        /// <summary>Whether a part is a cab's rear-view mirror at one end (#941, <see cref="MirrorDegrees"/>).</summary>
        public static bool IsMirror(PartMotion motion) => motion == PartMotion.MirrorPlusZ || motion == PartMotion.MirrorMinusZ;

        /// <summary>
        /// Where the mirrors at a vehicle's end should be, 1 out or 0 folded (#941):
        /// out on the end that leads the train, the one showing headlights
        /// (<see cref="CarLamps"/>), so only the cab the driver is in has them out;
        /// folded on the trailing cab and where cars or coupled units meet.
        /// </summary>
        public static float MirrorTarget(LampEnd end) => end == LampEnd.Head ? 1f : 0f;

        /// <summary>
        /// How far out a cab's mirrors are after <paramref name="seconds"/> more, 0
        /// folded to 1 out: towards <paramref name="target"/>, a full swing in
        /// <see cref="MirrorSeconds"/> (#941, <see cref="TrainMirrors"/>).
        /// </summary>
        public static float MirrorStep(float current, float target, float seconds)
        {
            float step = Math.Max(0f, seconds) / MirrorSeconds;
            float c = Math.Max(0f, Math.Min(1f, current));
            float t = Math.Max(0f, Math.Min(1f, target));
            return c < t ? Math.Min(t, c + step) : Math.Max(t, c - step);
        }

        /// <summary>
        /// How far a cab's rear-view mirror is turned about its Y axis, degrees
        /// (#941), when the mirrors at the vehicle's +Z end are
        /// <paramref name="outPlusZ"/> out and those at its -Z end
        /// <paramref name="outMinusZ"/> (0 folded to 1 out, eased at both ends of
        /// the swing). It swings outwards, away from the body on its side:
        /// <paramref name="nodeX"/> is where its hinge is across the model as the
        /// game draws it (+X the vehicle's right). A mirror is modelled folded
        /// along the body towards the vehicle's middle, so a <c>mirror+z</c>
        /// points to -Z: on the right (+X) it turns by a negative angle (Unity
        /// turns +Z towards +X for a positive one), on the left by a positive one,
        /// and a <c>mirror-z</c> the other way. Anything not a mirror: 0.
        /// </summary>
        public static float MirrorDegrees(PartMotion motion, float nodeX, float outPlusZ, float outMinusZ)
        {
            bool front = motion == PartMotion.MirrorPlusZ;
            if (!front && motion != PartMotion.MirrorMinusZ) return 0f;
            float t = Math.Max(0f, Math.Min(1f, front ? outPlusZ : outMinusZ));
            if (t <= 0f) return 0f;
            t = t * t * (3f - 2f * t);
            float side = nodeX >= 0f ? 1f : -1f;
            return MirrorSwingDegrees * t * side * (front ? -1f : 1f);
        }

        /// <summary>Whether a part is one of a pantograph's arms or its head (<see cref="FoldPantograph"/>).</summary>
        public static bool IsPantographArm(PartMotion motion) => motion >= PartMotion.PantographLower && motion <= PartMotion.PantographHead;

        /// <summary>
        /// How far up a vehicle's pantographs are after <paramref name="seconds"/> more,
        /// 0 folded to 1 raised: they rise under wires and fold elsewhere, a full
        /// stroke in <see cref="PantographSeconds"/>.
        /// </summary>
        public static float PantographStep(float current, bool underWire, float seconds)
        {
            float step = Math.Max(0f, seconds) / PantographSeconds;
            float c = Math.Max(0f, Math.Min(1f, current));
            return underWire ? Math.Min(1f, c + step) : Math.Max(0f, c - step);
        }

        /// <summary>
        /// A pantograph's arms when it is <paramref name="up"/> of the way up (0 folded,
        /// 1 as modelled), eased at both ends. The head rises and falls straight above
        /// where it was modelled, from <see cref="PantographFoldedMetres"/> over the lower
        /// hinge (or as low as the arms reach) to its modelled height; the knee follows,
        /// on the side it was modelled, the arms keeping their lengths.
        /// </summary>
        public static PantographFold FoldPantograph(in PantographRig rig, float up)
        {
            if (!rig.IsValid) return default;
            float t = Math.Max(0f, Math.Min(1f, up));
            t = t * t * (3f - 2f * t);
            double l1 = PantographRig.Length(rig.Ky - rig.By, rig.Kz - rig.Bz);
            double l2 = PantographRig.Length(rig.Hy - rig.Ky, rig.Hz - rig.Kz);
            double dz = rig.Hz - rig.Bz;
            double raised = rig.Hy - rig.By;
            // The lowest the head goes: folded, and no closer to the hinge than the arms let it.
            double closest = Math.Abs(l1 - l2) + 0.01;
            double reach = closest * closest - dz * dz;
            double folded = Math.Max(PantographFoldedMetres, reach > 0 ? Math.Sqrt(reach) : 0.0);
            folded = Math.Min(folded, raised);
            double h = folded + (raised - folded) * t;
            // The knee: two arms from the hinge to the head, bent the way they were modelled.
            double d = Math.Sqrt(dz * dz + h * h);
            d = Math.Max(Math.Abs(l1 - l2) + 1e-6, Math.Min(l1 + l2 - 1e-6, d));
            double cosA = Math.Max(-1.0, Math.Min(1.0, (l1 * l1 + d * d - l2 * l2) / (2.0 * l1 * d)));
            double a = Math.Acos(cosA);
            double side = Wrap(Angle(rig.Ky - rig.By, rig.Kz - rig.Bz) - Angle(raised, dz)) >= 0 ? 1.0 : -1.0;
            double knee = Angle(h, dz) + side * a;
            double ky = rig.By + l1 * Math.Cos(knee), kz = rig.Bz + l1 * Math.Sin(knee);
            double hy = rig.By + h;
            double lower = Wrap(knee - Angle(rig.Ky - rig.By, rig.Kz - rig.Bz));
            double upper = Wrap(Angle(hy - ky, rig.Hz - kz) - Angle(rig.Hy - rig.Ky, rig.Hz - rig.Kz));
            return new PantographFold((float)(lower * 180.0 / Math.PI), (float)(upper * 180.0 / Math.PI), (float)ky, (float)kz, (float)(raised - h));
        }

        /// <summary>The angle of (y, z) from +Y towards +Z, radians: a turn about X by a adds a to it.</summary>
        static double Angle(double y, double z) => Math.Atan2(z, y);

        static double Wrap(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }

        /// <summary>A point (y, z) turned about X by <paramref name="degrees"/> about (<paramref name="py"/>, <paramref name="pz"/>), as <see cref="PantographFold"/>'s angles turn the arms.</summary>
        public static (float y, float z) TurnAboutX(float y, float z, float py, float pz, float degrees)
        {
            double r = degrees * Math.PI / 180.0, c = Math.Cos(r), s = Math.Sin(r);
            double dy = y - py, dz = z - pz;
            return ((float)(py + dy * c - dz * s), (float)(pz + dy * s + dz * c));
        }

        /// <summary>
        /// Whether a pantograph is up (#919): only under wires, and of a vehicle
        /// with two only the trailing one, the one at its back for the way it
        /// goes (<paramref name="backwards"/>: towards -Z), so it switches when
        /// the vehicle reverses. A vehicle with one raises it under wires.
        /// </summary>
        public static bool PantographRaised(PartMotion motion, bool underWire, bool backwards)
        {
            if (!underWire) return false;
            switch (motion)
            {
                case PartMotion.Pantograph: return true;
                case PartMotion.PantographMinusZ: return !backwards;
                case PartMotion.PantographPlusZ: return backwards;
                default: return false;
            }
        }
    }
}
