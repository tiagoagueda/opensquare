using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The airport tool's ground handling parts (issue #1417 follow-up;
    /// docs/AVIATION.md "Ground handling"): apron service roads drawn as lines
    /// past the stands' heads (decision AG3: a stand of code C and up opens only
    /// with one), and ground vehicle yards placed by their middle and the way
    /// their gate faces (decision AG4), with the electric share of their fleet
    /// from the submenu. Pictures first; the checks and the money are the
    /// commands'.
    /// </summary>
    public static partial class PathToolsHud
    {
        static readonly int[] s_YardElectric = { 0, 25, 50, 100 };
        static int s_YardElectricPct;
        static bool s_ServiceRoadOneLane;

        /// <summary>Adds the apron road and vehicle yard tools and their submenu options to <paramref name="group"/>.</summary>
        static void AirportHandlingTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add)
        {
            string feature = OpenSquare.Core.Rules.Features.Airport;
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws the road the ground vehicles (tugs, buses, loaders) drive to the stands. Short text: keep the translation short too
            add(ServiceRoadTool(), group, 44, Translations.Mark("Airport: draw an apron road"), IconKind.Road, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places the depot of the ground vehicles that serve the stands. Short text: keep the translation short too
            add(GseYardTool(), group, 44, Translations.Mark("Airport: place a vehicle yard"), IconKind.Freight, feature);

            WorksOption(group, "airport", 403, "transport.airport.option.yard-electric", "The share of a new vehicle yard's fleet that is electric, with charging bays for it: click for the next",
                IconKind.Transformer, () => s_YardElectricPct + " %",
                () => s_YardElectricPct = s_YardElectric[(Array.IndexOf(s_YardElectric, s_YardElectricPct) + 1) % s_YardElectric.Length]);
            WorksOption(group, "airport", 404, "transport.airport.option.road-lanes", "The apron roads drawn: two lanes, or one for a narrow way behind the stands: click for the other",
                IconKind.CurvedRoad, () => s_ServiceRoadOneLane ? "1" : "2", () => s_ServiceRoadOneLane = !s_ServiceRoadOneLane);
        }

        static PathToolSpec ServiceRoadTool() => PartTool("transport.airport.service-road",
            Translations.Mark("Click along the apron road, past the heads of the stands and to the vehicle yards; Enter finishes it. Stands of code C and up open only with one."),
            2, 64, 3.5f, points =>
            {
                AirportPart p = Shape(AirportPartKind.ServiceRoad, points);
                p.Count = s_ServiceRoadOneLane ? 1 : 2;
                return p;
            });

        static PathToolSpec GseYardTool()
        {
            PathToolSpec spec = PartTool("transport.airport.gse-yard",
                Translations.Mark("Click the middle of the vehicle yard, then the way its gate faces, onto an apron road. It serves about ten stands; the submenu sets how much of its fleet is electric."),
                2, 2, 4f, YardPart);
            spec.Make = (points, _) =>
            {
                World world = World.DefaultGameObjectInjectionWorld;
                Core.Air.Airport a = world == null ? null : AirportEditor.Book(world.EntityManager).FindAt(points[0].x, points[0].z);
                return a == null ? null : new AddAirportYardCommand(a.Number, YardPart(points), new YardSetting { ElectricPct = s_YardElectricPct, FleetPct = 100 });
            };
            spec.Result = c => c is AddAirportYardCommand add && (add.Added != 0 || add.Reason != null)
                ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Built.") + Cost(add.Part.CostCents)
                : null;
            return spec;
        }

        static AirportPart YardPart(IReadOnlyList<float3> points)
        {
            float2 d = points[1].xz - points[0].xz;
            var p = new AirportPart
            {
                Kind = AirportPartKind.GseYard,
                HeadingDeg = AirportRunway.NormaliseDegrees(math.degrees(math.atan2(d.x, d.y))),
                Count = AirportHandling.ChargersFor(0, s_YardElectricPct),
            };
            p.Points.Add((points[0].x, points[0].z));
            return p;
        }
    }
}
