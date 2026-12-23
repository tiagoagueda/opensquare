using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The limits the airport, heliport and seaplane commands share (issue
    /// #1458; <see cref="IValidatedCommand"/>): wide enough for whatever a tool
    /// or the console gives, whose own refusals name what is wrong with it, and
    /// tight enough that a peer's values neither overflow a price nor keep the
    /// checks busy.
    /// </summary>
    static class AirCommandLimits
    {
        /// <summary>A place on the map, metres from its middle; a length or a footprint, metres; a heading, degrees.</summary>
        public const float MaxCoordinate = 1_000_000f, MaxLengthM = 100_000f, MaxHeadingDeg = 100_000f;

        /// <summary>The most points of a part: four times what the tools draw.</summary>
        public const int MaxPoints = 256;

        /// <summary>The largest value and count of a part (m³, m², passengers).</summary>
        public const int MaxValue = 10_000_000;

        /// <summary>The longest name sent; the game keeps fewer characters.</summary>
        public const int MaxNameChars = 256;

        /// <summary>The most an airport asked of the state may be said to cost, cents: 100 billion euros.</summary>
        public const long MaxEstimateCents = 10_000_000_000_000;

        public static string At(string what, float2 p) => CommandLimits.First(
            CommandLimits.Range(what + " X", p.x, -MaxCoordinate, MaxCoordinate),
            CommandLimits.Range(what + " Z", p.y, -MaxCoordinate, MaxCoordinate));

        public static string Heading(float headingDeg) => CommandLimits.Range("Heading", headingDeg, -MaxHeadingDeg, MaxHeadingDeg);

        public static string Length(string what, float metres) => CommandLimits.Range(what, metres, -MaxLengthM, MaxLengthM);

        /// <summary>The side of a runway or waterlane its buildings stand on: 1 right, -1 left, as the constructors make it.</summary>
        public static string Side(int side) => side == 1 || side == -1 ? null : $"Side {side} is neither 1 nor -1";

        public static string Name(string what, string name) =>
            name == null ? $"{what} is missing" : name.Length <= MaxNameChars ? null : $"{what} has {name.Length} characters, more than {MaxNameChars}";

        /// <summary>What a ready-made airport, heliport or seaplane base is placed with.</summary>
        public static string Placed(string id, float2 centre, float headingDeg) => CommandLimits.First(Name("Type", id), At("Centre", centre), Heading(headingDeg));

        public static string Placed(string id, float2 centre, float headingDeg, float lengthM, int side) =>
            CommandLimits.First(Placed(id, centre, headingDeg), Length("Length", lengthM), Side(side));
    }
}
