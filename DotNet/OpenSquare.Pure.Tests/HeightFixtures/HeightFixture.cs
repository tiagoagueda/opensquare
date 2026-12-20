using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests.HeightFixtures
{
    /// <summary>
    /// One height fixture (issue #1254): an OSM clip cut by Tools/osm/cut_clips.py and the Copernicus surface model under
    /// it cut by Tools/osm/cut_ground.py (both listed in Tools/osm/height_clips.tsv), loaded as the game loads a real map's
    /// streets (<see cref="OsmStreetNetwork.Load"/>, centred on the clip's box), with the ground read between the surface
    /// model's points as the map does, and the batch's heights planned (<see cref="ImportHeightPlan"/>) with the game's
    /// grade limits and lift per level. What the road editor then does is not here.
    /// </summary>
    public sealed class HeightFixture
    {
        /// <summary>The folder the fixtures are copied to beside the test assembly.</summary>
        public static string Folder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Heights");

        public readonly string Name;
        public readonly OsmStreetNetwork Streets;
        public readonly ImportHeightPlan.Rules Rules;
        public readonly ImportHeightPlan Plan;
        readonly double m_CentreLatitude, m_CentreLongitude;
        readonly double m_South, m_West, m_StepLat, m_StepLon;
        readonly double[,] m_Heights;
        readonly OsmStreetSections m_Sections = new OsmStreetSections();

        /// <summary>From <see cref="Folder"/>, or another folder with a clip and its ground.</summary>
        public HeightFixture(string name, string folder = null)
        {
            Name = name;
            folder ??= Folder;
            string clip = Path.Combine(folder, name + ".osm");
            ReadBounds(clip, out double south, out double west, out double north, out double east);
            m_CentreLatitude = (south + north) * 0.5;
            m_CentreLongitude = (west + east) * 0.5;
            NVector2 min = OsmStreetNetwork.Project(m_CentreLatitude, m_CentreLongitude, west, south);
            NVector2 max = OsmStreetNetwork.Project(m_CentreLatitude, m_CentreLongitude, east, north);
            Streets = OsmStreetNetwork.Load(clip, m_CentreLatitude, m_CentreLongitude, min, max, leftHandTraffic: false);
            m_Heights = ReadGround(Path.Combine(folder, name + ".ground"), out m_South, out m_West, out m_StepLat, out m_StepLon);

            var grades = new Dictionary<OsmStreetProfile, double>();
            Rules = new ImportHeightPlan.Rules
            {
                Ground = Ground,
                Existing = (x, z) => null,
                MaxGrade = piece =>
                {
                    if (grades.TryGetValue(piece.Profile, out double grade)) return grade;
                    grade = MaxGrade(piece);
                    grades[piece.Profile] = grade;
                    return grade;
                },
                LiftPerLevel = _ => LiftOfALevel(),
            };
            Plan = ImportHeightPlan.Make(Streets.Pieces, Rules);
        }

        /// <summary>
        /// The grade the road editor holds a road piece to, as the run the fixture's fault was found in held them (its
        /// audit.tsv: a motorway 4 %, a trunk road and a motorway's slip road 7 %, a trunk road's slip road 8 %), and the
        /// editor's default otherwise. Fixed here rather than read from a ruleset, so the fixture does not move with one.
        /// </summary>
        public double MaxGrade(OsmStreetPiece piece)
        {
            CrossSection section = m_Sections.For(piece.Profile);
            if (section == null) return RoadEngineering.DefaultMaxGrade;
            return section.Class switch
            {
                RoadClass.Motorway => section.Link ? 0.07 : 0.04,
                RoadClass.Trunk => section.Link ? 0.08 : 0.07,
                _ => RoadEngineering.DefaultMaxGrade,
            };
        }

        /// <summary>Half the width of a piece's road, as the import builds it.</summary>
        public float HalfWidth(OsmStreetPiece piece) => m_Sections.For(piece.Profile)?.HalfWidth ?? 6f;

        /// <summary>Whether a piece is a slip road.</summary>
        public bool IsLink(OsmStreetPiece piece) => m_Sections.For(piece.Profile)?.Link ?? false;

        /// <summary>How high a lifted street stands over the ground per level, as the import has it (ImportHeights).</summary>
        static double LiftOfALevel()
        {
            float clearance = 0f;
            for (int c = 0; c <= (int)RoadClass.Trunk; c++) clearance = Math.Max(clearance, RoadEngineering.MinClearance((RoadClass)c));
            return clearance + RoadEngineering.DeckDepth + 0.5f;
        }

        /// <summary>The surface model's height at a map place (metres from the clip's centre, x east, z north), straight between its points.</summary>
        public double Ground(double x, double z)
        {
            double latitude = m_CentreLatitude + z / OsmStreetNetwork.MetresPerDegree;
            double longitude = m_CentreLongitude + x / (OsmStreetNetwork.MetresPerDegree * Math.Cos(latitude * Math.PI / 180.0));
            int rows = m_Heights.GetLength(0), cols = m_Heights.GetLength(1);
            double r = Math.Max(0, Math.Min(rows - 1.000001, (latitude - m_South) / m_StepLat));
            double c = Math.Max(0, Math.Min(cols - 1.000001, (longitude - m_West) / m_StepLon));
            int r0 = (int)Math.Floor(r), c0 = (int)Math.Floor(c);
            double fr = r - r0, fc = c - c0;
            double south = m_Heights[r0, c0] + (m_Heights[r0, c0 + 1] - m_Heights[r0, c0]) * fc;
            double north = m_Heights[r0 + 1, c0] + (m_Heights[r0 + 1, c0 + 1] - m_Heights[r0 + 1, c0]) * fc;
            return south + (north - south) * fr;
        }

        static void ReadBounds(string path, out double south, out double west, out double north, out double east)
        {
            using XmlReader xml = XmlReader.Create(path, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore });
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.Name != "bounds") continue;
                south = double.Parse(xml.GetAttribute("minlat"), CultureInfo.InvariantCulture);
                west = double.Parse(xml.GetAttribute("minlon"), CultureInfo.InvariantCulture);
                north = double.Parse(xml.GetAttribute("maxlat"), CultureInfo.InvariantCulture);
                east = double.Parse(xml.GetAttribute("maxlon"), CultureInfo.InvariantCulture);
                return;
            }

            throw new InvalidDataException(path + ": no <bounds>");
        }

        /// <summary>A .ground file of cut_ground.py: its header line, then rows of heights south to north, each west to east.</summary>
        static double[,] ReadGround(string path, out double south, out double west, out double stepLat, out double stepLon)
        {
            var lines = new List<string>();
            foreach (string line in File.ReadAllLines(path))
            {
                if (line.Length > 0 && line[0] != '#') lines.Add(line);
            }

            string[] head = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            south = double.Parse(head[0], CultureInfo.InvariantCulture);
            west = double.Parse(head[1], CultureInfo.InvariantCulture);
            stepLat = double.Parse(head[2], CultureInfo.InvariantCulture);
            stepLon = double.Parse(head[3], CultureInfo.InvariantCulture);
            int rows = int.Parse(head[4], CultureInfo.InvariantCulture), cols = int.Parse(head[5], CultureInfo.InvariantCulture);
            var heights = new double[rows, cols];
            for (int r = 0; r < rows; r++)
            {
                string[] values = lines[1 + r].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (values.Length != cols) throw new InvalidDataException($"{path}: row {r} has {values.Length} heights, not {cols}");
                for (int c = 0; c < cols; c++) heights[r, c] = double.Parse(values[c], CultureInfo.InvariantCulture);
            }

            return heights;
        }
    }
}
