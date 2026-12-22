using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;

namespace OpenSquare.UI
{
    /// <summary>
    /// What the service building inspector says (issue #278,
    /// docs/design/SERVICES.md), Unity-free so it can be tested. Texts are
    /// English marked for translation; the panel translates them. The
    /// placement maths are <c>Presentation.Tools.ServicePlacement</c>.
    /// </summary>
    public static class ServiceFacts
    {
        /// <summary>The clients line with its two numbers ({0} served, {1} room), by what the type counts.</summary>
        public static string ClientsLine(ServiceDemand demand) => demand switch
        {
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Households => Translations.Mark("{0} of {1} households served"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Pupils or ServiceDemand.PrimaryPupils or ServiceDemand.SecondaryPupils => Translations.Mark("{0} of {1} pupils"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Infants => Translations.Mark("{0} of {1} children in day care"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Students => Translations.Mark("{0} of {1} students"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Cases => Translations.Mark("{0} of {1} cases heard last month"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Inmates => Translations.Mark("{0} prisoners in {1} places"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Mail => Translations.Mark("{0} of {1} items of mail sorted a month"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Graves => Translations.Mark("{0} of {1} graves taken"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Cremations => Translations.Mark("{0} of {1} cremations this month"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Waste => Translations.Mark("{0} of {1} of waste"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            ServiceDemand.Evacuees => Translations.Mark("{0} of {1} places taken by evacuees"),
            // TRANSLATORS: A name or label in the service facts. {0} is a value; {1} is a value
            _ => Translations.Mark("{0} of {1} residents served"),
        };

        /// <summary>How full it is: closed serves nobody, full turns the next homes away.</summary>
        public static FactTone ClientsTone(int load, int room, bool open)
        {
            if (!open) return FactTone.Normal;
            if (room <= 0) return FactTone.Bad;
            if (load >= room) return FactTone.Warning;
            return FactTone.Good;
        }

        /// <summary>Open or closed, and whether its staff are all at work.</summary>
        public static Fact Status(bool open, int staffingBp)
        {
            if (!open) return new Fact(Translations.Mark("Closed: it serves nobody and costs nothing"), FactTone.Warning);
            if (staffingBp <= 0) return new Fact(Translations.Mark("Open, but nobody works there: the services budget pays no staff"), FactTone.Bad);
            if (staffingBp < 10_000) return new Fact(Translations.Mark("Open, short of staff: the services budget is cut"), FactTone.Warning);
            return new Fact(Translations.Mark("Open and fully staffed"), FactTone.Good);
        }

        /// <summary>A service effect's name; an effect only a later service knows is shown by its key.</summary>
        public static string EffectName(string key) => key switch
        {
            ServiceEffects.Quality => Translations.Mark("Quality of life"),
            // TRANSLATORS: A name or label in the service facts. Short text: keep the translation short too
            ServiceEffects.Healthcare => Translations.Mark("Healthcare"),
            // TRANSLATORS: A name or label in the service facts. Short text: keep the translation short too
            ServiceEffects.School => Translations.Mark("School places"),
            // TRANSLATORS: A name or label in the service facts. Short text: keep the translation short too
            ServiceEffects.University => Translations.Mark("University places"),
            ServiceEffects.Leisure => Translations.Mark("Somewhere to go out"),
            ServiceEffects.Worship => Translations.Mark("A place of worship"),
            // TRANSLATORS: A name or label in the service facts. Short text: keep the translation short too
            "safety" => Translations.Mark("Safety"),
            _ => key,
        };
    }
}
