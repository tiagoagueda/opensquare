using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Pins
{
    /// <summary>
    /// The map pins (#806) travel with a saved game: the id counter and each note
    /// (see <see cref="MapPinBook.Write"/>). Shared by every player, so a joiner gets
    /// them with the city and a desync check compares them. A save made before this
    /// section opens with no pins. Version 1.
    /// </summary>
    [SaveSection]
    public sealed class MapPinSaveSection : SaveSection
    {
        public override string Id => "core.pins";
        public override int Version => 1;
        public override int Order => 960;

        public override void Write(SaveWriter w) => MapPins.Current.Write(w.Out);

        public override void Read(SaveReader r)
        {
            var book = new MapPinBook();
            book.Read(r.In, r.Version);
            MapPins.Replace(book);
        }

        public override void ReadMissing(SaveReader reader) => MapPins.Reset();
    }
}
