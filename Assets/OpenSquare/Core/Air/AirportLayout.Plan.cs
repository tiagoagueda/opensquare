using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// An airport built from parts laid out for the view and the flights (issue
    /// #1415; docs/AVIATION.md "Parts"): the same pieces, stands and ground an
    /// old airport's fixed layout gives, worked out from the parts instead. Its
    /// runway in whole pieces (scaled to its width), each taxiway in pieces along
    /// its centre line with a fillet at each turn and a holding position where it
    /// meets the runway (<see cref="TaxiNetwork"/>), the aprons in tiles, the
    /// stands sized from their letters, the passenger bridges at contact stands
    /// and the buildings where they stand. The flights' taxiway is the network's
    /// way between the holding positions nearest each runway end (<see cref="Spine"/>).
    /// </summary>
    public sealed partial class AirportLayout
    {
        /// <summary>The length of an apron road's drawn stretch, metres.</summary>
        public const float ServiceRoadPieceM = 20f;

        float m_LinkA, m_LinkB;
        (float x, float z) m_Terminal, m_Forecourt;
        readonly List<(float x, float z)> m_Spine = new List<(float x, float z)>();

        /// <summary>The taxiway network (null for an old airport's layout).</summary>
        public TaxiNetwork Network { get; }

        /// <summary>The flights' taxiway (issue #220's single line): the network's way from the holding position near end A to the one near end B; empty without one. An old airport's: its parallel taxiway between the links.</summary>
        public IReadOnlyList<(float x, float z)> Spine => m_Spine;

        /// <summary>The ground service of the open parts (issue #1417 follow-up): the apron roads, which stands they reach and open, the yards and their fleets (null for an old airport's layout).</summary>
        public GroundService Ground { get; }

        /// <summary>The runway-holding distance from the centre line the network was built with, metres.</summary>
        public float HoldingM { get; }

        /// <summary>
        /// Lays out an airport's parts: those open on <paramref name="day"/>
        /// (<see cref="long.MinValue"/>: all, as drawn while building). The
        /// runway is <paramref name="runway"/> (its heights; the plan's first
        /// runway part says its width, letter and approaches).
        /// </summary>
        public AirportLayout(AirportType type, in AirportRunway runway, AirportPlan plan, long day = long.MinValue)
        {
            Type = type ?? throw new ArgumentNullException(nameof(type));
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Runway = runway;
            bool Open(AirportPart p) => day == long.MinValue || p.IsOpenOn(day);

            AirportPart runwayPart = plan.First(AirportPartKind.Runway);
            int code = AerodromeCode.NumberOfLength(runway.LengthM);
            ApproachKind approach = runwayPart?.BestApproach ?? ApproachKind.Visual;
            HoldingM = AerodromeCode.HoldingPosition(code, approach);

            // The side: where the terminal stands, else the stands, else the right.
            (float x, float z)? anchor = null;
            AirportPart terminal = AirportTerminals.MainBuilding(plan);   // the old single terminal, or a processor hall (#1416)
            if (terminal != null) anchor = terminal.At;
            else
            {
                List<AirportPart> standParts = plan.Stands();
                if (standParts.Count > 0) anchor = standParts[0].At;
            }

            float anchorRight = 1f;
            if (anchor.HasValue) runway.ToLocal(anchor.Value.x, anchor.Value.z, out float _, out anchorRight);
            Side = anchorRight < 0f ? -1 : 1;

            // The network from the open taxiways.
            var lines = new List<(IReadOnlyList<(float x, float z)> points, CodeLetter letter)>();
            foreach (AirportPart p in plan.Of(AirportPartKind.Taxiway))
            {
                if (Open(p) && p.Points.Count >= 2) lines.Add((p.Points, p.Letter));
            }

            // Every runway (issue #1419), the first on the airport's own; the others' centre lines join the network.
            PlanRunways(plan, Open);
            Network = new TaxiNetwork(runway, lines, HoldingM, OtherRunwaysForNetwork());
            MakeSpine(runway);
            Ground = GroundService.For(plan, Open);

            BuildPlanPieces(runwayPart, code, Open);
            BuildTerminalPieces(Open);
            BuildCargoPieces(Open);
            BuildPlanStands(Open);

            // Where the terminal and its forecourt are, for the road check and the air routes.
            if (terminal != null)
            {
                (float tx, float tz) = terminal.At;
                (float _, float depth) = AirportPartCatalog.Size(terminal);
                double h = terminal.HeadingDeg * Math.PI / 180;
                m_Terminal = (tx, tz);
                m_Forecourt = (tx - (float)Math.Sin(h) * depth * 0.5f, tz - (float)Math.Cos(h) * depth * 0.5f);
            }
            else
            {
                m_Terminal = m_Forecourt = (runway.CentreX, runway.CentreZ);
            }

            (float al, float ac) = Local(m_Terminal.x, m_Terminal.z);
            TerminalAcross = ac;
            float standsAcross = 0f;
            foreach (AirportStand st in m_Stands) standsAcross += Local(st.X, st.Z).across;
            StandsAcross = m_Stands.Count > 0 ? standsAcross / m_Stands.Count : ac;
            float spineAcross = 0f;
            foreach ((float x, float z) q in m_Spine) spineAcross += Local(q.x, q.z).across;
            TaxiwayAcross = m_Spine.Count > 0 ? spineAcross / m_Spine.Count : HoldingM;
            m_LinkA = m_Spine.Count > 0 ? Local(m_Spine[0].x, m_Spine[0].z).along : -runway.LengthM * 0.5f;
            m_LinkB = m_Spine.Count > 0 ? Local(m_Spine[m_Spine.Count - 1].x, m_Spine[m_Spine.Count - 1].z).along : runway.LengthM * 0.5f;

            Area = PlanArea(runway, code, approach);
        }

        /// <summary>The network's way from near end A to near end B, cut where it comes within the holding distance of the runway.</summary>
        void MakeSpine(AirportRunway runway)
        {
            if (Network.EdgeCount <= 1) return;
            runway.End(0, out float ax, out float az, out float _);
            runway.End(1, out float bx, out float bz, out float _);
            List<(float x, float z)> route = Network.Route((ax, az), (bx, bz));
            if (route.Count < 3) return;
            route.RemoveAt(0);
            route.RemoveAt(route.Count - 1);
            // Trim each end to the holding position, so the flights' taxiway stays clear of the runway as the old one did.
            float Off((float x, float z) q)
            {
                runway.ToLocal(q.x, q.z, out float _, out float r);
                return Math.Abs(r);
            }

            List<(float x, float z)> Trim(List<(float x, float z)> line)
            {
                int i = 0;
                while (i < line.Count && Off(line[i]) < HoldingM - 0.5f) i++;
                if (i >= line.Count) return line;
                if (i > 0)
                {
                    (float x, float z) a = line[i - 1], b = line[i];
                    float fa = Off(a), fb = Off(b);
                    float t = Math.Abs(fb - fa) > 1e-4f ? (HoldingM - fa) / (fb - fa) : 0f;
                    line.RemoveRange(0, i);
                    line.Insert(0, (a.x + (b.x - a.x) * t, a.z + (b.z - a.z) * t));
                }

                return line;
            }

            route = Trim(route);
            route.Reverse();
            route = Trim(route);
            route.Reverse();
            if (route.Count >= 2) m_Spine.AddRange(route);
        }

        void AddPiece(AirportPieceKind kind, string asset, float x, float z, float yaw, float scaleX, float scaleZ, int partId)
        {
            (float along, float across) = Local(x, z);
            m_Pieces.Add(new AirportPiece(kind, asset, x, z, yaw, along, across, scaleX, scaleZ, partId));
        }

        /// <summary>Pieces along a polyline: each straight in whole pieces of about <paramref name="pieceM"/>, stretched to fit, their model X along it.</summary>
        void AddAlong(AirportPieceKind kind, string asset, IReadOnlyList<(float x, float z)> line, float pieceM, float scaleZ, int partId)
        {
            for (int i = 0; i + 1 < line.Count; i++)
            {
                (float x0, float z0) = line[i];
                (float x1, float z1) = line[i + 1];
                float dx = x1 - x0, dz = z1 - z0, length = (float)Math.Sqrt(dx * dx + dz * dz);
                if (length < 0.5f) continue;
                int n = Math.Max(1, (int)Math.Round(length / pieceM));
                float step = length / n;
                float yaw = (float)(Math.Atan2(dx, dz) * 180 / Math.PI) - 90f;   // a ground piece's X along the line
                for (int k = 0; k < n; k++)
                {
                    float t = (k + 0.5f) / n;
                    AddPiece(kind, asset, x0 + dx * t, z0 + dz * t, yaw, step / pieceM, scaleZ, partId);
                }
            }
        }

        void BuildPlanPieces(AirportPart runwayPart, int code, Func<AirportPart, bool> open)
        {
            const string pack = AirportPartCatalog.Pack;
            float h = Runway.HeadingDeg;

            // Each runway (issue #1419: the others too): whole pieces, a threshold at each end with its bar facing out, as wide as its part.
            foreach (LaidRunway lr in m_Runways)
            {
                if (lr.Part == null || (!lr.Primary && !open(lr.Part))) continue;
                AirportRunway g = lr.Geometry;
                int c = lr.Primary ? code : AerodromeCode.NumberOfLength(g.LengthM);
                float rh = g.HeadingDeg, rhalf = g.LengthM * 0.5f;
                float scale = AirportPartCatalog.PavedWidthOf(lr.Part, c) / (RunwayHalfM * 2f);
                int n = Math.Max(2, (int)Math.Round(g.LengthM / RunwayPieceM));
                float piece = g.LengthM / n;
                for (int i = 0; i < n; i++)
                {
                    float along = -rhalf + piece * (i + 0.5f);
                    g.ToWorld(along, 0f, out float x, out float z);
                    string asset = i == 0 || i == n - 1 ? pack + "runway-threshold" : pack + "runway-section";
                    float yaw = i == 0 ? rh + 90f : i == n - 1 ? rh - 90f : rh - 90f;
                    // Both models run along their X (the threshold turned end for end at end A).
                    AddPiece(i == 0 || i == n - 1 ? AirportPieceKind.RunwayThreshold : AirportPieceKind.RunwaySection, asset, x, z, yaw, piece / RunwayPieceM, scale, lr.Part.Id);
                }
            }

            // The taxiways and their fillets.
            foreach (AirportPart p in Plan.Of(AirportPartKind.Taxiway))
            {
                if (!open(p) || p.Points.Count < 2) continue;
                float scale = AirportPartCatalog.PavedWidthOf(p) / (TaxiwayHalfM * 2f);
                AddAlong(AirportPieceKind.Taxiway, pack + "taxiway-section", p.Points, TaxiwayPieceM, scale, p.Id);
            }

            foreach (List<(float x, float z)> fillet in Network.Fillets) AddAlong(AirportPieceKind.Taxiway, pack + "taxiway-section", fillet, 12f, 0.7f, 0);

            // The apron roads (#1417 follow-up): stretches of their width, the scale across them in metres (AirportPartCatalog.SlabOf).
            foreach (AirportPart p in Plan.Of(AirportPartKind.ServiceRoad))
            {
                if (open(p) && p.Points.Count >= 2) AddAlong(AirportPieceKind.ServiceRoad, string.Empty, p.Points, ServiceRoadPieceM, AirportPartCatalog.ServiceRoadWidth(p), p.Id);
            }

            foreach (HoldingPosition hp in Network.HoldingPositions) AddPiece(AirportPieceKind.HoldingPosition, pack + "holding-position", hp.X, hp.Z, hp.HeadingDeg, 1f, 1f, 0);

            // The aprons in 50 m tiles square to the runway, those whose middle is inside.
            foreach (AirportPart p in Plan.Of(AirportPartKind.Apron))
            {
                if (!open(p) || p.Points.Count < 3) continue;
                float minA = float.MaxValue, maxA = float.MinValue, minC = float.MaxValue, maxC = float.MinValue;
                var local = new List<(float a, float c)>();
                foreach ((float x, float z) q in p.Points)
                {
                    (float a, float c) = Local(q.x, q.z);
                    local.Add((a, c));
                    minA = Math.Min(minA, a);
                    maxA = Math.Max(maxA, a);
                    minC = Math.Min(minC, c);
                    maxC = Math.Max(maxC, c);
                }

                const float tile = 50f;
                for (float a = minA + tile * 0.5f; a < maxA; a += tile)
                {
                    for (float c = minC + tile * 0.5f; c < maxC; c += tile)
                    {
                        if (!Inside(local, a, c)) continue;
                        (float x, float z) = Point(a, c);
                        AddPiece(AirportPieceKind.Apron, pack + "apron-tile", x, z, h - 90f, 1f, 1f, p.Id);
                    }
                }
            }

            // The buildings and the rest.
            foreach (AirportPart p in Plan.Parts)
            {
                if (!open(p)) continue;
                AirportPieceKind kind;
                switch (p.Kind)
                {
                    case AirportPartKind.Terminal: kind = AirportPieceKind.Terminal; break;
                    case AirportPartKind.Tower: kind = AirportPieceKind.ControlTower; break;
                    case AirportPartKind.FireStation: kind = AirportPieceKind.FireStation; break;
                    case AirportPartKind.Hangar: kind = AirportPieceKind.Hangar; break;
                    case AirportPartKind.Windsock: kind = AirportPieceKind.Windsock; break;
                    case AirportPartKind.DeIcingPad: kind = AirportPieceKind.DeIcingPad; break;
                    case AirportPartKind.FuelFarm: kind = AirportPieceKind.FuelFarm; break;
                    case AirportPartKind.BowserBay: kind = AirportPieceKind.BowserBay; break;
                    case AirportPartKind.GseYard: kind = AirportPieceKind.GseYard; break;
                    default:
                        if (AtcParts.Is(p.Kind)) BuildAtcPieces(p);   // issue #1418
                        continue;
                }

                string asset = p.AssetId.Length > 0 ? p.AssetId : AirportPartCatalog.DefaultAsset(p.Kind, p);
                if (p.Kind == AirportPartKind.FuelFarm)
                {
                    AddFuelFarm(p, asset);
                    continue;
                }

                (float sx, float sz) = AirportPartCatalog.Size(p);
                (float dx, float dz) = AirportPartCatalog.ModelSize(p);
                (float x, float z) = p.At;
                // A footprint other than the model's stretches it.
                AddPiece(kind, asset, x, z, p.HeadingDeg, dx > 0f ? sx / dx : 1f, dz > 0f ? sz / dz : 1f, p.Id);
            }
        }

        /// <summary>A fuel farm (issue #1420): its model (three tanks, the pump house and the tanker gantry) at the back of its site, unstretched, and a fuel tank for each tank beyond three in rows in front of it.</summary>
        void AddFuelFarm(AirportPart p, string asset)
        {
            (float x, float z) = p.At;
            (float _, float d) = AirportPartCatalog.Size(p);
            double h = p.HeadingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), rx = fz, rz = -fx;
            float back = -d * 0.5f + 20f;
            AddPiece(AirportPieceKind.FuelFarm, asset, x + fx * back, z + fz * back, p.HeadingDeg, 1f, 1f, p.Id);
            foreach ((float across, float along) in AirportFuel.ExtraTanks(p))
            {
                AddPiece(AirportPieceKind.FuelTank, AirportPartCatalog.Pack + "fuel-tank", x + rx * across + fx * along, z + rz * across + fz * along, p.HeadingDeg, 1f, 1f, p.Id);
            }
        }

        void BuildPlanStands(Func<AirportPart, bool> open)
        {
            const string pack = AirportPartCatalog.Pack;
            int index = 0;
            foreach (AirportPart p in Plan.Stands())
            {
                (float width, float depth) = AirportPartCatalog.StandSize(p);
                (float x, float z) = p.At;
                double h = p.HeadingDeg * Math.PI / 180;
                float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h);
                bool legacy = p.Has(AirportPart.LegacySize);
                float stopFromMiddle = depth * 0.5f - 8f - (legacy ? 0f : AerodromeRules.Current.StagingStripM);
                float sx = x + fx * stopFromMiddle, sz = z + fz * stopFromMiddle;
                (float x, float z) tail = (x - fx * depth * 0.5f, z - fz * depth * 0.5f);
                (float ex, float ez) = tail;
                if (m_Spine.Count >= 2)
                {
                    float best = float.MaxValue;
                    for (int i = 0; i + 1 < m_Spine.Count; i++)
                    {
                        float d = TaxiNetwork.Distance(tail, m_Spine[i], m_Spine[i + 1], out float t);
                        if (d < best)
                        {
                            best = d;
                            ex = m_Spine[i].x + (m_Spine[i + 1].x - m_Spine[i].x) * t;
                            ez = m_Spine[i].z + (m_Spine[i + 1].z - m_Spine[i].z) * t;
                        }
                    }
                }

                CodeLetter letter = p.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)p.Letter) : p.Letter;
                // A stand still being built takes no plane (AO1); the flights leave it out and know the others by their part ids.
                // So is one no apron road reaches (decision AG3, #1417 follow-up).
                float maxSpan = !open(p) || !Ground.Opens(p) ? 0.01f : legacy ? 0f : AerodromeCode.MaxSpan(letter);
                bool contact = (p.Stand == StandKind.Contact || p.Stand == StandKind.Mars) && !AirportCargo.IsFreighterStand(p);   // no bridges at a freighter's (#1421)
                m_Stands.Add(new AirportStand(index++, x, z, AirportRunway.NormaliseDegrees(p.HeadingDeg), sx, sz, ex, ez, contact, maxSpan, p.Id));
                if (!open(p)) continue;
                AddPiece(AirportPieceKind.Stand, pack + "aircraft-stand", x, z, p.HeadingDeg, width / StandWidthM, depth / StandDepthM, p.Id);
                if (contact)
                {
                    // The bridges at the head of the stand, one behind the other along the fuselage's left side.
                    int bridges = Math.Max(1, Math.Min(3, (int)p.Bridges));
                    float lx = -fz, lz = fx;
                    for (int k = 0; k < bridges; k++)
                    {
                        float along = stopFromMiddle + 6.4f - k * 14f;
                        AddPiece(AirportPieceKind.JetBridge, pack + "jet-bridge", x + fx * along + lx * (k * 4f), z + fz * along + lz * (k * 4f), p.HeadingDeg, 1f, 1f, p.Id);
                    }
                }

                if (p.Has(AirportPart.Hydrant)) AddPiece(AirportPieceKind.HydrantPit, pack + "hydrant-pit", x + fz * width * 0.25f, z - fx * width * 0.25f, p.HeadingDeg, 1f, 1f, p.Id);
            }
        }

        static bool Inside(List<(float a, float c)> poly, float a, float c)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                (float ai, float ci) = poly[i];
                (float aj, float cj) = poly[j];
                if ((ci > c) != (cj > c) && a < (aj - ai) * (c - ci) / (cj - ci) + ai) inside = !inside;
            }

            return inside;
        }

        /// <summary>The ground an airport of parts takes: the runway's strip and its ends, and every part with its size, square to the runway.</summary>
        AirportArea PlanArea(in AirportRunway runway, int code, ApproachKind approach)
        {
            float strip = AerodromeCode.StripHalfWidth(code, approach);
            float minA = -runway.LengthM * 0.5f - EndClearM, maxA = runway.LengthM * 0.5f + EndClearM, minC = -strip, maxC = strip;
            void Take(float x, float z, float margin)
            {
                (float a, float c) = Local(x, z);
                minA = Math.Min(minA, a - margin);
                maxA = Math.Max(maxA, a + margin);
                minC = Math.Min(minC, c - margin);
                maxC = Math.Max(maxC, c + margin);
            }

            foreach (AirportPart p in Plan.Parts)
            {
                float margin;
                // Landside parts stand by the city's roads, outside the fence; their ground is checked on its own (#1416).
                if (AirportTerminals.IsLandside(p.Kind)) continue;
                switch (p.Kind)
                {
                    case AirportPartKind.Runway:
                    {
                        // The others' strips and clear ends (issue #1419); the first's are taken above.
                        if (p == Plan.First(AirportPartKind.Runway) || p.Points.Count < 2) continue;
                        float ms = AerodromeCode.StripHalfWidth(AerodromeCode.NumberOfLength(p.Length), p.BestApproach);
                        AirportRunway? g = p.RunwayGeometry(runway.Elevation);
                        if (!g.HasValue) continue;
                        for (int end = 0; end < 2; end++)
                        {
                            g.Value.ToWorld((end == 0 ? -1f : 1f) * (g.Value.LengthM * 0.5f + EndClearM), 0f, out float ex, out float ez);
                            Take(ex, ez, ms);
                        }

                        continue;
                    }

                    case AirportPartKind.FuelPipeline: continue;   // it runs out under the city: the airport's ground is not the pipe's
                    case AirportPartKind.Taxiway: margin = AirportPartCatalog.PavedWidthOf(p) * 0.5f; break;
                    case AirportPartKind.Stand:
                    {
                        (float w, float d) = AirportPartCatalog.StandSize(p);
                        margin = Math.Max(w, d) * 0.5f;
                        break;
                    }
                    case AirportPartKind.Apron:
                    case AirportPartKind.HydrantLine:
                        margin = 0f;
                        break;
                    case AirportPartKind.ServiceRoad: margin = AirportPartCatalog.ServiceRoadWidth(p) * 0.5f; break;
                    case AirportPartKind.Pier:
                    case AirportPartKind.Connector:
                        margin = AirportTerminals.PierWidth(p) * 0.5f;
                        break;
                    default:
                    {
                        // Radars, VORs and GBAS stand out on their own plots; approach lights take their ground out from the threshold (issue #1418).
                        if (AtcParts.Remote(p)) continue;
                        (float x, float z)? far = AtcFarPoint(p);
                        if (far.HasValue) Take(far.Value.x, far.Value.z, 10f);
                        (float sx, float sz) = AirportPartCatalog.Size(p);
                        if (AirportCargo.HasFootprint(p.Kind))
                        {
                            // Its own corners (#1421): a circle round a wide shed would take the ground of its docks and their road.
                            for (int corner = 0; corner < 4; corner++)
                            {
                                (float qx, float qz) = AirportTerminals.World(p, corner % 2 == 0 ? -sx * 0.5f : sx * 0.5f, corner < 2 ? -sz * 0.5f : sz * 0.5f);
                                Take(qx, qz, 0f);
                            }

                            continue;
                        }

                        margin = Math.Max(sx, sz) * 0.5f;
                        break;
                    }
                }

                foreach ((float x, float z) q in p.Points) Take(q.x, q.z, margin);
            }

            (float cx, float cz) = Point((minA + maxA) * 0.5f, (minC + maxC) * 0.5f);
            return new AirportArea(cx, cz, runway.DirX, runway.DirZ, (maxC - minC) * 0.5f, (maxA - minA) * 0.5f);
        }

        /// <summary>The way from a stand to line up at a runway end over the network (issue #1415: replaces the old fixed route).</summary>
        List<(float x, float z)> PlanTaxiRoute(int stand, int end)
        {
            var route = new List<(float x, float z)>();
            if (stand < 0 || stand >= m_Stands.Count) return route;
            AirportStand s = m_Stands[stand];
            Runway.End(end, out float x, out float z, out float _);
            return Network.Route((s.StopX, s.StopZ), (x, z));
        }
    }
}
