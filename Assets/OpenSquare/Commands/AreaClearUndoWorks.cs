using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    // The undo of what an area bulldoze took besides props and trees (M13 wave 2; undo kinds 14, 15 and 16): the stops,
    // stations, depots and car parks, the walls and the canals. Each is built again as the ordinary command builds it
    // (its own rules apply, but undo within the minute is free, like every undo: the bulldoze gave nothing back for
    // these, so building them for nothing leaves the city's money as it was before the bulldoze), where it stood and as it was drawn; what hung on it (a stop's
    // lines, a wall's gates, a canal's locks and gates) does not come back. Checked on the simulation's tick, as
    // RestoreAreaPropsCommand; the real minute is the player's machine's to keep (BuildUndo). Each one comes back only
    // when its sender removed it within the window, as noted on every machine (issue #1070, UndoLedger), and once: one that
    // is refused keeps its proof (#2006), and the whole can be tried again as long as nothing of it came back.

    static class AreaRestoreRules
    {
        /// <summary>Why a restore may not go ahead on this tick (marked for translation), or null.</summary>
        public static string TooLate(ulong builtTick, ulong tick) =>
            tick < builtTick || tick - builtTick > UndoBuildCommand.MaxTicks
                ? Translations.Mark("Too late to undo: it was built too long ago.")
                : null;

        /// <summary>What becomes of a restore that put <paramref name="undone"/> back, with something in the way of the rest or not (#2006).</summary>
        public static UndoAnswer AnswerFor(int undone, bool refused) => undone > 0 ? UndoAnswer.Applied : refused ? UndoAnswer.Refused : UndoAnswer.Gone;

        public static string Same(string what, params int[] lengths)
        {
            for (int i = 1; i < lengths.Length; i++)
            {
                if (lengths[i] != lengths[0]) return "The " + what + " lists differ in length";
            }

            return null;
        }

        /// <summary>Whether a flat list of points is the sum of the counts that cut it into lines, each of at least two points.</summary>
        public static string Lines(string what, int[] counts, int points)
        {
            if (counts == null) return "The " + what + " point counts are missing";
            int sum = 0;
            foreach (int c in counts)
            {
                if (c < 2 || c > WaterworksDesign.MaxPoints) return "A " + what + " has " + c + " points";
                sum += c;
            }

            return sum == points ? null : "The " + what + " point counts do not add up to the points";
        }
    }

    /// <summary>Puts back the stops, stations, depots and car parks an area bulldoze took (undo kind 14), each as placing it by hand.</summary>
    public sealed class RestoreAreaStopsCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        /// <summary>Who sent it: only what they removed comes back (issue #1070).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly ulong BuiltTick;

        /// <summary>Each one: its type id, where it stood, its heading, its levels and its ground mitigation (as the number).</summary>
        public readonly string[] Types;
        public readonly float3[] Positions;
        public readonly float[] Yaws;
        public readonly int[] Levels;
        public readonly int[] Mitigations;

        public int Undone { get; private set; }

        /// <summary>Why nothing (or not all) was put back, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public RestoreAreaStopsCommand(ulong builtTick, string[] types, float3[] positions, float[] yaws, int[] levels, int[] mitigations)
        {
            BuiltTick = builtTick;
            Types = types ?? Array.Empty<string>();
            Positions = positions ?? Array.Empty<float3>();
            Yaws = yaws ?? Array.Empty<float>();
            Levels = levels ?? Array.Empty<int>();
            Mitigations = mitigations ?? Array.Empty<int>();
        }

        public string Validate()
        {
            if (Types == null || Positions == null || Yaws == null || Levels == null || Mitigations == null) return "The stops' details are missing";
            string problem = CommandLimits.First(CommandLimits.Count("Types", Types, Core.Roads.AreaSelection.MaxItems),
                AreaRestoreRules.Same("stops'", Types.Length, Positions.Length, Yaws.Length, Levels.Length, Mitigations.Length));
            if (problem != null) return problem;
            foreach (int m in Mitigations)
            {
                if (!Core.Underground.GroundMitigations.IsKnown((Core.Underground.GroundMitigation)m)) return "A ground mitigation is not one the game knows";
            }

            return null;
        }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Permissions.TransportFacilities;
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            foreach (float3 p in Positions) yield return p.xz;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            Answer = UndoAnswer.Gone;
            if ((Reason = AreaRestoreRules.TooLate(BuiltTick, tick)) != null) return;
            bool refused = false;
            for (int i = 0; i < Types.Length; i++)
            {
                // Not one of the same place already (the bulldoze did not in the end remove it, or it was put back by hand).
                if (Simulation.Transport.TransportEditor.FindFacility(entityManager, Positions[i], 0.5f) != Entity.Null) continue;
                var place = new PlaceTransportFacilityCommand(Types[i], Positions[i], Yaws[i], Levels[i], GameSession.IsScenarioEditor,
                    (Core.Underground.GroundMitigation)Mitigations[i]) { Free = true };
                if (!UndoLedger.Holds(entityManager, Issuer, tick, place, out UndoProof proof, out byte[] drawing))
                {
                    Reason ??= UndoLedger.NotYours;
                    continue;
                }

                place.Drawing = drawing;   // a drawn street stop comes back as drawn (#1552)
                bool before = Simulation.Freight.FreightZones.PuttingBack;
                try
                {
                    Simulation.Freight.FreightZones.PuttingBack = true;   // it stood beside a converted yard before (#1363)
                    place.Apply(entityManager, tick);
                }
                finally
                {
                    Simulation.Freight.FreightZones.PuttingBack = before;
                }

                if (place.Placed != Entity.Null)
                {
                    Undone++;
                    UndoLedger.Use(entityManager, proof);
                }
                else
                {
                    // What stands in the way is said first, before what has no proof.
                    if (!refused) Reason = place.Reason ?? Reason;
                    refused = true;
                }
            }

            Answer = AreaRestoreRules.AnswerFor(Undone, refused);
            if (Undone == 0) Reason ??= Translations.Mark("Nothing of it is left to undo.");
        }
    }

    /// <summary>Puts back the walls an area bulldoze took (undo kind 15), each as building it by hand: a flat list of lines.</summary>
    public sealed class RestoreAreaWallsCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        /// <summary>Who sent it: only what they removed comes back (issue #1070).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly ulong BuiltTick;

        /// <summary>Each wall: its kind and retaining type as numbers (-1: none), how many points its line has, and its crest, foot, band and side.</summary>
        public readonly int[] Kinds;
        public readonly int[] Types;
        public readonly int[] PointCounts;
        [Net.AllowNonFinite] public readonly float[] Tops, Foots, Bands;
        public readonly int[] HighSideLeft;

        /// <summary>The lines' points, one wall's after another's.</summary>
        public readonly float2[] Points;

        public int Undone { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public RestoreAreaWallsCommand(ulong builtTick, int[] kinds, int[] types, int[] pointCounts, float[] tops, float[] foots, float[] bands, int[] highSideLeft, float2[] points)
        {
            BuiltTick = builtTick;
            Kinds = kinds ?? Array.Empty<int>();
            Types = types ?? Array.Empty<int>();
            PointCounts = pointCounts ?? Array.Empty<int>();
            Tops = tops ?? Array.Empty<float>();
            Foots = foots ?? Array.Empty<float>();
            Bands = bands ?? Array.Empty<float>();
            HighSideLeft = highSideLeft ?? Array.Empty<int>();
            Points = points ?? Array.Empty<float2>();
        }

        public string Validate()
        {
            if (Kinds == null || Types == null || PointCounts == null || Points == null || Tops == null || Foots == null || Bands == null || HighSideLeft == null) return "The walls' details are missing";
            string problem = CommandLimits.First(CommandLimits.Count("Kinds", Kinds, Core.Roads.AreaSelection.MaxItems),
                CommandLimits.Count("Points", Points, Core.Roads.AreaSelection.MaxItems * WaterworksDesign.MaxPoints),
                AreaRestoreRules.Same("walls'", Kinds.Length, Types.Length, PointCounts.Length, Tops.Length, Foots.Length, Bands.Length, HighSideLeft.Length),
                AreaRestoreRules.Lines("wall", PointCounts, Points.Length));
            if (problem != null) return problem;
            for (int i = 0; i < Kinds.Length; i++)
            {
                if (Kinds[i] < 0 || Kinds[i] > byte.MaxValue || !Enum.IsDefined(typeof(WallKind), (byte)Kinds[i])) return "A wall's kind is not one the game knows";
                if (Types[i] >= 0 && (Types[i] > byte.MaxValue || !Enum.IsDefined(typeof(RetainingType), (byte)Types[i]))) return "A retaining wall's type is not one the game knows";
            }

            return null;
        }

        /// <summary>Each wall as its own build command (null when the lists are not right), to ask what it needs and to apply.</summary>
        List<BuildWallCommand> Builds()
        {
            var builds = new List<BuildWallCommand>();
            if (Validate() != null) return builds;
            int at = 0;
            for (int i = 0; i < Kinds.Length; i++)
            {
                var line = new float2[PointCounts[i]];
                Array.Copy(Points, at, line, 0, line.Length);
                at += line.Length;
                builds.Add(new BuildWallCommand((WallKind)Kinds[i], line, Tops[i], Foots[i], Types[i] < 0 ? (RetainingType?)null : (RetainingType)Types[i],
                    HighSideLeft[i] != 0, Bands[i], GameSession.IsScenarioEditor));
            }

            return builds;
        }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string>();
            foreach (BuildWallCommand build in Builds())
            {
                string permission = build.PermissionIn(em);
                if (permission != null && seen.Add(permission)) yield return permission;
            }
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            foreach (BuildWallCommand build in Builds())
            foreach (float2 at in build.PlacesIn(em)) yield return at;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            Answer = UndoAnswer.Gone;
            if ((Reason = AreaRestoreRules.TooLate(BuiltTick, tick)) != null) return;
            bool refused = false;
            foreach (BuildWallCommand build in Builds())
            {
                if (!UndoLedger.Holds(entityManager, Issuer, tick, build, out UndoProof proof, out byte[] stood))
                {
                    Reason ??= UndoLedger.NotYours;
                    continue;
                }

                build.Free = true;
                build.Before = Simulation.Utilities.StoodBefore.Read(stood); // what was built there since is asked about (#1808)
                build.Apply(entityManager, tick);
                if (build.Built > 0)
                {
                    Undone++;
                    UndoLedger.Use(entityManager, proof);
                }
                else
                {
                    // What stands in the way is said first, before what has no proof.
                    if (!refused) Reason = build.Reason ?? Reason;
                    refused = true;
                }
            }

            Answer = AreaRestoreRules.AnswerFor(Undone, refused);
            if (Undone == 0) Reason ??= Translations.Mark("Nothing of it is left to undo.");
        }
    }

    /// <summary>Puts back the canals an area bulldoze took (undo kind 16), each as digging it by hand: a flat list of lines.</summary>
    public sealed class RestoreAreaCanalsCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        /// <summary>Who sent it: only what they removed comes back (issue #1070).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly ulong BuiltTick;

        /// <summary>Each canal: its bank and use as numbers, and how many points its line has.</summary>
        public readonly int[] Banks;
        public readonly int[] Uses;
        public readonly int[] PointCounts;

        /// <summary>The lines' points, with the width and depth at each, one canal's after another's.</summary>
        public readonly float2[] Points;
        public readonly float[] Widths, Depths;

        public int Undone { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public RestoreAreaCanalsCommand(ulong builtTick, int[] banks, int[] uses, int[] pointCounts, float2[] points, float[] widths, float[] depths)
        {
            BuiltTick = builtTick;
            Banks = banks ?? Array.Empty<int>();
            Uses = uses ?? Array.Empty<int>();
            PointCounts = pointCounts ?? Array.Empty<int>();
            Points = points ?? Array.Empty<float2>();
            Widths = widths ?? Array.Empty<float>();
            Depths = depths ?? Array.Empty<float>();
        }

        public string Validate()
        {
            if (Banks == null || Uses == null || PointCounts == null || Points == null || Widths == null || Depths == null) return "The canals' details are missing";
            string problem = CommandLimits.First(CommandLimits.Count("Banks", Banks, Core.Roads.AreaSelection.MaxItems),
                CommandLimits.Count("Points", Points, Core.Roads.AreaSelection.MaxItems * WaterworksDesign.MaxPoints),
                AreaRestoreRules.Same("canals'", Banks.Length, Uses.Length, PointCounts.Length),
                AreaRestoreRules.Same("canal points'", Points.Length, Widths.Length, Depths.Length),
                AreaRestoreRules.Lines("canal", PointCounts, Points.Length));
            if (problem != null) return problem;
            for (int i = 0; i < Banks.Length; i++)
            {
                if (Banks[i] < 0 || Banks[i] > byte.MaxValue || !Enum.IsDefined(typeof(CanalBank), (byte)Banks[i])) return "A canal's bank is not one the game knows";
                if (Uses[i] < 0 || Uses[i] > byte.MaxValue || !Enum.IsDefined(typeof(CanalUse), (byte)Uses[i])) return "A canal's use is not one the game knows";
            }

            return null;
        }

        List<DigCanalCommand> Digs()
        {
            var digs = new List<DigCanalCommand>();
            if (Validate() != null) return digs;
            int at = 0;
            for (int i = 0; i < Banks.Length; i++)
            {
                int n = PointCounts[i];
                var line = new float2[n];
                var widths = new float[n];
                var depths = new float[n];
                Array.Copy(Points, at, line, 0, n);
                Array.Copy(Widths, at, widths, 0, n);
                Array.Copy(Depths, at, depths, 0, n);
                at += n;
                digs.Add(new DigCanalCommand(line, widths, depths, (CanalBank)Banks[i], (CanalUse)Uses[i], GameSession.IsScenarioEditor));
            }

            return digs;
        }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string>();
            foreach (DigCanalCommand dig in Digs())
            {
                string permission = dig.PermissionIn(em);
                if (permission != null && seen.Add(permission)) yield return permission;
            }
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            foreach (DigCanalCommand dig in Digs())
            foreach (float2 at in dig.PlacesIn(em)) yield return at;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            Answer = UndoAnswer.Gone;
            if ((Reason = AreaRestoreRules.TooLate(BuiltTick, tick)) != null) return;
            bool refused = false;
            foreach (DigCanalCommand dig in Digs())
            {
                if (!UndoLedger.Holds(entityManager, Issuer, tick, dig, out UndoProof proof, out byte[] stood))
                {
                    Reason ??= UndoLedger.NotYours;
                    continue;
                }

                dig.Free = true;
                dig.Before = Simulation.Utilities.StoodBefore.Read(stood); // what was built there since is asked about (#1808)
                dig.Apply(entityManager, tick);
                if (dig.Built > 0)
                {
                    Undone++;
                    UndoLedger.Use(entityManager, proof);
                }
                else
                {
                    // What stands in the way is said first, before what has no proof.
                    if (!refused) Reason = dig.Reason ?? Reason;
                    refused = true;
                }
            }

            Answer = AreaRestoreRules.AnswerFor(Undone, refused);
            if (Undone == 0) Reason ??= Translations.Mark("Nothing of it is left to undo.");
        }
    }
}
