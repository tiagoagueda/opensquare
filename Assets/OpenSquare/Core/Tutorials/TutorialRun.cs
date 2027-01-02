using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using OpenSquare.Core.Keys;

namespace OpenSquare.Core.Tutorials
{
    /// <summary>
    /// The statistics tutorials add to the rule statistics
    /// (<c>game.stat</c>) their conditions read. The counts are of what the
    /// player did since the tutorial started (restarting it sets them back to
    /// zero); the others are the city as it is now.
    /// <see cref="RoadsBuilt"/> also falls when a street is removed.
    /// </summary>
    public static class TutorialStats
    {
        /// <summary>The player's streets still standing: a road drawn or a roundabout is one, a grid one for each block side.</summary>
        public const string RoadsBuilt = "roads_built";

        /// <summary>Cells given a zone (removing zoning does not count).</summary>
        public const string ZoneCellsPainted = "zone_cells_painted";

        /// <summary>Cells given a zone for homes: the ruleset's residential and mixed groups.</summary>
        public const string HomeZoneCells = "home_zone_cells";

        /// <summary>Cells given a zone for jobs: the ruleset's commercial, industrial and mixed groups.</summary>
        public const string JobZoneCells = "job_zone_cells";

        /// <summary>Electricity facilities placed: grid connections, plants, transformers.</summary>
        public const string PowerFacilities = "power_facilities";

        /// <summary>Power lines and cables built, under roads too.</summary>
        public const string PowerLines = "power_lines";

        /// <summary>Water facilities placed: sources, reservoirs, pumps.</summary>
        public const string WaterFacilities = "water_facilities";

        /// <summary>Water mains built, under roads too.</summary>
        public const string WaterMains = "water_mains";

        /// <summary>Buildings with electricity now, at the last check of the networks.</summary>
        public const string PoweredBuildings = "powered_buildings";

        /// <summary>Buildings with drinking water now, at the last check of the networks.</summary>
        public const string WateredBuildings = "watered_buildings";

        /// <summary>Buildings with no electricity now (not connected, cut off or shed).</summary>
        public const string UnpoweredBuildings = "unpowered_buildings";

        /// <summary>Buildings with no drinking water now (not connected, dry or short).</summary>
        public const string DryBuildings = "dry_buildings";

        /// <summary>Grid connections and power plants standing in the city.</summary>
        public const string PowerSources = "power_sources";

        /// <summary>Electricity transformers standing in the city.</summary>
        public const string PowerTransformers = "power_transformers";

        /// <summary>Water connections and water sources standing in the city.</summary>
        public const string WaterSources = "water_sources";

        /// <summary>Streets with no power cable under them (<see cref="TutorialStreets"/>): bought, free or imported, not the map's own road.</summary>
        public const string StreetsWithoutPower = "streets_without_power";

        /// <summary>Streets with no water main under them, as <see cref="StreetsWithoutPower"/>.</summary>
        public const string StreetsWithoutWater = "streets_without_water";

        /// <summary>The counts kept by <see cref="TutorialRun.Count"/>.</summary>
        public static readonly IReadOnlyList<string> Counted = new[]
        {
            RoadsBuilt, ZoneCellsPainted, HomeZoneCells, JobZoneCells, PowerFacilities, PowerLines, WaterFacilities, WaterMains,
        };

        public static readonly IReadOnlyList<string> Names = new[]
        {
            RoadsBuilt, ZoneCellsPainted, HomeZoneCells, JobZoneCells, PowerFacilities, PowerLines, WaterFacilities, WaterMains, PoweredBuildings, WateredBuildings,
            UnpoweredBuildings, DryBuildings, PowerSources, PowerTransformers, WaterSources, StreetsWithoutPower, StreetsWithoutWater,
        };

        /// <summary>True when a zone of this ruleset group gives homes (residential, mixed).</summary>
        public static bool ZoneGivesHomes(string group) => group == "residential" || group == "mixed";

        /// <summary>True when a zone of this ruleset group gives jobs (commercial, industrial, mixed).</summary>
        public static bool ZoneGivesJobs(string group) => group == "commercial" || group == "industrial" || group == "mixed";
    }

    /// <summary>
    /// What a step's <c>highlight</c> entries match. An entry is a HUD id
    /// (a toolbar tool such as <c>road.straight</c>, a submenu option, a panel,
    /// or <c>overlays</c> and <c>speed</c> for those buttons); one ending in
    /// <c>*</c> matches every id it begins (<c>power.*</c>); <c>zone:group</c>
    /// matches the zoning tools of the ruleset's zones in that group
    /// (<c>zone:residential</c>), whatever the ruleset calls them.
    /// </summary>
    public static class TutorialHighlight
    {
        public const string ZoneToolPrefix = "zoning.zone.";
        public const string ZoneGroupPrefix = "zone:";

        /// <summary>
        /// True when <paramref name="pattern"/> matches the HUD id
        /// <paramref name="id"/>. <paramref name="zoneGroup"/> gives a zone
        /// id's group (null when unknown).
        /// </summary>
        public static bool Matches(string pattern, string id, Func<string, string> zoneGroup = null)
        {
            if (string.IsNullOrEmpty(pattern) || string.IsNullOrEmpty(id))
            {
                return false;
            }

            if (pattern == id)
            {
                return true;
            }

            if (pattern.EndsWith("*", StringComparison.Ordinal))
            {
                return id.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal);
            }

            if (pattern.StartsWith(ZoneGroupPrefix, StringComparison.Ordinal) && id.StartsWith(ZoneToolPrefix, StringComparison.Ordinal) && zoneGroup != null)
            {
                return zoneGroup(id.Substring(ZoneToolPrefix.Length)) == pattern.Substring(ZoneGroupPrefix.Length);
            }

            return false;
        }

        /// <summary>True when any of a step's highlight entries matches <paramref name="id"/>.</summary>
        public static bool Any(TutorialStep step, string id, Func<string, string> zoneGroup = null)
        {
            if (step == null)
            {
                return false;
            }

            foreach (string pattern in step.Highlight)
            {
                if (Matches(pattern, id, zoneGroup))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Whether a city is ready for a lesson (<see cref="Tutorial.Needs"/>):
    /// the first comparison that does not hold, for the reason shown on the
    /// greyed button. Unity-free.
    /// </summary>
    public static class TutorialNeeds
    {
        /// <summary>
        /// Null when <paramref name="tutorial"/> needs nothing or its needs
        /// hold; otherwise the comparison to word (of the first alternative
        /// when there are several). A statistic nothing measures fails.
        /// </summary>
        public static Achievements.Comparison? Unmet(Tutorial tutorial, Func<string, double?> read)
        {
            Achievements.AchievementCondition needs = tutorial?.Needs;
            if (needs == null || needs.Holds(name => read?.Invoke(name)))
            {
                return null;
            }

            foreach (Achievements.Comparison c in needs.AnyOf[0])
            {
                if (!(read?.Invoke(c.Stat) is double v) || !c.Holds(v))
                {
                    return c;
                }
            }

            return needs.AnyOf[0][0];
        }
    }

    /// <summary>
    /// The <c>{key:id}</c> placeholder in a step's title, text and hint: it
    /// prints the key the player has for that action of the key map
    /// (<see cref="KeyMap"/>). Filled in after translating. Unity-free.
    /// </summary>
    public static class TutorialText
    {
        const string Opening = "{key:";

        static readonly Regex s_Key = new Regex(@"\{key:([^{}]*)\}", RegexOptions.CultureInvariant);

        /// <summary>What is wrong with a text's placeholders, or null.</summary>
        public static string Problem(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            foreach (Match m in s_Key.Matches(text))
            {
                if (KeyMap.Find(m.Groups[1].Value) == null)
                {
                    return $"{m.Value} names no action of the key map, such as {{key:road.straight}}";
                }
            }

            return s_Key.Replace(text, string.Empty).Contains(Opening) ? "a {key:...} is not closed" : null;
        }

        /// <summary>
        /// <paramref name="text"/> with each known <c>{key:id}</c> replaced by
        /// <paramref name="keyName"/> of the id (null: the key in force as
        /// <see cref="KeyChord.Display"/> writes it). An unknown one (a
        /// translation's slip) is left as written.
        /// </summary>
        public static string Expand(string text, Func<string, string> keyName = null)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(Opening, StringComparison.Ordinal) < 0)
            {
                return text;
            }

            return s_Key.Replace(text, m =>
            {
                string id = m.Groups[1].Value;
                if (KeyMap.Find(id) == null)
                {
                    return m.Value;
                }

                return keyName != null ? keyName(id) : KeyBindings.Current.ChordOf(id).Display();
            });
        }
    }

    /// <summary>
    /// Whether the player may do what a lesson asks (#1998): its tools are not
    /// locked, and the player's offices may give its commands. Unity-free; the
    /// interface says what the tools and commands need.
    /// </summary>
    public static class TutorialAccess
    {
        /// <summary>
        /// The locked feature that stops <paramref name="tutorial"/>, or null.
        /// A step is stopped when its <c>tool</c> is locked, or, with no
        /// <c>tool</c>, when every tool it lights is. <paramref name="featureOf"/>
        /// gives a HUD id's feature: null when the id is no tool, empty when
        /// the tool is never locked.
        /// </summary>
        public static string LockedFeature(Tutorial tutorial, Func<string, string> featureOf, Func<string, bool> unlocked)
        {
            if (tutorial == null || featureOf == null || unlocked == null)
            {
                return null;
            }

            foreach (TutorialStep step in tutorial.Steps)
            {
                IEnumerable<string> ids = step.Tool != null ? new[] { step.Tool } : step.Highlight;
                string locked = null;
                bool open = false;
                foreach (string id in ids)
                {
                    string feature = featureOf(id);
                    if (feature == null)
                    {
                        continue;
                    }

                    if (feature.Length == 0 || unlocked(feature))
                    {
                        open = true;
                        break;
                    }

                    locked = locked ?? feature;
                }

                if (!open && locked != null)
                {
                    return locked;
                }
            }

            return null;
        }

        /// <summary>
        /// The first permission a step's <c>command</c> needs that the player
        /// does not have, or null. <paramref name="permissionOf"/> gives a
        /// command type's permission (null: none).
        /// </summary>
        public static string MissingPermission(Tutorial tutorial, Func<string, string> permissionOf, Func<string, bool> may)
        {
            if (tutorial == null || permissionOf == null || may == null)
            {
                return null;
            }

            foreach (TutorialStep step in tutorial.Steps)
            {
                string permission = step.Command != null ? permissionOf(step.Command) : null;
                if (permission != null && !may(permission))
                {
                    return permission;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// A street the player built in a tutorial, as points along it: four for
    /// each piece (an eighth, three, five and seven eighths), at most three
    /// pieces. It stands while a road is under any of them.
    /// </summary>
    public sealed class TutorialStreet
    {
        /// <summary>Most points kept of one street.</summary>
        public const int MaxPoints = 12;

        public IReadOnlyList<TutorialPoint> Points { get; }

        public TutorialStreet(IReadOnlyList<TutorialPoint> points)
        {
            if (points == null || points.Count <= MaxPoints)
            {
                Points = points != null ? new List<TutorialPoint>(points) : new List<TutorialPoint>();
                return;
            }

            // A long road keeps its first, middle and last pieces.
            var kept = new List<TutorialPoint>(MaxPoints);
            int pieces = points.Count / 4;
            foreach (int piece in new[] { 0, pieces / 2, pieces - 1 })
            {
                for (int i = 0; i < 4; i++) kept.Add(points[piece * 4 + i]);
            }

            Points = kept;
        }

        /// <summary>The middle and heading of its middle piece; false when it has too few points.</summary>
        public bool TryMiddle(out TutorialPoint middle, out float dirX, out float dirZ)
        {
            middle = default;
            dirX = dirZ = 0f;
            if (Points.Count < 2)
            {
                return false;
            }

            int first = Points.Count >= 4 ? Points.Count / 4 / 2 * 4 + 1 : 0;
            TutorialPoint a = Points[first], b = Points[first + 1];
            middle = new TutorialPoint((a.X + b.X) * 0.5f, (a.Z + b.Z) * 0.5f);
            dirX = b.X - a.X;
            dirZ = b.Z - a.Z;
            return true;
        }
    }

    /// <summary>
    /// Which applied commands a tutorial counts (issue #642, #643): only the
    /// local player's, so in a shared game another player's roads do not
    /// pass this player's step, and nor do the rules' or the AI's. A command
    /// that carries a <c>Reason</c> (a string property or field, the pattern
    /// most commands follow) was refused when it is set; a type without one
    /// counts as applied. Unity-free; the reflection is read once per type.
    /// </summary>
    public static class TutorialCommands
    {
        static readonly Dictionary<Type, Func<object, string>> s_Reasons = new Dictionary<Type, Func<object, string>>();

        /// <summary>The prefix of a command's count in <see cref="TutorialRun.CountOf"/>: <c>command:AddBusLineCommand</c>.</summary>
        public const string CountPrefix = "command:";

        /// <summary>True when a command <paramref name="issuer"/> gave counts for the player at this machine.</summary>
        public static bool Counts(int issuer, int localPlayer) => issuer == localPlayer;

        /// <summary>The count a step's <c>command</c> reads.</summary>
        public static string CountOf(string typeName) => CountPrefix + typeName;

        /// <summary>True when the applied command was refused: its <c>Reason</c> is set.</summary>
        public static bool Refused(object command)
        {
            if (command == null)
            {
                return true;
            }

            Type type = command.GetType();
            Func<object, string> reason;
            lock (s_Reasons)
            {
                if (!s_Reasons.TryGetValue(type, out reason))
                {
                    reason = ReasonOf(type);
                    s_Reasons[type] = reason;
                }
            }

            return reason != null && !string.IsNullOrEmpty(reason(command));
        }

        static Func<object, string> ReasonOf(Type type)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
            PropertyInfo property = type.GetProperty("Reason", flags);
            if (property != null && property.PropertyType == typeof(string) && property.GetIndexParameters().Length == 0 && property.CanRead)
            {
                return o => (string)property.GetValue(o);
            }

            FieldInfo field = type.GetField("Reason", flags);
            if (field != null && field.FieldType == typeof(string))
            {
                return o => (string)field.GetValue(o);
            }

            return null;
        }
    }

    /// <summary>
    /// How far the log of applied commands has been read (#1998). What is done
    /// while no tutorial runs is passed over, so Restart and Resume count only
    /// what comes after them. Unity-free.
    /// </summary>
    public sealed class TutorialLog
    {
        int m_Next;

        /// <summary>Starts from the end of the log: what was done before does not count.</summary>
        public void SkipTo(int end) => m_Next = end;

        /// <summary>
        /// The first entry to count of a log that keeps <paramref name="start"/>
        /// to <paramref name="end"/>; <paramref name="end"/> when there is none,
        /// when nothing runs, or when the log was cleared. All are read then.
        /// </summary>
        public int Take(int start, int end, bool running)
        {
            int from = running && m_Next <= end ? Math.Max(m_Next, start) : end;
            m_Next = end;
            return from;
        }
    }

    /// <summary>
    /// A tutorial being played: which step is showing, what the player has
    /// done since it started, and when a step is done. The UI feeds it the
    /// player's actions (<see cref="Count"/>, <see cref="ToolTurnedOn"/>,
    /// <see cref="PanelOpen"/>, <see cref="CommandApplied"/>) and calls
    /// <see cref="Check"/>; it never changes the simulation. Progress is
    /// reported to <see cref="Changed"/> for the player's profile.
    /// </summary>
    public sealed class TutorialRun
    {
        readonly Dictionary<string, long> m_Counts = new Dictionary<string, long>(StringComparer.Ordinal);
        bool m_ToolSeen;
        bool m_OpenSeen;
        bool m_SkipJudged;
        int m_SkipWaits;
        readonly List<TutorialStreet> m_Streets = new List<TutorialStreet>();

        /// <summary>Most streets followed; any beyond are counted and never taken off again.</summary>
        public const int MaxStreets = 256;

        /// <summary>Checks (two a second) a step waits for the figures of its <see cref="TutorialStep.SkipIf"/> before it is shown without them.</summary>
        public const int MaxSkipWaits = 6;

        public Tutorial Tutorial { get; }

        /// <summary>The step showing, 0 based; equals the number of steps once finished.</summary>
        public int StepIndex { get; private set; }

        /// <summary>True once every step is done (or skipped one by one).</summary>
        public bool Finished => StepIndex >= Tutorial.Steps.Count;

        /// <summary>True once the player ended the tutorial early.</summary>
        public bool Abandoned { get; private set; }

        /// <summary>True while it is being played, its card folded or not.</summary>
        public bool Running => !Finished && !Abandoned;

        /// <summary>
        /// True while the player has put the card aside (#1998). What the
        /// player does still counts, but no step is passed or left out until
        /// the card is back, so nothing it says is missed.
        /// </summary>
        public bool Folded { get; private set; }

        /// <summary>True once the player closed the card that says it is finished.</summary>
        public bool Dismissed { get; private set; }

        /// <summary>True while the card is up: a step, or the word that it is finished.</summary>
        public bool CardUp => (Running && !Folded) || (Finished && !Dismissed);

        /// <summary>True while it needs the HUD's corner, as the card or the button that brings it back; then the goals card steps aside.</summary>
        public bool HoldsCorner => Running || CardUp;

        /// <summary>True when it stopped or was put aside and can be taken up where it was.</summary>
        public bool CanResume => !Finished && (Abandoned || Folded);

        public TutorialStep Current => Running ? Tutorial.Steps[StepIndex] : null;

        /// <summary>
        /// True while it is not known whether the step is left out
        /// (<see cref="TutorialStep.SkipIf"/>): a figure it reads is not there
        /// yet, just after a load. The card says it is looking, rather than
        /// show a step that may vanish. At most <see cref="MaxSkipWaits"/> checks.
        /// </summary>
        public bool Deciding => Running && Current.SkipIf != null && !m_SkipJudged;

        /// <summary>Raised after the step changes, the card is put aside or comes back, and the tutorial finishes, restarts or is ended.</summary>
        public event Action<TutorialRun> Changed;

        public TutorialRun(Tutorial tutorial, int startStep = 0)
        {
            Tutorial = tutorial ?? throw new ArgumentNullException(nameof(tutorial));
            StepIndex = Math.Max(0, Math.Min(startStep, tutorial.Steps.Count));
        }

        /// <summary>How many of <paramref name="stat"/> the player has done since the tutorial started.</summary>
        public long CountOf(string stat) => m_Counts.TryGetValue(stat, out long n) ? n : 0;

        /// <summary>Adds to one of the counted statistics (<see cref="TutorialStats.Counted"/>).</summary>
        public void Count(string stat, long by = 1)
        {
            if (string.IsNullOrEmpty(stat) || by <= 0)
            {
                return;
            }

            m_Counts[stat] = CountOf(stat) + by;
        }

        /// <summary>The streets followed, oldest first.</summary>
        public IReadOnlyList<TutorialStreet> Streets => m_Streets;

        /// <summary>The newest street still standing, for <c>last-road</c> and <c>zone-here</c>; null when none is.</summary>
        public TutorialStreet LastStreet => m_Streets.Count > 0 ? m_Streets[m_Streets.Count - 1] : null;

        /// <summary>
        /// Counts a street the player built (<see cref="TutorialStats.RoadsBuilt"/>)
        /// and follows it; a path, a track or a motorway
        /// (<see cref="TutorialStreets.IsStreet(Roads.Lanes.CrossSection)"/>) does not count.
        /// </summary>
        public void StreetBuilt(IReadOnlyList<TutorialPoint> points, Roads.Lanes.CrossSection section = null)
        {
            if (!TutorialStreets.IsStreet(section))
            {
                return;
            }

            Count(TutorialStats.RoadsBuilt);
            if (points != null && points.Count > 0 && m_Streets.Count < MaxStreets)
            {
                m_Streets.Add(new TutorialStreet(points));
            }
        }

        /// <summary>
        /// Takes off the streets no longer there (undone or pulled down):
        /// <paramref name="roadAt"/> says whether a road runs under a point.
        /// </summary>
        public void DropRemovedStreets(Func<TutorialPoint, bool> roadAt)
        {
            if (roadAt == null)
            {
                return;
            }

            for (int i = m_Streets.Count - 1; i >= 0; i--)
            {
                bool stands = false;
                foreach (TutorialPoint p in m_Streets[i].Points)
                {
                    if (roadAt(p))
                    {
                        stands = true;
                        break;
                    }
                }

                if (!stands)
                {
                    m_Streets.RemoveAt(i);
                    long left = CountOf(TutorialStats.RoadsBuilt) - 1;
                    if (left > 0) m_Counts[TutorialStats.RoadsBuilt] = left;
                    else m_Counts.Remove(TutorialStats.RoadsBuilt);
                }
            }
        }

        /// <summary>Every count kept: the counted statistics and the commands applied (<see cref="TutorialCommands.CountOf"/>), for the save.</summary>
        public IReadOnlyDictionary<string, long> Counts => m_Counts;

        /// <summary>Tells the run a command of this type (its type name) was applied for the local player and not refused.</summary>
        public void CommandApplied(string typeName)
        {
            if (!string.IsNullOrEmpty(typeName))
            {
                Count(TutorialCommands.CountOf(typeName));
            }
        }

        /// <summary>Tells the run a panel (a HUD panel id, a tab's name) is open; a step waiting for it notes it.</summary>
        public void PanelOpen(string id)
        {
            if (Current?.Open != null && Current.Open == id)
            {
                m_OpenSeen = true;
            }
        }

        /// <summary>
        /// A step done with a command uses it up, so two "draw a line" steps
        /// need two lines and a player ahead passes both; one left out or
        /// skipped uses none.
        /// </summary>
        void UseCommand(TutorialStep step)
        {
            if (step.Command == null)
            {
                return;
            }

            string count = TutorialCommands.CountOf(step.Command);
            long left = CountOf(count) - 1;
            if (left > 0) m_Counts[count] = left;
            else m_Counts.Remove(count);
        }

        /// <summary>Tells the run a toolbar tool is on; a step waiting for that tool notes it.</summary>
        public void ToolTurnedOn(string toolId)
        {
            if (Current?.Tool != null && Current.Tool == toolId)
            {
                m_ToolSeen = true;
            }
        }

        /// <summary>
        /// A statistic as a step's condition reads it: the tutorial's counts,
        /// then <paramref name="read"/> (the city's statistics), null when
        /// nothing provides it.
        /// </summary>
        public double? Read(string name, Func<string, double?> read)
        {
            if (m_Counts.TryGetValue(name, out long n))
            {
                return n;
            }

            foreach (string counted in TutorialStats.Counted)
            {
                if (counted == name)
                {
                    return 0;
                }
            }

            return read?.Invoke(name);
        }

        /// <summary>True when the showing step's tool and condition (those it has) are met.</summary>
        public bool StepDone(Func<string, double?> read)
        {
            TutorialStep step = Current;
            if (step == null || step.Manual)
            {
                return false;
            }

            return (step.Tool == null || m_ToolSeen)
                   && (step.Open == null || m_OpenSeen)
                   && (step.Command == null || CountOf(TutorialCommands.CountOf(step.Command)) >= 1)
                   && (step.Condition == null || step.Condition.Holds(name => Read(name, read)));
        }

        /// <summary>
        /// Moves past every step that is done, so a player ahead of the
        /// tutorial is not held back, and leaves out a step whose
        /// <see cref="TutorialStep.SkipIf"/> holds as it begins. That is judged
        /// once, as soon as the figures it reads are known
        /// (<see cref="Deciding"/>). Returns how many steps were passed; none
        /// while the card is folded.
        /// </summary>
        public int Check(Func<string, double?> read)
        {
            int passed = 0;
            while (Running && !Folded)
            {
                if (!m_SkipJudged)
                {
                    bool? leaveOut = Current.SkipIf == null ? false : Current.SkipIf.Judge(name => Read(name, read));
                    if (leaveOut == true)
                    {
                        Advance();
                        passed++;
                        continue;
                    }

                    // A figure nothing ever gives must not hold the lesson up.
                    m_SkipJudged = leaveOut == false || ++m_SkipWaits >= MaxSkipWaits;
                }

                if (!StepDone(read))
                {
                    break;
                }

                UseCommand(Current);
                Advance();
                passed++;
            }

            if (passed > 0)
            {
                Changed?.Invoke(this);
            }

            return passed;
        }

        /// <summary>Next on a step the player reads and moves on from, or Skip on any other: on to the next step.</summary>
        public void Next()
        {
            if (!Running)
            {
                return;
            }

            Advance();
            Changed?.Invoke(this);
        }

        /// <summary>Back to the first step, the counts at zero.</summary>
        public void Restart()
        {
            StepIndex = 0;
            Abandoned = false;
            Folded = false;
            Dismissed = false;
            m_ToolSeen = false;
            m_OpenSeen = false;
            ForgetSkip();
            m_Counts.Clear();
            m_Streets.Clear();
            Changed?.Invoke(this);
        }

        /// <summary>
        /// The card's cross: a step folds to the button that brings it back,
        /// a finished tutorial's card goes for good. Never ends a tutorial.
        /// </summary>
        public void PutAside()
        {
            if (!CardUp)
            {
                return;
            }

            if (Finished) Dismissed = true;
            else Folded = true;
            Changed?.Invoke(this);
        }

        /// <summary>
        /// Takes a tutorial put aside or ended up again at its step (the
        /// folded card's button, the pause menu's Resume). One that was put
        /// aside keeps what the step has seen since.
        /// </summary>
        public void Resume()
        {
            if (!CanResume)
            {
                return;
            }

            if (Abandoned)
            {
                Abandoned = false;
                m_ToolSeen = false;
                m_OpenSeen = false;
                ForgetSkip();
            }

            Folded = false;
            Changed?.Invoke(this);
        }

        /// <summary>
        /// Puts back what a save kept (<see cref="TutorialSaveState"/>): the counts, and whether it had been ended or put aside.
        /// A step the player was already reading (<paramref name="judged"/>) is not left out now.
        /// </summary>
        internal void Restore(IEnumerable<KeyValuePair<string, long>> counts, bool ended, IEnumerable<TutorialStreet> streets = null, bool folded = false, bool judged = true)
        {
            m_SkipJudged = judged;
            m_Streets.Clear();
            if (streets != null) m_Streets.AddRange(streets);
            m_Counts.Clear();
            if (counts != null)
            {
                foreach (KeyValuePair<string, long> c in counts)
                {
                    if (!string.IsNullOrEmpty(c.Key) && c.Value > 0)
                    {
                        m_Counts[c.Key] = c.Value;
                    }
                }
            }

            Abandoned = ended && !Finished;
            Folded = folded && Running;
        }

        /// <summary>Ends the tutorial where it is.</summary>
        public void Abandon()
        {
            if (!Running)
            {
                return;
            }

            Abandoned = true;
            Folded = false;
            Changed?.Invoke(this);
        }

        void Advance()
        {
            StepIndex++;
            m_ToolSeen = false;
            m_OpenSeen = false;
            ForgetSkip();
        }

        void ForgetSkip()
        {
            m_SkipJudged = false;
            m_SkipWaits = 0;
        }
    }
}
