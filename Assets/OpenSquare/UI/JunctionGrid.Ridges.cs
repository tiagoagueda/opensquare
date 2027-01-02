using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OpenSquare.UI
{
    // The grid's ridge cells (#1763): a hill raised across a cell and a line straight through it, so that every type of
    // tunnel can be looked at going straight into a hillside and down a cutting. And what the tunnels of ridge and tunnel
    // cells came out as, read back from what was built, with the pictures of their entrances.
    public sealed partial class JunctionGrid
    {
        /// <summary>The picture of an entrance as one standing before it sees it: the eyes come to about 2 m over the ground.</summary>
        const float EyeDistance = 35f, EyePitch = 3f, EyeBefore = 5f;

        /// <summary>The picture out of a tunnel: what it looks at is so far inside the mouth, and the camera so much further in. The camera takes 7 degrees off its own in a bore, and comes to about 2 m over the road: higher, a tunnel that goes down brings it up to the overhead wire, which then stands before it as a dark wedge.</summary>
        const float OutFrom = 6f, OutDistance = 25f, OutTilt = -6f;

        /// <summary>Trees are kept this far from a tunnel cell's middle and from its entrances, metres.</summary>
        const float TreesFrom = 200f;

        /// <summary>A tunnel as it was built.</summary>
        sealed class Dug
        {
            public string Design;
            public float Length;
            public readonly List<Mouth> Mouths = new List<Mouth>();
        }

        /// <summary>An entrance as it was built: on the running surface, and which way is out (degrees, x = cos, z = sin).</summary>
        struct Mouth
        {
            public float3 At;
            public float Out;
            public MouthApproach Approach;
            public TunnelPortalKind Portal;
            public readonly string Way => Approach == MouthApproach.Straight ? "straight" : "cutting";
        }

        /// <summary>What <c>ridges</c> stands for: every line <c>tunnels</c> has, the monorails, the funiculars that may have a tunnel (a street's follows its street) and the canals of every class.</summary>
        static List<string> RidgeKinds() => RidgeKind.All(
            TunnelKinds().Select(kind => kind.Substring(Mark(Level.Tunnel).Length)),
            MonorailCatalog.Types.Select(t => t.Id),
            Funiculars.Types.Where(t => !t.Street).Select(t => t.Id),
            TunnelLineProfiles.CanalBoatNames.Where((_, boat) => CanalTunnels.IsClass(boat)));

        static int CanalBoat(string name) => Array.IndexOf(TunnelLineProfiles.CanalBoatNames, name);

        /// <summary>The ridge a kind needs, by the rules in force; null, with the reason, for a line there is none of.</summary>
        static RidgeShape RidgeFor(string kind, out string why)
        {
            RidgeKind ridge = RidgeKind.Parse(kind);
            TunnelMouthRules rules = TunnelRules.Current.Mouths;
            RidgeNeeds needs = default;
            why = null;
            switch (ridge.Line)
            {
                case RidgeLine.Monorail:
                    MonorailType monorail = MonorailCatalog.Type(ridge.Inner);
                    if (monorail == null) why = "no monorail type " + ridge.Inner;
                    else needs = RidgeNeeds.Of(monorail);
                    break;
                case RidgeLine.Funicular:
                    FunicularType funicular = Funiculars.Type(ridge.Inner);
                    if (funicular == null) why = "no funicular type " + ridge.Inner;
                    else needs = RidgeNeeds.Of(funicular);
                    break;
                case RidgeLine.Canal:
                    int boat = CanalBoat(ridge.Inner);
                    if (!CanalTunnels.IsClass(boat)) why = "no canal of class " + ridge.Inner;
                    else needs = RidgeNeeds.OfCanal(boat);
                    break;
                default:
                    CrossSection section = Section(ridge.Inner, out _);
                    if (section == null) why = "no road or rail kind " + ridge.Inner;
                    else needs = RidgeNeeds.Track(UndergroundTunnels.TunnelFrom(section), section.TotalWidth);
                    break;
            }

            return why != null ? null : RidgeShape.Of(rules, needs, 1f / Terraformer.EmbankmentSlope);
        }

        /// <summary>
        /// Raises the ridges of all ridge cells, before anything is built: the ground of each set to its shape in one go
        /// (<see cref="Terraformer.GradeArea"/>, as a landmark's ground is), between ticks, with nothing waiting to be applied.
        /// </summary>
        static IEnumerator RaiseRidges(List<Cell> cells)
        {
            int raised = 0;
            foreach (Cell cell in cells)
            {
                if (cell.Ridge == null) continue;
                while (CommandQueue.PendingCount > 0) yield return null;
                RidgeShape ridge = cell.Ridge;
                float3 centre = cell.Centre;
                float2 half = new float2(ridge.Along, ridge.Across);
                TerraformResult result = Terraformer.GradeArea(MapSession.Current, new float4(centre.xz - half, centre.xz + half), (at, ground) =>
                {
                    float up = ridge.GroundAt(at.x - centre.x, at.y - centre.z);
                    return up > 0f ? centre.y + up : ground;
                }, TerraformContext.ScenarioEditor);
                if (!result.Applied) Debug.LogWarning(LogPrefix + $"{cell.Name}: its ridge was not raised");
                raised++;
                yield return null;
            }

            if (raised == 0) yield break;
            for (int f = 0; f < 10; f++) yield return null;
            Debug.Log(LogPrefix + $"raised {raised} ridges");
        }

        /// <summary>Notes that nothing could be asked for, so that the list says why.</summary>
        static void Refuse(Cell cell, string why)
        {
            Debug.LogWarning(LogPrefix + why);
            cell.Commands.Add(new Arm { Built = () => false, Why = () => why });
        }

        /// <summary>
        /// The line through a cell's ridge, from end to end in one piece and level (a funicular climbs): a road or railway in
        /// the tunnel slope mode with both ends on the ground, as the road tool draws it; a monorail between two stations
        /// that goes straight on through the hill; a funicular from the foot to a terrace beyond the top; a canal tunnel
        /// between the ends of two canals dug up to the hill, once those are full.
        /// </summary>
        static IEnumerator BuildThroughRidge(Cell cell, TerraformContext context)
        {
            RidgeShape ridge = cell.Ridge;
            if (ridge == null)
            {
                RidgeFor(cell.Kind, out string why);
                Refuse(cell, why);
                yield break;
            }

            RidgeKind kind = RidgeKind.Parse(cell.Kind);
            float3 Ground(float x)
            {
                float3 p = cell.Centre + new float3(x, 0f, 0f);
                p.y = MapSession.GroundHeight(p.x, p.z);
                return p;
            }

            float3 from = Ground(ridge.Start), to = Ground(ridge.End);
            var wish = new LineTunnelWish { ApproachStart = kind.Start, ApproachEnd = kind.End };
            cell.Buried = true;
            switch (kind.Line)
            {
                case RidgeLine.Monorail:
                {
                    var add = new AddMonorailLineCommand(kind.Inner, new[] { from, to }, new[] { true, true }, new[] { 0f }, 0, true, null, wish);
                    QueueOther(cell, add, () => add.Line != Entity.Null, () => add.Reason);
                    break;
                }
                case RidgeLine.Funicular:
                {
                    var add = new PlaceFunicularCommand(kind.Inner, from, to, null, new FunicularDig { Tunnel = true }, true, wish);
                    QueueOther(cell, add, () => add.Placed != Entity.Null, () => add.Reason);
                    break;
                }
                case RidgeLine.Canal:
                {
                    int boat = CanalBoat(kind.Inner);
                    float width = RidgeNeeds.CanalWidth(boat), depth = TunnelLineProfiles.CanalDepth(TunnelLineProfiles.CanalBoats[boat]);
                    float west = ridge.StartFoot - RidgeNeeds.CanalGap, east = ridge.EndFoot + RidgeNeeds.CanalGap;
                    foreach ((float outer, float inner) in new[] { (ridge.Start, west), (ridge.End, east) })
                    {
                        var dig = new DigCanalCommand(new[] { cell.Centre.xz + new float2(outer, 0f), cell.Centre.xz + new float2(inner, 0f) },
                            new[] { width }, new[] { depth }, CanalBank.Earth, CanalUse.Navigation, true);
                        QueueOther(cell, dig, () => dig.Built > 0, () => dig.Reason);
                    }

                    while (CommandQueue.PendingCount > 0) yield return null;
                    for (int f = 0; f < 5; f++) yield return null;
                    var add = new DigCanalTunnelCommand(new[] { cell.Centre.xz + new float2(west - RidgeNeeds.CanalIn, 0f), cell.Centre.xz + new float2(east + RidgeNeeds.CanalIn, 0f) },
                        boat, false, false, true, wish);
                    QueueOther(cell, add, () => add.Built > 0, () => add.Reason);
                    break;
                }
                default:
                {
                    CrossSection section = Section(kind.Inner, out _);
                    var shape = new RoadShape { Tunnel = new TunnelWish { ApproachStart = kind.Start, ApproachEnd = kind.End } };
                    Queue(cell, new BuildRoadCommand(Bezier3.Line(from, to), context, section, RoadVerticalMode.ConstantSlopeTunnel, null, TunnelLayout.Auto, shape));
                    break;
                }
            }

            while (CommandQueue.PendingCount > 0) yield return null;
        }

        // ---------- What was built ----------

        /// <summary>Whether a kind has a tunnel to look at: a ridge, or a line with the tunnel mark.</summary>
        static bool HasTunnel(string kind) => RidgeKind.Is(kind) || kind.Split('*').Any(side => LevelOf(side, out _) == Level.Tunnel);

        /// <summary>
        /// Reads the tunnels of the ridge and tunnel cells back: the design, the length, and where each entrance stands, how
        /// the line comes to it and what it is. The pictures are then taken of the entrances as they are, not as they were
        /// reckoned; a tunnel arm's is taken there too.
        /// </summary>
        static void ReadTunnels(EntityManager em, List<Cell> cells)
        {
            List<Cell> having = cells.Where(c => HasTunnel(c.Kind)).ToList();
            if (having.Count == 0) return;

            Dug At(float3 p)
            {
                Cell best = having[0];
                foreach (Cell c in having)
                {
                    if (math.distancesq(c.Centre.xz, p.xz) < math.distancesq(best.Centre.xz, p.xz)) best = c;
                }

                return best.Tunnel ??= new Dug();
            }

            void Note(Dug dug, DigMethod method, string form, in TunnelSection bores, float length)
            {
                dug.Length += length;
                dug.Design ??= string.Format(CultureInfo.InvariantCulture, "{0}, {1}{2} x {3:0.0} x {4:0.0} m {5}",
                    method, form, bores.Bores, bores.InnerWidth, bores.InnerHeight, bores.Shape);
            }

            static float Heading(float3 way) => math.degrees(math.atan2(way.z, way.x));

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    RoadSegment segment = em.GetComponentData<RoadSegment>(e);
                    RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                    if (!how.Stretch) continue;
                    Dug dug = At(segment.Curve.Position(0.5f));
                    TunnelSection bores = UndergroundTunnels.SectionOf(em, e, SegmentCrossSection.Read(em, e), how, segment.Length);
                    Note(dug, how.Method, $"{TunnelForms.Built(how.Form)}, {how.Layout}, ", bores, segment.Length);
                    TunnelRunning running = TunnelRunning.Of(em, e);
                    foreach (bool atEnd in new[] { false, true })
                    {
                        if (!UndergroundTunnels.PortalAtEnd(em, e, atEnd)) continue;
                        float3 at = atEnd ? segment.Curve.D : segment.Curve.A;
                        dug.Mouths.Add(new Mouth
                        {
                            At = at, Out = Heading(at - segment.Curve.Position(atEnd ? 0.95f : 0.05f)),
                            Approach = atEnd ? running.ApproachEnd : running.ApproachStart, Portal = atEnd ? how.PortalEnd : how.PortalStart,
                        });
                    }
                }
            }

            foreach (Entity line in LineTunnels.Lines(em))
            {
                foreach (LineTunnels.Tunnel t in LineTunnels.TunnelsOf(em, line))
                {
                    Dug dug = At((t.A + t.B) * 0.5f);
                    Note(dug, t.Method, "", t.Section, t.Length);
                    foreach (bool atEnd in new[] { false, true })
                    {
                        TunnelPortalKind portal = atEnd ? t.PortalB : t.PortalA;
                        if (portal == TunnelPortalKind.Auto) continue;   // it ends below ground
                        dug.Mouths.Add(new Mouth
                        {
                            At = atEnd ? t.B : t.A, Out = Heading(atEnd ? t.B - t.A : t.A - t.B), Approach = LineTunnels.ApproachOf(em, t, atEnd), Portal = portal,
                        });
                    }
                }
            }

            foreach (Cell cell in having)
            {
                if (cell.Tunnel == null) continue;
                List<Mouth> mouths = cell.Tunnel.Mouths;
                if (cell.Ridge != null)
                {
                    mouths.Sort((a, b) => a.At.x.CompareTo(b.At.x));   // the line's start first
                    foreach (Mouth m in mouths) cell.Mouths.Add((m.At, m.Out, "mouth"));
                    continue;
                }

                // A tunnel arm's entrance where it is, by the arm it is on.
                for (int i = 0; i < cell.Mouths.Count; i++)
                {
                    (float3 at, float heading, string name) = cell.Mouths[i];
                    if (name != "mouth" || mouths.Count == 0) continue;
                    Mouth near = mouths.OrderBy(m => math.distancesq(m.At.xz, at.xz)).First();
                    if (math.distance(near.At.xz, at.xz) < 100f) cell.Mouths[i] = (near.At, heading, name);
                }
            }
        }

        /// <summary>The list's columns on a cell's tunnel: its design, its length, and for each entrance how the line comes to it and what it is.</summary>
        static string TunnelColumns(Cell cell) => cell.Tunnel == null
            ? "-\t-\t-"
            : string.Join("\t", cell.Tunnel.Design, F(cell.Tunnel.Length), cell.Tunnel.Mouths.Count == 0 ? "none" : MouthWords(cell.Tunnel));

        static string MouthWords(Dug tunnel) => string.Join(" | ", tunnel.Mouths.Select((m, i) => $"{i + 1} {m.Way} {m.Portal}"));

        /// <summary>A line in the log for each ridge cell: what was built, or why it was not; and the entrances that are not as asked.</summary>
        static void RidgeSummary(List<Cell> cells)
        {
            int all = 0, built = 0, other = 0;
            foreach (Cell cell in cells)
            {
                if (!RidgeKind.Is(cell.Kind)) continue;
                all++;
                string refused = string.Join(" | ", cell.Commands.Where(c => c.Made == 0).Select(c => c.Reason ?? "never applied (refused before it ran)"));
                if (refused.Length > 0 || cell.Tunnel == null)
                {
                    Debug.LogWarning(LogPrefix + $"ridge: {cell.Name}: refused: {(refused.Length > 0 ? refused : "built, but not in a tunnel")}");
                    continue;
                }

                built++;
                RidgeKind kind = RidgeKind.Parse(cell.Kind);
                List<Mouth> mouths = cell.Tunnel.Mouths;
                bool Not(MouthApproach asked, int i) => asked != MouthApproach.Auto && (mouths[i].Approach == MouthApproach.Straight) != (asked == MouthApproach.Straight);
                bool wrong = mouths.Count != 2 || Not(kind.Start, 0) || Not(kind.End, 1);
                if (wrong) other++;
                string line = LogPrefix + string.Format(CultureInfo.InvariantCulture, "ridge: {0}: built: {1}, {2:0} m; {3}", cell.Name, cell.Tunnel.Design, cell.Tunnel.Length, MouthWords(cell.Tunnel));
                if (wrong) Debug.LogWarning(line + "; not the entrances asked for");
                else Debug.Log(line);
            }

            if (all > 0) Debug.Log(LogPrefix + $"ridges: {built} of {all} built, {all - built} refused, {other} with an entrance that is not as asked for");
        }

        // ---------- Their pictures ----------

        /// <summary>
        /// Keeps the wild trees away from the tunnel and ridge cells and what is before their entrances: that land is planned
        /// as transport land, on which none are drawn. On open land left unplanned one stands now and then, also on a bare map.
        /// </summary>
        static void ClearTrees(List<Cell> cells)
        {
            CategoryLayer plan = MapSession.Current.LandUsePlan;
            foreach (Cell cell in cells)
            {
                if (!HasTunnel(cell.Kind)) continue;
                float around = cell.Ridge != null ? math.max(TreesFrom, math.max(cell.Ridge.Along, cell.Ridge.Across) + 50f) : TreesFrom;
                plan.Paint(cell.Centre.xz, around, (byte)LandUse.Transport);
                foreach ((float3 at, float _, string _) in cell.Mouths) plan.Paint(at.xz, TreesFrom, (byte)LandUse.Transport);
            }
        }

        /// <summary>An entrance as one standing before it sees it, looking into it.</summary>
        static CameraView EyeView(float3 mouth, float heading)
        {
            float a = math.radians(heading);
            return new CameraView
            {
                Focus = mouth + new float3(math.cos(a), 0f, math.sin(a)) * EyeBefore, Yaw = YawFrom(heading), Distance = EyeDistance,
                Tilt = EyePitch - RtsCameraMath.AutoPitch(EyeDistance),
            };
        }

        /// <summary>Out of the bore whose mouth is nearest, from inside it; false when no bore opens there.</summary>
        static bool OutView(float3 mouth, out CameraView view)
        {
            view = default;
            TunnelBore bore = null;
            bool atEnd = false;
            float nearest = 40f;   // of two bores side by side each is some metres off the line
            foreach (TunnelBore b in TunnelBoreRegistry.All)
            {
                foreach (bool end in new[] { false, true })
                {
                    if (!(end ? b.End : b.Start).Open) continue;
                    System.Numerics.Vector3 p = b.Path[end ? b.Path.Length - 1 : 0];
                    float d = math.distance(new float2(p.X, p.Z), mouth.xz);
                    if (d >= nearest) continue;
                    nearest = d;
                    bore = b;
                    atEnd = end;
                }
            }

            if (bore == null) return false;
            float inside = math.min(OutFrom, bore.Length * 0.25f);
            System.Numerics.Vector3 focus = bore.At(atEnd ? bore.Length - inside : inside, out System.Numerics.Vector2 way);
            if (!atEnd) way = -way;
            view = new CameraView
            {
                Focus = new float3(focus.X, focus.Y + TunnelCamera.FocusHeight, focus.Z), Yaw = math.degrees(math.atan2(way.X, way.Y)),
                Distance = math.min(OutDistance, bore.Length * 0.6f), Tilt = OutTilt,
            };
            return true;
        }
    }
}
