using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The ground handling of an airport of parts (issue #1417 follow-up,
    /// docs/AVIATION.md "Ground handling"): its vehicle yards' settings and its
    /// handlers, on the world's <see cref="AirportBook"/>. Called by the
    /// commands, so edits replay the same. Each returns null when done, else why
    /// not (untranslated).
    /// </summary>
    public static class AirportHandlingEditor
    {
        static string Find(EntityManager em, int number, out AirportBook book, out Airport a)
        {
            book = AirportEditor.Book(em);
            a = book.Find(number);
            if (a == null) return Translations.Mark("There is no such airport.");
            if (a.IsLegacy) return Translations.Mark("Convert the airport to parts first.");
            return null;
        }

        /// <summary>Why a yard of this airport cannot have the handler <paramref name="handlerId"/>, or null.</summary>
        public static string HandlerProblem(EntityManager em, int number, int handlerId)
        {
            if (Find(em, number, out _, out Airport a) is string why) return why;
            return a.Plan.Handler(handlerId) == null ? Translations.Mark("There is no such handler.") : null;
        }

        /// <summary>A vehicle yard's handler, electric share and fleet share (decision AG4).</summary>
        public static string SetYard(EntityManager em, int number, int partId, YardSetting setting)
        {
            if (Find(em, number, out AirportBook book, out Airport a) is string why) return why;
            AirportPart part = a.Plan.Find(partId);
            // TRANSLATORS: refusal when a command names a part of an airport that is not a ground vehicle yard.
            if (part == null || part.Kind != AirportPartKind.GseYard) return Translations.Mark("That is not a vehicle yard.");
            // TRANSLATORS: refusal when a command names a ground handler the airport has not licensed.
            if (a.Plan.Handler(setting.HandlerId) == null) return Translations.Mark("There is no such handler.");
            a.Plan.SetYard(partId, setting);
            book.Touch(a);
            return null;
        }

        /// <summary>Licenses a handler (decision AC7), or lets an airline handle itself; its new id in <paramref name="id"/>.</summary>
        public static string AddHandler(EntityManager em, int number, HandlerKind kind, string name, uint colour, out int id)
        {
            id = 0;
            if (Find(em, number, out AirportBook book, out Airport a) is string why) return why;
            // TRANSLATORS: refusal when a command would add a second airport company as a ground handler; it is always there.
            if (kind == HandlerKind.AirportCompany) return Translations.Mark("The airport company already handles here.");
            // TRANSLATORS: refusal when an airport has as many ground handlers as it may license.
            if (a.Plan.Handlers.Count >= MaxHandlers) return Translations.Mark("No more handlers can be licensed here.");
            id = a.Plan.AddHandler(kind, Clip(name), colour).Id;
            book.Touch(a);
            return null;
        }

        /// <summary>Withdraws a handler's licence: its yards go to the airport company.</summary>
        public static string RemoveHandler(EntityManager em, int number, int handlerId)
        {
            if (Find(em, number, out AirportBook book, out Airport a) is string why) return why;
            // TRANSLATORS: refusal when a command would take the airport company's ground handling away; it always handles.
            if (handlerId == 0) return Translations.Mark("The airport company always handles here.");
            if (!a.Plan.RemoveHandler(handlerId)) return Translations.Mark("There is no such handler.");
            book.Touch(a);
            return null;
        }

        /// <summary>A handler's colour (0xRRGGBB): its vehicles' paint until the liveries of #1432.</summary>
        public static string SetHandlerColour(EntityManager em, int number, int handlerId, uint colour)
        {
            if (Find(em, number, out AirportBook book, out Airport a) is string why) return why;
            AirportHandler h = a.Plan.Handler(handlerId);
            if (h == null) return Translations.Mark("There is no such handler.");
            h.Colour = colour & 0xFFFFFF;
            book.Touch(a);
            return null;
        }

        /// <summary>The most handlers an airport keeps, the airport company with them.</summary>
        public const int MaxHandlers = 8;

        static string Clip(string name)
        {
            string n = (name ?? string.Empty).Trim();
            return n.Length > 40 ? n.Substring(0, 40) : n;
        }
    }
}
