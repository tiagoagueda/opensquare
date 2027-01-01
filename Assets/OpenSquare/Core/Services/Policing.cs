using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// The numbers of the police (issue #285, docs/design/SERVICES.md "Police").
    /// Constants for now; a ruleset could set them.
    /// </summary>
    public static class PoliceRules
    {
        /// <summary>The service category whose buildings answer police calls (<c>services/police.lua</c>; the ruleset's <c>services.police</c> entry).</summary>
        public const string Category = "police";

        /// <summary>The service effect police buildings give: crime (#287, <c>Crime.SafetyEffect</c>) reads it.</summary>
        public const string SafetyEffect = "safety";

        /// <summary>The crime number layer (#287, <c>Crime.LayerName</c>): 0 to 100 per cell.</summary>
        public const string CrimeLayer = "crime";

        /// <summary>Crime index of a cell at its worst.</summary>
        public const float CrimeMax = 100f;

        /// <summary>The dispatcher's handler keys (<see cref="ServiceCall.Kind"/>).</summary>
        public const string IncidentKind = "police.incident";
        public const string PatrolKind = "police.patrol";

        /// <summary>A road crash with people hurt (issue #1867): the police secure the road. No crime, so nobody is arrested.</summary>
        public const string CrashKind = "police.crash";

        /// <summary>
        /// Calls for the police a game hour from a hectare at crime index 100.
        /// Crime (#287) records about 200 crimes a year per 1000 residents at
        /// 100; at some 100 residents a hectare and about three calls for each
        /// crime recorded that is 0.007 an hour.
        /// </summary>
        public const double CallsPerHectareHourAtMax = 0.007;

        /// <summary>At most this many incidents a game hour, whatever the crime (a city on fire does not flood the queue).</summary>
        public const int MaxIncidentsPerHour = 48;

        /// <summary>Game hours caught up at once (a pace change, a long tick): older ones are skipped.</summary>
        public const int MaxHoursCaughtUp = 4;

        /// <summary>Per cent of incidents that are serious (burglary, robbery) and violent (assault); the rest are minor.</summary>
        public const int SeriousPercent = 25, ViolentPercent = 5;

        /// <summary>An incident nobody answers within this many seconds of the movement clock is given up.</summary>
        public const int IncidentPatienceSeconds = 240;

        /// <summary>Seconds on site at an incident (movement clock); 0: the vehicles' own service time.</summary>
        public const int IncidentSeconds = 0;

        /// <summary>Seconds a patrol car stays at a hotspot before moving on (movement clock).</summary>
        public const int PatrolSeconds = 45;

        /// <summary>Seconds a planned patrol may wait for a car before it is dropped.</summary>
        public const int PatrolPatienceSeconds = 45;

        /// <summary>Patrols are planned this often, seconds of the movement clock.</summary>
        public const int PatrolRoundSeconds = 30;

        /// <summary>Patrols go at most this far from their station, metres (whatever its range).</summary>
        public const float MaxPatrolRadius = 2500f;

        /// <summary>Patrol targets are at least this far apart in one round, metres.</summary>
        public const float PatrolSpacing = 250f;

        /// <summary>Arrest chance when the car is there within <see cref="FastResponseSeconds"/>, and at <see cref="SlowResponseSeconds"/> or later, basis points.</summary>
        public const int FastArrestBp = 7000, SlowArrestBp = 1000;

        public const int FastResponseSeconds = 60, SlowResponseSeconds = 600;

        /// <summary>The police-presence layer: where patrols have been lately (0 to 100), for crime and the map.</summary>
        public const string PresenceLayer = "police-presence";

        public const float PresenceCellMetres = 64f;
        public const float PresenceRadius = 200f;

        /// <summary>Presence a patrol leaves at its stop, and an answered incident.</summary>
        public const float PatrolPresence = 60f, IncidentPresence = 30f;

        /// <summary>Share of presence kept each game day.</summary>
        public const float PresenceKeptPerDay = 0.5f;

        /// <summary>
        /// The chance an answered incident ends in an arrest, basis points:
        /// <see cref="FastArrestBp"/> within <see cref="FastResponseSeconds"/>,
        /// falling straight to <see cref="SlowArrestBp"/> at <see cref="SlowResponseSeconds"/>.
        /// </summary>
        public static int ArrestChanceBp(int responseSeconds)
        {
            if (responseSeconds <= FastResponseSeconds) return FastArrestBp;
            if (responseSeconds >= SlowResponseSeconds) return SlowArrestBp;
            return FastArrestBp - (int)((long)(FastArrestBp - SlowArrestBp) * (responseSeconds - FastResponseSeconds) / (SlowResponseSeconds - FastResponseSeconds));
        }

        /// <summary>
        /// What of its harm a serious or violent crime does (issue #1867), per cent: <see cref="FastHarmPercent"/> when the car is
        /// there within <see cref="FastResponseSeconds"/>, rising straight to all of it at <see cref="SlowResponseSeconds"/>, and when nobody comes.
        /// </summary>
        public static int HarmPercent(int responseSeconds)
        {
            if (responseSeconds <= FastResponseSeconds) return FastHarmPercent;
            if (responseSeconds >= SlowResponseSeconds) return 100;
            return FastHarmPercent + (100 - FastHarmPercent) * (responseSeconds - FastResponseSeconds) / (SlowResponseSeconds - FastResponseSeconds);
        }

        public const int FastHarmPercent = 30;

        /// <summary>How long the state's own police (issue #1867) take to a crime no car of the city comes to, seconds: they come from outside it.</summary>
        public const int StateResponseSeconds = 300;

        /// <summary>What a burglary or robbery takes from a household, and from a shop's takings, cents, before <see cref="HarmPercent"/> and the draw (half to one and a half times).</summary>
        public const long HouseholdLossCents = 400_00, FirmLossCents = 800_00;

        /// <summary>Per cent of serious crimes near a shop or a restaurant that are at its expense; the others, and those near none, at a household's.</summary>
        public const int FirmVictimPercent = 40;

        /// <summary>A crime's victim lives or trades within this many metres of it.</summary>
        public const float VictimMetres = 150f;

        /// <summary>The chance, in millionths, that one crime cell has an incident in a game hour.</summary>
        public static int IncidentChancePpm(float crime, float cellSize)
        {
            if (!(crime > 0f)) return 0;
            double hectares = (double)cellSize * cellSize / 10_000.0;
            double chance = Math.Min(1.0, Math.Min(CrimeMax, crime) / CrimeMax * CallsPerHectareHourAtMax * hectares);
            return (int)Math.Round(chance * 1_000_000);
        }

        /// <summary>Patrol cars a building keeps back for calls: half its fleet, rounded down.</summary>
        public static int Reserve(int fleet) => Math.Max(0, fleet) / 2;

        // SplitMix64: the same numbers on every machine.
        public static ulong Hash(ulong a, ulong b = 0, ulong c = 0, ulong d = 0)
        {
            ulong x = a ^ 0x5851F42D4C957F2DUL;
            x = Mix(x) ^ b;
            x = Mix(x) ^ c;
            x = Mix(x) ^ d;
            return Mix(x);
        }

        static ulong Mix(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }
    }

    /// <summary>How bad an incident is.</summary>
    public enum IncidentSeverity : byte
    {
        /// <summary>Theft, vandalism, a disturbance.</summary>
        Minor = 1,

        /// <summary>Burglary, robbery.</summary>
        Serious = 2,

        /// <summary>Assault.</summary>
        Violent = 3,
    }

    /// <summary>One crime: where, and how bad.</summary>
    public readonly struct CrimePlace
    {
        public readonly float X, Z;
        public readonly IncidentSeverity Severity;

        public CrimePlace(float x, float z, IncidentSeverity severity)
        {
            X = x;
            Z = z;
            Severity = severity;
        }
    }

    /// <summary>
    /// What a serious or violent crime does to its victim (issue #1867), waiting to be applied to the people and firms about
    /// (<see cref="PoliceDepartment.TakeHarms"/>): always one crime, whatever the call stood for.
    /// </summary>
    public readonly struct CrimeHarm
    {
        public readonly CrimePlace Place;

        /// <summary>Share of its harm it did (<see cref="PoliceRules.HarmPercent"/>).</summary>
        public readonly int Percent;

        /// <summary>The crime's own draw: who, and how much.</summary>
        public readonly ulong Draw;

        public CrimeHarm(CrimePlace place, int percent, ulong draw)
        {
            Place = place;
            Percent = percent;
            Draw = draw;
        }

        public bool Violent => Place.Severity == IncidentSeverity.Violent;

        /// <summary>Money a serious crime takes of a base loss: the draw's half to one and a half times, times the harm.</summary>
        public long Loss(long baseCents) => baseCents * (50 + (long)((Draw >> 16) % 101UL)) / 100 * Percent / 100;

        /// <summary>Whether a violent crime hurt its victim: as likely as its harm.</summary>
        public bool Hurts => Violent && (int)((Draw >> 24) % 100UL) < Percent;

        /// <summary>Whether a serious crime is at a shop's expense when one is near.</summary>
        public bool AtFirm => !Violent && (int)((Draw >> 32) % 100UL) < PoliceRules.FirmVictimPercent;
    }

    /// <summary>
    /// Who is near a crime (issue #1867): households or firms by number, added in a fixed order, one of those
    /// within <see cref="PoliceRules.VictimMetres"/> picked by the crime's draw.
    /// </summary>
    public sealed class VictimMap
    {
        readonly Dictionary<(int, int), List<(int id, float x, float z)>> m_Cells = new Dictionary<(int, int), List<(int, float, float)>>();
        readonly List<int> m_Near = new List<int>();

        static int Cell(float v) => (int)Math.Floor(v / PoliceRules.VictimMetres);

        public void Add(int id, float x, float z)
        {
            (int, int) key = (Cell(x), Cell(z));
            if (!m_Cells.TryGetValue(key, out List<(int, float, float)> list)) m_Cells[key] = list = new List<(int, float, float)>();
            list.Add((id, x, z));
        }

        /// <summary>One of those near, every one as likely; -1 when nobody is.</summary>
        public int Pick(float x, float z, ulong draw)
        {
            m_Near.Clear();
            int ci = Cell(x), cj = Cell(z);
            for (int j = cj - 1; j <= cj + 1; j++)
            {
                for (int i = ci - 1; i <= ci + 1; i++)
                {
                    if (!m_Cells.TryGetValue((i, j), out List<(int id, float x, float z)> list)) continue;
                    foreach ((int id, float hx, float hz) in list)
                    {
                        float dx = hx - x, dz = hz - z;
                        if (dx * dx + dz * dz <= PoliceRules.VictimMetres * PoliceRules.VictimMetres) m_Near.Add(id);
                    }
                }
            }

            return m_Near.Count == 0 ? -1 : m_Near[(int)(draw % (ulong)m_Near.Count)];
        }
    }

    /// <summary>A crime the police are called to (<see cref="PoliceDepartment.Report"/>).</summary>
    public struct PoliceIncident
    {
        /// <summary>Never reused.</summary>
        public long Id;
        public float X, Z;
        public IncidentSeverity Severity;

        /// <summary>The dispatcher job answering it.</summary>
        public long Job;

        /// <summary>Movement-clock tick it was reported.</summary>
        public ulong Tick;

        /// <summary>Incidents it stands for (issue #1862): one in this many is driven to at the calendar's pace; at least 1.</summary>
        public int Weight;

        /// <summary>Each of the crimes it stands for, <see cref="Weight"/> of them; null when they are all at its own place and as bad.</summary>
        internal CrimePlace[] Places;

        /// <summary>The <paramref name="k"/>-th crime it stands for.</summary>
        public CrimePlace PlaceOf(int k) => Places != null && (uint)k < (uint)Places.Length ? Places[k] : new CrimePlace(X, Z, Severity);
    }

    /// <summary>
    /// An arrest: an offender taken in at an incident (at an incident that stands for several, <see cref="Weight"/> of them). What the courts
    /// (issue #286) hear about through <see cref="PoliceDepartment.Arrested"/>.
    /// </summary>
    public readonly struct PoliceArrest
    {
        public readonly long Incident;
        public readonly float X, Z;
        public readonly IncidentSeverity Severity;

        /// <summary>The police building whose car made it.</summary>
        public readonly int Building;

        /// <summary>Movement-clock tick.</summary>
        public readonly ulong Tick;

        /// <summary>Offenders taken in, at least 1.</summary>
        public readonly int Weight;

        public PoliceArrest(long incident, float x, float z, IncidentSeverity severity, int building, ulong tick, int weight = 1)
        {
            Weight = Math.Max(1, weight);
            Incident = incident;
            X = x;
            Z = z;
            Severity = severity;
            Building = building;
            Tick = tick;
        }
    }

    /// <summary>What the police have done since the game started (saved).</summary>
    public sealed class PoliceStats
    {
        public int Incidents;
        public int Answered;
        public int Arrests;

        /// <summary>Incidents nobody answered: no police at all, or no car free in time.</summary>
        public int Unanswered;

        /// <summary>Incidents no car of the city came to that the state's own police saw to (issue #1867).</summary>
        public int StateAnswered;
        public int Patrols;

        /// <summary>Road crashes the police came to (issue #1867); not among the incidents.</summary>
        public int Crashes;

        /// <summary>Victims of serious and violent crimes (issue #1867): robbed households and firms, and people hurt.</summary>
        public int Robbed, Hurt;

        /// <summary>What was taken from them, cents.</summary>
        public long LossCents;

        /// <summary>Movement-clock ticks from report to arrival, summed over <see cref="Answered"/>.</summary>
        public ulong ResponseTicks;

        /// <summary>Mean response, seconds, or 0.</summary>
        public double MeanResponseSeconds => Answered == 0 ? 0 : ResponseTicks / (double)Answered / SimConstants.TicksPerSecond;
    }

    /// <summary>
    /// The police (issue #285, docs/design/SERVICES.md "Police"): turns the
    /// crime layer (#287) into incidents, calls the nearest free patrol car
    /// to each as an emergency (<see cref="ServiceDispatcher"/>, #281), makes
    /// arrests when the car gets there in time (<see cref="Arrested"/>, for
    /// the courts, #286), and between calls sends spare cars to patrol the
    /// worst streets near their stations, leaving police presence behind
    /// (<see cref="PoliceRules.PresenceLayer"/>). The police buildings' standing
    /// effect on crime is their <c>safety</c> coverage, which crime reads
    /// itself. Pure and deterministic (fixed orders, hashed draws from the
    /// world seed); saved with <see cref="Write"/>.
    /// </summary>
    public sealed class PoliceDepartment
    {
        readonly SortedDictionary<long, PoliceIncident> m_Open = new SortedDictionary<long, PoliceIncident>();
        readonly IncidentHandler m_IncidentHandler;
        readonly PatrolHandler m_PatrolHandler;
        readonly CrashHandler m_CrashHandler;
        readonly List<CrimeHarm> m_Harms = new List<CrimeHarm>();
        long m_NextIncident = 1;

        /// <summary>Incidents drawn since the last one a car was called to: the next stands for them too.</summary>
        readonly List<CrimePlace> m_Held = new List<CrimePlace>();

        public PoliceDepartment()
        {
            m_IncidentHandler = new IncidentHandler(this);
            m_PatrolHandler = new PatrolHandler(this);
            m_CrashHandler = new CrashHandler(this);
        }

        public PoliceStats Stats { get; private set; } = new PoliceStats();

        /// <summary>Seed of the draws (the world's); set before the first <see cref="RollIncidents"/>.</summary>
        public uint Seed;

        /// <summary>The last game hour incidents were drawn for, or -1 before the first.</summary>
        public long LastHour { get; set; } = -1;

        /// <summary>Where patrols and answered incidents leave presence; null: nowhere (tests, no map).</summary>
        public NumberLayer Presence;

        /// <summary>Where arrests and missed calls are marked, for crime (<see cref="People.Crime.ArrestsLayer"/>, <see cref="People.Crime.MissedLayer"/>, issue #1867); null: nowhere.</summary>
        public NumberLayer ArrestsMade, MissedCalls;

        /// <summary>
        /// Whether the state runs the police here (issue #1867): a crime no car of the city comes to is then seen to by the
        /// state's own, later (<see cref="PoliceRules.StateResponseSeconds"/>), and is no missed call. Asked each time, as a load restores the rules after the police; null: it does not.
        /// </summary>
        public Func<bool> StateOnDuty { get; set; }

        /// <summary>
        /// Raised for every incident with arrests (<see cref="PoliceArrest.Weight"/>), inside the dispatcher's update. The courts
        /// (#286) subscribe when their world is created (code, not state).
        /// </summary>
        public event Action<PoliceArrest> Arrested;

        /// <summary>Incidents reported and not yet over, by id.</summary>
        public IEnumerable<PoliceIncident> Open => m_Open.Values;

        public int OpenCount => m_Open.Count;

        /// <summary>Harms of serious crimes not yet applied (<see cref="TakeHarms"/>).</summary>
        public int HarmCount => m_Harms.Count;

        /// <summary>Registers the incident and patrol handlers on <paramref name="dispatcher"/>; again whenever a world starts.</summary>
        public void Attach(ServiceDispatcher dispatcher)
        {
            dispatcher.Handle(PoliceRules.IncidentKind, m_IncidentHandler);
            dispatcher.Handle(PoliceRules.PatrolKind, m_PatrolHandler);
            dispatcher.Handle(PoliceRules.CrashKind, m_CrashHandler);
        }

        /// <summary>
        /// Reports a crime: the police are called to it as an emergency.
        /// Crime (#287) or a mod may call it with incidents of its own;
        /// <see cref="RollIncidents"/> draws the ordinary ones. It may stand for
        /// <paramref name="weight"/> incidents, all with its response (issue #1862). Returns the incident's id.
        /// </summary>
        public long Report(ServiceDispatcher dispatcher, float x, float z, IncidentSeverity severity, ulong tick, int weight = 1) =>
            Report(dispatcher, x, z, severity, tick, weight, null);

        long Report(ServiceDispatcher dispatcher, float x, float z, IncidentSeverity severity, ulong tick, int weight, CrimePlace[] places)
        {
            var incident = new PoliceIncident { Id = m_NextIncident++, X = x, Z = z, Severity = severity, Tick = tick, Weight = Math.Max(1, Math.Min(MaxWeight, weight)), Places = places };
            Stats.Incidents += incident.Weight;
            m_Open[incident.Id] = incident;
            incident.Job = dispatcher.Call(new ServiceCall
            {
                Category = PoliceRules.Category,
                Kind = PoliceRules.IncidentKind,
                X = x,
                Z = z,
                Emergency = true,
                ServiceSeconds = PoliceRules.IncidentSeconds,
                Target = incident.Id,
                Amount = (int)severity,
                Weight = incident.Weight,
                ExpiresAfterTicks = (ulong)PoliceRules.IncidentPatienceSeconds * SimConstants.TicksPerSecond,
            }, tick);
            m_Open[incident.Id] = incident;
            return incident.Id;
        }

        /// <summary>
        /// Calls the police to a road crash with people hurt (issue #1867): blue lights, no crime and so no arrest.
        /// Crashes happen in the traffic itself, so each is one at every pace. Returns the job's id.
        /// </summary>
        public long ReportCrash(ServiceDispatcher dispatcher, float x, float z, ulong tick) => dispatcher.Call(new ServiceCall
        {
            Category = PoliceRules.Category,
            Kind = PoliceRules.CrashKind,
            X = x,
            Z = z,
            Emergency = true,
            ServiceSeconds = PoliceRules.IncidentSeconds,
            Amount = 1,
            ExpiresAfterTicks = (ulong)PoliceRules.IncidentPatienceSeconds * SimConstants.TicksPerSecond,
        }, tick);

        /// <summary>
        /// Draws the incidents of every game hour since the last, up to
        /// <paramref name="hour"/> (at most <see cref="PoliceRules.MaxHoursCaughtUp"/>),
        /// from the crime layer, and reports one in <paramref name="weight"/> of them,
        /// standing for those since the last (issue #1862). Without police
        /// <paramref name="cars"/> in the city nobody is called: each goes unanswered at once (issue #1867). The first call only sets
        /// the hour. Returns how many were reported.
        /// </summary>
        public int RollIncidents(ServiceDispatcher dispatcher, NumberLayer crime, long hour, ulong tick, int weight = 1, bool cars = true)
        {
            if (LastHour < 0 || hour < LastHour)
            {
                LastHour = hour;
                return 0;
            }

            long from = Math.Max(LastHour + 1, hour - PoliceRules.MaxHoursCaughtUp + 1);
            LastHour = hour;
            if (!cars)
            {
                // The last police building is gone: those waiting for a call to come are missed too.
                foreach (CrimePlace held in m_Held) Unheard(held);
                m_Held.Clear();
            }

            if (crime == null || crime.IsEmpty) return 0;
            int reported = 0;
            for (long h = from; h <= hour; h++)
            {
                foreach ((float x, float z, IncidentSeverity severity) in Draw(crime, Seed, h))
                {
                    var place = new CrimePlace(x, z, severity);
                    if (!cars)
                    {
                        Unheard(place);
                        continue;
                    }

                    m_Held.Add(place);
                    if (m_Held.Count < weight) continue;
                    Report(dispatcher, x, z, severity, tick, m_Held.Count, m_Held.Count > 1 ? m_Held.ToArray() : null);
                    m_Held.Clear();
                    reported++;
                }
            }

            return reported;
        }

        /// <summary>A crime in a city without police: counted, unanswered.</summary>
        void Unheard(CrimePlace place)
        {
            Stats.Incidents++;
            GiveUp(new PoliceIncident { Id = m_NextIncident++, X = place.X, Z = place.Z, Severity = place.Severity, Weight = 1 });
        }

        /// <summary>
        /// No car of the city came. Where the state runs the police its own see to it, later; anywhere else nobody does:
        /// counted, remembered around each crime for a while, and the harm done in full.
        /// </summary>
        void GiveUp(in PoliceIncident incident)
        {
            if (StateOnDuty != null && StateOnDuty())
            {
                Stats.StateAnswered += incident.Weight;
                Harm(incident, PoliceRules.HarmPercent(PoliceRules.StateResponseSeconds));
                return;
            }

            Stats.Unanswered += incident.Weight;
            if (incident.Places == null) People.Crime.Mark(MissedCalls, incident.X, incident.Z, People.Crime.MissedPoints, incident.Weight);
            else
            {
                foreach (CrimePlace p in incident.Places) People.Crime.Mark(MissedCalls, p.X, p.Z, People.Crime.MissedPoints);
            }

            Harm(incident, 100);
        }

        /// <summary>The victims of an incident that is over, one for each serious or violent crime it stands for.</summary>
        void Harm(in PoliceIncident incident, int percent)
        {
            for (int k = 0; k < incident.Weight; k++)
            {
                CrimePlace p = incident.PlaceOf(k);
                if (p.Severity < IncidentSeverity.Serious) continue;
                m_Harms.Add(new CrimeHarm(p, percent, PoliceRules.Hash(Seed, 0x71C71AUL, (ulong)incident.Id, (ulong)k)));
            }
        }

        /// <summary>The harms done since the last call, in order; each is given once, for <c>PoliceSystem</c> to apply.</summary>
        public List<CrimeHarm> TakeHarms()
        {
            var taken = new List<CrimeHarm>(m_Harms);
            m_Harms.Clear();
            return taken;
        }

        /// <summary>
        /// The incidents of one game hour: each crime cell has one with
        /// <see cref="PoliceRules.IncidentChancePpm"/>, drawn from the seed, the
        /// hour and the cell, in tile then cell order (Z then X).
        /// </summary>
        public static List<(float x, float z, IncidentSeverity severity)> Draw(NumberLayer crime, uint seed, long hour)
        {
            var list = new List<(float, float, IncidentSeverity)>();
            if (crime == null) return list;
            for (int tj = 0; tj < crime.TilesZ; tj++)
            {
                for (int ti = 0; ti < crime.TilesX; ti++)
                {
                    if (!crime.HasTile(ti, tj)) continue;
                    int i0 = ti << NumberLayer.TileShift, j0 = tj << NumberLayer.TileShift;
                    int i1 = Math.Min(crime.CellsX, i0 + NumberLayer.TileSize), j1 = Math.Min(crime.CellsZ, j0 + NumberLayer.TileSize);
                    for (int j = j0; j < j1; j++)
                    {
                        for (int i = i0; i < i1; i++)
                        {
                            int ppm = PoliceRules.IncidentChancePpm(crime.Get(i, j), crime.CellSize);
                            if (ppm <= 0) continue;
                            ulong h = PoliceRules.Hash(seed, (ulong)hour, (ulong)(uint)i, (ulong)(uint)j);
                            if ((int)(h % 1_000_000UL) >= ppm) continue;
                            int kind = (int)((h >> 32) % 100UL);
                            IncidentSeverity severity = kind < PoliceRules.ViolentPercent ? IncidentSeverity.Violent
                                : kind < PoliceRules.ViolentPercent + PoliceRules.SeriousPercent ? IncidentSeverity.Serious
                                : IncidentSeverity.Minor;
                            // Somewhere in the cell, not always its centre.
                            float ox = ((h >> 8) & 0xFF) / 255f - 0.5f, oz = ((h >> 16) & 0xFF) / 255f - 0.5f;
                            list.Add((crime.CellX(i) + ox * crime.CellSize, crime.CellZ(j) + oz * crime.CellSize, severity));
                            if (list.Count >= PoliceRules.MaxIncidentsPerHour) return list;
                        }
                    }
                }
            }

            return list;
        }

        /// <summary>
        /// Sends spare patrol cars out: for each police building (by id) with
        /// more cars at home than its <see cref="PoliceRules.Reserve"/>, one
        /// patrol per spare car to the worst spot within its range (crime less
        /// presence, cells of the crime layer; spots of one round at least
        /// <see cref="PoliceRules.PatrolSpacing"/> apart), or, with no crime
        /// there, a point of its area drawn from the seed. No patrols while
        /// incidents wait for a car; one no road leads to (issue #1867) holds nobody back,
        /// and a spot like it is passed over while its call waits. Returns the patrols called.
        /// </summary>
        public int PlanPatrols(ServiceDispatcher dispatcher, IReadOnlyList<ServicePoint> buildings, NumberLayer crime, long round, ulong tick)
        {
            var chosen = new List<(float x, float z)>();
            foreach (ServiceJob j in dispatcher.Jobs)
            {
                if (j.Status != ServiceJobStatus.Waiting || j.Call.Category != PoliceRules.Category) continue;
                if (j.RetryTick == 0) return 0;
                chosen.Add((j.Call.X, j.Call.Z));
            }

            var sorted = new List<ServicePoint>(buildings ?? Array.Empty<ServicePoint>());
            sorted.Sort((a, b) => a.Id.CompareTo(b.Id));
            int called = 0;
            foreach (ServicePoint p in sorted)
            {
                ServiceType type = dispatcher.Registry.Find(p.TypeKey);
                if (type?.Vehicles == null || type.CategoryId != PoliceRules.Category) continue;
                if (type.Vehicles.Flies) continue; // helicopters answer emergencies only (issue #221)
                int fleet = dispatcher.Fleet(p.Id);
                int spare = dispatcher.Free(p.Id) - PoliceRules.Reserve(fleet);
                for (int k = 0; k < spare; k++)
                {
                    if (!PatrolTarget(p, type.RangeMetres, crime, chosen, round, k, out float x, out float z)) break;
                    chosen.Add((x, z));
                    dispatcher.Call(new ServiceCall
                    {
                        Category = PoliceRules.Category,
                        Kind = PoliceRules.PatrolKind,
                        X = x,
                        Z = z,
                        Emergency = false,
                        ServiceSeconds = PoliceRules.PatrolSeconds,
                        Target = p.Id,
                        ExpiresAfterTicks = (ulong)PoliceRules.PatrolPatienceSeconds * SimConstants.TicksPerSecond,
                    }, tick);
                    called++;
                }
            }

            return called;
        }

        bool PatrolTarget(in ServicePoint p, int range, NumberLayer crime, List<(float x, float z)> chosen, long round, int k, out float x, out float z)
        {
            x = z = 0f;
            float r = Math.Max(50f, Math.Min(range, PoliceRules.MaxPatrolRadius));
            if (crime != null && !crime.IsEmpty)
            {
                float best = 0f;
                bool found = false;
                crime.CellOf(p.X - r, p.Z - r, out int i0, out int j0);
                crime.CellOf(p.X + r, p.Z + r, out int i1, out int j1);
                for (int j = j0; j <= j1; j++)
                {
                    float cz = crime.CellZ(j), dz = cz - p.Z;
                    for (int i = i0; i <= i1; i++)
                    {
                        float c = crime.Get(i, j);
                        if (!(c > best)) continue;
                        float cx = crime.CellX(i), dx = cx - p.X;
                        if (dx * dx + dz * dz > r * r) continue;
                        float score = c * (1f - (Presence != null ? Math.Min(100f, Presence.Sample(cx, cz)) / 100f : 0f));
                        if (!(score > best) || Near(chosen, cx, cz)) continue;
                        best = score;
                        x = cx;
                        z = cz;
                        found = true;
                    }
                }

                if (found) return true;
            }

            // No crime about: a beat somewhere in its area.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                ulong h = PoliceRules.Hash(Seed, (ulong)round, (ulong)(uint)p.Id, (ulong)(k * 4 + attempt));
                double angle = (h & 0xFFFF) / 65536.0 * 2 * Math.PI;
                double dist = r * (0.25 + 0.75 * ((h >> 16) & 0xFFFF) / 65536.0);
                x = p.X + (float)(Math.Cos(angle) * dist);
                z = p.Z + (float)(Math.Sin(angle) * dist);
                if (!Near(chosen, x, z)) return true;
            }

            return false;
        }

        static bool Near(List<(float x, float z)> chosen, float x, float z)
        {
            float s2 = PoliceRules.PatrolSpacing * PoliceRules.PatrolSpacing;
            foreach ((float cx, float cz) in chosen)
            {
                float dx = cx - x, dz = cz - z;
                if (dx * dx + dz * dz < s2) return true;
            }

            return false;
        }

        /// <summary>
        /// Presence fades: call once a game day. At the faster paces patrols pass as often by the
        /// movement clock and less often by the calendar, each standing for several days' patrols:
        /// call it only every so many days then.
        /// </summary>
        public void FadePresence() => Presence?.Decay(PoliceRules.PresenceKeptPerDay);

        void LeavePresence(float x, float z, float points) =>
            Presence?.Splat(x, z, PoliceRules.PresenceRadius, points, NumberFalloff.Linear, NumberCombine.Max);

        sealed class IncidentHandler : ServiceJobHandler
        {
            readonly PoliceDepartment m_Police;

            public IncidentHandler(PoliceDepartment police) => m_Police = police;

            public override void Arrived(ServiceDispatcher dispatcher, ServiceJob job, ulong tick)
            {
                PoliceDepartment d = m_Police;
                int stands = job.Call.Stands;
                d.Stats.Answered += stands;
                ulong response = tick >= job.CalledTick ? tick - job.CalledTick : 0;
                d.Stats.ResponseTicks += response * (ulong)stands;
                d.LeavePresence(job.Call.X, job.Call.Z, PoliceRules.IncidentPresence);
                long id = job.Call.Target;
                if (!d.m_Open.TryGetValue(id, out PoliceIncident incident)) return;
                d.m_Open.Remove(id);
                int seconds = (int)Math.Min(int.MaxValue, response / SimConstants.TicksPerSecond);
                d.Harm(incident, PoliceRules.HarmPercent(seconds));
                ulong roll = PoliceRules.Hash(d.Seed, 0xA77E57UL, (ulong)id);
                // The chance of each times how many, rounded up or down by the draw: for one incident, yes or no.
                int arrests = (int)(((long)stands * PoliceRules.ArrestChanceBp(seconds) + 9_999 - (long)(roll % 10_000UL)) / 10_000);
                if (arrests <= 0) return;
                d.Stats.Arrests += arrests;
                // Each where its crime was: spread evenly over those the call stood for.
                int first = (int)(roll / 10_000UL % (ulong)stands);
                if (incident.Places == null) People.Crime.Mark(d.ArrestsMade, incident.X, incident.Z, People.Crime.ArrestPoints, arrests);
                else
                {
                    for (int k = 0; k < arrests; k++)
                    {
                        CrimePlace p = incident.PlaceOf((int)((first + (long)k * stands / arrests) % stands));
                        People.Crime.Mark(d.ArrestsMade, p.X, p.Z, People.Crime.ArrestPoints);
                    }
                }

                d.Arrested?.Invoke(new PoliceArrest(id, incident.X, incident.Z, incident.Severity, job.Building, tick, arrests));
            }

            public override void Failed(ServiceDispatcher dispatcher, ServiceJob job, ServiceJobEnd why, ulong tick)
            {
                if (!m_Police.m_Open.TryGetValue(job.Call.Target, out PoliceIncident incident)) return;
                m_Police.m_Open.Remove(job.Call.Target);
                m_Police.GiveUp(incident);
            }
        }

        sealed class CrashHandler : ServiceJobHandler
        {
            readonly PoliceDepartment m_Police;

            public CrashHandler(PoliceDepartment police) => m_Police = police;

            public override void Arrived(ServiceDispatcher dispatcher, ServiceJob job, ulong tick)
            {
                m_Police.Stats.Crashes++;
                m_Police.LeavePresence(job.Call.X, job.Call.Z, PoliceRules.IncidentPresence);
            }
        }

        sealed class PatrolHandler : ServiceJobHandler
        {
            readonly PoliceDepartment m_Police;

            public PatrolHandler(PoliceDepartment police) => m_Police = police;

            public override void Arrived(ServiceDispatcher dispatcher, ServiceJob job, ulong tick)
            {
                m_Police.Stats.Patrols++;
                m_Police.LeavePresence(job.Call.X, job.Call.Z, PoliceRules.PatrolPresence);
            }
        }

        // ---------------------------------------------------------------- saved games

        /// <summary>Format of <see cref="Write"/>; 1 is the first, 2 incidents that stand for several (issue #1862), each at its own place, and the harm of crimes (#1867).</summary>
        public const int SaveVersion = 2;

        /// <summary>Writes the counters, the totals, the hour and every open incident. Not the handlers, the seed or the layers (the presence layer is a saved number layer).</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_NextIncident);
            w.Write(LastHour);
            w.Write(Stats.Incidents);
            w.Write(Stats.Answered);
            w.Write(Stats.Arrests);
            w.Write(Stats.Unanswered);
            w.Write(Stats.Patrols);
            w.Write(Stats.ResponseTicks);
            w.Write(Stats.Crashes);
            w.Write(Stats.StateAnswered);
            w.Write(Stats.Robbed);
            w.Write(Stats.Hurt);
            w.Write(Stats.LossCents);
            WritePlaces(w, m_Held);
            w.Write(m_Harms.Count);
            foreach (CrimeHarm h in m_Harms)
            {
                WritePlace(w, h.Place);
                w.Write(h.Percent);
                w.Write(h.Draw);
            }

            w.Write(m_Open.Count);
            foreach (PoliceIncident i in m_Open.Values)
            {
                w.Write(i.Id);
                w.Write(i.X);
                w.Write(i.Z);
                w.Write((byte)i.Severity);
                w.Write(i.Job);
                w.Write(i.Tick);
                w.Write(i.Weight);
                WritePlaces(w, i.Places ?? Array.Empty<CrimePlace>());
            }
        }

        /// <summary>Most crimes one call may stand for: far more than at any pace.</summary>
        const int MaxWeight = 100_000;

        static void WritePlace(BinaryWriter w, CrimePlace p)
        {
            w.Write(p.X);
            w.Write(p.Z);
            w.Write((byte)p.Severity);
        }

        static CrimePlace ReadPlace(BinaryReader r)
        {
            float x = r.ReadSingle(), z = r.ReadSingle();
            return new CrimePlace(x, z, (IncidentSeverity)r.ReadByte());
        }

        static void WritePlaces(BinaryWriter w, IReadOnlyCollection<CrimePlace> places)
        {
            w.Write(places.Count);
            foreach (CrimePlace p in places) WritePlace(w, p);
        }

        static void ReadPlaces(BinaryReader r, List<CrimePlace> into)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > MaxWeight) throw new InvalidDataException("police: bad crime count");
            for (int k = 0; k < n; k++) into.Add(ReadPlace(r));
        }

        public void Read(BinaryReader r, int version = SaveVersion)
        {
            Clear();
            m_NextIncident = r.ReadInt64();
            LastHour = r.ReadInt64();
            Stats = new PoliceStats
            {
                Incidents = r.ReadInt32(),
                Answered = r.ReadInt32(),
                Arrests = r.ReadInt32(),
                Unanswered = r.ReadInt32(),
                Patrols = r.ReadInt32(),
                ResponseTicks = r.ReadUInt64(),
            };
            if (version >= 2)
            {
                Stats.Crashes = r.ReadInt32();
                Stats.StateAnswered = r.ReadInt32();
                Stats.Robbed = r.ReadInt32();
                Stats.Hurt = r.ReadInt32();
                Stats.LossCents = r.ReadInt64();
                ReadPlaces(r, m_Held);
                int harms = r.ReadInt32();
                for (int k = 0; k < harms; k++)
                {
                    CrimePlace p = ReadPlace(r);
                    int percent = Math.Max(0, Math.Min(100, r.ReadInt32()));
                    m_Harms.Add(new CrimeHarm(p, percent, r.ReadUInt64()));
                }
            }

            int open = r.ReadInt32();
            for (int k = 0; k < open; k++)
            {
                var i = new PoliceIncident
                {
                    Id = r.ReadInt64(),
                    X = r.ReadSingle(),
                    Z = r.ReadSingle(),
                    Severity = (IncidentSeverity)r.ReadByte(),
                    Job = r.ReadInt64(),
                    Tick = r.ReadUInt64(),
                    Weight = version >= 2 ? r.ReadInt32() : 1,
                };
                if (i.Weight < 1 || i.Weight > MaxWeight) throw new InvalidDataException("police: bad incident weight");
                if (version >= 2)
                {
                    var places = new List<CrimePlace>();
                    ReadPlaces(r, places);
                    if (places.Count > 0 && places.Count != i.Weight) throw new InvalidDataException("police: an incident's crimes are not as many as it stands for");
                    if (places.Count > 0) i.Places = places.ToArray();
                }

                m_Open[i.Id] = i;
            }
        }

        /// <summary>No incidents, the counters from the start. Keeps the handlers, the subscribers and the seed.</summary>
        public void Clear()
        {
            m_Open.Clear();
            m_NextIncident = 1;
            m_Held.Clear();
            m_Harms.Clear();
            LastHour = -1;
            Stats = new PoliceStats();
        }

        /// <summary>
        /// Drops open incidents whose dispatcher job is gone (a save whose
        /// dispatcher section was missing), counting them unanswered.
        /// </summary>
        public void Reconcile(ServiceDispatcher dispatcher)
        {
            var gone = new List<long>();
            foreach (PoliceIncident i in m_Open.Values)
            {
                if (dispatcher.Job(i.Job) == null) gone.Add(i.Id);
            }

            foreach (long id in gone)
            {
                Stats.Unanswered += m_Open[id].Weight;
                m_Open.Remove(id);
            }
        }
    }
}
