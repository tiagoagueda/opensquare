using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Transit
{
    /// <summary>What a drawn street stop keeps that depends on its street's cross-section (<see cref="StreetStopPlan.Refit"/>).</summary>
    public struct StreetStopFit
    {
        // How it was drawn: never changed by a new cross-section.
        public StreetStopLayout Layout;
        public StreetStopServes Serves;
        public int Side;
        public bool StepFree;
        public bool HoldSignal;

        // Where that is in the cross-section: worked out again.
        public int Strip;

        /// <summary>The parking lane it took, −1 for none.</summary>
        public int ParkingStrip;
        public float Across, PlatformWidth, RaisedRoadWidth;
    }

    /// <summary>
    /// A street's cross-section changed under a drawn stop (#1401): the stop keeps its lane or track, or the change is
    /// refused. Unity-free.
    /// </summary>
    public sealed partial class StreetStopPlan
    {
        // TRANSLATORS: Why a street's lanes cannot be changed as the player asked: a drawn bus or tram stop needs what the change takes away.
        public static readonly string StopLosesItsPlace = Translations.Mark("A stop drawn along this street would lose its lane, its track or its kerb: remove the stop first.");

        // TRANSLATORS: Why a street's lanes cannot be changed as the player asked: two bus or tram stops drawn along it would then need the same lane or the same platform.
        public static readonly string StopsWouldMeet = Translations.Mark("Two stops drawn along this street would end up in the same place: remove one of them first.");

        /// <summary>How far inside a strip the place asked about lies, m.</summary>
        const float Inside = 0.01f;

        /// <summary>
        /// Finds a drawn stop's place in its street's new cross-section, or answers why the street cannot change so
        /// (<see cref="StopLosesItsPlace"/>, the stop left as it is). The lane keeps its rank among the lanes of its kind
        /// (buses drive in it, or tram track) and way, counted from the side the stop boards on, so a change and its undo
        /// always come back to the same strip. The stop must stand there as it was drawn: the same layout and side, the
        /// parking lane it took still at its kerb, and no width limit broken that it keeps now.
        /// </summary>
        public static string Refit(CrossSection was, CrossSection becomes, TrafficSide road, TrafficSide tram, ref StreetStopFit stop, PlatformRules rules = null)
        {
            if (was == null || becomes == null || SameStrips(was, becomes)) return null;
            rules ??= PlatformRules.Current;
            int strip = SameLane(was, stop.Strip, stop.Side, (stop.Serves & StreetStopServes.Trams) != 0, becomes);
            if (strip < 0 || !Stands(was, road, tram, stop, stop.Strip, rules, out StreetStopFit old, out bool wasWide) ||
                !Stands(becomes, road, tram, stop, strip, rules, out StreetStopFit now, out bool wide))
            {
                return StopLosesItsPlace;
            }

            // Traffic between the kerb and the track where there was none: it was built without the signal that holds it (C1).
            if (now.HoldSignal && !stop.HoldSignal) return StopLosesItsPlace;
            if (wasWide && !wide) return StopLosesItsPlace;
            stop.Strip = strip;
            stop.ParkingStrip = now.ParkingStrip;
            stop.Across = Moved(stop.Across, old.Across, now.Across);
            stop.PlatformWidth = Moved(stop.PlatformWidth, old.PlatformWidth, now.PlatformWidth);
            stop.RaisedRoadWidth = Moved(stop.RaisedRoadWidth, old.RaisedRoadWidth, now.RaisedRoadWidth);
            return null;
        }

        /// <summary>
        /// A drawn stop's place once its street's traffic keeps to the other side (#1729), its cross-section laid out anew
        /// from <paramref name="was"/> to <paramref name="becomes"/>. A stop goes to the other side of the street with the
        /// traffic it serves, so the same vehicles come by it going the same way: <paramref name="moves"/>. One whose own
        /// kind keeps its side (trams that kept to another than the road) stays by its track. False when it has no place
        /// there any more, the stop left as it is.
        /// </summary>
        public static bool Turned(CrossSection was, TrafficSides from, CrossSection becomes, TrafficSides to, ref StreetStopFit stop, out bool moves, PlatformRules rules = null)
        {
            bool trams = (stop.Serves & StreetStopServes.Trams) != 0;
            moves = trams ? from.Tram != to.Tram : from.Road != to.Road;
            StreetStopFit now = stop;
            CrossSection laid = was;
            if (moves)
            {
                laid = was.Mirrored();
                now.Side = -stop.Side;
                now.Strip = was.Lanes.Count - 1 - stop.Strip;
                now.ParkingStrip = stop.ParkingStrip < 0 ? -1 : was.Lanes.Count - 1 - stop.ParkingStrip;
                now.Across = -stop.Across;
            }

            if (trams && moves != (from.Road != to.Road))
            {
                // Only one of road and trams changes: the tracks are laid with the road, and trams run them the other way.
                laid = laid.Clone();
                for (int i = 0; i < laid.Lanes.Count; i++)
                {
                    LaneSpec lane = laid.Lanes[i];
                    if (lane.Type != LaneType.LightRail || lane.Direction == LaneDirection.Both) continue;
                    lane.Direction = lane.Direction == LaneDirection.Forward ? LaneDirection.Backward : LaneDirection.Forward;
                    laid.Lanes[i] = lane;
                }
            }

            if (Refit(laid, becomes, to.Road, to.Tram, ref now, rules) != null) return false;
            stop = now;
            return true;
        }

        /// <summary>
        /// Why a street cannot change from <paramref name="was"/> to <paramref name="becomes"/> because of how its drawn
        /// stops then stand to each other, or null: each keeps its own place (<see cref="Refit"/>), but two may come to
        /// clash (<see cref="StopsWouldMeet"/>, by <see cref="StreetStopOverlaps.Of"/>), or a median they board from a
        /// side each become too narrow for both (<see cref="StopLosesItsPlace"/>). <paramref name="before"/> and
        /// <paramref name="after"/> are the same stops in the same order. Two that stand so already are no reason.
        /// </summary>
        public static string RefitTogether(CrossSection was, CrossSection becomes, IReadOnlyList<StreetStopPlace> before, IReadOnlyList<StreetStopPlace> after, PlatformRules rules = null)
        {
            float least = (rules ?? PlatformRules.Current).StreetStops.MedianMinWidth - 1e-4f;
            for (int i = 0; i < after.Count; i++)
            {
                for (int k = i + 1; k < after.Count; k++)
                {
                    StreetStopMeeting now = StreetStopOverlaps.Of(becomes, after[i], after[k]);
                    if (now == StreetStopMeeting.Clear) continue;
                    StreetStopMeeting old = StreetStopOverlaps.Of(was, before[i], before[k]);
                    if (now == StreetStopMeeting.Clash)
                    {
                        if (old != StreetStopMeeting.Clash) return StopsWouldMeet;
                        continue;
                    }

                    bool narrow = Math.Min(after[i].Width, after[k].Width) < least;
                    bool wasNarrow = old == StreetStopMeeting.OtherSide && Math.Min(before[i].Width, before[k].Width) < least;
                    if (narrow && !wasNarrow) return StopLosesItsPlace;
                }
            }

            return null;
        }

        /// <summary>Whether two cross-sections have the same strips (only their lines, lamps, walls or limits differ).</summary>
        static bool SameStrips(CrossSection a, CrossSection b)
        {
            if (a.Lanes.Count != b.Lanes.Count) return false;
            for (int i = 0; i < a.Lanes.Count; i++)
            {
                if (!a.Lanes[i].Equals(b.Lanes[i])) return false;
            }

            return true;
        }

        /// <summary>A value that followed <paramref name="old"/> follows <paramref name="now"/>: exactly when it was the same.</summary>
        static float Moved(float value, float old, float now) =>
            now == old ? value : Math.Abs(value - old) < 1e-4f ? now : value + (now - old);

        /// <summary>The strip of <paramref name="becomes"/> with the rank <paramref name="strip"/> has in <paramref name="was"/>, −1 for none.</summary>
        static int SameLane(CrossSection was, int strip, int side, bool track, CrossSection becomes)
        {
            bool Kind(CrossSection s, int i) => track ? s.Lanes[i].Type == LaneType.LightRail : CarriesBuses(s, i);
            if (strip < 0 || strip >= was.Lanes.Count || !Kind(was, strip)) return -1;
            LaneDirection way = was.Lanes[strip].Direction;
            int step = side >= 0 ? 1 : -1, rank = 0;
            for (int i = strip + step; i >= 0 && i < was.Lanes.Count; i += step)
            {
                if (Kind(was, i) && was.Lanes[i].Direction == way) rank++;
            }

            for (int i = step > 0 ? becomes.Lanes.Count - 1 : 0; i >= 0 && i < becomes.Lanes.Count; i -= step)
            {
                if (!Kind(becomes, i) || becomes.Lanes[i].Direction != way) continue;
                if (rank == 0) return i;
                rank--;
            }

            return -1;
        }

        /// <summary>
        /// Whether a stop drawn as <paramref name="stop"/> stands at <paramref name="strip"/> of <paramref name="section"/>,
        /// as <see cref="Check"/> places one there, with its measures there (<paramref name="at"/>) and whether its waiting
        /// room, and the footway beside its ramps, are wide enough.
        /// </summary>
        static bool Stands(CrossSection section, TrafficSide road, TrafficSide tram, in StreetStopFit stop, int strip, PlatformRules rules, out StreetStopFit at, out bool wide)
        {
            at = stop;
            wide = false;
            if (strip < 0 || strip >= section.Lanes.Count) return false;
            // A street with room to spare: only its cross-section is asked about.
            var site = new StreetStopSite { Section = section, Road = road, Tram = tram, Length = 1000f };
            var request = new StreetStopRequest { Serves = stop.Serves, From = 400f, To = 440f, Across = PointAt(section, stop, strip) };
            StreetStopPlan plan = Check(site, request, rules);
            // Its lane, side and layout found and a waiting room there; a plan refused before that has none of them.
            if (plan.Strip != strip || plan.Layout != stop.Layout || plan.Side != stop.Side || plan.Serves != stop.Serves || !(plan.PlatformWidth > 0f)) return false;

            float width = plan.PlatformWidth, across = plan.Across, kerb = plan.KerbEdge(section);
            // A tram stop at the kerb keeps the place it was pressed at on the pavement: it follows the kerb.
            if (plan.Layout == StreetStopLayout.Kerbside) across = kerb;
            at.Strip = strip;
            if (stop.ParkingStrip >= 0)
            {
                // The parking lane its pavement was brought out over (C9), as Raise takes it.
                int parking = plan.KerbParking(section);
                if (parking < 0) return false;
                at.ParkingStrip = parking;
                width += section.Lanes[parking].Width;
                Unity.Mathematics.float2 edges = section.LaneEdges(parking);
                kerb = stop.Side > 0 ? edges.x : edges.y;
                if (plan.Serves == StreetStopServes.Buses) across = kerb;
            }

            at.Across = across;
            at.PlatformWidth = width;
            at.HoldSignal = plan.HoldSignal;
            at.RaisedRoadWidth = 0f;
            if (stop.StepFree && plan.HoldSignal)
            {
                Unity.Mathematics.float2 track = section.LaneEdges(strip);
                at.RaisedRoadWidth = Math.Abs(kerb - (stop.Side > 0 ? track.y : track.x));
            }

            wide = !WidthLimit(plan.Layout, plan.Kind, plan.BothSides, rules).Judge(width, TooNarrow, TooNarrow).IsRefused;
            if (stop.StepFree && plan.Layout == StreetStopLayout.Kerbside)
            {
                wide &= width >= rules.StreetStops.RampWidth + rules.StreetStops.ClearFootway - 1e-4f;
            }

            return true;
        }

        /// <summary>Where across <paramref name="section"/> a press draws a stop as <paramref name="stop"/> was drawn, at <paramref name="strip"/>.</summary>
        static float PointAt(CrossSection section, in StreetStopFit stop, int strip)
        {
            int side = stop.Side >= 0 ? 1 : -1;
            if ((stop.Serves & StreetStopServes.Trams) != 0)
            {
                switch (stop.Layout)
                {
                    case StreetStopLayout.Kerbside:
                        return side * section.HalfWidth; // on the pavement
                    case StreetStopLayout.Cape:
                    {
                        // Just inside the kerb: past an island's width where one would fit.
                        int edge = side > 0 ? LastCarriageway(section) : FirstCarriageway(section);
                        if (edge < 0) return 0f;
                        Unity.Mathematics.float2 kerb = section.LaneEdges(edge);
                        return side > 0 ? kerb.y - Inside : kerb.x + Inside;
                    }

                    case StreetStopLayout.Island:
                    {
                        Unity.Mathematics.float2 track = section.LaneEdges(strip);
                        return side > 0 ? track.y + Inside : track.x - Inside;
                    }
                }
            }

            // In the lane or track, on the side it boards from.
            return section.LaneOffset(strip) + side * Inside;
        }
    }
}
