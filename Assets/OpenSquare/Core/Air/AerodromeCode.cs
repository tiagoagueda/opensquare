using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ICAO aerodrome reference code letter (Annex 14, Table 1-1), by
    /// wingspan: A under 15 m, B under 24 m, C under 36 m, D under 52 m, E
    /// under 65 m, F under 80 m. The FAA airplane design groups I to VI map
    /// one to one onto A to F (<see cref="AerodromeCode.FaaGroup"/>), so one
    /// letter scale drives every ruleset (issue #1415). Part of the save
    /// format (by value).
    /// </summary>
    public enum CodeLetter : byte
    {
        A = 0,
        B = 1,
        C = 2,
        D = 3,
        E = 4,
        F = 5,
    }

    /// <summary>How a runway end is approached (issue #1415; the instrument categories come with #1418). Part of the save format (by value).</summary>
    public enum ApproachKind : byte
    {
        /// <summary>By sight only (a non-instrument runway).</summary>
        Visual = 0,

        /// <summary>An instrument approach without vertical guidance (VOR, RNP).</summary>
        NonPrecision = 1,

        /// <summary>A precision approach (ILS or GBAS, CAT I and better).</summary>
        Precision = 2,
    }

    /// <summary>The wake turbulence category (ICAO Doc 4444: light, medium, heavy and the A380's super). Part of the save format (by value).</summary>
    public enum WakeCategory : byte
    {
        Light = 0,
        Medium = 1,
        Heavy = 2,
        Super = 3,
    }

    /// <summary>
    /// The aerodrome reference code and the sizes that follow from it (issue
    /// #1415; docs/AVIATION.md "Code scale"): ICAO Annex 14 9th edition
    /// (2022, amendment 18) values everywhere, region differences in the
    /// ruleset's <c>aerodrome_rules</c> (<see cref="AerodromeRules"/>). Values
    /// marked [K] in the research were recalled, not re-read; they are noted
    /// where they are used. Pure arithmetic, the same on every machine.
    /// </summary>
    public static class AerodromeCode
    {
        /// <summary>The widest wingspan of each letter, metres (exclusive: a 36.0 m span is a D).</summary>
        static readonly float[] s_SpanLimit = { 15f, 24f, 36f, 52f, 65f, 80f };

        /// <summary>The letter of a wingspan, metres; F for anything wider (Doc 9157 for over 80 m).</summary>
        public static CodeLetter LetterOfSpan(double spanM)
        {
            for (int i = 0; i < s_SpanLimit.Length; i++)
            {
                if (spanM < s_SpanLimit[i]) return (CodeLetter)i;
            }

            return CodeLetter.F;
        }

        /// <summary>The widest wingspan a letter takes, metres.</summary>
        public static float MaxSpan(CodeLetter letter) => s_SpanLimit[Index(letter)];

        /// <summary>The code number of an aeroplane reference field length (or of a runway's length), metres: 1 under 800, 2 under 1 200, 3 under 1 800, else 4.</summary>
        public static int NumberOfLength(double lengthM) => lengthM < 800 ? 1 : lengthM < 1_200 ? 2 : lengthM < 1_800 ? 3 : 4;

        /// <summary>The FAA airplane design group of a letter: "I" to "VI".</summary>
        public static string FaaGroup(CodeLetter letter) => s_Faa[Index(letter)];

        static readonly string[] s_Faa = { "I", "II", "III", "IV", "V", "VI" };

        /// <summary>A letter from its name: "C", "c", or the FAA group "III" (also "ADG-III", "adg iii").</summary>
        public static bool TryParseLetter(string text, out CodeLetter letter)
        {
            letter = CodeLetter.C;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim().ToUpperInvariant();
            if (t.StartsWith("ADG", StringComparison.Ordinal)) t = t.Substring(3).Trim(' ', '-', '_');
            if (t.Length == 1 && t[0] >= 'A' && t[0] <= 'F')
            {
                letter = (CodeLetter)(t[0] - 'A');
                return true;
            }

            int at = Array.IndexOf(s_Faa, t);
            if (at < 0) return false;
            letter = (CodeLetter)at;
            return true;
        }

        static int Index(CodeLetter letter) => Math.Max(0, Math.Min(5, (int)letter));

        // ---------------------------------------------------------------- the main gear (OMGWS)

        /// <summary>
        /// The band of an outer main gear wheel span, metres (Annex 14 §3.1.10,
        /// §3.9.4): 0 under 4.5, 1 under 6, 2 under 9, 3 from 9 (to 15).
        /// </summary>
        public static int OmgwsBand(double omgwsM) => omgwsM < 4.5 ? 0 : omgwsM < 6 ? 1 : omgwsM < 9 ? 2 : 3;

        /// <summary>A typical outer main gear wheel span for a letter, metres, for aircraft whose data gives none [K]: an ATR 72's 4.6 m is a B-ish band 1, an A320's 8.95 m band 2, a 777's 12.9 m band 3.</summary>
        public static float DefaultOmgws(CodeLetter letter) => s_Omgws[Index(letter)];

        static readonly float[] s_Omgws = { 3.0f, 4.6f, 8.0f, 10.5f, 12.9f, 14.3f };

        // ---------------------------------------------------------------- runways

        /// <summary>The runway width for a code number and main-gear band, metres (Annex 14 §3.1.10); 0 where the table has none (a code 4 runway for small gear takes 45 anyway).</summary>
        public static float RunwayWidth(int codeNumber, int omgwsBand)
        {
            int n = Math.Max(1, Math.Min(4, codeNumber)), b = Math.Max(0, Math.Min(3, omgwsBand));
            return s_RunwayWidth[n - 1, b];
        }

        static readonly float[,] s_RunwayWidth =
        {
            { 18f, 18f, 23f, 23f },     // code 1 (the table stops at band 2: wider gear takes the next code's)
            { 23f, 23f, 30f, 30f },     // code 2
            { 30f, 30f, 30f, 45f },     // code 3
            { 45f, 45f, 45f, 45f },     // code 4
        };

        /// <summary>
        /// Half the runway strip's width, metres (Annex 14 §3.4.3–3.4.5):
        /// 140 m for an instrument runway of code 3 or 4, 70 m for code 1 or 2;
        /// a visual runway 75 m (code 3 and 4; ICAO's 55 m for code 3, EASA's
        /// 75 m, <see cref="AerodromeRules.VisualStripCode3M"/>), 40 m (code 2), 30 m (code 1).
        /// </summary>
        public static float StripHalfWidth(int codeNumber, ApproachKind approach, AerodromeRules rules = null)
        {
            bool instrument = approach != ApproachKind.Visual;
            if (codeNumber >= 3) return instrument ? 140f : codeNumber == 3 ? (rules ?? AerodromeRules.Default).VisualStripCode3M : 75f;
            return instrument ? 70f : codeNumber == 2 ? 40f : 30f;
        }

        /// <summary>The graded part of the strip either side of the centre line, metres (Annex 14 §3.4.8): 75 m for instrument code 3 or 4, 40 m for code 1 or 2.</summary>
        public static float GradedHalfWidth(int codeNumber, ApproachKind approach) => codeNumber >= 3 ? 75f : 40f;

        /// <summary>The strip beyond each runway end, metres (Annex 14 §3.4.2): 60 m, 30 m for a visual code 1 runway.</summary>
        public static float StripEnd(int codeNumber, ApproachKind approach) => codeNumber == 1 && approach == ApproachKind.Visual ? 30f : 60f;

        /// <summary>
        /// Crosswind a runway takes, knots (Annex 14 §3.1.3): 20 for a reference
        /// field length of 1 500 m or more, 13 from 1 200 m, 10 below. The
        /// ruleset may change them (<see cref="AerodromeRules"/>).
        /// </summary>
        public static double CrosswindLimitKt(double fieldLengthM, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Default;
            return fieldLengthM >= 1_500 ? r.CrosswindLongKt : fieldLengthM >= 1_200 ? r.CrosswindMidKt : r.CrosswindShortKt;
        }

        /// <summary>
        /// The runway-holding position's distance from the runway's centre line,
        /// metres (Annex 14 Table 3-2): by code number and approach.
        /// </summary>
        public static float HoldingPosition(int codeNumber, ApproachKind approach)
        {
            int n = Math.Max(1, Math.Min(4, codeNumber)) - 1;
            return approach switch
            {
                ApproachKind.Precision => new[] { 60f, 60f, 90f, 90f }[n],
                ApproachKind.NonPrecision => new[] { 40f, 40f, 75f, 75f }[n],
                _ => new[] { 30f, 40f, 55f, 75f }[n],
            };
        }

        // ---------------------------------------------------------------- taxiways

        /// <summary>A straight taxiway's width for a main-gear band, metres (Annex 14 §3.9.4): 7.5, 10.5, 15, 23.</summary>
        public static float TaxiwayWidth(int omgwsBand) => new[] { 7.5f, 10.5f, 15f, 23f }[Math.Max(0, Math.Min(3, omgwsBand))];

        /// <summary>A taxiway's width for the letter it is designed for (its typical main gear, <see cref="DefaultOmgws"/>), metres.</summary>
        public static float TaxiwayWidth(CodeLetter letter) => TaxiwayWidth(OmgwsBand(DefaultOmgws(letter)));

        /// <summary>The taxiway with its shoulders, metres (Annex 14 §3.10.1): 25 (C), 34 (D), 38 (E), 44 (F); A and B have none.</summary>
        public static float TaxiwayWithShoulders(CodeLetter letter) => new[] { 7.5f, 10.5f, 25f, 34f, 38f, 44f }[Index(letter)];

        /// <summary>
        /// From a taxiway's centre line to a runway's, metres (Annex 14 Table 3-1,
        /// columns 2 to 9), by the taxiway's letter and the runway's code number
        /// and whether it is an instrument runway; non-instrument code 3 uses the
        /// region's (<see cref="AerodromeRules.VisualCode3TaxiwayExtraM"/>: EASA
        /// adds 20 m). 0 where the table has no value (a letter the code does not take).
        /// </summary>
        public static float TaxiwayToRunway(CodeLetter letter, int codeNumber, bool instrument, AerodromeRules rules = null)
        {
            int l = Index(letter), n = Math.Max(1, Math.Min(4, codeNumber)) - 1;
            float v = instrument ? s_TaxiInstrument[l, n] : s_TaxiVisual[l, n];
            if (!instrument && n == 2 && v > 0f) v += (rules ?? AerodromeRules.Default).VisualCode3TaxiwayExtraM;
            return v;
        }

        static readonly float[,] s_TaxiInstrument =
        {
            { 77.5f, 77.5f, 0f, 0f },
            { 82f, 82f, 152f, 0f },
            { 88f, 88f, 158f, 158f },
            { 0f, 0f, 166f, 166f },
            { 0f, 0f, 172.5f, 172.5f },
            { 0f, 0f, 180f, 180f },
        };

        // Code 3 the ICAO values (EASA adds 20 m through the rules); code 4 as EASA's (ICAO gives the same).
        static readonly float[,] s_TaxiVisual =
        {
            { 37.5f, 47.5f, 0f, 0f },
            { 42f, 52f, 67f, 0f },
            { 48f, 58f, 73f, 93f },
            { 0f, 0f, 81f, 101f },
            { 0f, 0f, 87.5f, 107.5f },
            { 0f, 0f, 95f, 115f },
        };

        /// <summary>Between two parallel taxiways' centre lines, metres (Annex 14 Table 3-1, column 10).</summary>
        public static float TaxiwayToTaxiway(CodeLetter letter) => new[] { 23f, 32f, 44f, 63f, 76f, 91f }[Index(letter)];

        /// <summary>From a taxiway's centre line to an object, metres (column 11).</summary>
        public static float TaxiwayToObject(CodeLetter letter) => new[] { 15.5f, 20f, 26f, 37f, 43.5f, 51f }[Index(letter)];

        /// <summary>Between two stand taxilanes, metres (column 12).</summary>
        public static float TaxilaneToTaxilane(CodeLetter letter) => new[] { 19.5f, 28.5f, 40.5f, 59.5f, 72.5f, 87.5f }[Index(letter)];

        /// <summary>From a stand taxilane's centre line to an object, metres (column 13).</summary>
        public static float TaxilaneToObject(CodeLetter letter) => new[] { 12f, 16.5f, 22.5f, 33.5f, 40f, 47.5f }[Index(letter)];

        /// <summary>A taxiway curve's centre-line radius at a junction, metres [K, Doc 9157 Part 2: 45 m for D to F at 30 km/h, 30 m for C]; the fillet widens the pavement inside it.</summary>
        public static float TurnRadius(CodeLetter letter) => new[] { 15f, 20f, 30f, 45f, 45f, 45f }[Index(letter)];

        /// <summary>A rapid exit taxiway's angle to the runway, degrees (Annex 14 §3.9.15–3.9.18: 25 to 45, preferably 30), and its turn-off radius, metres (550 for code 3 and 4, 275 below).</summary>
        public const float RapidExitDeg = 30f, RapidExitMinDeg = 25f, RapidExitMaxDeg = 45f;

        public static float RapidExitRadius(int codeNumber) => codeNumber >= 3 ? 550f : 275f;

        // ---------------------------------------------------------------- stands

        /// <summary>Clearance round a parked aircraft, metres (Annex 14 §3.13.7): 3 (A, B), 4.5 (C), 7.5 (D to F).</summary>
        public static float StandClearance(CodeLetter letter) => letter <= CodeLetter.B ? 3f : letter == CodeLetter.C ? 4.5f : 7.5f;

        /// <summary>
        /// A stand's width, side by side with the next, metres (decision AC2):
        /// the letter's widest span and its clearance (C 40.5 ≈ 41, E 72.5 ≈ 72, F 87.5 ≈ 88).
        /// </summary>
        public static float StandWidth(CodeLetter letter) => MaxSpan(letter) + StandClearance(letter);

        /// <summary>
        /// A stand's depth from its head to the taxilane's edge, metres [E,
        /// research table "stand sizes"], without the staging strip at its head
        /// (<see cref="AerodromeRules.StagingStripM"/>).
        /// </summary>
        public static float StandDepth(CodeLetter letter) => new[] { 20f, 35f, 50f, 62f, 80f, 85f }[Index(letter)];

        // ---------------------------------------------------------------- fire

        /// <summary>
        /// The rescue and fire-fighting category an aircraft needs (Annex 14
        /// Table 9-1): by overall length and, when wider, its fuselage: 1 under
        /// 9 m up to 10 under 90 m.
        /// </summary>
        public static int FireCategory(double lengthM, double fuselageWidthM)
        {
            int byLength = 10;
            for (int i = 0; i < s_FireLength.Length; i++)
            {
                if (lengthM < s_FireLength[i])
                {
                    byLength = i + 1;
                    break;
                }
            }

            // A fuselage wider than the category's allows takes the next one up (Table 9-1, note).
            if (byLength < 10 && fuselageWidthM > s_FireWidth[byLength - 1]) byLength++;
            return byLength;
        }

        static readonly float[] s_FireLength = { 9f, 12f, 18f, 24f, 28f, 39f, 49f, 61f, 76f, 90f };
        static readonly float[] s_FireWidth = { 2f, 2f, 3f, 4f, 4f, 5f, 5f, 7f, 7f, 8f };

        /// <summary>Rescue and fire-fighting vehicles a category needs: 1 for 1 to 5, 2 for 6 and 7, 3 for 8 to 10 (Annex 14 §9.2.40; 6 to 10 [K]).</summary>
        public static int FireVehicles(int category) => category <= 5 ? 1 : category <= 7 ? 2 : 3;

        // ---------------------------------------------------------------- wake

        /// <summary>A wake category for aircraft whose data gives none, by letter: A light, B and C medium, D and E heavy, F super from a 75 m span (the A380) and heavy below.</summary>
        public static WakeCategory DefaultWake(CodeLetter letter, double spanM) =>
            letter == CodeLetter.A ? WakeCategory.Light : letter <= CodeLetter.C ? WakeCategory.Medium : letter == CodeLetter.F && spanM >= 75 ? WakeCategory.Super : WakeCategory.Heavy;

        /// <summary>A wake category from its letter in data: L, M, H or J (ICAO's mark for the A380's super).</summary>
        public static bool TryParseWake(string text, out WakeCategory wake)
        {
            wake = WakeCategory.Medium;
            switch ((text ?? "").Trim().ToUpperInvariant())
            {
                case "L": case "LIGHT": wake = WakeCategory.Light; return true;
                case "M": case "MEDIUM": wake = WakeCategory.Medium; return true;
                case "H": case "HEAVY": wake = WakeCategory.Heavy; return true;
                case "J": case "S": case "SUPER": wake = WakeCategory.Super; return true;
                default: return false;
            }
        }

        /// <summary>The FAA aircraft approach category of an approach speed, knots: A under 91, B under 121, C under 141, D under 166, else E.</summary>
        public static char ApproachCategory(double approachKt) => approachKt < 91 ? 'A' : approachKt < 121 ? 'B' : approachKt < 141 ? 'C' : approachKt < 166 ? 'D' : 'E';
    }
}
