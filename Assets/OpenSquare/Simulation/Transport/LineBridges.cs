using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A span of a bridge that carries a funicular or a monorail (#1765), on the line's entity and saved with it
    /// (<see cref="LineBridges.Write"/>). Metres along the line on the ground plane.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LineBridgeSpan : IBufferElementData
    {
        public float From, To;
        public BridgeType Type;
        public BridgeForm Form;
        public BridgePierForm Pier;

        /// <summary>An arch over the deck.</summary>
        public bool Above;

        /// <summary>Not a bridge under the line but the longer steel beam a monorail runs on there.</summary>
        public bool TrackBeam;

        /// <summary>Half the width of its deck, metres.</summary>
        public float HalfWidth;

        public readonly BridgeSpan Span => new BridgeSpan(From, To, Type, Above, Form, Pier);
    }

    /// <summary>What a line's bridges cost, and the day they were built (<see cref="GameCalendar.DayNumber"/>).</summary>
    public struct LineBridgeState : IComponentData
    {
        public long CostCents;
        public long BuiltDay;
    }

    /// <summary>
    /// The bridges of funiculars and monorails (#1765): planned with the roads' designer (<see cref="LineBridgePlanner"/>),
    /// kept on the line's entity, paid and kept up with the line. Main thread only.
    /// </summary>
    public static class LineBridges
    {
        /// <summary>Changes whenever a line with bridges is built, taken up or loaded.</summary>
        public static uint Version { get; private set; }

        static readonly BridgeSpan[] s_None = Array.Empty<BridgeSpan>();

        static LineBridges() => UndergroundIndex.Register("58 line bridges", AddVolumes, UndergroundKind.Foundation);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => UndergroundIndex.Register("58 line bridges", AddVolumes, UndergroundKind.Foundation);

        public static void Touch() => Version++;

        /// <summary>The year a design must be known in: the game's, or 0 in the scenario editor, where anything can be built.</summary>
        static int Year(EntityManager em, bool editor) => editor ? 0 : Utilities.UtilityEditor.GameYear(em) ?? 0;

        // ---------------------------------------------------------------- planning

        /// <summary>
        /// The bridges of a funicular on its own formation, at the rails' own heights (<paramref name="heightAt"/>, by metres on
        /// the ground plane); its passing loop makes a bridge there two tracks wide. Null without a map.
        /// </summary>
        public static LineBridgePlan Plan(EntityManager em, FunicularType type, FunicularTrack track, Func<float, float> heightAt, LineTunnelPlan tunnels, in BridgeAsk ask, bool editor)
        {
            if (!MapSession.HasMap || type.Street || track.HorizontalM <= 0f) return null;
            BridgePath path = PathOf(track, heightAt);
            bool[] inTunnel = null;
            if (tunnels != null && tunnels.Pieces.Count > 0)
            {
                inTunnel = new bool[path.Points.Length];
                for (int k = 0; k < inTunnel.Length; k++) inTunnel[k] = tunnels.Holds(path.Along[k]);
            }

            float width = Funiculars.BridgeWidth(type), wide = width + Funiculars.LoopSpacing(type), middle = track.HorizontalM * 0.5f;
            // The loop as it lies on the ground plane: half its length to each side of the middle of the track.
            float reach = Funiculars.LoopLength(type) * 0.5f;
            return LineBridgePlanner.OnGrade(path.Stations(MapSession.Current), RoadNetworkEditor.UnderLine(em, path, wide * 0.5f, inTunnel), width, wide, middle - reach, middle + reach,
                ask.Wish(BridgeLoads.Funicular, Year(em, editor)));
        }

        /// <summary>The rails of a funicular as a path with a point at most every 5 m, every corner among them.</summary>
        public static BridgePath PathOf(FunicularTrack track, Func<float, float> heightAt)
        {
            var points = new List<float3>();
            void Add(float s)
            {
                track.At(s, out float x, out float z);
                points.Add(new float3(x, heightAt(s), z));
            }

            var at = new List<float>(track.S);
            at.AddRange(track.GradeS);
            at.Sort();
            float before = 0f;
            Add(0f);
            foreach (float s in at)
            {
                if (s - before < 0.05f) continue;
                int pieces = math.max(1, (int)math.ceil((s - before) / Step));
                for (int k = 1; k <= pieces; k++) Add(before + (s - before) * k / pieces);
                before = s;
            }

            return new BridgePath(points.ToArray());
        }

        /// <summary>How far apart the points of a line are looked at, metres.</summary>
        const float Step = 5f;

        /// <summary>A monorail's running surface as a path.</summary>
        public static BridgePath PathOf(IReadOnlyList<MonorailSupport> supports)
        {
            List<System.Numerics.Vector3> route = MonorailTunnels.Route(supports, Step);
            var points = new float3[route.Count];
            for (int i = 0; i < points.Length; i++) points[i] = new float3(route[i].X, route[i].Y, route[i].Z);
            return new BridgePath(points);
        }

        /// <summary>A running surface <paramref name="under"/> metres lower: the deck its beams lie on.</summary>
        public static BridgePath Lower(BridgePath path, float under)
        {
            var points = (float3[])path.Points.Clone();
            for (int i = 0; i < points.Length; i++) points[i].y -= under;
            return new BridgePath(points);
        }

        /// <summary>A monorail laid out again with its piers out of what it may not stand in, and its bridges (<see cref="MonorailBridges.Span"/>).</summary>
        public static MonorailLayout Span(EntityManager em, MonorailType type, MonorailLayout first, Func<IReadOnlyList<LineGap>, MonorailLayout> lay, in BridgeAsk ask, bool editor)
        {
            if (!MapSession.HasMap || !first.Ok) return first;
            List<List<(double X, double Y, double Z)>> decks = MonorailDecks.All(em);
            IReadOnlyList<BridgeStation> Survey(MonorailLayout layout)
            {
                BridgeStation[] stations = PathOf(layout.Supports).Stations(MapSession.Current);
                for (int i = 0; i < stations.Length && decks.Count > 0; i++)
                {
                    // On a landmark's deck its own bridge carries the beams (#592).
                    if (MonorailDecks.OnDeck(decks, stations[i].X, stations[i].Deck, stations[i].Z)) stations[i].Water = float.NaN;
                }

                return stations;
            }

            return MonorailBridges.Span(type, first, lay, Survey, RoadNetworkEditor.TracksCrossed(em, PathOf(first.Supports), MonorailBridges.DeckWidth(type) * 0.5f),
                RoadNetworkEditor.UnderBeams(em, PathOf(first.Supports), MonorailBridges.DeckWidth(type) * 0.5f), ask, Year(em, editor));
        }

        // TRANSLATORS: why a monorail or funicular cannot be built; shown by the cursor in its tool
        public static readonly string LineMeetsBridge = Translations.Mark("The bridge of another monorail or funicular is in the way: pass clear over or under it.");

        /// <summary>Why the piers of a line's bridges cannot stand where they are planned for the roads and railways there (English, marked for translation), or null.</summary>
        public static string PierRefusal(EntityManager em, BridgePath deck, LineBridgePlan bridges) =>
            bridges == null || bridges.Pieces.Count == 0 ? null : OtherLines.RoadRefusal(em, OtherLines.PiersOf(deck, bridges));

        /// <summary>Why a new line cannot run past the bridges of the others (English, marked for translation), or null: it needs room over or under their decks, and none of their piers in its way.</summary>
        public static string LineRefusal(EntityManager em, List<OtherLinePart> parts)
        {
            if (parts.Count == 0 || Lines(em).Count == 0) return null;
            var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (OtherLinePart p in parts)
            {
                box = new float4(math.min(box.x, math.min(p.A.x, p.B.x) - p.Half), math.min(box.y, math.min(p.A.z, p.B.z) - p.Half),
                    math.max(box.z, math.max(p.A.x, p.B.x) + p.Half), math.max(box.w, math.max(p.A.z, p.B.z) + p.Half));
            }

            List<OtherLinePart> theirs = OtherLines.Near(em, box);
            theirs.RemoveAll(t => !t.OnBridge);
            List<OtherLineSolid> piers = OtherLines.SolidsNear(em, box);
            piers.RemoveAll(s => s.Kind != OtherLineKind.BridgePier);
            foreach (OtherLinePart p in parts)
            {
                foreach (OtherLinePart t in theirs)
                {
                    if (p.Low < t.Top && t.Low < p.Top && FunicularLines.SegmentsCross(p.A.xz, p.B.xz, t.A.xz, t.B.xz, p.Half + t.Half)) return LineMeetsBridge;
                }

                foreach (OtherLineSolid s in piers)
                {
                    if (p.Low >= s.Top) continue;
                    float2 along = s.Foot.Forward * s.Foot.HalfSize.y;
                    if (FunicularLines.SegmentsCross(p.A.xz, p.B.xz, s.Foot.Centre - along, s.Foot.Centre + along, p.Half + s.Foot.HalfSize.x)) return OtherLines.LineMeetsPier;
                }
            }

            return null;
        }

        /// <summary>Why its bridges may not stand under the height limits (#573): their decks, towers and arches; null where they may.</summary>
        public static string HeightRefusal(BridgePath deck, LineBridgePlan bridges)
        {
            foreach (LineBridgePiece p in bridges.Pieces)
            {
                if (p.TrackBeam) continue;
                var line = new List<(float x, float z, float top)>();
                for (int k = 0; k < p.Spans.Count; k++)
                {
                    BridgeSpan s = p.Spans[k];
                    int steps = math.max(1, (int)math.ceil(s.Length / Step));
                    for (int i = 0; i <= steps; i++)
                    {
                        float along = s.Length * i / steps;
                        float3 at = deck.PositionAt(s.From + along);
                        line.Add((at.x, at.z, at.y + BridgeTowers.SuperstructureAt(BridgeRules.Current, p.Spans, k, along)));
                    }
                }

                if (OverheadStructures.LineHeightRefusal(line, p.HalfWidth) is string limit) return limit;
            }

            return null;
        }

        // ---------------------------------------------------------------- the line's entity

        /// <summary>Puts a plan's bridges on a line just built.</summary>
        public static void Build(EntityManager em, Entity line, LineBridgePlan plan, bool editor)
        {
            if (plan == null || plan.Pieces.Count == 0) return;
            DynamicBuffer<LineBridgeSpan> spans = em.AddBuffer<LineBridgeSpan>(line);
            foreach (LineBridgeSpan s in Of(plan)) spans.Add(s);
            em.AddComponentData(line, new LineBridgeState { CostCents = editor ? 0 : plan.CostCents, BuiltDay = Today(em) });
            Touch();
        }

        static long Today(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.IsEmpty ? 0 : GameCalendar.DayNumber(q.GetSingleton<SimClock>().CalendarMs);
        }

        public static bool Has(EntityManager em, Entity line) => em.HasBuffer<LineBridgeSpan>(line) && em.GetBuffer<LineBridgeSpan>(line, true).Length > 0;

        /// <summary>A line's spans, in order along it; none for a line without bridges.</summary>
        public static List<LineBridgeSpan> Of(EntityManager em, Entity line)
        {
            var list = new List<LineBridgeSpan>();
            if (!em.HasBuffer<LineBridgeSpan>(line)) return list;
            foreach (LineBridgeSpan s in em.GetBuffer<LineBridgeSpan>(line, true)) list.Add(s);
            return list;
        }

        /// <summary>A plan's spans, in order along the line; none without a plan.</summary>
        public static List<LineBridgeSpan> Of(LineBridgePlan plan)
        {
            var list = new List<LineBridgeSpan>();
            if (plan == null) return list;
            foreach (LineBridgePiece p in plan.Pieces)
            {
                foreach (BridgeSpan s in p.Spans)
                {
                    list.Add(new LineBridgeSpan { From = s.From, To = s.To, Type = s.Type, Form = s.Form, Pier = s.Pier, Above = s.Above, TrackBeam = p.TrackBeam, HalfWidth = p.HalfWidth });
                }
            }

            return list;
        }

        /// <summary>The bridges under a line in runs of spans that touch and are as wide, those that are only a longer beam left out.</summary>
        public static List<(float halfWidth, List<BridgeSpan> spans)> Decks(List<LineBridgeSpan> all)
        {
            var runs = new List<(float halfWidth, List<BridgeSpan> spans)>();
            foreach (LineBridgeSpan s in all)
            {
                if (s.TrackBeam) continue;
                List<BridgeSpan> last = runs.Count > 0 ? runs[runs.Count - 1].spans : null;
                if (last == null || math.abs(last[last.Count - 1].To - s.From) > 0.05f || math.abs(runs[runs.Count - 1].halfWidth - s.HalfWidth) > 0.01f)
                {
                    runs.Add((s.HalfWidth, last = new List<BridgeSpan>()));
                }

                last.Add(s.Span);
            }

            return runs;
        }

        /// <summary>
        /// How deep what carries a line reaches <paramref name="under"/> its running surface <paramref name="along"/> metres
        /// along it, and how high <paramref name="over"/> it, metres, where one of its bridges does; false elsewhere.
        /// <paramref name="beam"/> is the depth of the beam that lies on the bridge.
        /// </summary>
        public static bool RoomAt(List<LineBridgeSpan> spans, float along, float beam, out float under, out float over)
        {
            BridgeRules rules = BridgeRules.Current;
            under = over = 0f;
            for (int i = 0; i < spans.Count; i++)
            {
                LineBridgeSpan s = spans[i];
                float length = s.To - s.From;
                if (along < s.From || along > s.To || length <= 0f) continue;
                under = s.TrackBeam ? rules.TrackBeamDepthAt(length) : beam + OverheadClearance.DepthUnder(s.Span, (along - s.From) / length, rules);
                over = s.TrackBeam ? 0f : BridgeTowers.SuperstructureAt(rules, spans.ConvertAll(x => x.Span), i, along - s.From) - beam; // its pylons by the spans beside it
                return true;
            }

            return false;
        }

        /// <summary>Whether a line lies on a bridge's deck <paramref name="along"/> metres along it, or within <paramref name="near"/> metres of one's end.</summary>
        public static bool OnDeck(List<LineBridgeSpan> spans, float along, float near) => spans.Exists(s => !s.TrackBeam && along >= s.From - near && along <= s.To + near);

        /// <summary>How deep a monorail's own beam is there, metres: <paramref name="usual"/>, or a longer steel beam's depth.</summary>
        public static float BeamDepthAt(List<LineBridgeSpan> spans, float along, float usual)
        {
            foreach (LineBridgeSpan s in spans)
            {
                if (s.TrackBeam && along >= s.From && along <= s.To) return BridgeRules.Current.TrackBeamDepthAt(s.To - s.From);
            }

            return usual;
        }

        /// <summary>Metres of a line on bridges, and what they cost, cents.</summary>
        public static (float metres, long cents) Total(EntityManager em, Entity line)
        {
            float metres = 0f;
            foreach (LineBridgeSpan s in Of(em, line)) metres += s.To - s.From;
            return (metres, em.HasComponent<LineBridgeState>(line) ? em.GetComponentData<LineBridgeState>(line).CostCents : 0);
        }

        /// <summary>What a line's bridges cost a year, cents, by their designs, decks and age (<see cref="BridgeUpkeep"/>), as a road's. The line books it with its own upkeep.</summary>
        public static long YearCents(EntityManager em, Entity line)
        {
            if (!Has(em, line)) return 0;
            LineBridgeState state = em.GetComponentData<LineBridgeState>(line);
            double age = state.BuiltDay > 0 ? math.max(0L, Today(em) - state.BuiltDay) / 365.25 : 0.0;
            long cents = 0;
            foreach (LineBridgeSpan s in Of(em, line)) cents += BridgeUpkeep.Current.UpkeepPerYearCents(s.Type, (s.To - s.From) * 2.0 * s.HalfWidth, age, s.Form);
            return cents;
        }

        /// <summary>The path a line's bridges run along, at their deck: a funicular's rails, or under a monorail's beams.</summary>
        public static BridgePath DeckPath(EntityManager em, Entity line)
        {
            if (em.HasComponent<Funicular>(line))
            {
                Funicular f = em.GetComponentData<Funicular>(line);
                FunicularTrack track = FunicularLines.Track(em, line, f);
                return PathOf(track, FunicularLines.Heights(f, track));
            }

            return Lower(PathOf(MonorailEditor.Supports(em, line)), MonorailBridges.BeamDepth);
        }

        /// <summary>Every line with bridges, in persistent-id order.</summary>
        public static List<Entity> Lines(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LineBridgeSpan>());
            if (query.IsEmpty) return new List<Entity>();
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            return UndergroundIndex.InOrder(em, entities);
        }

        // ---------------------------------------------------------------- below ground

        /// <summary>
        /// The foundations of the bridges' piers, towers and ends. A monorail's own piers stand at the ends of its bridges
        /// (<see cref="MonorailFoundations"/>).
        /// </summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            foreach (Entity e in Lines(em))
            {
                List<(float, List<BridgeSpan>)> decks = Decks(Of(em, e));
                if (decks.Count == 0) continue;
                BridgePath path = DeckPath(em, e);
                foreach ((float half, List<BridgeSpan> spans) in decks) BuiltBridgeFoundations.AddLine(UndergroundIndex.OwnerId(em, e), path, spans, half, !em.HasComponent<Funicular>(e), into);
            }
        }

        // ---------------------------------------------------------------- saving, inside the line's own section

        public static void Write(SaveWriter w, Entity e)
        {
            List<LineBridgeSpan> spans = Of(w.EntityManager, e);
            w.Out.Write(spans.Count);
            if (spans.Count == 0) return;
            LineBridgeState state = w.EntityManager.GetComponentData<LineBridgeState>(e);
            w.Out.Write(state.CostCents);
            w.Out.Write(state.BuiltDay);
            foreach (LineBridgeSpan s in spans)
            {
                w.Out.Write(s.From);
                w.Out.Write(s.To);
                w.Out.Write((byte)s.Type);
                w.Out.Write((byte)s.Form);
                w.Out.Write((byte)s.Pier);
                w.Out.Write(s.Above);
                w.Out.Write(s.TrackBeam);
                w.Out.Write(s.HalfWidth);
            }
        }

        public static void Read(SaveReader r, Entity e)
        {
            int n = r.In.ReadInt32();
            if (n == 0) return;
            r.EntityManager.AddComponentData(e, new LineBridgeState { CostCents = r.In.ReadInt64(), BuiltDay = r.In.ReadInt64() });
            DynamicBuffer<LineBridgeSpan> spans = r.EntityManager.AddBuffer<LineBridgeSpan>(e);
            for (int i = 0; i < n; i++)
            {
                spans.Add(new LineBridgeSpan
                {
                    From = r.In.ReadSingle(), To = r.In.ReadSingle(), Type = (BridgeType)r.In.ReadByte(), Form = (BridgeForm)r.In.ReadByte(), Pier = (BridgePierForm)r.In.ReadByte(),
                    Above = r.In.ReadBoolean(), TrackBeam = r.In.ReadBoolean(), HalfWidth = r.In.ReadSingle(),
                });
            }
        }
    }
}
