using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>How a line of any kind is shown: its colour, badge and name.</summary>
    public sealed class LineLook
    {
        /// <summary>Its id in the passengers' network (<see cref="TransitGraph.Line.Id"/>).</summary>
        public int Id;
        public NamedLineKind Kind;
        public int Number;
        public TransitMode Mode;

        /// <summary>0xRRGGBB.</summary>
        public int Colour;

        /// <summary>The name the player gave it, empty for none.</summary>
        public string Name = string.Empty;

        /// <summary>Its number, with M before a monorail's as on its chip.</summary>
        public string Badge => (Kind == NamedLineKind.Monorail ? "M" : string.Empty) + Number.ToString(Translations.Culture);

        /// <summary>The badge and the name.</summary>
        public string Label => LineLabels.Of(Badge, Name);
    }

    /// <summary>
    /// The looks of the lines in the passengers' network (<see cref="TransitDemandSystem.LinesNow"/>) by id, for the
    /// journey planner and the network diagram (issues #717, #675). Street lifts have none: they are a way through a
    /// street, not a line to pick.
    /// </summary>
    public static class TransitLineLooks
    {
        /// <summary>Changes whenever a line's look may have.</summary>
        public static (uint, uint, uint, uint, uint) Version(EntityManager em) =>
            (TransportEditor.Version(em), MonorailEditor.Version(em), FerryEditor.Version(em), RopewayEditor.Version(em), FunicularLines.Version);

        public static Dictionary<int, LineLook> All(EntityManager em)
        {
            var looks = new Dictionary<int, LineLook>();
            foreach ((Entity e, BusLine l) in TransportEditor.Lines(em)) Add(e, l.Number, NamedLineKind.Transit, l.Number, l.Mode, l.ColourRgb);
            foreach ((Entity e, MonorailLine l) in MonorailEditor.Lines(em)) Add(e, PeopleMovers.LineId(PeopleMoverKind.Monorail, l.Number), NamedLineKind.Monorail, l.Number, TransitMode.Monorail, l.ColourRgb);
            foreach ((Entity e, FerryLine l) in FerryEditor.Lines(em)) Add(e, PeopleMovers.LineId(PeopleMoverKind.Ferry, l.Number), NamedLineKind.Ferry, l.Number, TransitMode.Ferry, l.ColourRgb);
            foreach ((Entity e, CableCarLine l) in RopewayEditor.Lines(em)) Add(e, PeopleMovers.LineId(PeopleMoverKind.CableCar, l.Number), NamedLineKind.CableCar, l.Number, TransitMode.CableCar, l.ColourRgb);
            foreach ((Entity e, Funicular l) in FunicularLines.All(em)) Add(e, PeopleMovers.LineId(PeopleMoverKind.Funicular, l.Number), NamedLineKind.Funicular, l.Number, TransitMode.Funicular, l.ColourRgb);
            return looks;

            void Add(Entity e, int id, NamedLineKind kind, int number, TransitMode mode, int colour) =>
                looks[id] = new LineLook { Id = id, Kind = kind, Number = number, Mode = mode, Colour = colour, Name = TransitLineNames.Get(em, e) ?? string.Empty };
        }

        /// <summary>Whether a line of the network is one to pick: not a street lift.</summary>
        public static bool IsLine(int id) => PeopleMovers.KindOf(id) != PeopleMoverKind.StreetLift;
    }
}
