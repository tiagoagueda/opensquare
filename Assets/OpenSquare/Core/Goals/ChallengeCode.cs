using System;
using System.IO;
using System.Text;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Goals
{
    /// <summary>
    /// A challenge to share (issue #658, docs/design/GOALS.md): a line of text
    /// that starts the same map with the same rules on another machine, with
    /// no server. It holds the scenario or the generated map's seed and
    /// ground, the ruleset, the difficulty, the pace, the modifiers, how many
    /// years until the score is taken, and which game and packages it was
    /// made with, so a player whose own differ is told. Never cheats, names
    /// or files. The text is base 32 (capitals and digits that are not taken
    /// for one another) with a checksum: a mistyped one is refused, not
    /// played wrong. Unity-free.
    /// </summary>
    public sealed class ChallengeCode
    {
        /// <summary>What every code starts with, so a pasted text is known for one.</summary>
        public const string Prefix = "OSQ-";

        /// <summary>The newest layout this build reads and writes. A build reads every earlier one.</summary>
        public const byte Format = 2;

        // What a code is written as: 1, which every game reads, or 2 for a map from generator 4 on (issue #1822) or with hazards
        // other than the usual (issue #1819). A game that knows only 1 does not look at the generator and would make other
        // ground, and would call a code with hazards damaged; of a 2 it says that a newer version made it.
        byte Written => HasMap && (Ground.Shape >= 4 || HasHazards) ? Format : (byte)1;

        bool HasHazards => !Disasters.PlaceHazards.IsUsual(Hazards);

        /// <summary>The longest text read, characters.</summary>
        public const int MaxLength = GoalRun.MaxCodeLength;

        public const int DefaultYears = 10, MaxYears = 100;

        /// <summary>A generated map's sides, metres, as the new-game page allows.</summary>
        public const float MinSide = 1_000f, MaxSide = 200_000f;

        const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford's: no I, L, O or U
        const int MaxNames = 256, MaxText = 200; // bytes

        /// <summary>The game version it was made with.</summary>
        public string GameVersion = string.Empty;

        /// <summary>A fingerprint of the packages it was made with (<see cref="Fingerprint"/>).</summary>
        public uint Packages;

        /// <summary>Years until the score is taken; 0 for no end.</summary>
        public int Years = DefaultYears;

        /// <summary>The choices of the new game. Only what the code carries is meaningful: see <see cref="CopyTo"/>.</summary>
        public GameSetup Setup = new GameSetup();

        /// <summary>A generated map; false when the scenario brings its own.</summary>
        public bool HasMap;

        public float Width, Length, CellSize = 8f;
        public ProceduralSettings Ground;
        public string Climate = string.Empty;

        /// <summary>The map's natural hazards (<see cref="Disasters.PlaceHazards.Types"/>); empty for the usual ones (issue #1819).</summary>
        public string Hazards = string.Empty;

        /// <summary>Puts the shared choices into a new game's setup. The player's own cheats go: a shared challenge has none.</summary>
        public void CopyTo(GameSetup setup)
        {
            GameSetup s = Setup;
            setup.Mode = s.Mode;
            setup.ScenarioId = s.ScenarioId;
            setup.RulesetId = s.RulesetId;
            setup.Seed = s.Seed;
            setup.StartCalendarMs = s.StartCalendarMs;
            setup.Pace = s.Pace;
            setup.ConstructionSpeed = s.ConstructionSpeed;
            setup.StartMoneyPercent = s.StartMoneyPercent;
            setup.DemandPercent = s.DemandPercent;
            setup.UpkeepPercent = s.UpkeepPercent;
            setup.TrafficSides = s.TrafficSides;
            setup.Disasters = s.Disasters;
            setup.DisasterFrequency = s.DisasterFrequency;
            setup.DisasterKinds = (string[])s.DisasterKinds.Clone();
            setup.ClimateChange = s.ClimateChange;
            setup.Challenges = s.Challenges;
            setup.Career = s.Career;
            setup.AllRegions = s.AllRegions;
            setup.ChosenRegions = (string[])s.ChosenRegions.Clone();
            setup.Modifiers = (string[])s.Modifiers.Clone();
            setup.ChallengeYears = Years;
            setup.Cheats = Cheats.None;
            setup.StarterArea = s.StarterArea;
            setup.ImportExistingCity = false;
        }

        // ---------- Text ----------

        public override string ToString() => Prefix + Encode(Bytes());

        /// <summary>
        /// Reads a pasted code: spaces, line breaks, hyphens and small letters
        /// do not matter. Null with <paramref name="error"/> (English, marked
        /// for translation) when it is not one, is damaged, or was made by a
        /// newer game. Never throws.
        /// </summary>
        public static ChallengeCode Read(string text, out string error)
        {
            error = Translations.Mark("This is not a challenge code.");
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength * 2) return null;
            byte[] all = Decode(text);
            if (all == null || all.Length < 6) return null;

            error = Translations.Mark("This challenge code is damaged: copy all of it again.");
            int n = all.Length - 4;
            uint sum = (uint)(all[n] | all[n + 1] << 8 | all[n + 2] << 16 | all[n + 3] << 24);
            if (Crc(all, n) != sum) return null;
            if (all[0] == 0 || all[0] > Format)
            {
                error = Translations.Mark("This challenge code was made by a newer version of the game.");
                return null;
            }

            try
            {
                using var i = new BinaryReader(new MemoryStream(all, 1, n - 1, false), Encoding.UTF8);
                ChallengeCode code = ReadBody(i);
                if (code == null)
                {
                    error = Translations.Mark("This challenge code was made by a newer version of the game.");
                    return null;
                }

                if (i.BaseStream.Position != i.BaseStream.Length) return null;
                error = null;
                return code;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException || e is FormatException || e is OverflowException)
            {
                return null;
            }
        }

        byte[] Bytes()
        {
            using var stream = new MemoryStream();
            using (var o = new BinaryWriter(stream, new UTF8Encoding(false), true))
            {
                o.Write(Written);
                WriteBody(o);
            }

            byte[] body = stream.ToArray();
            uint sum = Crc(body, body.Length);
            int n = body.Length;
            Array.Resize(ref body, n + 4);
            for (int k = 0; k < 4; k++) body[n + k] = (byte)(sum >> (8 * k));
            return body;
        }

        [Flags]
        enum Has : ushort
        {
            None = 0,
            Scenario = 1 << 0,
            Map = 1 << 1,
            Climate = 1 << 2,
            Challenges = 1 << 3,
            Career = 1 << 4,
            AllRegions = 1 << 5,
            Disasters = 1 << 6,
            Kinds = 1 << 7,
            Regions = 1 << 8,
            Starter = 1 << 9,
            Hazards = 1 << 10,
        }

        void WriteBody(BinaryWriter o)
        {
            GameSetup s = Setup;
            Has has = (s.Mode == GameMode.Scenario ? Has.Scenario : 0) | (HasMap ? Has.Map : 0) | (s.ClimateChange ? Has.Climate : 0)
                | (s.Challenges ? Has.Challenges : 0) | (s.Career ? Has.Career : 0) | (s.AllRegions ? Has.AllRegions : 0)
                | (s.Disasters == DisasterSetting.On ? Has.Disasters : 0) | (Any(s.DisasterKinds) ? Has.Kinds : 0)
                | (Any(s.ChosenRegions) ? Has.Regions : 0) | (s.StarterArea ? Has.Starter : 0)
                | (HasMap && HasHazards ? Has.Hazards : 0);
            o.Write((ushort)has);
            Text(o, GameVersion);
            o.Write(Packages);
            o.Write((byte)Math.Max(0, Math.Min(MaxYears, Years)));
            if (s.Mode == GameMode.Scenario) Text(o, s.ScenarioId);
            Text(o, s.RulesetId);
            o.Write(s.Seed);
            o.Write(s.StartCalendarMs);
            o.Write((byte)s.Pace);
            o.Write((byte)s.ConstructionSpeed);
            o.Write((ushort)Percent(s.StartMoneyPercent, Difficulty.MinStartMoney, Difficulty.MaxStartMoney));
            o.Write((ushort)Percent(s.DemandPercent, Difficulty.MinDemand, Difficulty.MaxDemand));
            o.Write((ushort)Percent(s.UpkeepPercent, Difficulty.MinUpkeep, Difficulty.MaxUpkeep));
            o.Write(Bits(s.TrafficSides));
            if (s.Disasters == DisasterSetting.On) o.Write(s.DisasterFrequency);
            if (Any(s.DisasterKinds)) Names(o, s.DisasterKinds);
            if (Any(s.ChosenRegions)) Names(o, s.ChosenRegions);
            Names(o, s.Modifiers ?? Array.Empty<string>());
            if (!HasMap) return;
            o.Write(Width);
            o.Write(Length);
            o.Write(CellSize);
            o.Write((byte)Ground.Shape);
            Text(o, MapLayoutSpec.Format(Ground));
            Text(o, Climate);
            if (HasHazards) Text(o, Hazards);
        }

        static ChallengeCode ReadBody(BinaryReader i)
        {
            var has = (Has)i.ReadUInt16();
            var code = new ChallengeCode { GameVersion = Text(i), Packages = i.ReadUInt32(), Years = Math.Min(MaxYears, (int)i.ReadByte()) };
            GameSetup s = code.Setup;
            s.Mode = (has & Has.Scenario) != 0 ? GameMode.Scenario : GameMode.Sandbox;
            if (s.Mode == GameMode.Scenario) s.ScenarioId = Text(i);
            s.RulesetId = Text(i);
            s.Seed = i.ReadUInt32();
            s.StartCalendarMs = i.ReadInt64();
            if (s.StartCalendarMs < GameCalendar.ToMilliseconds(1800, 1, 1) || s.StartCalendarMs > GameCalendar.ToMilliseconds(2300, 1, 1)) throw new InvalidDataException("the start date is out of range");
            s.Pace = (CalendarPace)i.ReadByte();
            if (!Enum.IsDefined(typeof(CalendarPace), s.Pace)) throw new InvalidDataException("unknown pace");
            s.ConstructionSpeed = (ConstructionSpeed)i.ReadByte();
            if (!ConstructionSpeeds.IsValid(s.ConstructionSpeed)) throw new InvalidDataException("unknown construction speed");
            s.StartMoneyPercent = Percent(i.ReadUInt16(), Difficulty.MinStartMoney, Difficulty.MaxStartMoney);
            s.DemandPercent = Percent(i.ReadUInt16(), Difficulty.MinDemand, Difficulty.MaxDemand);
            s.UpkeepPercent = Percent(i.ReadUInt16(), Difficulty.MinUpkeep, Difficulty.MaxUpkeep);
            s.TrafficSides = Sides(i.ReadByte());
            s.ClimateChange = (has & Has.Climate) != 0;
            s.Challenges = (has & Has.Challenges) != 0;
            s.Career = (has & Has.Career) != 0 && s.Mode == GameMode.Sandbox;
            s.AllRegions = (has & Has.AllRegions) != 0;
            s.StarterArea = (has & Has.Starter) != 0;
            s.Disasters = (has & Has.Disasters) != 0 ? DisasterSetting.On : DisasterSetting.Off;
            if (s.Disasters == DisasterSetting.On) s.DisasterFrequency = InRange(i.ReadSingle(), 0.1f, 5f);
            if ((has & Has.Kinds) != 0) s.DisasterKinds = Names(i);
            if ((has & Has.Regions) != 0) s.ChosenRegions = Names(i);
            s.Modifiers = Names(i);
            if (s.Modifiers.Length > GoalModifiers.MaxModifiers) throw new InvalidDataException("too many modifiers");
            code.HasMap = (has & Has.Map) != 0;
            if (!code.HasMap)
            {
                if (s.Mode != GameMode.Scenario) throw new InvalidDataException("neither a map nor a scenario");
                return code;
            }

            code.Width = InRange(i.ReadSingle(), MinSide, MaxSide);
            code.Length = InRange(i.ReadSingle(), MinSide, MaxSide);
            code.CellSize = InRange(i.ReadSingle(), 1f, 64f);
            ProceduralSettings ground = ProceduralSettings.Default(s.Seed);
            ground.Shape = i.ReadByte();
            if (ground.Shape > ProceduralSettings.CurrentShape) return null; // before TryParse, which would make it the current one
            if (!MapLayoutSpec.TryParse(Text(i).Split(','), 0, ref ground, out string bad)) throw new InvalidDataException(bad);
            code.Ground = ground;
            code.Climate = Text(i);
            if ((has & Has.Hazards) == 0) return code;
            string hazards = Text(i);
            Disasters.PlaceHazards.HazardType kind = Disasters.PlaceHazards.Type(hazards);
            if (kind == null) return null; // a kind this game does not have: it would play the usual ones
            code.Hazards = Disasters.PlaceHazards.IsUsual(kind.Id) ? string.Empty : kind.Id;
            return code;
        }

        static bool Any(string[] names) => names != null && names.Length > 0;

        static int Percent(int percent, int min, int max) => Difficulty.Clamp(percent, min, max);

        static float InRange(float v, float min, float max) =>
            v >= min && v <= max ? v : throw new InvalidDataException("a number is out of range");

        /// <summary>One bit for each way, set for the left.</summary>
        static byte Bits(in TrafficSides s)
        {
            int Bit(TrafficSide side, int k) => side == TrafficSide.Left ? 1 << k : 0;
            return (byte)(Bit(s.Road, 0) | Bit(s.HeavyRail, 1) | Bit(s.LightRail, 2) | Bit(s.Tram, 3) | Bit(s.Metro, 4));
        }

        static TrafficSides Sides(int bits)
        {
            TrafficSide Bit(int k) => (bits >> k & 1) != 0 ? TrafficSide.Left : TrafficSide.Right;
            return new TrafficSides { Road = Bit(0), HeavyRail = Bit(1), LightRail = Bit(2), Tram = Bit(3), Metro = Bit(4) };
        }

        static void Names(BinaryWriter o, string[] names)
        {
            int n = Math.Min(MaxNames - 1, names.Length);
            o.Write((byte)n);
            for (int k = 0; k < n; k++) Text(o, names[k]);
        }

        static string[] Names(BinaryReader i)
        {
            var names = new string[i.ReadByte()];
            for (int k = 0; k < names.Length; k++) names[k] = Text(i);
            return names;
        }

        /// <summary>A text with its length in bytes before it, checked before anything is read.</summary>
        static void Text(BinaryWriter o, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            if (bytes.Length > MaxText) throw new ArgumentException("a text is too long for a challenge code");
            o.Write((byte)bytes.Length);
            o.Write(bytes);
        }

        static string Text(BinaryReader i)
        {
            int n = i.ReadByte();
            byte[] bytes = i.ReadBytes(n);
            if (bytes.Length < n) throw new EndOfStreamException();
            string text = Encoding.UTF8.GetString(bytes);
            foreach (char c in text)
            {
                if (char.IsControl(c)) throw new InvalidDataException("a control character");
            }

            return text;
        }

        // ---------- Base 32 and the checksum ----------

        static string Encode(byte[] bytes)
        {
            var b = new StringBuilder(bytes.Length * 8 / 5 + 1);
            int held = 0, bits = 0;
            foreach (byte x in bytes)
            {
                held = held << 8 | x;
                bits += 8;
                while (bits >= 5)
                {
                    b.Append(Letters[held >> (bits - 5) & 31]);
                    bits -= 5;
                }

                held &= (1 << bits) - 1;
            }

            if (bits > 0) b.Append(Letters[held << (5 - bits) & 31]);
            return b.ToString();
        }

        /// <summary>The bytes of a code, or null when it has no prefix or a letter no code has.</summary>
        static byte[] Decode(string text)
        {
            var clean = new StringBuilder(text.Length);
            foreach (char raw in text)
            {
                if (char.IsWhiteSpace(raw) || raw == '-') continue;
                clean.Append(char.ToUpperInvariant(raw));
            }

            string head = Prefix.Substring(0, Prefix.Length - 1);
            if (clean.Length <= head.Length || clean.ToString(0, head.Length) != head) return null;
            var bytes = new MemoryStream(clean.Length * 5 / 8);
            int held = 0, bits = 0;
            for (int k = head.Length; k < clean.Length; k++)
            {
                char c = clean[k] == 'O' ? '0' : clean[k] == 'I' || clean[k] == 'L' ? '1' : clean[k];
                int v = Letters.IndexOf(c);
                if (v < 0) return null;
                held = held << 5 | v;
                bits += 5;
                if (bits < 8) continue;
                bits -= 8;
                bytes.WriteByte((byte)(held >> bits));
                held &= (1 << bits) - 1;
            }

            return bytes.ToArray();
        }

        static uint Crc(byte[] bytes, int count)
        {
            uint crc = 0xFFFFFFFFu;
            for (int k = 0; k < count; k++)
            {
                crc ^= bytes[k];
                for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320u : crc >> 1;
            }

            return ~crc;
        }

        /// <summary>A short mark of a list of "package version" lines, in any order: the same packages give the same mark.</summary>
        public static uint Fingerprint(System.Collections.Generic.IEnumerable<string> packages)
        {
            var sorted = new System.Collections.Generic.List<string>(packages ?? Array.Empty<string>());
            sorted.Sort(StringComparer.Ordinal);
            byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\n", sorted));
            return Crc(bytes, bytes.Length);
        }
    }
}
