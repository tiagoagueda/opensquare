using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Sky;

namespace OpenSquare.Core.Air
{
    /// <summary>How much a finding of <see cref="AirportReview"/> matters (decision AC3: preferred values warn, limits refuse).</summary>
    public enum FindingLevel : byte
    {
        /// <summary>Below the preferred value: it may be built, the player is told what it costs (a cut payload, a slower turn, a lower category).</summary>
        Warn,

        /// <summary>Past the limit: it may not be built so.</summary>
        Refuse,
    }

    /// <summary>One thing <see cref="AirportReview.Check"/> found: how much it matters, what (English, translated when shown, with <see cref="Args"/> for its places) and the part it is about (0: the whole airport).</summary>
    public readonly struct AirportFinding
    {
        public readonly FindingLevel Level;
        public readonly string Message;
        public readonly object[] Args;
        public readonly int PartId;

        public AirportFinding(FindingLevel level, string message, int partId, params object[] args)
        {
            Level = level;
            Message = message;
            PartId = partId;
            Args = args ?? Array.Empty<object>();
        }

        /// <summary>The message in English with its places filled.</summary>
        public string English => Args.Length == 0 ? Message : string.Format(System.Globalization.CultureInfo.InvariantCulture, Message, Args);

        public override string ToString() => $"{Level}: {English} (part {PartId})";
    }

    /// <summary>The fire service's cover of an airport of parts (decision AR4): its category, the drive time to the runway's far end and the category it may claim.</summary>
    public struct FireCover
    {
        /// <summary>The station's category (0: no station open).</summary>
        public int StationCategory;

        /// <summary>Seconds from the call to the far end of the runway (or its middle, by the rules): turn-out and the drive over the network.</summary>
        public double DriveSeconds;

        /// <summary>What it may claim: the station's, or <see cref="AerodromeRules.FireLateCategory"/> at most when the drive is past the limit.</summary>
        public int Category;
    }

    /// <summary>
    /// The checks and capacity of an airport of parts (issue #1415; docs/AVIATION.md
    /// "Checks", "Capacity"). <see cref="Check"/> goes through the runway (one in
    /// version 1; its strip and runway end safety areas free of anything but
    /// frangible parts; usability in the local winds), the taxiways (their
    /// separation from the runway and from buildings, the rapid exits' angles),
    /// the stands (no overlaps, each reachable), the fire cover (drive time), the
    /// tower (its view of the runway) and the soft height layer (the transitional
    /// surface, warnings only). <see cref="Capacity"/> works out what the parts
    /// handle and names the one that limits it. Plain arithmetic in the runway's
    /// frame, the same on every machine.
    /// </summary>
    public static class AirportReview
    {
        /// <summary>The tower's eye must see the runway's far end at least this far below the horizontal, degrees (the FAA's 0.8° rule for a cab's view of the movement area).</summary>
        public const double TowerViewDeg = 0.8;

        /// <summary>A stand whose tail is farther than this from any taxiway or apron is not reachable, metres.</summary>
        public const float StandReachM = 120f;

        /// <summary>The transitional surface rises from the strip's edge 1 in 7 (Annex 14 Table 4-1, code 3 and 4: 14.3 %).</summary>
        public const double TransitionalSlope = 1.0 / 7.0;

        /// <summary>A building part's height for the height checks, metres [E: the models' heights; a tower its own].</summary>
        public static float HeightOf(AirportPart p) => p.Kind switch
        {
            AirportPartKind.Tower => Math.Max(10, p.Value),
            AirportPartKind.Terminal => p.Value > 800 ? 25f : 14f,
            AirportPartKind.FireStation => 11f,
            AirportPartKind.Hangar => 28f,
            AirportPartKind.FuelFarm => 15f,
            AirportPartKind.BowserBay => 6f,
            AirportPartKind.Windsock => 4.6f,
            AirportPartKind.GseYard => 6f,
            AirportPartKind.Stand => (p.Stand == StandKind.Contact || p.Stand == StandKind.Mars) && !AirportCargo.IsFreighterStand(p) ? 6f : 0f,
            _ => AtcParts.Is(p.Kind) ? AtcParts.HeightOf(p) : AirportCargo.Is(p.Kind) ? AirportCargo.HeightOf(p) : AirportTerminals.HeightOf(p),   // issue #1418, #1421, #1416
        };

        /// <summary>Whether a part may stand on the runway strip (frangible, or ground level: decision AR2).</summary>
        public static bool Frangible(AirportPart p) =>
            p.Kind == AirportPartKind.Runway || p.Kind == AirportPartKind.Taxiway || p.Kind == AirportPartKind.Windsock ||
            p.Kind == AirportPartKind.HydrantLine || p.Kind == AirportPartKind.FuelPipeline || p.Kind == AirportPartKind.ServiceRoad || AtcParts.Frangible(p);

        internal static bool IsBuilding(AirportPart p) =>
            p.Kind == AirportPartKind.Terminal || p.Kind == AirportPartKind.Tower || p.Kind == AirportPartKind.FireStation ||
            p.Kind == AirportPartKind.Hangar || p.Kind == AirportPartKind.FuelFarm || p.Kind == AirportPartKind.BowserBay ||
            p.Kind == AirportPartKind.DeIcingPad || p.Kind == AirportPartKind.FuelRack || p.Kind == AirportPartKind.GseYard || AirportTerminals.IsBuilding(p.Kind) || AtcParts.IsBuilding(p) ||
            AirportCargo.HasFootprint(p.Kind);

        /// <summary>The corners of a part's footprint in the runway frame (along, right): a building's or stand's rectangle, a line's points, an apron's polygon.</summary>
        public static List<(float along, float right)> Outline(in AirportRunway runway, AirportPart p)
        {
            var list = new List<(float along, float right)>();
            if (p.Kind == AirportPartKind.Stand || IsBuilding(p) || p.Kind == AirportPartKind.Windsock)
            {
                (float w, float d) = p.Kind == AirportPartKind.Stand ? AirportPartCatalog.StandSize(p) : AirportPartCatalog.Size(p);
                double h = p.HeadingDeg * Math.PI / 180;
                float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), rx = fz, rz = -fx;
                (float x, float z) = p.At;
                foreach ((float sa, float sb) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                {
                    float cx = x + rx * w * 0.5f * sa + fx * d * 0.5f * sb, cz = z + rz * w * 0.5f * sa + fz * d * 0.5f * sb;
                    runway.ToLocal(cx, cz, out float a, out float r);
                    list.Add((a, r));
                }

                return list;
            }

            foreach ((float x, float z) q in p.Points)
            {
                runway.ToLocal(q.x, q.z, out float a, out float r);
                list.Add((a, r));
            }

            return list;
        }

        /// <summary>
        /// Checks an airport of parts laid out as <paramref name="layout"/>
        /// (<see cref="AirportLayout.Plan"/> set). <paramref name="climate"/> (null:
        /// none known) adds the wind and length checks. Refusals first, then
        /// warnings, each in part order.
        /// </summary>
        public static List<AirportFinding> Check(AirportLayout layout, Climate climate = null, AerodromeRules rules = null)
        {
            var found = new List<AirportFinding>();
            if (layout?.Plan == null) return found;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AirportPlan plan = layout.Plan;
            AirportRunway rw = layout.Runway;
            void Warn(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Warn, m, id, args));
            void Refuse(string m, int id) => found.Add(new AirportFinding(FindingLevel.Refuse, m, id));

            // ---- the runway
            int runways = plan.Count(AirportPartKind.Runway);
            AirportPart runway = plan.First(AirportPartKind.Runway);
            if (runways == 0)
            {
                Refuse(Translations.Mark("An airport needs a runway."), 0);
                return found;
            }

            int code = AerodromeCode.NumberOfLength(rw.LengthM);
            ApproachKind approach = runway.BestApproach;
            float strip = AerodromeCode.StripHalfWidth(code, approach, r);
            float half = rw.LengthM * 0.5f;

            // Each runway's strip and end safety areas (issue #1419: every runway, each in its own frame).
            foreach (LaidRunway lr in layout.Runways)
            {
                AirportPart own = lr.Part ?? runway;
                CheckStrip(found, plan, lr.Geometry, own, r);
            }

            if (climate != null)
            {
                // The system's usability (Annex 14: 95 % for the runways together, issue #1419).
                var headings = new List<(double, double)>();
                foreach (LaidRunway lr in layout.Runways) headings.Add((lr.Geometry.HeadingDeg, AerodromeCode.CrosswindLimitKt(lr.Geometry.LengthM, r)));
                double usable = RunwayPerformance.Usability(climate, headings);
                if (usable * 100 < r.UsabilityPreferredPct)
                {
                    // TRANSLATORS: A check of the airport tool: crosswinds close the runway too often; {0} is a percentage.
                    Warn(Translations.Mark("Crosswinds: usable only {0}% of the time."), runway.Id, Math.Round(usable * 100));
                }
            }

            CheckRunwayPairs(found, layout, r);

            // ---- the taxiways
            foreach (AirportPart p in plan.Of(AirportPartKind.Taxiway))
            {
                if (p.Points.Count < 2) continue;
                if (p.Has(AirportPart.RapidExit))
                {
                    // Against the runway it leaves (the nearest, issue #1419).
                    float angle = TaxiNetwork.ExitAngle(layout.NearestRunway(p.Points[0].x, p.Points[0].z).Geometry, p.Points);
                    if (angle < AerodromeCode.RapidExitMinDeg - 0.5f || angle > AerodromeCode.RapidExitMaxDeg + 0.5f)
                    {
                        // TRANSLATORS: A check of the airport tool: a rapid exit taxiway leaves the runway at the wrong angle.
                        Warn(Translations.Mark("A rapid exit should leave the runway at 25° to 45°."), p.Id);
                    }

                    continue;
                }

                // Against every runway it runs beside (issue #1419).
                bool told = false;
                foreach (LaidRunway lr in layout.Runways)
                {
                    if (told) break;
                    AirportRunway g = lr.Geometry;
                    ApproachKind ga = (lr.Part ?? runway).BestApproach;
                    float need = AerodromeCode.TaxiwayToRunway(p.Letter, AerodromeCode.NumberOfLength(g.LengthM), ga != ApproachKind.Visual, r);
                    if (need <= 0f) continue;
                    float gHalf = g.LengthM * 0.5f;
                    for (int i = 0; i + 1 < p.Points.Count; i++)
                    {
                        g.ToLocal(p.Points[i].x, p.Points[i].z, out float a0, out float r0);
                        g.ToLocal(p.Points[i + 1].x, p.Points[i + 1].z, out float a1, out float r1);
                        float da = Math.Abs(a1 - a0), dr = Math.Abs(r1 - r0);
                        // Only a stretch running with the runway (within 15°) and beside it.
                        if (da < 1f || dr / da > 0.27f || Math.Max(a0, a1) < -gHalf || Math.Min(a0, a1) > gHalf) continue;
                        float off = Math.Min(Math.Abs(r0), Math.Abs(r1));
                        if (off < need * r.TaxiwaySeparationLimitShare)
                        {
                            // TRANSLATORS: A check of the airport tool: a taxiway is too close to the runway.
                            Refuse(Translations.Mark("This taxiway is too close to the runway."), p.Id);
                            told = true;
                            break;
                        }

                        if (off < need)
                        {
                            // TRANSLATORS: A check of the airport tool: a taxiway is closer to the runway than recommended.
                            Warn(Translations.Mark("This taxiway is closer to the runway than recommended."), p.Id);
                            told = true;
                            break;
                        }
                    }
                }
            }

            // Buildings clear of the taxiways (the object clearance of each taxiway's letter).
            foreach (AirportPart b in plan.Parts)
            {
                if (!IsBuilding(b) || b.Kind == AirportPartKind.DeIcingPad) continue;
                (float w, float d) = AirportPartCatalog.Size(b);
                float radius = Math.Min(w, d) * 0.5f;
                foreach (AirportPart t in plan.Of(AirportPartKind.Taxiway))
                {
                    if (DistanceToLine(b.At, t.Points) < AerodromeCode.TaxiwayToObject(t.Letter) + radius * 0.5f)
                    {
                        // TRANSLATORS: A check of the airport tool: a building is too close to a taxiway's centre line.
                        Refuse(Translations.Mark("It stands too close to a taxiway."), b.Id);
                        break;
                    }
                }
            }

            // ---- the stands
            List<AirportPart> stands = plan.Stands();
            for (int i = 0; i < stands.Count; i++)
            {
                List<(float, float)> a = Outline(rw, stands[i]);
                for (int j = i + 1; j < stands.Count; j++)
                {
                    // An old airport's 40 m rows of 45 m stands stay legal (decision AC2).
                    if (stands[i].Has(AirportPart.LegacySize) && stands[j].Has(AirportPart.LegacySize)) continue;
                    if (Overlap(a, Outline(rw, stands[j]), 0.5f))
                    {
                        // TRANSLATORS: A check of the airport tool: two aircraft stands overlap.
                        Refuse(Translations.Mark("Two stands overlap."), stands[j].Id);
                    }
                }

                (float width, float depth) = AirportPartCatalog.StandSize(stands[i]);
                double h = stands[i].HeadingDeg * Math.PI / 180;
                (float x, float z) tail = (stands[i].At.x - (float)Math.Sin(h) * depth * 0.5f, stands[i].At.z - (float)Math.Cos(h) * depth * 0.5f);
                bool reached = false;
                foreach (AirportPart t in plan.Parts)
                {
                    if (t.Kind == AirportPartKind.Taxiway && DistanceToLine(tail, t.Points) < StandReachM) reached = true;
                    else if (t.Kind == AirportPartKind.Apron && t.Points.Count >= 3 && InsidePolygon(t.Points, tail)) reached = true;
                    if (reached) break;
                }

                // TRANSLATORS: A check of the airport tool: no taxiway or apron reaches an aircraft stand.
                if (!reached) Warn(Translations.Mark("No taxiway or apron reaches this stand."), stands[i].Id);
            }

            // ---- the fire cover
            FireCover fire = Fire(layout, long.MinValue, r);
            if (fire.StationCategory == 0)
            {
                // TRANSLATORS: A check of the airport tool: no fire station, so only the smallest planes may use it.
                Warn(Translations.Mark("No fire station: only light aircraft may use it."), 0);
            }
            else if (fire.DriveSeconds > r.FireLimitS)
            {
                // TRANSLATORS: A check of the airport tool: the fire station is too far from the runway; {0} is minutes, {1} the fire category it may still claim.
                Warn(Translations.Mark("The fire station is more than {0} minutes from the runway: category {1} at most."), plan.First(AirportPartKind.FireStation)?.Id ?? 0, Math.Round(r.FireLimitS / 60.0, 1), fire.Category);
            }
            else if (fire.DriveSeconds > r.FirePreferredS)
            {
                // TRANSLATORS: A check of the airport tool: the fire station is farther from the runway than recommended; {0} is minutes.
                Warn(Translations.Mark("The fire station is more than {0} minutes from the runway."), plan.First(AirportPartKind.FireStation)?.Id ?? 0, Math.Round(r.FirePreferredS / 60.0, 1));
            }

            // ---- air traffic control and the navigation aids (issue #1418: the tower's view over every runway, the tiers, each runway end's kit, the zones)
            AtcSiting.Check(layout, r, found);

            // ---- the soft height layer (it also raises the minima: AtcSiting.Survey)
            foreach (AirportPart b in plan.Parts)
            {
                float height = HeightOf(b);
                if (height <= 0f || b.Kind == AirportPartKind.Windsock || b.Kind == AirportPartKind.FuelFarm || AtcParts.Frangible(b)) continue;   // a farm's is AirportFuel.Check's (a limit); a glide path has to stand there (#1448)
                // Under each runway's transitional surface (issue #1419).
                foreach (LaidRunway lr in layout.Runways)
                {
                    AirportRunway g = lr.Geometry;
                    float gHalf = g.LengthM * 0.5f;
                    float gStrip = AerodromeCode.StripHalfWidth(AerodromeCode.NumberOfLength(g.LengthM), (lr.Part ?? runway).BestApproach, r);
                    float nearest = float.MaxValue;
                    foreach ((float a, float rr) in Outline(g, b))
                    {
                        if (a >= -gHalf && a <= gHalf) nearest = Math.Min(nearest, Math.Abs(rr));
                    }

                    if (nearest == float.MaxValue || nearest < gStrip) continue;
                    if (height > (nearest - gStrip) * TransitionalSlope)
                    {
                        // TRANSLATORS: A check of the airport tool: a building rises through the sloping surface that keeps the sides of the runway clear.
                        Warn(Translations.Mark("It rises through the runway's transitional surface."), b.Id);
                        break;
                    }
                }
            }

            // The terminal's own checks (issue #1416).
            AirportTerminals.Check(layout, found, r);

            found.AddRange(AirportFuel.Check(layout, r));   // issue #1420

            // ---- ground handling (#1417 follow-up): apron roads, yards, handlers
            AirportHandling.Check(layout, found, r);

            // ---- cargo sheds, their rooms, docks and freighter stands (issue #1421)
            AirportCargo.Check(layout, found, r);

            // The heliport pads of the plan (#1423), if it has any.
            if (plan.Count(AirportPartKind.HeliPad) > 0) HeliportReview.Check(plan, found, r);

            // One finding of a kind for a part, however many runways see it.
            var seen = new HashSet<(FindingLevel, string, int)>();
            found.RemoveAll(f => !seen.Add((f.Level, f.English, f.PartId)));
            found.Sort((x, y) => x.Level != y.Level ? y.Level.CompareTo(x.Level) : x.PartId.CompareTo(y.PartId));
            return found;
        }

        /// <summary>One runway's strip and runway end safety areas: only frangible things on the strip, nothing in the safety areas (each runway in its own frame, issue #1419).</summary>
        static void CheckStrip(List<AirportFinding> found, AirportPlan plan, in AirportRunway rw, AirportPart runway, AerodromeRules r)
        {
            int code = AerodromeCode.NumberOfLength(rw.LengthM);
            ApproachKind approach = runway.BestApproach;
            float strip = AerodromeCode.StripHalfWidth(code, approach, r);
            float stripEnd = AerodromeCode.StripEnd(code, approach);
            float half = rw.LengthM * 0.5f;
            float resaHalf = AirportPartCatalog.WidthOf(runway, code);   // a RESA twice the runway's width (Annex 14 §3.5.4)
            foreach (AirportPart p in plan.Parts)
            {
                if (Frangible(p) || p.Kind == AirportPartKind.Apron) continue;
                List<(float along, float right)> outline = Outline(rw, p);
                if (outline.Count == 0) continue;
                float minA = float.MaxValue, maxA = float.MinValue, minR = float.MaxValue, maxR = float.MinValue;
                foreach ((float a, float rr) in outline)
                {
                    minA = Math.Min(minA, a);
                    maxA = Math.Max(maxA, a);
                    minR = Math.Min(minR, rr);
                    maxR = Math.Max(maxR, rr);
                }

                bool acrossStrip = minR < strip && maxR > -strip;
                bool alongStrip = minA < half + stripEnd && maxA > -half - stripEnd;
                if (acrossStrip && alongStrip)
                {
                    // TRANSLATORS: A check of the airport tool: something solid stands on the runway's strip, the cleared ground either side of it.
                    found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("It stands on the runway strip: only frangible things may."), p.Id));
                    continue;
                }

                // The runway end safety areas beyond the strip's ends.
                bool acrossResa = minR < resaHalf && maxR > -resaHalf;
                foreach (float sign in new[] { -1f, 1f })
                {
                    float from = half + stripEnd, limit = from + (float)r.ResaLimitM, preferred = from + (float)r.ResaPreferredM;
                    float near = sign > 0 ? minA : -maxA, far = sign > 0 ? maxA : -minA;
                    if (!acrossResa || far < from) continue;
                    // TRANSLATORS: A check of the airport tool: the runway end safety area, the clear ground beyond the runway's end.
                    if (near < limit) found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("It stands in the runway end safety area."), p.Id));
                    // TRANSLATORS: A check of the airport tool: the runway end safety area is shorter than recommended.
                    else if (near < preferred) found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("The runway end safety area is shorter than recommended."), p.Id));
                }
            }
        }

        /// <summary>
        /// The runways together (issue #1419, decision AC11): parallels nearer
        /// than the visual spacing are refused; a pair meant for segregated use
        /// that is too close for it is told; and so is an airport whose runways
        /// take no arrivals, or no departures.
        /// </summary>
        static void CheckRunwayPairs(List<AirportFinding> found, AirportLayout layout, AerodromeRules r)
        {
            IReadOnlyList<LaidRunway> all = layout.Runways;
            if (all.Count < 2) return;
            bool arrivals = false, departures = false;
            foreach (LaidRunway lr in all)
            {
                arrivals |= lr.Use != RunwayUse.Departures;
                departures |= lr.Use != RunwayUse.Arrivals;
            }

            // TRANSLATORS: A check of the airport tool: every runway is set for take-offs only.
            if (!arrivals) found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("No runway takes arrivals."), 0));
            // TRANSLATORS: A check of the airport tool: every runway is set for landings only.
            if (!departures) found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("No runway takes departures."), 0));
            for (int i = 0; i < all.Count; i++)
            {
                Runway a = all[i].ToFlightRunway();
                for (int j = i + 1; j < all.Count; j++)
                {
                    Runway b = all[j].ToFlightRunway();
                    RunwayPair pair = RunwayLayout.Pair(a, b, true, r.Runways);
                    int id = all[j].PartId;
                    if (pair.Link == RunwayLink.TooClose)
                    {
                        // TRANSLATORS: A check of the airport tool: two parallel runways are too close together to be used at once.
                        found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("These runways are too close side by side."), id));
                        continue;
                    }

                    bool segregated = (a.Use == RunwayUse.Arrivals && b.Use == RunwayUse.Departures) || (a.Use == RunwayUse.Departures && b.Use == RunwayUse.Arrivals);
                    if (segregated && pair.Parallel && pair.Link != RunwayLink.Segregated && pair.Link != RunwayLink.Independent)
                    {
                        // TRANSLATORS: A check of the airport tool: one parallel runway is for landings and the other for take-offs, but they are too close for both at once.
                        found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("Too close for landings on one and take-offs on the other at once."), id));
                    }
                }
            }
        }

        /// <summary>Whether any finding refuses.</summary>
        public static bool Refuses(List<AirportFinding> found, out string message)
        {
            foreach (AirportFinding f in found)
            {
                if (f.Level == FindingLevel.Refuse)
                {
                    message = f.English;
                    return true;
                }
            }

            message = null;
            return false;
        }

        /// <summary>
        /// The fire service's cover on <paramref name="day"/>: the best open station's
        /// category, and its drive to the runway's far end (or middle, by the rules):
        /// turn-out plus the network's drive at the rules' speed. Past
        /// <see cref="AerodromeRules.FireLimitS"/> it claims no more than
        /// <see cref="AerodromeRules.FireLateCategory"/>.
        /// </summary>
        public static FireCover Fire(AirportLayout layout, long day, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            var best = new FireCover();
            if (layout?.Plan == null) return best;
            foreach (AirportPart p in layout.Plan.Of(AirportPartKind.FireStation))
            {
                if (day != long.MinValue && !p.IsOpenOn(day)) continue;
                double drive = 0;
                // To the farthest of every open runway (issue #1419).
                foreach (LaidRunway lr in layout.Runways)
                {
                    if (!lr.Primary && lr.Part != null && day != long.MinValue && !lr.Part.IsOpenOn(day)) continue;
                    AirportRunway g = lr.Geometry;
                    if (r.FireToMidpoint)
                    {
                        drive = Math.Max(drive, layout.Network.DriveLength(p.At, (g.CentreX, g.CentreZ)));
                        continue;
                    }

                    for (int end = 0; end < 2; end++)
                    {
                        g.End(end, out float ex, out float ez, out float _);
                        drive = Math.Max(drive, layout.Network.DriveLength(p.At, (ex, ez)));
                    }
                }

                var cover = new FireCover
                {
                    StationCategory = Math.Max(1, p.Value),
                    DriveSeconds = r.FireTurnOutS + drive / (r.FireSpeedKmh / 3.6),
                };
                // An old airport's station, converted, keeps the cover it had (decision AC14).
                cover.Category = cover.DriveSeconds > r.FireLimitS && !p.Has(AirportPart.LegacySize) ? Math.Min(cover.StationCategory, r.FireLateCategory) : cover.StationCategory;
                if (cover.Category > best.Category || (cover.Category == best.Category && (best.StationCategory == 0 || cover.DriveSeconds < best.DriveSeconds))) best = cover;
            }

            return best;
        }

        // ---------------------------------------------------------------- capacity

        /// <summary>A light piston plane (a Cessna 172's size): what a general-aviation airfield plans for when no airliner can use it.</summary>
        public static readonly AircraftDesign LightAircraft = MakeLight();

        static AircraftDesign MakeLight()
        {
            AircraftDesign d = AircraftDesign.Derive(11, 8.3, 4, 0, 65, 500, 1, null);
            d.Avgas = true;
            d.FuelLitresPerKm = 0.25;
            d.RefuelLitresPerMinute = 100;
            return d;
        }

        /// <summary>Movements an hour of a single runway (decision AC7) [E, from FAA AC 150/5060-5's single-runway figures]: with a parallel taxiway 28, 3 more for each rapid exit (two at most), 2 for a non-precision and 4 for a precision approach; without a parallel taxiway (backtracking) 10. The control's tier caps it (issue #1418: <see cref="AtcStatus.RateOf"/>, 10 with a windsock only, 15 with AFIS).</summary>
        public const int RunwayBaseMovements = 28, RunwayBacktrackMovements = 10;

        /// <summary>
        /// What an airport of parts handles on <paramref name="day"/>
        /// (<see cref="long.MinValue"/>: with every part): the largest airliner its
        /// runway, stands and fire cover take; the runway's movements; the stands'
        /// (each by its turnaround, <see cref="Turnaround"/>); the terminals'
        /// passengers; the least of them and what limits it; a year at the busy
        /// hours of its size (decision AC7: 2 000 to 3 300).
        /// </summary>
        public static AirportCapacity Capacity(AirportLayout layout, long day = long.MinValue, Climate climate = null, AerodromeRules rules = null, TerminalAccess access = default,
            double atcStaffing = 1)
        {
            var c = new AirportCapacity();
            if (layout?.Plan == null) return c;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AirportPlan plan = layout.Plan;
            AirportRunway rw = layout.Runway;
            bool Open(AirportPart p) => day == long.MinValue || p.IsOpenOn(day);
            AirportPart runway = plan.First(AirportPartKind.Runway);
            if (runway == null || !Open(runway))
            {
                c.Limit = AirportLimit.Runway;
                return c;
            }

            // The runways: each its own figure (decision AC7), together by how they work with each other (issue #1419, decision AC1).
            // Before the aircraft, for they bound the freighters of an airport with no other planes too (issue #1421).
            var flight = new List<Runway>();
            var own = new List<double>();
            var laid = new List<LaidRunway>();
            foreach (LaidRunway lr in layout.Runways)
            {
                if (!lr.Primary && lr.Part != null && !Open(lr.Part)) continue;
                laid.Add(lr);
                flight.Add(lr.ToFlightRunway());
            }

            // The approach each runway's kit gives (issue #1418, AC10), not only the one declared.
            AtcStatus atc = AtcStatus.Of(plan, day, null, r.Atc);
            bool anyParallel = false;
            for (int i = 0; i < laid.Count; i++)
            {
                LaidRunway lr = laid[i];
                bool parallel = lr.Primary ? layout.Spine.Count >= 2 : HasParallelTaxiway(plan, lr.Geometry, Open);
                anyParallel |= parallel;
                int rets = 0;
                foreach (AirportPart t in plan.Of(AirportPartKind.Taxiway))
                {
                    if (!Open(t) || !t.Has(AirportPart.RapidExit) || t.Points.Count < 1) continue;
                    if (laid.Count == 1 || NearestOf(laid, t.Points[0]) == i) rets++;
                }

                int partId = (lr.Part ?? runway).Id;
                ApproachCategory best = ApproachCategory.Visual;
                foreach (RunwayEndAtc e in atc.Ends)
                {
                    if (e.PartId == partId && e.Category > best) best = e.Category;
                }

                own.Add(parallel
                    ? RunwayBaseMovements + 3 * Math.Min(2, rets) + (best >= ApproachCategory.CatI ? 4 : best == ApproachCategory.NonPrecision ? 2 : 0)
                    : RunwayBacktrackMovements);
            }

            int[] gains = new int[laid.Count];
            int runwayMovements = (int)Math.Floor(RunwayLayout.Movements(flight, own, gains, r.Runways) + 1e-6);
            c.Runways = laid.Count;
            foreach (int g in gains) c.RunwaysAdding += g > 0 ? 1 : 0;
            AirportLimit runwayLimit = anyParallel ? AirportLimit.Runway : AirportLimit.Taxiways;
            // The control's tier and its staff (issue #1418, AC8): a windsock or AFIS caps the rate; understaffed posts lower it.
            int controlled = atc.RateOf(runwayMovements, atcStaffing);
            if (controlled < runwayMovements)
            {
                runwayMovements = controlled;
                runwayLimit = AirportLimit.Tower;
            }

            c.RunwayMovementsPerHour = runwayMovements;

            FireCover fire = Fire(layout, day, r);
            AircraftCategory aircraft = LargestAircraft(layout, day, fire.Category, climate, r);
            AircraftDesign design;
            if (aircraft != null)
            {
                design = AircraftDesign.Of(aircraft);
                c.Aircraft = aircraft.Class;
            }
            else
            {
                // A field no airliner can use plans for light aircraft, if they can.
                design = LightAircraft;
                bool stand = false;
                foreach (AirportPart s in plan.Stands()) stand |= Open(s) && !AirportCargo.IsFreighterStand(s);
                if (!stand || !Admits(layout, runway, CodeLetter.F, Math.Max(2, fire.Category), design, climate, r))
                {
                    c.Limit = AirportLimit.Aircraft;
                    return c;
                }

                c.Aircraft = AircraftClass.Light;
            }

            c.PassengersPerMovement = Math.Max(1, design.Seats * Airports.LoadFactorPct / 100);

            // The stands: each that takes the airliner turns it round in its own time.
            Turnaround.Setting setting = SettingOf(plan, day);
            double standMovements = 0;
            foreach (AirportPart s in plan.Stands())
            {
                if (!Open(s) || AirportCargo.IsFreighterStand(s) || !(layout.Ground?.Opens(s, r) ?? true)) continue;   // no passengers on a freighter stand (#1421)
                CodeLetter letter = s.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)s.Letter) : s.Letter;
                if (!s.Has(AirportPart.LegacySize) && letter < design.Letter) continue;
                Turnaround.Setting here = setting;
                here.Stand = AirportTerminals.BoardsAs(plan, s, day, r);   // a contact stand whose bridges reach no gate boards by bus (#1416)
                here.NoseIn = GroundVehicles.NoseIn(s);   // its tug all the same (#1455)
                here.Bridges = s.Bridges;
                here.Fuel = FuelOf(plan, s, day);
                // Its yard's vehicles, shared at the busiest with every other stand the yard serves (#1417 follow-up).
                here.Pools = layout.Ground?.PoolsFor(s.Id);
                here.Busy = layout.Ground?.PeersOf(s.Id) ?? 0;
                double minutes = Turnaround.Work(design, here, r).Minutes;
                if (minutes > 0) standMovements += 2 * 60 / minutes;
            }

            c.StandMovementsPerHour = (int)Math.Floor(standMovements);
            int terminal = 0;
            foreach (AirportPart t in plan.Of(AirportPartKind.Terminal))
            {
                if (Open(t)) terminal += Math.Max(0, t.Value);
            }

            c.RunwayPassengersPerHour = c.RunwayMovementsPerHour * c.PassengersPerMovement;
            c.StandPassengersPerHour = c.StandMovementsPerHour * c.PassengersPerMovement;

            // A terminal built from parts (issue #1416): its chain of processors, the slowest naming the bottleneck.
            c.Chain = AirportTerminals.Chain(plan, day, c.PassengersPerMovement, Math.Min(c.RunwayPassengersPerHour, c.StandPassengersPerHour), access, r);
            if (c.Chain != null) terminal = (int)Math.Min(int.MaxValue, (long)terminal + c.Chain.PassengersPerHour);
            c.TerminalPassengersPerHour = terminal;
            c.PassengersPerHour = c.RunwayPassengersPerHour;
            c.Limit = runwayLimit;
            if (c.StandPassengersPerHour < c.PassengersPerHour)
            {
                c.PassengersPerHour = c.StandPassengersPerHour;
                c.Limit = AirportLimit.Stands;
            }

            if (c.TerminalPassengersPerHour < c.PassengersPerHour)
            {
                c.PassengersPerHour = c.TerminalPassengersPerHour;
                c.Limit = AirportLimit.Terminal;
            }

            c.MovementsPerHour = c.PassengersPerMovement > 0 ? (c.PassengersPerHour + c.PassengersPerMovement - 1) / c.PassengersPerMovement : 0;
            c.MovementsPerHour = Math.Min(c.MovementsPerHour, Math.Min(c.RunwayMovementsPerHour, c.StandMovementsPerHour));
            c.PassengersPerDay = c.PassengersPerHour * Airports.BusyHoursPerDay;
            c.PassengersPerYear = (long)c.PassengersPerHour * BusyHours(c.PassengersPerHour, r);
            return c;
        }

        /// <summary>The runway (by its place in <paramref name="laid"/>) whose centre line is nearest a point.</summary>
        static int NearestOf(List<LaidRunway> laid, (float x, float z) q)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < laid.Count; i++)
            {
                float d = laid[i].Geometry.DistanceToCentreLine(q.x, q.z);
                if (d < bestD - 1e-3f)
                {
                    bestD = d;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Beyond the first runway (issue #1419): whether taxiways run beside a runway (within 15° and 400 m) along at least 60 % of it.</summary>
        static bool HasParallelTaxiway(AirportPlan plan, in AirportRunway rw, Func<AirportPart, bool> open)
        {
            float half = rw.LengthM * 0.5f, covered = 0f;
            foreach (AirportPart t in plan.Of(AirportPartKind.Taxiway))
            {
                if (!open(t) || t.Has(AirportPart.RapidExit)) continue;
                for (int i = 0; i + 1 < t.Points.Count; i++)
                {
                    rw.ToLocal(t.Points[i].x, t.Points[i].z, out float a0, out float r0);
                    rw.ToLocal(t.Points[i + 1].x, t.Points[i + 1].z, out float a1, out float r1);
                    float da = Math.Abs(a1 - a0), dr = Math.Abs(r1 - r0);
                    if (da < 1f || dr / da > 0.27f || Math.Min(Math.Abs(r0), Math.Abs(r1)) > 400f) continue;
                    covered += Math.Max(0f, Math.Min(half, Math.Max(a0, a1)) - Math.Max(-half, Math.Min(a0, a1)));
                }
            }

            return covered >= rw.LengthM * 0.6f;
        }

        /// <summary>The busy hours a year of an airport of <paramref name="passengersPerHour"/>: the band its year falls in, from the smallest up (decision AC7).</summary>
        public static int BusyHours(int passengersPerHour, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            int hours = r.BusyHoursSmall;
            for (int i = 0; i < 4; i++)
            {
                int next = r.BusyHoursFor((long)passengersPerHour * hours);
                if (next <= hours) break;
                hours = next;
            }

            return hours;
        }

        /// <summary>
        /// The largest airliner (<see cref="Airports.Aircraft"/>) an airport of parts
        /// takes on <paramref name="day"/>: within its runway's letter and the
        /// largest open stand's, the runway long enough (<see cref="RunwayPerformance"/>:
        /// at most a payload cut), and no more than the fire cover's category
        /// (<paramref name="fireCategory"/>). Null when none.
        /// </summary>
        public static AircraftCategory LargestAircraft(AirportLayout layout, long day, int fireCategory, Climate climate = null, AerodromeRules rules = null)
        {
            if (layout?.Plan == null) return null;
            AirportPart runway = layout.Plan.First(AirportPartKind.Runway);
            if (runway == null) return null;
            CodeLetter standLetter = CodeLetter.A;
            bool anyStand = false, legacy = false;
            foreach (AirportPart s in layout.Plan.Stands())
            {
                if ((day != long.MinValue && !s.IsOpenOn(day)) || AirportCargo.IsFreighterStand(s)) continue;
                anyStand = true;
                legacy |= s.Has(AirportPart.LegacySize);
                CodeLetter l = s.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)s.Letter) : s.Letter;
                if (l > standLetter) standLetter = l;
            }

            if (!anyStand) return null;
            AircraftCategory best = null;
            foreach (AircraftCategory a in Airports.Aircraft)
            {
                if (!Admits(layout, runway, legacy ? CodeLetter.F : standLetter, fireCategory, AircraftDesign.Of(a), climate, rules)) continue;
                if (best == null || a.Seats > best.Seats) best = a;
            }

            return best;
        }

        /// <summary>Whether an airport of parts takes an aircraft of <paramref name="d"/>: its runway's letter, the stands' letter, the runway's length (no worse than a payload cut) and the fire category.</summary>
        /// <remarks>With several runways (issue #1419) it takes what any open runway takes (<see cref="AdmitsOn"/>).</remarks>
        public static bool Admits(AirportLayout layout, AirportPart runway, CodeLetter standLetter, int fireCategory, AircraftDesign d, Climate climate = null, AerodromeRules rules = null)
        {
            if (d == null || runway == null) return false;
            if (layout.Runways.Count <= 1) return AdmitsOn(runway, layout.Runway, standLetter, fireCategory, d, climate, rules);
            foreach (LaidRunway r in layout.Runways)
            {
                if (r.Part != null && (r.Open || r.Primary) && AdmitsOn(r.Part, r.Geometry, standLetter, fireCategory, d, climate, rules)) return true;
            }

            return false;
        }

        /// <summary>Whether one runway of an airport of parts takes an aircraft of <paramref name="d"/> (issue #1419): its letter, the stands' letter, its corrected length and the fire category.</summary>
        public static bool AdmitsOn(AirportPart runway, in AirportRunway geometry, CodeLetter standLetter, int fireCategory, AircraftDesign d, Climate climate = null, AerodromeRules rules = null)
        {
            if (d == null || runway == null) return false;
            if (d.Letter > runway.Letter || d.Letter > standLetter) return false;
            if (d.FireCategory > Math.Max(fireCategory, 2)) return false;   // no station at all still takes category 1 and 2 (light aircraft)
            return Fit(geometry, d, climate, rules) != RunwayFit.TooShort;
        }

        /// <summary>How the runway fits a design: its field length corrected for the aerodrome's elevation, reference temperature (the climate's hottest month; ISA without one) and slope.</summary>
        public static RunwayFit Fit(in AirportRunway rw, AircraftDesign d, Climate climate = null, AerodromeRules rules = null)
        {
            double elevation = rw.Elevation;
            double reference = climate != null ? RunwayPerformance.ReferenceTemperature(climate, elevation) : RunwayPerformance.IsaTemperature(elevation);
            double required = RunwayPerformance.RequiredLength(d.FieldLengthM, elevation, reference, Math.Abs(rw.GradientPct), rules);
            return RunwayPerformance.Fit(rw.LengthM, required, rules);
        }

        /// <summary>The turnaround setting an airport's parts give on <paramref name="day"/>: its refuellers, its de-icing pad and (with no vehicle pools drawn yet, decision AS6) enough of every other vehicle.</summary>
        public static Turnaround.Setting SettingOf(AirportPlan plan, long day)
        {
            var s = new Turnaround.Setting { Fuel = FuelSupply.Outside };
            if (plan == null) return s;
            foreach (AirportPart p in plan.Parts)
            {
                if (day != long.MinValue && !p.IsOpenOn(day)) continue;
                if (p.Kind == AirportPartKind.BowserBay) s.Refuellers += Math.Max(1, p.Count);
                if (p.Kind == AirportPartKind.DeIcingPad) s.DeIcingPad = true;
            }

            return s;
        }

        /// <summary>How a stand is fuelled on <paramref name="day"/> (decision AF5): its hydrant pit when a hydrant line and a fuel farm are open, else a refueller when a bowser bay is, else a tanker from outside.</summary>
        public static FuelSupply FuelOf(AirportPlan plan, AirportPart stand, long day)
        {
            bool farm = false, line = false, bay = false;
            foreach (AirportPart p in plan.Parts)
            {
                if (day != long.MinValue && !p.IsOpenOn(day)) continue;
                farm |= p.Kind == AirportPartKind.FuelFarm;
                line |= p.Kind == AirportPartKind.HydrantLine;
                bay |= p.Kind == AirportPartKind.BowserBay;
            }

            if (stand != null && stand.Has(AirportPart.Hydrant) && farm && line) return FuelSupply.Hydrant;
            return bay ? FuelSupply.Bowser : FuelSupply.Outside;
        }

        // ---------------------------------------------------------------- geometry

        static float DistanceToLine((float x, float z) p, IReadOnlyList<(float x, float z)> line)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < line.Count; i++) best = Math.Min(best, TaxiNetwork.Distance(p, line[i], line[i + 1], out float _));
            if (line.Count == 1) best = (float)Math.Sqrt((p.x - line[0].x) * (p.x - line[0].x) + (p.z - line[0].z) * (p.z - line[0].z));
            return best;
        }

        internal static bool InsidePolygon(IReadOnlyList<(float x, float z)> poly, (float x, float z) p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if ((poly[i].z > p.z) != (poly[j].z > p.z) && p.x < (poly[j].x - poly[i].x) * (p.z - poly[i].z) / (poly[j].z - poly[i].z) + poly[i].x) inside = !inside;
            }

            return inside;
        }

        /// <summary>Whether two convex outlines overlap by more than <paramref name="slack"/> metres (separating axes).</summary>
        internal static bool Overlap(List<(float a, float b)> p, List<(float a, float b)> q, float slack)
        {
            foreach (List<(float a, float b)> poly in new[] { p, q })
            {
                for (int i = 0; i < poly.Count; i++)
                {
                    (float a0, float b0) = poly[i];
                    (float a1, float b1) = poly[(i + 1) % poly.Count];
                    float nx = -(b1 - b0), ny = a1 - a0;
                    float len = (float)Math.Sqrt(nx * nx + ny * ny);
                    if (len < 1e-4f) continue;
                    nx /= len;
                    ny /= len;
                    float pMin = float.MaxValue, pMax = float.MinValue, qMin = float.MaxValue, qMax = float.MinValue;
                    foreach ((float a, float b) in p)
                    {
                        float d = a * nx + b * ny;
                        pMin = Math.Min(pMin, d);
                        pMax = Math.Max(pMax, d);
                    }

                    foreach ((float a, float b) in q)
                    {
                        float d = a * nx + b * ny;
                        qMin = Math.Min(qMin, d);
                        qMax = Math.Max(qMax, d);
                    }

                    if (pMax - slack <= qMin || qMax - slack <= pMin) return false;
                }
            }

            return true;
        }
    }
}
