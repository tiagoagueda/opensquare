using OpenSquare.Core.Pins;
using OpenSquare.Core.Politics;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Puts a note on the map (issue #806, <see cref="MapPinBook"/>): a place, a few
    /// words, a colour, and whether the other players see it. Every player may; the
    /// issuer owns it. The text is cleaned as the book keeps it, and checked again
    /// for a peer's copy, which no constructor made (issue #500).
    /// </summary>
    public sealed class PlaceMapPinCommand : ISimCommand, IIssuedCommand, IValidatedCommand
    {
        public readonly float X;
        public readonly float Z;
        public readonly string Text;
        public readonly bool Shared;
        public readonly byte Colour;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public bool Applied { get; private set; }

        /// <summary>Why it did nothing (English, translatable), or null.</summary>
        public string Reason { get; private set; }

        public PlaceMapPinCommand(float x, float z, string text, bool shared, byte colour)
        {
            X = x;
            Z = z;
            Text = MapPinBook.CleanText(text);
            Shared = shared;
            Colour = colour;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("X", X, -MapPinBook.MapHalfSizeMetres, MapPinBook.MapHalfSizeMetres),
            CommandLimits.Range("Z", Z, -MapPinBook.MapHalfSizeMetres, MapPinBook.MapHalfSizeMetres),
            Text != null && Text.Length <= MapPinBook.MaxTextChars ? null : "Text is too long",
            Text == MapPinBook.CleanText(Text) ? null : "Text has characters a pin may not",
            Colour < MapPinBook.Colours ? null : "Colour is not one of the pins'");

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            Reason = null;
            MapPinBook book = MapPins.Current;
            string problem = book.Problem(Issuer, X, Z, Text, Colour);
            if (problem != null)
            {
                Reason = problem;
                return;
            }

            book.Add(Issuer, X, Z, Text, Shared, Colour, out _);
            Applied = true;
            MapPins.RaiseChanged();
        }
    }

    /// <summary>Takes a note off the map: its owner may.</summary>
    public sealed class RemoveMapPinCommand : ISimCommand, IIssuedCommand
    {
        public readonly int PinId;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public bool Applied { get; private set; }

        public string Reason { get; private set; }

        public RemoveMapPinCommand(int pinId)
        {
            PinId = pinId;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Reason = MapPins.Current.Remove(PinId, Issuer, false);
            Applied = Reason == null;
            if (Applied)
            {
                MapPins.RaiseChanged();
            }
        }
    }
}
