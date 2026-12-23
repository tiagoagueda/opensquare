using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Kerbside stops and capes (#1403, T3; decisions C1, C7, C9): raised boarding at a height from the region's street
    /// heights, a ramp beyond each end of the boarding length with a clear footway beside a kerbside ramp (too narrow a
    /// pavement: refused, or the parking lane beside it taken when the player accepts the offer), the tram stop signal that
    /// holds the traffic lanes between the kerb and the track while doors are open (a priced part, T1), and the road raised
    /// to the platform there, without which a kerbside tram stop is not step-free (C1, like a cape). Every stop also keeps
    /// <see cref="StreetStopRules.StopLineDistance"/> from a junction's stop line (C7). Unity-free.
    /// </summary>
    public sealed partial class StreetStopPlan
    {
        /// <summary>It has step-free boarding (<see cref="StreetStopFlags.StepFreeBoarding"/>): a raised kerb or platform with its ramps, and the raised road a kerbside tram stop needs.</summary>
        public bool StepFree;

        /// <summary>The raised kerb or platform's height, mm (0: a plain kerb).</summary>
        public int HeightMm;

        /// <summary>The ramps up to it, one beyond each end of the boarding (C9), and how long each is along the street, m.</summary>
        public int Ramps;
        public float RampMetres;

        /// <summary>The stretch raised, ramps included, metres along the street.</summary>
        public float RaisedFrom => From - RampMetres;
        public float RaisedTo => To + RampMetres;

        /// <summary>A kerbside tram stop with traffic lanes between the kerb and the track: its signal holds them while doors are open (C1).</summary>
        public bool HoldSignal;

        /// <summary>How wide the road raised to the platform is, from the kerb to the track (C1), m; 0 for none.</summary>
        public float RaisedRoadWidth;

        /// <summary>The parking lane the stop takes, its pavement brought out over it (C9), −1 for none; and its width, m.</summary>
        public int ParkingStrip = -1;
        public float ParkingWidth;

        /// <summary>Refused for want of room for the ramps and the clear footway, where taking the parking lane would give it: the tool offers that (C9).</summary>
        public bool ParkingOffer;

        public static readonly string NoRoomForRamps = Translations.Mark("The pavement is too narrow for the ramps and a clear footway: draw it with a plain kerb");
        public static readonly string TakeTheParkingLane = Translations.Mark("The pavement is too narrow for the ramps and a clear footway: the stop can take the parking lane");

        /// <summary>The stretch a stop keeps to, off the junctions' stop lines at the ends that meet a junction (C7, #1403).</summary>
        static void KeepOffStopLines(StreetStopSite site, PlatformRules rules, ref float start, ref float end)
        {
            float d = Math.Max(0f, rules.StreetStops.StopLineDistance);
            if (site.StartJunction) start += d;
            if (site.EndJunction) end -= d;
            if (end < start) end = start;
        }

        /// <summary>
        /// The raised boarding of a kerbside stop or a cape (C1, C9), when step-free boarding is asked for: its height, its
        /// ramps beyond the boarding (the boarding drawn back where the street between its junctions,
        /// <paramref name="trimStart"/>–<paramref name="trimEnd"/>, has no room for them), the clear footway beside a
        /// kerbside ramp or the parking lane taken for it, and at a kerbside tram stop the road raised from the kerb to the
        /// track. The stop signal of a kerbside tram stop comes whatever its kerb.
        /// </summary>
        void Raise(StreetStopSite site, in StreetStopRequest request, PlatformRules rules, float trimStart, float trimEnd)
        {
            bool kerbside = Layout == StreetStopLayout.Kerbside;
            HoldSignal = kerbside && Tram != null && Tram.Form == TramStopForm.Kerbside;
            if (!request.StepFree || (!kerbside && Layout != StreetStopLayout.Cape)) return;
            PlatformKindRules k = rules.Kind(Kind);
            HeightMm = request.HeightMm > 0 && k.AllowsHeight(request.HeightMm) ? request.HeightMm : k.DefaultHeight(request.VehicleFloorsMm);
            if (HeightMm <= 0) return;

            // C9: the ramps lie beyond the boarding length, inside the street.
            RampMetres = rules.Ramp.Length(HeightMm / 1000f);
            Ramps = 2;
            float lo = Math.Max(From, trimStart + RampMetres), hi = Math.Min(To, trimEnd - RampMetres);
            From = lo;
            To = Math.Max(lo, hi);

            CrossSection section = site.Section;
            float kerb = KerbEdge(section);
            if (kerbside)
            {
                // A clear footway beside the ramp (C9), else the parking lane taken, offered first.
                float need = rules.StreetStops.RampWidth + rules.StreetStops.ClearFootway;
                if (PlatformWidth < need - 1e-4f)
                {
                    int parking = KerbParking(section);
                    if (parking < 0 || PlatformWidth + section.Lanes[parking].Width < need - 1e-4f)
                    {
                        Refuse(NoRoomForRamps);
                        return;
                    }

                    if (!request.TakeParking)
                    {
                        ParkingOffer = true;
                        Refuse(TakeTheParkingLane);
                        return;
                    }

                    ParkingStrip = parking;
                    ParkingWidth = section.Lanes[parking].Width;
                    PlatformWidth += ParkingWidth;
                    Unity.Mathematics.float2 edges = section.LaneEdges(parking);
                    kerb = Side > 0 ? edges.x : edges.y;
                    if (Serves == StreetStopServes.Buses) Across = kerb;
                }

                // C1: a kerbside tram stop is step-free only with the road raised from the kerb to the track.
                if (Tram != null && Tram.Form == TramStopForm.Kerbside && Strip >= 0 && Strip < section.Lanes.Count)
                {
                    Unity.Mathematics.float2 track = section.LaneEdges(Strip);
                    RaisedRoadWidth = Math.Abs(kerb - (Side > 0 ? track.y : track.x));
                }
            }

            StepFree = true;
        }

        /// <summary>The kerb on the boarding side: the carriageway's outer edge there.</summary>
        float KerbEdge(CrossSection section)
        {
            int edge = Side > 0 ? LastCarriageway(section) : FirstCarriageway(section);
            if (edge < 0) return Across;
            Unity.Mathematics.float2 e = section.LaneEdges(edge);
            return Side > 0 ? e.y : e.x;
        }

        /// <summary>The parking lane at the kerb on the boarding side, between it and the lane or track vehicles stand in; −1 for none.</summary>
        int KerbParking(CrossSection section)
        {
            int edge = Side > 0 ? LastCarriageway(section) : FirstCarriageway(section);
            if (edge < 0 || edge == Strip || section.Lanes[edge].Type != LaneType.Parking) return -1;
            return Side > 0 ? (edge > Strip ? edge : -1) : (edge < Strip ? edge : -1);
        }

        /// <summary>The raised boarding's parts (#1403): the stop signal, the raised kerb, the ramps, the parking lane built over and the raised road.</summary>
        void PriceRaised(StreetStopCosts costs, PriceFactors factors)
        {
            void Add(string key, PartMeasure m, int count = 1)
            {
                if (!costs.Has(key) || count <= 0) return;
                long cents = costs.Part(key).PriceCents(m, factors) * count;
                if (cents > 0) Costs.Add((key, cents));
            }

            if (HoldSignal) Add(StreetStopKeys.TramStopSignal, PartMeasure.One);
            if (!StepFree) return;
            // A cape's platform is its own part already; at the kerb the kerb is raised along the boarding.
            if (Layout == StreetStopLayout.Kerbside) Add(StreetStopKeys.BoardingKerb, new PartMeasure(Length));
            Add(StreetStopKeys.Ramp, PartMeasure.One, Ramps);
            float raised = RaisedTo - RaisedFrom;
            float area = raised * (ParkingStrip >= 0 ? ParkingWidth : 0f) + raised * RaisedRoadWidth;
            if (area > 0f) Add(StreetStopKeys.RaisedRoad, new PartMeasure(area: area));
        }
    }
}
