using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>What a block of a drawn car park is: its colour.</summary>
    public enum CarParkBlockKind : byte
    {
        /// <summary>The ground of a car park.</summary>
        Asphalt,

        /// <summary>The bays' lines.</summary>
        Paint,

        /// <summary>Decks, ramps, columns and parapets.</summary>
        Concrete,

        /// <summary>The stair and lift towers.</summary>
        Tower,

        /// <summary>The lamps' posts.</summary>
        Lamp,
    }

    /// <summary>One block, in its car park's own frame (<see cref="AirportTerminals.World"/>): metres across, ahead and up to its middle, its size, and how it is turned and tilted.</summary>
    public struct CarParkBlock
    {
        public CarParkBlockKind Kind;
        public float Across, Ahead, Up, Width, High, Depth, YawDeg;

        /// <summary>Degrees its far end is raised (a ramp).</summary>
        public float RiseDeg;
    }

    /// <summary>One bay: the middle of a car standing in it, and the way its nose points in the car park's frame, degrees.</summary>
    public struct CarParkBay
    {
        public float Across, Ahead, Up, YawDeg;

        /// <summary>From 0 to 1, the same every time: a bay is taken while the share of cars is above it.</summary>
        public float Rank;
    }

    /// <summary>
    /// An airport's car park as it is drawn (issue #1703; docs/AVIATION.md "Terminals"): laid out in its own footprint
    /// and levels, as big or small as it was drawn. Rows of bays either side of 6 m aisles along its longer side; one
    /// level is asphalt with lamps, more are open decks on columns with parapets, a ramp for each and stair towers.
    /// Bays are laid out only where they can be seen: on the top level and along the sides of the ones below.
    /// Unity-free, no part of the simulation.
    /// </summary>
    public sealed class AirportCarPark
    {
        /// <summary>A bay's length and width, an aisle's width and a level's height, metres (as the models of core.europe-starter's car parks).</summary>
        public const float BayDeepM = 5f, BayWideM = 2.5f, AisleM = 6f, LevelM = 3f;

        /// <summary>How far the ground slab goes down, so it stands on sloping ground, metres; the asphalt's height.</summary>
        const float FootingM = 1.5f, TopM = 0.1f;

        const float SlabM = 0.3f, ParapetM = 1.1f, TowerM = 5f, LampM = 6f;

        /// <summary>The most columns along a row.</summary>
        const int MaxColumns = 60;

        readonly List<CarParkBlock> m_Blocks = new List<CarParkBlock>();
        readonly List<CarParkBay> m_Bays = new List<CarParkBay>();

        /// <summary>Its rows run ahead, not across: it is deeper than wide.</summary>
        readonly bool m_Turned;

        public IReadOnlyList<CarParkBlock> Blocks => m_Blocks;

        public IReadOnlyList<CarParkBay> Bays => m_Bays;

        public int Levels { get; }

        public AirportCarPark(AirportPart part)
        {
            (float w, float d) = AirportPartCatalog.Size(part);
            Levels = AirportTerminals.Levels(part);
            m_Turned = d > w;
            float along = Math.Max(w, d), deep = Math.Min(w, d);
            if (!(deep > 0.5f)) return;

            Add(CarParkBlockKind.Asphalt, 0f, 0f, (TopM - FootingM) * 0.5f, along, TopM + FootingM, deep);

            // Turning aisles at both ends, where there is room for them; the ramps are in them.
            float turning = Levels > 1 || along >= 24f ? AisleM : 0f;
            int bays = Math.Max(0, (int)Math.Floor((along - 1f - 2f * turning) / BayWideM + 1e-3f));
            List<(float middle, int nose)> rows = Rows(deep - 1f, out List<float> between);
            float roof = Height(Levels - 1);
            for (int i = 1; i < Levels; i++) Add(CarParkBlockKind.Concrete, 0f, 0f, Height(i) - SlabM * 0.5f, along, SlabM, deep);
            for (int r = 0; r < rows.Count && bays > 0; r++)
            {
                bool side = r == 0 || r == rows.Count - 1;
                for (int k = 0; k <= bays; k++) Add(CarParkBlockKind.Paint, (k - bays * 0.5f) * BayWideM, rows[r].middle, roof + 0.01f, 0.12f, 0.02f, BayDeepM);
                for (int level = side ? 0 : Levels - 1; level < Levels; level++)
                {
                    for (int k = 0; k < bays; k++) AddBay((k + 0.5f - bays * 0.5f) * BayWideM, rows[r].middle, Height(level), rows[r].nose, r, k, level);
                }
            }

            if (Levels > 1) Building(along, deep, roof, between);
            else Lamps(along, between.Count > 0 ? between : new List<float> { deep * 0.5f - 0.9f });
        }

        /// <summary>The height of a level's floor over the ground.</summary>
        static float Height(int level) => level == 0 ? TopM : level * LevelM;

        /// <summary>The rows of bays across the depth, and the lines between two rows back to back.</summary>
        static List<(float middle, int nose)> Rows(float room, out List<float> between)
        {
            const float module = 2f * BayDeepM + AisleM;
            var rows = new List<(float middle, int nose)>();
            between = new List<float>();
            int whole = (int)Math.Floor(room / module + 1e-3f);
            float left = room - whole * module;
            bool half = left >= BayDeepM + AisleM - 1e-3f, only = whole == 0 && !half && room >= BayDeepM;
            float used = whole * module + (half ? BayDeepM + AisleM : only ? BayDeepM : 0f), at = -used * 0.5f;
            for (int i = 0; i < whole; i++)
            {
                if (i > 0) between.Add(at);
                rows.Add((at + BayDeepM * 0.5f, -1));
                rows.Add((at + module - BayDeepM * 0.5f, 1));
                at += module;
            }

            if (half || only)
            {
                if (whole > 0) between.Add(at);
                rows.Add((at + BayDeepM * 0.5f, -1));
            }

            return rows;
        }

        void Building(float along, float deep, float roof, List<float> between)
        {
            float a = along * 0.5f, d = deep * 0.5f;
            for (int i = 1; i < Levels; i++)
            {
                float up = Height(i) + ParapetM * 0.5f;
                foreach (float s in new[] { -1f, 1f })
                {
                    Add(CarParkBlockKind.Concrete, 0f, s * (d - 0.125f), up, along, ParapetM, 0.25f);
                    Add(CarParkBlockKind.Concrete, s * (a - 0.125f), 0f, up, 0.25f, ParapetM, deep);
                }
            }

            var lines = new List<float>(between) { -d + 0.3f, d - 0.3f };
            int columns = Math.Max(1, Math.Min(MaxColumns, (int)Math.Round((along - 0.6f) / (3f * BayWideM))));
            foreach (float v in lines)
            {
                for (int k = 0; k <= columns; k++) Add(CarParkBlockKind.Concrete, (along - 0.6f) * ((float)k / columns - 0.5f), v, roof * 0.5f, 0.5f, roof, 0.5f);
            }

            // A ramp up to each level in the turning aisles, one end and the other in turn, clear of the towers.
            float run = Math.Max(6f, Math.Min(24f, deep - 2f * TowerM - 1f));
            for (int i = 0; i + 1 < Levels; i++)
            {
                float from = Height(i), rise = Height(i + 1) - from, s = i % 2 == 0 ? -1f : 1f;
                float length = (float)Math.Sqrt(run * run + rise * rise);
                Add(CarParkBlockKind.Concrete, s * (a - 0.5f - AisleM * 0.5f), 0f, from + rise * 0.5f - SlabM * 0.5f, AisleM - 1f, SlabM, length, (float)(Math.Atan2(rise, run) * 180 / Math.PI));
            }

            float tower = Math.Min(TowerM, deep * 0.4f), high = roof + LevelM;
            Add(CarParkBlockKind.Tower, a - tower * 0.5f, d - tower * 0.5f, high * 0.5f, tower, high, tower);
            if (along > 60f) Add(CarParkBlockKind.Tower, -a + tower * 0.5f, -d + tower * 0.5f, high * 0.5f, tower, high, tower);
        }

        void Lamps(float along, List<float> between)
        {
            int n = Math.Max(1, (int)Math.Round(along / 40f));
            foreach (float v in between)
            {
                for (int k = 0; k < n; k++)
                {
                    float u = along * ((k + 0.5f) / n - 0.5f);
                    Add(CarParkBlockKind.Lamp, u, v, TopM + LampM * 0.5f, 0.15f, LampM, 0.15f);
                    Add(CarParkBlockKind.Lamp, u, v, TopM + LampM, 0.4f, 0.12f, 1.6f);
                }
            }
        }

        /// <summary>A block at <paramref name="u"/> along the rows and <paramref name="v"/> across them.</summary>
        void Add(CarParkBlockKind kind, float u, float v, float up, float width, float high, float depth, float rise = 0f) => m_Blocks.Add(new CarParkBlock
        {
            Kind = kind, Across = m_Turned ? v : u, Ahead = m_Turned ? -u : v, Up = up, Width = width, High = high, Depth = depth, YawDeg = m_Turned ? 90f : 0f, RiseDeg = rise,
        });

        void AddBay(float u, float v, float up, int nose, int row, int k, int level)
        {
            unchecked
            {
                uint h = (uint)row * 0x85EBCA77u ^ (uint)k * 0xC2B2AE3Du ^ (uint)level * 0x27D4EB2Fu;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                m_Bays.Add(new CarParkBay
                {
                    Across = m_Turned ? v : u, Ahead = m_Turned ? -u : v, Up = up,
                    YawDeg = (m_Turned ? 90f : 0f) + (nose > 0 ? 0f : 180f), Rank = (h & 0xFFFFu) / 65536f,
                });
            }
        }

        /// <summary>
        /// How many cars an airport's passengers want to park on a full day for each space it has
        /// (<see cref="AirportTerminals.SpacesWanted"/>, as the parking fees). None before it has a car park or passengers.
        /// </summary>
        public static float WantedPerSpace(Airport airport)
        {
            if (airport?.Plan == null) return 0f;
            double spaces = 0;
            foreach (AirportPart p in airport.Plan.Of(AirportPartKind.CarPark))
            {
                if (p.IsOpenOn(airport.Today)) spaces += Math.Max(0, p.Count);
            }

            return spaces > 0 ? (float)(AirportTerminals.SpacesWanted(airport.Capacity) / spaces) : 0f;
        }

        /// <summary>The share of the spaces taken: the day's demand (<see cref="WantedPerSpace"/>) by how full the stands are (<paramref name="busy"/>, 0 to 1).</summary>
        public static float Taken(float wantedPerSpace, float busy) => busy > 0f ? Math.Max(0f, Math.Min(1f, wantedPerSpace * Math.Min(1f, busy))) : 0f;
    }
}
