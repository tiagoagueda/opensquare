using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// What a player asks of the tunnels of a new funicular, monorail or canal (#1763): how they are dug, their bores, their
    /// form, the entrance at each end, the utility lines they carry and walls along their cuttings. Everything left at its
    /// default is picked by the game. A line may have several tunnels: the start of each is the end nearer the line's own
    /// start (for a funicular the station clicked first).
    /// </summary>
    public struct LineTunnelWish
    {
        /// <summary>0 for the method the ground suggests, else 1 + the <see cref="DigMethod"/> (<see cref="Method"/>).</summary>
        public byte Dig;

        /// <summary>One bore or a bore for each way; a monorail only.</summary>
        public TunnelLayout Layout;

        public TunnelForm Form;
        public TunnelPortalKind PortalStart, PortalEnd;

        /// <summary>How the line comes to its first and its last mouth; the game picks for those between (<see cref="TunnelMouthPlacing"/>).</summary>
        public MouthApproach ApproachStart, ApproachEnd;

        public BoreLineSet Lines;

        /// <summary>The cuttings that lead to the tunnels stand between retaining walls instead of slopes.</summary>
        public bool Walls;

        /// <summary>How steep the ways down into the ground and up again are, in hundredths of the steepest the type climbs; 0 for as steep as it can. A monorail only: a funicular's grade follows from its depths, and a canal is level.</summary>
        public byte Ramp;

        /// <summary>The gentlest ways down a player may ask for, in hundredths of the steepest.</summary>
        public const int GentlestRamp = 10;

        /// <summary>The same as a share of the steepest.</summary>
        public readonly float RampShare => Ramp == 0 ? 1f : Ramp / 100f;

        public readonly DigMethod? Method => Dig == 0 ? (DigMethod?)null : (DigMethod)(Dig - 1);

        public static byte DigOf(DigMethod? method) => method is DigMethod m ? (byte)(1 + (int)m) : (byte)0;

        /// <summary>The same wish for the line laid from its other end.</summary>
        public readonly LineTunnelWish Turned()
        {
            LineTunnelWish w = this;
            (w.PortalStart, w.PortalEnd) = (PortalEnd, PortalStart);
            (w.ApproachStart, w.ApproachEnd) = (ApproachEnd, ApproachStart);
            return w;
        }

        public readonly bool Same(in LineTunnelWish o) => Dig == o.Dig && Layout == o.Layout && Form == o.Form && PortalStart == o.PortalStart
            && PortalEnd == o.PortalEnd && ApproachStart == o.ApproachStart && ApproachEnd == o.ApproachEnd && Lines == o.Lines && Walls == o.Walls && Ramp == o.Ramp;

        /// <summary>What the designer is asked besides the method and the bores.</summary>
        public readonly TunnelWish ForDesigner => new TunnelWish { Form = Form, PortalStart = PortalStart, PortalEnd = PortalEnd };

        /// <summary>Whether every choice is one this game knows: a peer's copy may hold anything.</summary>
        public readonly bool Known => Dig <= DigRates.Methods && Enum.IsDefined(typeof(TunnelLayout), Layout) && Enum.IsDefined(typeof(TunnelForm), Form)
            && Enum.IsDefined(typeof(TunnelPortalKind), PortalStart) && Enum.IsDefined(typeof(TunnelPortalKind), PortalEnd)
            && ApproachStart <= MouthApproach.Straight && ApproachEnd <= MouthApproach.Straight && ((int)Lines >> BoreLines.All.Length) == 0
            && (Ramp == 0 || (Ramp >= GentlestRamp && Ramp <= 100));

        /// <summary>The layout <see cref="Write"/> writes, its first byte.</summary>
        const byte Bytes = 1;

        /// <summary>Kept with a line the state was asked for.</summary>
        public readonly void Write(BinaryWriter o)
        {
            o.Write(Bytes);
            o.Write(Dig);
            o.Write((byte)Layout);
            o.Write((byte)Form);
            o.Write((byte)PortalStart);
            o.Write((byte)PortalEnd);
            o.Write((ushort)Lines);
            o.Write(Walls);
            o.Write(Ramp);
            o.Write((byte)ApproachStart);
            o.Write((byte)ApproachEnd);
        }

        /// <summary>Reads it back; a choice this game does not know leaves everything to the game.</summary>
        public static LineTunnelWish Read(BinaryReader i)
        {
            byte layout = i.ReadByte();
            if (layout != Bytes) throw new InvalidDataException("a line's tunnel wishes in layout " + layout + ", not " + Bytes);
            var w = new LineTunnelWish
            {
                Dig = i.ReadByte(), Layout = (TunnelLayout)i.ReadByte(), Form = (TunnelForm)i.ReadByte(), PortalStart = (TunnelPortalKind)i.ReadByte(),
                PortalEnd = (TunnelPortalKind)i.ReadByte(), Lines = (BoreLineSet)i.ReadUInt16(), Walls = i.ReadBoolean(), Ramp = i.ReadByte(),
                ApproachStart = (MouthApproach)i.ReadByte(), ApproachEnd = (MouthApproach)i.ReadByte(),
            };
            return w.Known ? w : default;
        }

        /// <summary>The dig methods offered for these tunnels. A floating tunnel is for roads and railways.</summary>
        public static readonly DigMethod[] Methods = { DigMethod.CutAndCover, DigMethod.TunnelBoring, DigMethod.DrillAndBlast, DigMethod.ImmersedTube };

        /// <summary>The kinds of entrance a player may pick for a use, the game's choice first.</summary>
        public static IEnumerable<TunnelPortalKind> Entrances(TunnelUse use)
        {
            for (TunnelPortalKind kind = TunnelPortalKind.Auto; kind <= TunnelPortalKind.Arch; kind++)
            {
                if (kind != TunnelPortalKind.VentedHood && TunnelPortals.Allows(use, kind)) yield return kind;
            }
        }

        /// <summary>The forms a player may pick for a use, the game's choice first.</summary>
        public static bool Allows(TunnelUse use, TunnelForm form) => form == TunnelForm.Auto || form == TunnelForm.Plain || form == TunnelForm.FlatArch
            || (form == TunnelForm.ServiceBore && use == TunnelUse.Monorail);

        /// <summary>Why these wishes cannot be for a line of this use whatever the ground, in English for the UI to translate, or null.</summary>
        public readonly string Problem(TunnelUse use)
        {
            // TRANSLATORS: Why a funicular's, a monorail's or a canal's tunnel cannot be built: one of the choices sent for it is not one this game has
            if (!Known) return Translations.Mark("Unknown choice for the tunnel.");
            // TRANSLATORS: Why a funicular's or a canal's tunnel cannot be built with twin bores
            if (Layout == TunnelLayout.TwinBore && use != TunnelUse.Monorail) return Translations.Mark("Only a monorail has a bore for each way.");
            // TRANSLATORS: Why a canal tunnel cannot carry pipes and cables
            if (Lines != BoreLineSet.None && !LineTunnelLines.Carries(use)) return Translations.Mark("A canal tunnel carries no pipes or cables.");
            return null;
        }
    }

    /// <summary>The utility lines in the tunnel of a funicular or a monorail (#1763), by the rules of every tunnel (<see cref="BoreLines"/>).</summary>
    public static class LineTunnelLines
    {
        /// <summary>Whether tunnels of this use may carry utility lines at all: a canal's carry none.</summary>
        public static bool Carries(TunnelUse use) => use == TunnelUse.Funicular || use == TunnelUse.Monorail;

        /// <summary>The way that stands in for the line where a price is asked for a line under a road or track: these have no cross-section of their own.</summary>
        static readonly CrossSection s_Way = new CrossSection { Id = "line-tunnel", Lanes = { new LaneSpec(LaneType.Driving, LaneDirection.Forward, 4f) } };

        public static BoreLineSite Site(TunnelUse use, in TunnelSection bores) => new BoreLineSite { Use = use, Bores = bores };

        /// <summary>What laying the lines costs when the tunnel is built, cents.</summary>
        public static long LayCents(BoreLineSet lines, double metres)
        {
            long cents = 0;
            foreach (BoreLine line in BoreLines.In(lines)) cents += BoreLines.LayCents(s_Way, line, metres);
            return cents;
        }

        /// <summary>What laying one in a standing tunnel costs, or taking it out, cents.</summary>
        public static long ChangeCents(BoreLine line, bool on, double metres, BoreLineRules rules = null) => BoreLines.ChangeCents(s_Way, line, on, metres, rules);
    }
}
