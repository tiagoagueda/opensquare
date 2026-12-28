using System;
using System.IO;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// What a player asks of a new tunnel besides its dig method and bores (#1679): its form, what holds a
    /// floating tunnel, extra equipment and the entrance at each end. Everything left at its default is
    /// picked by the game. Sent inside <see cref="Roads.RoadShape"/>, so its floats are always finite.
    /// </summary>
    public struct TunnelWish
    {
        public TunnelForm Form;
        public TunnelMooring Mooring;
        public TunnelFittings Fittings;

        /// <summary>The entrances where the route starts and ends.</summary>
        public TunnelPortalKind PortalStart, PortalEnd;

        /// <summary>Metres of hood at each end; 0 for what the trains need.</summary>
        public float HoodStart, HoodEnd;

        /// <summary>The track runs in a street at that end, so a tram goes down a ramp in it.</summary>
        public bool InStreetStart, InStreetEnd;

        /// <summary>
        /// A road's tunnel without the road's sidewalks (#1744): the bore is for the vehicles alone and nobody walks
        /// through. Left false, the tunnel is as the road: its sidewalks go on inside.
        /// </summary>
        public bool NoSidewalks;

        /// <summary>
        /// How the overhead line is fixed to the roof (#1757); <see cref="TunnelOverhead.Unchosen"/> for what the game
        /// picks for the line. A design the line cannot have is built as the game's pick.
        /// </summary>
        public TunnelOverhead Overhead;

        /// <summary>
        /// How the line comes to its mouth where the route starts and ends (#1763): in a cutting, straight into the
        /// hillside, or as the game picks for the ground.
        /// </summary>
        public MouthApproach ApproachStart, ApproachEnd;

        /// <summary>How steep its ramps are made (#1763); <see cref="RampSlope.Auto"/> for as gentle as the drawn length allows.</summary>
        public RampSlope Ramps;

        public readonly bool Same(in TunnelWish o) => Form == o.Form && Mooring == o.Mooring && Fittings == o.Fittings
            && PortalStart == o.PortalStart && PortalEnd == o.PortalEnd && HoodStart == o.HoodStart && HoodEnd == o.HoodEnd
            && InStreetStart == o.InStreetStart && InStreetEnd == o.InStreetEnd && NoSidewalks == o.NoSidewalks && Overhead == o.Overhead
            && ApproachStart == o.ApproachStart && ApproachEnd == o.ApproachEnd && Ramps == o.Ramps;

        /// <summary>
        /// These wishes, kept by a tool, after the player changed some of them with another road or track in hand (#1763).
        /// The player saw <paramref name="shown"/>, what of these that road can have, and set <paramref name="chosen"/>:
        /// only what differs between the two was changed, so a choice that road cannot have stays kept for one that can.
        /// </summary>
        public readonly TunnelWish With(in TunnelWish shown, in TunnelWish chosen)
        {
            TunnelWish kept = this;
            if (chosen.Form != shown.Form) kept.Form = chosen.Form;
            if (chosen.Mooring != shown.Mooring) kept.Mooring = chosen.Mooring;
            TunnelFittings turned = chosen.Fittings ^ shown.Fittings;
            kept.Fittings = (kept.Fittings & ~turned) | (chosen.Fittings & turned);
            // An entrance and the length of its hood are one choice.
            if (chosen.PortalStart != shown.PortalStart || chosen.HoodStart != shown.HoodStart) (kept.PortalStart, kept.HoodStart) = (chosen.PortalStart, chosen.HoodStart);
            if (chosen.PortalEnd != shown.PortalEnd || chosen.HoodEnd != shown.HoodEnd) (kept.PortalEnd, kept.HoodEnd) = (chosen.PortalEnd, chosen.HoodEnd);
            if (chosen.InStreetStart != shown.InStreetStart) kept.InStreetStart = chosen.InStreetStart;
            if (chosen.InStreetEnd != shown.InStreetEnd) kept.InStreetEnd = chosen.InStreetEnd;
            if (chosen.NoSidewalks != shown.NoSidewalks) kept.NoSidewalks = chosen.NoSidewalks;
            if (chosen.Overhead != shown.Overhead) kept.Overhead = chosen.Overhead;
            if (chosen.ApproachStart != shown.ApproachStart) kept.ApproachStart = chosen.ApproachStart;
            if (chosen.ApproachEnd != shown.ApproachEnd) kept.ApproachEnd = chosen.ApproachEnd;
            if (chosen.Ramps != shown.Ramps) kept.Ramps = chosen.Ramps;
            return kept;
        }

        /// <summary>
        /// The layout <see cref="Write"/> writes, its first byte: 2 adds <see cref="NoSidewalks"/> (#1744), 3 <see cref="Overhead"/> (#1757),
        /// 4 the two approaches and <see cref="Ramps"/> (#1763).
        /// </summary>
        const byte Layout = 4;

        /// <summary>Longest hood read back, metres: beyond any real one.</summary>
        const float MaxHood = 1_000f;

        /// <summary>Kept with a road the state was asked for (politics save version 18).</summary>
        public readonly void Write(BinaryWriter o)
        {
            o.Write(Layout);
            o.Write((int)Form);
            o.Write((int)Mooring);
            o.Write((int)Fittings);
            o.Write((int)PortalStart);
            o.Write((int)PortalEnd);
            o.Write(HoodStart);
            o.Write(HoodEnd);
            o.Write(InStreetStart);
            o.Write(InStreetEnd);
            o.Write(NoSidewalks);
            o.Write((byte)Overhead);
            o.Write((byte)ApproachStart);
            o.Write((byte)ApproachEnd);
            o.Write((byte)Ramps);
        }

        /// <summary>
        /// Reads it back. Bytes from before it was kept end where it would start: everything is then left to the
        /// game, as when they were written. So is a choice this game does not know.
        /// </summary>
        public static TunnelWish Read(BinaryReader i)
        {
            if (i.BaseStream.Position >= i.BaseStream.Length) return default;
            byte layout = i.ReadByte();
            if (layout < 1 || layout > Layout) throw new InvalidDataException("a tunnel's wishes in layout " + layout + ", not 1 to " + Layout);
            var w = new TunnelWish
            {
                Form = Known((TunnelForm)i.ReadInt32()),
                Mooring = Known((TunnelMooring)i.ReadInt32()),
                Fittings = (TunnelFittings)i.ReadInt32() & (TunnelFittings.ReliefDucts | TunnelFittings.Cooling | TunnelFittings.WideShuttles),
                PortalStart = Known((TunnelPortalKind)i.ReadInt32()),
                PortalEnd = Known((TunnelPortalKind)i.ReadInt32()),
                HoodStart = Hood(i.ReadSingle()),
                HoodEnd = Hood(i.ReadSingle()),
                InStreetStart = i.ReadBoolean(),
                InStreetEnd = i.ReadBoolean(),
            };
            // Asked for before the choice was kept: as the road.
            if (layout >= 2) w.NoSidewalks = i.ReadBoolean();
            // Asked for before there was a choice: the game picks.
            if (layout >= 3) w.Overhead = Known((TunnelOverhead)i.ReadByte());
            if (layout >= 4)
            {
                w.ApproachStart = Known((MouthApproach)i.ReadByte());
                w.ApproachEnd = Known((MouthApproach)i.ReadByte());
                w.Ramps = Known((RampSlope)i.ReadByte());
            }

            return w;
        }

        static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(typeof(T), value) ? value : default;

        static float Hood(float metres) => metres > 0f && metres <= MaxHood ? metres : 0f;
    }

    /// <summary>What decides whether a tunnel can have a form.</summary>
    public struct FormSite
    {
        public TunnelUse Use;
        public DigMethod Method;

        /// <summary>The bores before the form is applied.</summary>
        public TunnelSection Section;

        /// <summary>A road whose directions are kept apart: a median, or two lanes and more each way.</summary>
        public bool Divided;
    }

    /// <summary>
    /// The forms of tunnels (#1679): which use, method and ground each is possible in, and what it does to the bores.
    /// </summary>
    public static class TunnelForms
    {
        /// <summary>The form used when the player leaves it to the game: a service bore for very long main and high-speed lines.</summary>
        public static TunnelForm Resolve(TunnelForm asked, TunnelUse use, DigMethod method, float length, TunnelRules rules = null)
        {
            if (asked != TunnelForm.Auto) return asked;
            rules ??= TunnelRules.Current;
            bool bored = method == DigMethod.TunnelBoring || method == DigMethod.DrillAndBlast;
            bool line = use == TunnelUse.MainLine || use == TunnelUse.HighSpeed || use == TunnelUse.Maglev;
            return bored && line && length >= rules.RailServiceBoreFrom ? TunnelForm.ServiceBore : TunnelForm.Plain;
        }

        /// <summary>The form of a tunnel already built: saves from before forms were kept have plain bores.</summary>
        public static TunnelForm Built(TunnelForm saved) => saved == TunnelForm.Auto ? TunnelForm.Plain : saved;

        /// <summary>The outline a method digs for a form.</summary>
        public static TunnelShape ShapeOf(DigMethod method, TunnelForm form) =>
            form == TunnelForm.FlatArch && method == DigMethod.DrillAndBlast ? TunnelShape.FlatArch : TunnelProfiles.ShapeOf(method);

        /// <summary>Why a tunnel cannot have the form, in English (translated when shown), or null.</summary>
        public static string Problem(TunnelForm form, in FormSite s, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            bool box = s.Section.Shape == TunnelShape.Box;
            switch (form)
            {
                case TunnelForm.ServiceBore:
                    if (s.Use == TunnelUse.Canal || s.Use == TunnelUse.FootCycle || s.Use == TunnelUse.Funicular)
                    {
                        // TRANSLATORS: Why a tunnel cannot be built. A service bore is a small extra tunnel beside the main ones, for rescue and maintenance
                        return Translations.Mark("Only roads and railways have a service bore.");
                    }

                    if (s.Method == DigMethod.Floating)
                    {
                        // TRANSLATORS: Why a tunnel cannot be built. A service bore is a small extra tunnel beside the main ones
                        return Translations.Mark("A floating tunnel has no service bore.");
                    }

                    // TRANSLATORS: Why a tunnel cannot be built. The passage is for rescue and maintenance, between the two halves of a concrete box
                    return box && s.Section.Bores < 2 ? Translations.Mark("A box has its service passage between two cells; build twin bores.") : null;

                case TunnelForm.SharedBox:
                    // TRANSLATORS: Why a tunnel cannot be built. A shared box is one wide concrete box carrying a road and a railway side by side
                    return Translations.Mark("A shared box is made by adding a line beside a tunnel built as a box.");

                case TunnelForm.DoubleDeck:
                    if (s.Use != TunnelUse.Road || !s.Divided)
                    {
                        // TRANSLATORS: Why a tunnel cannot be built. A divided road keeps its two directions apart
                        return Translations.Mark("Only a divided road can have one carriageway over the other.");
                    }

                    return s.Method == DigMethod.DrillAndBlast || s.Method == DigMethod.Floating
                        // TRANSLATORS: Why a tunnel cannot be built. Two decks: one carriageway over the other
                        ? Translations.Mark("Two decks need a bored tunnel or a box.") : null;

                case TunnelForm.FlatArch:
                    if (s.Method != DigMethod.DrillAndBlast)
                    {
                        // TRANSLATORS: Why a tunnel cannot be built. A flat arch is a wide tunnel with a low curved roof
                        return Translations.Mark("A flat arch is blasted in rock.");
                    }

                    // TRANSLATORS: Why a tunnel cannot be built. A flat arch is a wide tunnel with a low curved roof
                    return s.Section.InnerWidth > rules.FlatArchMaxSpan ? Translations.Mark("Too wide for a flat arch; build twin bores.") : null;

                default:
                    return null;
            }
        }

        /// <summary>The bores of a method with a form that only adds to them (a service bore); the others are sized by <see cref="TunnelProfiles"/>.</summary>
        public static TunnelSection Dress(in TunnelSection plain, TunnelForm form, DigClass ground, TunnelRules rules = null) =>
            form == TunnelForm.ServiceBore ? TunnelProfiles.WithService(plain, ground, rules) : plain;

        /// <summary>The name of a form, in English (translated when shown).</summary>
        public static string Name(TunnelForm form) => form switch
        {
            // TRANSLATORS: A form of tunnel: bores for the road or track alone. Short text: keep the translation short too
            TunnelForm.Plain => Translations.Mark("Plain bores"),
            // TRANSLATORS: A form of tunnel with a small extra bore for rescue and maintenance. Short text: keep the translation short too
            TunnelForm.ServiceBore => Translations.Mark("With a service bore"),
            // TRANSLATORS: A form of tunnel: one wide box with a road and a railway side by side. Short text: keep the translation short too
            TunnelForm.SharedBox => Translations.Mark("Shared box"),
            // TRANSLATORS: A form of tunnel: one carriageway over the other. Short text: keep the translation short too
            TunnelForm.DoubleDeck => Translations.Mark("Two decks"),
            // TRANSLATORS: A form of tunnel: wide, with a low curved roof. Short text: keep the translation short too
            TunnelForm.FlatArch => Translations.Mark("Flat arch"),
            // TRANSLATORS: The form of a tunnel is left to the game. Short text: keep the translation short too
            _ => Translations.Mark("Form as the rules suggest"),
        };

        /// <summary>The name of what holds a floating tunnel, in English (translated when shown).</summary>
        public static string Name(TunnelMooring mooring) => mooring switch
        {
            // TRANSLATORS: What holds a floating tunnel in place. Short text: keep the translation short too
            TunnelMooring.Tethers => Translations.Mark("Cables to the sea floor"),
            // TRANSLATORS: What holds a floating tunnel in place. Short text: keep the translation short too
            TunnelMooring.Pontoons => Translations.Mark("Floats at the surface"),
            // TRANSLATORS: What holds a floating tunnel in place is left to the game. Short text: keep the translation short too
            _ => Translations.Mark("Mooring by the depth of the water"),
        };

        /// <summary>Said wherever a floating tunnel is offered.</summary>
        // TRANSLATORS: Shown with the choice of a floating tunnel, a tube hanging in deep water
        public static readonly string NeverBuilt = Translations.Mark("No floating tunnel has ever been built.");
    }
}
