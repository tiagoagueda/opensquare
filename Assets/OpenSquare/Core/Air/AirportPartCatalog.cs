using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What each kind of airport part costs, how long it takes to build, its
    /// upkeep, its posts and its model (issue #1415, decisions AN2, AC4, AC13;
    /// docs/AVIATION.md "Parts"). Prices are 2024 euros from the research [E]
    /// unless noted: pavement €150 a m² (runway and taxiway, with shoulders),
    /// apron €200 a m², a passenger bridge €1.6 M, a hydrant pit €1 M built with
    /// its stand (×2.5 retrofitted under a working apron), terminals €3 500 a m²
    /// (one level) and €5 500 (two levels), a tower €8 M to 30 m, €25 M to 50 m
    /// and €60 M above, a fire station €5 M and €1.2 M a tender, a fuel farm
    /// €1 000 a m³ and €2 M, a hangar €1 500 a m². A preset costs the sum of its
    /// parts (AC13). Pure arithmetic in whole cents.
    /// </summary>
    public static class AirportPartCatalog
    {
        public const string Pack = Airports.AirportsPack + "/";

        /// <summary>The model a kind is drawn with unless the part names one (the assets of #1425 fill in those not there yet: the view draws a plain slab or skips them).</summary>
        public static string DefaultAsset(AirportPartKind kind, AirportPart part = null) => kind switch
        {
            AirportPartKind.Runway => Pack + "runway-section",
            AirportPartKind.Taxiway => Pack + "taxiway-section",
            AirportPartKind.Apron => Pack + "apron-tile",
            AirportPartKind.Stand => Pack + "aircraft-stand",
            AirportPartKind.Terminal => Pack + (part != null && part.Value > 800 ? "terminal-large" : "terminal-small"),
            AirportPartKind.Tower => Pack + (part != null && part.Value > 0 && part.Value <= SmallTowerM ? "control-tower-small" : "control-tower"),
            AirportPartKind.FireStation => Pack + (part != null && part.Value > 0 && part.Value <= SmallFireCategory ? "airport-fire-station-small" : "airport-fire-station"),
            AirportPartKind.DeIcingPad => Pack + "deicing-pad",
            AirportPartKind.FuelFarm => Pack + "fuel-farm",
            AirportPartKind.HydrantLine => Pack + "hydrant-pit",
            AirportPartKind.BowserBay => Pack + "bowser-bay",
            AirportPartKind.Hangar => Pack + "hangar",
            AirportPartKind.Windsock => part != null && part.Value > 0 ? AtcParts.LitWindsockAsset : Pack + "windsock",
            // The apron roads and yards (#1417 follow-up) are drawn as slabs (SlabOf) until they have models.
            // The terminal parts (#1416) and air traffic control parts (#1418) have their models; the heliport parts (#1423) are laid out by HeliportPieces and drawn by HeliportView (#1444).
            _ => part != null && AirportTerminals.IsTerminalKind(kind) ? AirportTerminals.DefaultAsset(part) : part != null && AtcParts.Is(kind) ? AtcParts.DefaultAsset(part) : AirportCargo.DefaultAsset(kind, part),   // #1421
        };

        /// <summary>A tower up to this tall, metres, is drawn as the small tower (27 m), a fire station up to this category as the two-bay one (#1425's models).</summary>
        public const int SmallTowerM = 30, SmallFireCategory = 5;

        /// <summary>The footprint of the model a part is drawn with, metres (across its front, deep): a part of another footprint stretches it.</summary>
        public static (float x, float z) ModelSize(AirportPart p) => p.Kind switch
        {
            AirportPartKind.Tower => p.Value > 0 && p.Value <= SmallTowerM ? (15.16f, 10.08f) : (21.91f, 14.08f),
            AirportPartKind.FireStation => p.Value > 0 && p.Value <= SmallFireCategory ? (26f, 28f) : (48f, 34f),
            AirportPartKind.FuelFarm => (95f, 40f),
            AirportPartKind.BowserBay => (26f, 12f),
            _ => AirportTerminals.IsTerminalKind(p.Kind) ? AirportTerminals.ModelSize(p) : AirportCargo.Is(p.Kind) ? AirportCargo.ModelSize(p) : DefaultSize(p),
        };

        /// <summary>A building part's footprint when it gives none, metres (across its front, deep): the models' sizes.</summary>
        public static (float x, float z) DefaultSize(AirportPart p) => p.Kind switch
        {
            AirportPartKind.Terminal => p.Value > 800 ? (244f, 75f) : (83f, 42f),
            AirportPartKind.Tower => p.Value > 0 && p.Value <= SmallTowerM ? (15.16f, 10.08f) : (21.91f, 14.08f),
            AirportPartKind.FireStation => p.Value > 0 && p.Value <= SmallFireCategory ? (26f, 28f) : (48f, 34f),
            AirportPartKind.Hangar => (153f, 61.6f),
            AirportPartKind.Windsock => p.Value > 0 ? (4.8f, 6.07f) : (1.2f, 4.56f),
            AirportPartKind.DeIcingPad => (AerodromeCode.StandWidth(p.Letter) + 20f, AerodromeCode.StandDepth(p.Letter) + 20f),
            AirportPartKind.FuelFarm => AirportFuel.FarmSize(p),
            AirportPartKind.BowserBay => (26f, 12f),
            AirportPartKind.GseYard => AirportHandling.YardSize(p.Value > 0 ? p.Value : AerodromeRules.Current.HandlingYardStands),
            AirportPartKind.FuelRack => (14f, 22f),
            _ => AirportTerminals.IsTerminalKind(p.Kind) ? AirportTerminals.DefaultSize(p) : AtcParts.Is(p.Kind) ? AtcParts.Size(p) : AirportCargo.Is(p.Kind) ? AirportCargo.DefaultSize(p) : HeliportCatalog.Size(p),   // #1416, #1418, #1421, #1423
        };

        /// <summary>The road kind (road preset) apron service roads are (decision AG3; core.roads' presets.toml).</summary>
        public const string ServiceRoadPreset = "core.apron-service-road";

        /// <summary>An apron road's width, metres: its own, else 7 for two lanes or 3.5 for one (<see cref="AirportPart.Count"/> 1).</summary>
        public static float ServiceRoadWidth(AirportPart p) => p.WidthM > 0f ? p.WidthM : p.Count == 1 ? 3.5f : 7f;

        /// <summary>
        /// The plain block the view draws for a piece whose model is not there yet
        /// (the assets of #1425): width across its model's X, depth, height, metres;
        /// zero for a piece that is skipped instead. An apron tile is a 50 m square
        /// of pavement, a holding position a bar across the taxiway, a de-icing pad,
        /// bowser bay or fuel farm its part's footprint (the farm 12 m high, its tanks).
        /// </summary>
        public static (float x, float z, float height) SlabOf(in AirportPiece piece, AirportPart part)
        {
            switch (piece.Kind)
            {
                case AirportPieceKind.Apron: return (50f * piece.ScaleX, 50f * piece.ScaleZ, 0.08f);
                case AirportPieceKind.HoldingPosition: return (1.2f, 23f, 0.03f);
                case AirportPieceKind.HydrantPit: return (1.5f, 1.5f, 0.1f);
                case AirportPieceKind.Navaid: return part != null && part.Kind == AirportPartKind.Gbas ? (6f, 6f, 3f) : (0f, 0f, 0f);   // a GBAS station's cabinets (#1418)
                case AirportPieceKind.DeIcingPad:
                case AirportPieceKind.BowserBay:
                case AirportPieceKind.FuelFarm:
                case AirportPieceKind.GseYard:
                {
                    if (part == null) return (0f, 0f, 0f);
                    (float x, float z) = Size(part);
                    return (x, z, piece.Kind == AirportPieceKind.FuelFarm ? 12f : piece.Kind == AirportPieceKind.BowserBay ? 3f : 0.1f);
                }
                // An apron road's stretch: its length along, its width across (the piece's scale, metres).
                case AirportPieceKind.ServiceRoad: return (AirportLayout.ServiceRoadPieceM * piece.ScaleX, piece.ScaleZ, 0.12f);
                default: return part != null && AirportCargo.Is(part.Kind) ? AirportCargo.SlabOf(piece, part) : AirportTerminals.SlabOf(piece, part);
            }
        }

        /// <summary>The footprint of a building part, metres (its own, or its kind's).</summary>
        public static (float x, float z) Size(AirportPart p)
        {
            if (HeliportCatalog.IsHeliKind(p.Kind)) return HeliportCatalog.Size(p);
            (float dx, float dz) = DefaultSize(p);
            return (p.SizeX > 0f ? p.SizeX : dx, p.SizeZ > 0f ? p.SizeZ : dz);
        }

        /// <summary>A runway's or taxiway's paved width, metres: its own, else its letter's.</summary>
        public static float WidthOf(AirportPart p, int codeNumber = 4)
        {
            if (p.WidthM > 0f) return p.WidthM;
            return p.Kind == AirportPartKind.Runway
                ? AerodromeCode.RunwayWidth(codeNumber, AerodromeCode.OmgwsBand(AerodromeCode.DefaultOmgws(p.Letter)))
                : AerodromeCode.TaxiwayWidth(p.Letter);
        }

        /// <summary>The paved width with its shoulders, metres: a runway of D to F to at least 60 m (Annex 14 §3.2), a taxiway its letter's (§3.10.1).</summary>
        public static float PavedWidthOf(AirportPart p, int codeNumber = 4)
        {
            float w = WidthOf(p, codeNumber);
            if (p.Kind == AirportPartKind.Runway) return p.Letter >= CodeLetter.D ? Math.Max(60f, w + 15f) : w + 10f;
            return Math.Max(w, AerodromeCode.TaxiwayWithShoulders(p.Letter));
        }

        /// <summary>A stand's frontage and depth, metres: 45 by 50 for an old airport's (legacy), else its letter's (decision AC2) with the staging strip at its head; a MARS stand is an E frontage for two C's.</summary>
        public static (float width, float depth) StandSize(AirportPart p, AerodromeRules rules = null)
        {
            if (p.Has(AirportPart.LegacySize)) return (AirportLayout.StandWidthM, AirportLayout.StandDepthM);
            CodeLetter letter = p.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)p.Letter) : p.Letter;
            return (AerodromeCode.StandWidth(letter), AerodromeCode.StandDepth(letter) + (rules ?? AerodromeRules.Current).StagingStripM);
        }

        /// <summary>The area of a polygon, m².</summary>
        public static double Area(IReadOnlyList<(float x, float z)> points)
        {
            double a = 0;
            for (int i = 0; i < points.Count; i++)
            {
                (float x0, float z0) = points[i];
                (float x1, float z1) = points[(i + 1) % points.Count];
                a += (double)x0 * z1 - (double)x1 * z0;
            }

            return Math.Abs(a) * 0.5;
        }

        /// <summary>
        /// What a part costs to build, cents. <paramref name="retrofit"/>: a hydrant pit
        /// put under a stand that is already open costs 2.5 times as much (AF5).
        /// </summary>
        public static long PriceCents(AirportPart p, bool retrofit = false)
        {
            const long euro = 100;
            switch (p.Kind)
            {
                case AirportPartKind.Runway:
                    return (long)Math.Round(p.Length * PavedWidthOf(p, AerodromeCode.NumberOfLength(p.Length)) * 150.0) * euro + 2_000_000 * euro;
                case AirportPartKind.Taxiway:
                    return (long)Math.Round(p.Length * PavedWidthOf(p) * 150.0) * euro;
                case AirportPartKind.Apron:
                    return p.Points.Count >= 3 ? (long)Math.Round(Area(p.Points) * 200.0) * euro : 0;
                case AirportPartKind.Stand:
                {
                    long cost = AirportCargo.IsFreighterStand(p) ? AirportCargo.StandPriceCents() : 300_000 * euro + (p.Stand == StandKind.Contact || p.Stand == StandKind.Mars ? Math.Max(1, (int)p.Bridges) * 1_600_000 * euro : 0);
                    if (p.Has(AirportPart.Hydrant)) cost += (retrofit ? 2_500_000 : 1_000_000) * euro;
                    return cost;
                }
                case AirportPartKind.Terminal:
                {
                    (float x, float z) = Size(p);
                    bool large = p.Value > 800;
                    return (long)Math.Round(x * z * (large ? 2 * 5_500.0 : 3_500.0)) * euro;
                }
                case AirportPartKind.Tower:
                    return (p.Value <= 30 ? 8_000_000 : p.Value <= 50 ? 25_000_000 : 60_000_000) * euro;
                case AirportPartKind.FireStation:
                    return (5_000_000 + 1_200_000L * TendersOf(p)) * euro;
                case AirportPartKind.DeIcingPad:
                {
                    (float x, float z) = Size(p);
                    return ((long)Math.Round(x * z * 200.0) + 2_000_000) * euro;
                }
                case AirportPartKind.FuelFarm:
                    return (2_000_000 + 1_000L * Math.Max(0, p.Value)) * euro;
                case AirportPartKind.HydrantLine:
                    return (long)Math.Round(p.Length * 500.0) * euro;
                case AirportPartKind.BowserBay:
                    return (500_000 + 500_000L * Math.Max(1, p.Count)) * euro;
                case AirportPartKind.Hangar:
                {
                    (float x, float z) = Size(p);
                    return (long)Math.Round(x * z * 1_500.0) * euro;
                }
                case AirportPartKind.Windsock:
                    return (p.Value > 0 ? 40_000 : 20_000) * euro;
                case AirportPartKind.ServiceRoad:
                    // Apron pavement for vehicles, €120 a m² [E].
                    return (long)Math.Round(p.Length * ServiceRoadWidth(p) * 120.0) * euro;
                case AirportPartKind.GseYard:
                {
                    (float x, float z) = Size(p);
                    return ((long)Math.Round(x * z * 200.0) + AirportHandling.YardBaseEuros + AirportHandling.ChargerEuros * Math.Max(0, p.Count)) * euro;
                }
                case AirportPartKind.FuelPipeline:
                case AirportPartKind.FuelRack:
                    return AirportFuel.PriceCents(p);
                default:
                    return AirportTerminals.IsTerminalKind(p.Kind) ? AirportTerminals.PriceCents(p) : AtcParts.Is(p.Kind) ? AtcParts.PriceCents(p) : AirportCargo.Is(p.Kind) ? AirportCargo.PriceCents(p) : HeliportCatalog.PriceCents(p);   // #1416, #1418, #1421, #1423
            }
        }

        /// <summary>A fire station's tenders: its own count, else its category's (<see cref="AerodromeCode.FireVehicles"/>).</summary>
        public static int TendersOf(AirportPart p) => p.Count > 0 ? p.Count : AerodromeCode.FireVehicles(Math.Max(1, p.Value));

        /// <summary>
        /// Days a part takes to build (decision AN2) [E]: a runway 300 days and 5 a
        /// 100 m, a taxiway 90 and 2 a 100 m, an apron 90 and 1 a 1 000 m², a stand
        /// 45 and 30 a bridge, a terminal 240 and a day a 50 m² (at most 900), a
        /// tower 360, a fire station 240, a de-icing pad 120, a fuel farm 270, a
        /// hydrant line 60, a bowser bay 30, a hangar 300, a windsock 3.
        /// </summary>
        public static int BuildDays(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.Runway: return 300 + (int)(p.Length / 100f * 5f);
                case AirportPartKind.Taxiway: return 90 + (int)(p.Length / 100f * 2f);
                case AirportPartKind.Apron: return 90 + (int)(p.Points.Count >= 3 ? Area(p.Points) / 1_000.0 : 0);
                case AirportPartKind.Stand: return 45 + 30 * (!AirportCargo.IsFreighterStand(p) && (p.Stand == StandKind.Contact || p.Stand == StandKind.Mars) ? Math.Max(1, (int)p.Bridges) : 0);
                case AirportPartKind.Terminal:
                {
                    (float x, float z) = Size(p);
                    return Math.Min(900, 240 + (int)(x * z / 50f));
                }
                case AirportPartKind.Tower: return 360;
                case AirportPartKind.FireStation: return 240;
                case AirportPartKind.DeIcingPad: return 120;
                case AirportPartKind.FuelFarm: return 270;
                case AirportPartKind.HydrantLine: return 60;
                case AirportPartKind.BowserBay: return 30;
                case AirportPartKind.Hangar: return 300;
                case AirportPartKind.Windsock: return 3;
                case AirportPartKind.ServiceRoad: return 30 + (int)(p.Length / 100f);
                case AirportPartKind.GseYard: return 120;
                case AirportPartKind.FuelPipeline:
                case AirportPartKind.FuelRack: return AirportFuel.BuildDays(p);
                default: return AirportTerminals.IsTerminalKind(p.Kind) ? AirportTerminals.BuildDays(p) : AtcParts.Is(p.Kind) ? AtcParts.BuildDays(p) : AirportCargo.Is(p.Kind) ? AirportCargo.BuildDays(p) : HeliportCatalog.IsHeliKind(p.Kind) ? HeliportCatalog.BuildDays(p) : 30;
            }
        }

        /// <summary>Whether a part's upkeep is a mechanical system's (bridges, hydrants, fuel plant) rather than a building's or pavement's.</summary>
        public static bool Mechanical(AirportPart p) => HeliportCatalog.Mechanical(p) ||
            p.Kind == AirportPartKind.FuelFarm || p.Kind == AirportPartKind.HydrantLine || p.Kind == AirportPartKind.BowserBay ||
            p.Kind == AirportPartKind.FuelPipeline || p.Kind == AirportPartKind.FuelRack ||
            (p.Kind == AirportPartKind.Stand && (((p.Stand == StandKind.Contact || p.Stand == StandKind.Mars) && !AirportCargo.IsFreighterStand(p)) || p.Has(AirportPart.Hydrant))) ||
            AirportTerminals.Mechanical(p) || AtcParts.Mechanical(p) || AirportCargo.Mechanical(p);

        /// <summary>A part's yearly upkeep, cents: its price (or what it would cost, for a converted one) by the rules' rate.</summary>
        public static long UpkeepCentsPerYear(AirportPart p, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            long price = p.CostCents > 0 ? p.CostCents : PriceCents(p);
            return price * (Mechanical(p) ? r.UpkeepMechanicalBp : r.UpkeepBuildingBp) / 10_000;
        }

        /// <summary>
        /// A part's posts by employer (decision AC4) [E]: a runway 10 for the
        /// operator; a stand 20 for the handler; a terminal a quarter of its
        /// busy-hour passengers for the operator and a fifth for the shops; a tower
        /// 6 (to 30 m) or 16 for ATC; a fire station 12 a tender (shifts) for the
        /// operator; a de-icing pad 10 for the handler; a fuel farm 8, a hydrant
        /// line 2 and a bowser bay 3 a refueller for the fuel supplier; a hangar 80
        /// for the operator.
        /// </summary>
        public static void AddPosts(AirportPart p, Dictionary<AirportEmployer, int> into)
        {
            void Add(AirportEmployer e, int n)
            {
                if (n <= 0) return;
                into.TryGetValue(e, out int had);
                into[e] = had + n;
            }

            switch (p.Kind)
            {
                case AirportPartKind.Runway: Add(AirportEmployer.Operator, 10); break;
                case AirportPartKind.Stand: Add(AirportEmployer.Handler, 20); break;
                case AirportPartKind.Terminal:
                    Add(AirportEmployer.Operator, Math.Max(10, p.Value / 4));
                    Add(AirportEmployer.Shops, p.Value / 5);
                    break;
                case AirportPartKind.Tower: Add(AirportEmployer.Atc, p.Value <= 30 ? 6 : 16); break;
                case AirportPartKind.FireStation: Add(AirportEmployer.Operator, 12 * TendersOf(p)); break;
                case AirportPartKind.DeIcingPad: Add(AirportEmployer.Handler, 10); break;
                case AirportPartKind.FuelFarm: Add(AirportEmployer.Fuel, 8); break;
                case AirportPartKind.HydrantLine: Add(AirportEmployer.Fuel, 2); break;
                case AirportPartKind.BowserBay: Add(AirportEmployer.Fuel, 3 * Math.Max(1, p.Count)); break;
                case AirportPartKind.Hangar: Add(AirportEmployer.Operator, 80); break;
                case AirportPartKind.GseYard: Add(AirportEmployer.Handler, AirportHandling.YardPosts(p)); break;
                case AirportPartKind.FuelPipeline:
                case AirportPartKind.FuelRack: Add(AirportEmployer.Fuel, AirportFuel.Posts(p)); break;
                default:
                    if (AirportTerminals.IsTerminalKind(p.Kind)) AirportTerminals.AddPosts(p, into);
                    else if (AtcParts.Is(p.Kind)) AtcParts.AddPosts(p, into);   // issue #1418
                    else if (AirportCargo.Is(p.Kind)) Add(AirportEmployer.Cargo, AirportCargo.Posts(p));   // issue #1421
                    else HeliportCatalog.AddPosts(p, into);
                    break;
            }
        }

        /// <summary>Whether the city pays an employer's wages (decision AC4): the operator, the handler and the fuel supplier when the city runs the airport; ATC only with a contract tower (decision AC6, #1418: the state's service is paid by the landing instead); never the shops or cargo firms.</summary>
        public static bool CityPays(AirportEmployer e, AirportPlan plan)
        {
            bool city = plan == null || plan.Ownership == AirportOwnership.City;
            switch (e)
            {
                case AirportEmployer.Operator:
                case AirportEmployer.Handler:
                case AirportEmployer.Fuel:
                    return city;
                case AirportEmployer.Atc:
                    return plan != null && plan.ContractTower;
                default:
                    return false;
            }
        }
    }
}
