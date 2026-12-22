using System.Collections.Generic;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The player's choice of a third-rail stretch's conductor rail (issue #1177): which side of its tracks it lies and
    /// how the trains' shoes touch it, kept on the cross-section (<see cref="CrossSection.ThirdRailSideChoice"/>,
    /// <see cref="CrossSection.ThirdRailContactChoice"/>) as 0 for the kind's rule, else the choice + 1, so a stretch
    /// laid before (or an older save) follows the rules as it did. Each edit returns a changed copy, as the other
    /// cross-section edits do.
    /// </summary>
    public static class ThirdRailChoices
    {
        /// <summary>The kept byte of a side; null for the kind's rule.</summary>
        public static byte Encode(ThirdRailPlacement? side) => side.HasValue ? (byte)((byte)side.Value + 1) : (byte)0;

        /// <summary>The kept byte of a contact; null for the kind's rule.</summary>
        public static byte Encode(ThirdRailContact? contact) => contact.HasValue ? (byte)((byte)contact.Value + 1) : (byte)0;

        /// <summary>The side a kept byte names (outer for 0 or one this game does not know).</summary>
        public static ThirdRailPlacement SideOf(byte choice) =>
            choice >= 1 && choice <= (byte)ThirdRailPlacement.AwayFromPlatform + 1 ? (ThirdRailPlacement)(choice - 1) : ThirdRailPlacement.Outer;

        /// <summary>The contact a kept byte names (top for 0 or one this game does not know).</summary>
        public static ThirdRailContact ContactOf(byte choice) =>
            choice >= 1 && choice <= (byte)ThirdRailContact.Bottom + 1 ? (ThirdRailContact)(choice - 1) : ThirdRailContact.Top;

        /// <summary>A kept side byte as a saved one reads back: one this game does not know is the kind's rule.</summary>
        public static byte Known(byte side) => side <= (byte)ThirdRailPlacement.AwayFromPlatform + 1 ? side : (byte)0;

        /// <summary>A kept contact byte as a saved one reads back: one this game does not know is the kind's rule.</summary>
        public static byte KnownContact(byte contact) => contact <= (byte)ThirdRailContact.Bottom + 1 ? contact : (byte)0;

        /// <summary>The side choice of the stretch stored the other way round: left becomes right, and right left.</summary>
        public static byte Reversed(byte choice)
        {
            if (choice == Encode(ThirdRailPlacement.Left)) return Encode(ThirdRailPlacement.Right);
            if (choice == Encode(ThirdRailPlacement.Right)) return Encode(ThirdRailPlacement.Left);
            return choice;
        }

        /// <summary>Whether the stretch has a conductor rail to choose for: third-rail railway, not rubber-tyred track (its guide bars carry the current).</summary>
        public static bool Offers(CrossSection section)
        {
            if (section == null || section.Network != TrackNetwork.Rail || (section.Overhead & OverheadWires.ThirdRail) == 0) return false;
            RailCrossSection rail = RailSections.RailOf(section);
            return rail == null || !rail.RubberTyred;
        }

        /// <summary>The side its conductor rail lies by its own choice, else its kind's rule (outer for none).</summary>
        public static ThirdRailPlacement Side(CrossSection section)
        {
            if (section == null) return ThirdRailPlacement.Outer;
            if (section.ThirdRailSideChoice != 0) return SideOf(section.ThirdRailSideChoice);
            return RailSections.RailOf(section)?.ThirdRailSide ?? ThirdRailPlacement.Outer;
        }

        /// <summary>How the shoes touch its conductor rail by its own choice, else its kind's rule (top for none).</summary>
        public static ThirdRailContact Contact(CrossSection section)
        {
            if (section == null) return ThirdRailContact.Top;
            if (section.ThirdRailContactChoice != 0) return ContactOf(section.ThirdRailContactChoice);
            return RailSections.RailOf(section)?.ThirdRailContact ?? ThirdRailContact.Top;
        }

        /// <summary>The offsets of its tracks across it, metres.</summary>
        public static List<float> TrackOffsets(CrossSection section)
        {
            var offsets = new List<float>();
            for (int i = 0; section != null && i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.Rail) offsets.Add(section.LaneOffset(i));
            }

            return offsets;
        }

        /// <summary>
        /// Why <paramref name="side"/> cannot be chosen for the stretch with <paramref name="contact"/> (English, marked for
        /// translation), or null when it can: the inner side needs room between the tracks (<see cref="ThirdRailLayout.InnerFits"/>).
        /// </summary>
        public static string Refusal(CrossSection section, ThirdRailPlacement side, ThirdRailContact contact)
        {
            if (side != ThirdRailPlacement.Inner || section == null) return null;
            return ThirdRailLayout.InnerRefusal(ThirdRailLayout.LeastSpacing(TrackOffsets(section)), section.TrackGaugeMm, contact);
        }

        /// <summary>
        /// The side the stretch's rail is drawn on (#1177): its own or its kind's, but outer where the inner side does not fit
        /// between its tracks (a stretch laid before the rule, or one whose contact was changed since).
        /// </summary>
        public static ThirdRailPlacement DrawnSide(CrossSection section)
        {
            ThirdRailPlacement side = Side(section);
            return Refusal(section, side, Contact(section)) == null ? side : ThirdRailPlacement.Outer;
        }

        /// <summary>
        /// Whether the conductor rail changes where one stretch runs straight on into the next (#1177): another side or
        /// another contact, so the rail stops in a short ramped gap there (<see cref="ThirdRailLayout.SideChangeHalfGap"/>)
        /// instead of running on. Left and right are the way each stretch was drawn: two stretches drawn opposite ways
        /// (<paramref name="sameWay"/> false) have them swapped.
        /// </summary>
        public static bool ChangesAt(ThirdRailPlacement a, ThirdRailContact contactA, ThirdRailPlacement b, ThirdRailContact contactB, bool sameWay)
        {
            if (contactA != contactB) return true;
            if (!sameWay && b == ThirdRailPlacement.Left) b = ThirdRailPlacement.Right;
            else if (!sameWay && b == ThirdRailPlacement.Right) b = ThirdRailPlacement.Left;
            return a != b;
        }

        /// <summary>The stretch with its conductor rail on <paramref name="side"/> (null: back to its kind's rule); anything else, or a refused side, unchanged.</summary>
        public static CrossSection WithThirdRailSide(this CrossSection section, ThirdRailPlacement? side)
        {
            CrossSection copy = section.Clone();
            if (!Offers(section)) return copy;
            if (side.HasValue && Refusal(section, side.Value, Contact(section)) != null) return copy;
            copy.ThirdRailSideChoice = Encode(side);
            return copy;
        }

        /// <summary>The stretch with its trains' shoes touching the conductor rail as <paramref name="contact"/> says (null: back to its kind's rule); anything else unchanged.</summary>
        public static CrossSection WithThirdRailContact(this CrossSection section, ThirdRailContact? contact)
        {
            CrossSection copy = section.Clone();
            if (!Offers(section)) return copy;
            copy.ThirdRailContactChoice = Encode(contact);
            return copy;
        }
    }
}
