using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;

namespace OpenSquare.Core.Dock
{
    /// <summary>
    /// Which tools read each setting of the works' click tools (issue #1719): the airport, heliport, seaplane,
    /// robotaxi, wall and canal tools. All the transport tools share one group, so a setting with no tool of its
    /// own would be in the options card whatever transport tool is in hand; the card shows one only while a tool
    /// listed here is in hand. An option not listed cannot be registered (<see cref="ToolsOf"/>). Unity-free, so
    /// it is tested in .NET (<c>WorksOptionsTests</c>).
    /// </summary>
    public static class WorksOptions
    {
        /// <summary>In a list of tools: the tool of any old airport type, whose id is <c>transport.</c> and the type's, which a package may name as it likes.</summary>
        public const string AirportTypes = "<airport types>";

        const string TransportPrefix = "transport.";
        const string A = "transport.airport.", H = "transport.heli.", S = "transport.sea.", W = "waterworks.";

        /// <summary>Every airport tool: what only shows something of an airport (its terminals' inside, its staff) is there with each of them.</summary>
        static readonly string[] s_EveryAirportTool = { AirportTypes, A + "*" };

        /// <summary>By option id: the tools that read it, by id; a * at the end stands for any ending.</summary>
        static readonly Dictionary<string, string[]> s_Tools = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            // Airports.
            [A + "option.side"] = new[] { AirportTypes, A + "preset.*" },
            [A + "option.stand"] = new[] { A + "stand" },
            [A + "option.letter"] = new[] { A + "runway", A + "taxiway", A + "stand", A + "pier", A + "gate", A + "bus-gate", A + "deicing", A + "cargo-stand" },
            [A + "option.runway-use"] = new[] { A + "runway" },
            [A + "option.runway-approach"] = new[] { A + "runway" },
            // The parts whose ground has a gradient limit (AirportGradients.Refusal): the others are never levelled for.
            [A + "option.level"] = new[]
            {
                A + "preset.*", A + "runway", A + "taxiway", A + "stand",
                A + "cargo-shed", A + "cargo-sort", A + "cargo-mail", A + "cargo-docks", A + "cargo-yard", A + "cargo-stand",
            },
            [A + "option.levels"] = new[] { A + "hall", A + "satellite", A + "car-park" },
            [A + "option.international"] = new[] { A + "hall" },
            [A + "option.processor"] = new[] { A + "processors" },
            [A + "option.step"] = new[] { A + "processors" },
            [A + "option.connector"] = new[] { A + "connector" },
            [A + "option.support"] = new[] { A + "support" },
            [A + "option.tower"] = new[] { A + "tower" },
            [A + "option.firestation"] = new[] { A + "firestation" },
            [A + "option.fuelfarm"] = new[] { A + "fuelfarm" },
            [A + "option.bowserbay"] = new[] { A + "bowserbay" },
            [A + "option.windsock"] = new[] { A + "windsock" },
            [A + "option.lights"] = new[] { A + "lights" },
            [A + "option.rvr"] = new[] { A + "rvr" },
            [A + "option.restricted-kind"] = new[] { A + "restricted" },
            [A + "option.restricted-top"] = new[] { A + "restricted" },
            [A + "option.yard-electric"] = new[] { A + "gse-yard" },
            [A + "option.road-lanes"] = new[] { A + "service-road" },
            [A + "option.inside"] = s_EveryAirportTool,
            [A + "staff.operator"] = s_EveryAirportTool,
            [A + "staff.handler"] = s_EveryAirportTool,
            [A + "staff.atc"] = s_EveryAirportTool,
            [A + "staff.shops"] = s_EveryAirportTool,
            [A + "staff.cargo"] = s_EveryAirportTool,
            [A + "staff.fuel"] = s_EveryAirportTool,
            [A + "staff.tenant"] = s_EveryAirportTool,
            [A + "staff.border"] = s_EveryAirportTool,

            // Heliports: a path drawn by hand is one, whatever a new pad gets.
            [H + "option.length"] = new[] { H + "part.pad", H + "part.stand" },
            [H + "option.paths"] = new[] { H + "part.pad" },
            [H + "option.vertiport"] = new[] { H + "part.pad" },
            [H + "option.charger"] = new[] { H + "part.charger" },
            [H + "option.cap"] = new[] { H + "part.pad" },

            // Seaplanes: only a waterlane begins a base, which keeps the craft it is checked for.
            [S + "option.side"] = new[] { S + "preset.*" },
            [S + "option.span"] = new[] { S + "berth" },
            [S + "option.craft"] = new[] { S + "lane" },

            ["transport.robotaxi.option.service"] = new[] { "transport.robotaxi.area.*" },

            // Walls and canals.
            [W + "option.height"] = new[] { W + "wall.floodwall", W + "wall.levee" },
            [W + "option.quay"] = new[] { W + "wall.quay" },
            [W + "option.retain"] = new[] { W + "wall.retaining" },
            [W + "option.width"] = new[] { W + "canal.navigation", W + "canal.drainage", W + "canal.millrace", W + "canal.stormchannel", W + "canal.reshape" },
            [W + "option.depth"] = new[] { W + "canal.navigation", W + "canal.drainage", W + "canal.millrace", W + "canal.stormchannel", W + "canal.reshape" },
            [W + "option.banks"] = new[] { W + "canal.navigation", W + "canal.drainage", W + "canal.millrace", W + "canal.stormchannel" },
        };

        /// <summary>The options listed.</summary>
        public static IReadOnlyCollection<string> All => s_Tools.Keys;

        /// <summary>Whether an option is one of these.</summary>
        public static bool Lists(string option) => option != null && s_Tools.ContainsKey(option);

        /// <summary>The tools that read an option; an option not listed is refused, so that a new row says whose it is.</summary>
        public static IReadOnlyList<string> ToolsOf(string option) => s_Tools.TryGetValue(option ?? string.Empty, out string[] tools)
            ? tools
            : throw new ArgumentException($"'{option}' is not in WorksOptions: list the tools that read it", nameof(option));

        /// <summary>Whether a tool (by id; null for none in hand) reads an option.</summary>
        public static bool Reads(string option, string tool)
        {
            IReadOnlyList<string> tools = ToolsOf(option);
            if (string.IsNullOrEmpty(tool)) return false;
            foreach (string t in tools)
            {
                if (t == AirportTypes ? IsAirportType(tool)
                    : t.EndsWith("*", StringComparison.Ordinal) ? tool.StartsWith(t.Substring(0, t.Length - 1), StringComparison.Ordinal)
                    : t == tool) return true;
            }

            return false;
        }

        static bool IsAirportType(string tool) => tool.StartsWith(TransportPrefix, StringComparison.Ordinal) && Airports.Type(tool.Substring(TransportPrefix.Length)) != null;
    }
}
