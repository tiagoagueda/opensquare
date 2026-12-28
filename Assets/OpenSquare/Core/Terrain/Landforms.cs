using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Terrain
{
    /// <summary>A shape the ground of an invented map can take (issue #961): built in code, asked for by a <see cref="Landform"/>. Stored in <c>map.json</c> by number: never renumber.</summary>
    public enum LandformForm
    {
        /// <summary>Fields of sand dunes, their crests across the wind.</summary>
        Dunes = 0,

        /// <summary>Flat-topped hills with a cliff round them, and the buttes left of them.</summary>
        Mesas = 1,

        /// <summary>Rivers that rise on the map are dry beds that run after storms.</summary>
        Wadis = 2,

        /// <summary>Basins with no way out dry to flat pans of salt.</summary>
        SaltFlats = 3,

        /// <summary>U-shaped valleys, cirques and moraines where the last ice age's glaciers lay.</summary>
        Glacial = 4,

        /// <summary>Hollows that drain underground, sinks, springs and deep gorges.</summary>
        Karst = 5,

        /// <summary>Volcanoes: cones with a crater, calderas, and small cones on their flanks.</summary>
        Cones = 6,

        /// <summary>Low ground levelled by lava flows.</summary>
        LavaPlains = 7,

        /// <summary>Wide rivers that wind over their plains, with cut-off bends beside them.</summary>
        Meanders = 8,

        /// <summary>Wide swamps on the low ground by the water.</summary>
        Swamps = 9,

        /// <summary>Deep red earth where rock has weathered in the heat and the rain.</summary>
        Weathering = 10,
    }

    /// <summary>Whether an invented map gets the landforms of its climate and rock (issue #961), a New game choice. Stored in <c>map.json</c> by number: never renumber.</summary>
    public enum LandformsChoice
    {
        /// <summary>None: every map made before the choice.</summary>
        Off = 0,
        On = 1,
    }

    /// <summary>
    /// One landform (issue #961): a package's <c>landforms/*.toml</c>, data and no code. It asks for a shape
    /// (<see cref="Form"/>) where the climate at the weather station lies inside its ranges and, for the shapes that
    /// follow the rock, on the units it names, and says how much of it there is and how big it is. Its public fields
    /// are what a map keeps of it in <c>map.json</c>. Pure; tested in .NET (<c>LandformsTests</c>).
    /// </summary>
    [Serializable]
    public sealed class Landform
    {
        public const string Folder = "landforms/";

        public string Id = string.Empty;

        public LandformForm Form;

        /// <summary>The bedrock it forms on (<see cref="GeologyUnit"/> numbers); empty for any.</summary>
        public int[] Units = Array.Empty<int>();

        /// <summary>How much of the ground that suits it, 0 to 1.</summary>
        public float Share;

        /// <summary>How wide one is, metres; for <see cref="LandformForm.Meanders"/> the length of a bend in river widths.</summary>
        public float Size;

        /// <summary>How high or deep one is, metres; for <see cref="LandformForm.Meanders"/> the swing of a bend in river widths.</summary>
        public float Height;

        /// <summary>For <see cref="LandformForm.Glacial"/>: how much colder the ice age was, °C.</summary>
        public float Cooling;

        /// <summary>For <see cref="LandformForm.Meanders"/>: how much wider the rivers are.</summary>
        public float Widen = 1f;

        /// <summary>English, for the docs and messages. Not kept with the map.</summary>
        [NonSerialized] public string Name = string.Empty;

        /// <summary>Of two landforms with the same shape that both fit, the higher wins.</summary>
        [NonSerialized] public int Priority;

        /// <summary>The climate it forms in: annual mean and warmest month, °C, and yearly rain, mm, at the station.</summary>
        [NonSerialized] public float AnnualMin = -60f, AnnualMax = 60f, WarmestMin = -60f, WarmestMax = 60f, RainMin, RainMax = 20000f;

        public bool On(GeologyUnit unit) => Units == null || Units.Length == 0 || Array.IndexOf(Units, (int)unit) >= 0;

        /// <summary>Whether a climate lies in its ranges.</summary>
        public bool Fits(in CoverClimate climate) =>
            climate.MeanTemperature >= AnnualMin && climate.MeanTemperature <= AnnualMax
            && climate.WarmestMonth >= WarmestMin && climate.WarmestMonth <= WarmestMax
            && climate.Precipitation >= RainMin && climate.Precipitation <= RainMax;

        /// <summary>The words a file uses for <see cref="LandformForm"/>, in the order of their numbers.</summary>
        public static readonly string[] FormWords =
        {
            "dunes", "mesas", "wadis", "salt-flats", "glacial", "karst", "cones", "lava-plains", "meanders", "swamps", "weathering",
        };

        static readonly HashSet<string> s_Keys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "name", "form", "priority", "annual", "warmest", "rain", "units", "share", "size", "height", "cooling", "widen",
        };

        /// <summary>The largest <see cref="Size"/> and <see cref="Height"/> a file may give, metres.</summary>
        public const float MaxSize = 20000f, MaxHeight = 2000f;

        /// <summary>A unit by the name files use: its own in lower case with dashes ("marl-basin"); Unknown when there is none.</summary>
        public static GeologyUnit UnitOf(string word)
        {
            foreach (GeologyUnit unit in GeologyUnits.All)
            {
                if (WordOf(unit) == word) return unit;
            }

            return GeologyUnit.Unknown;
        }

        static string WordOf(GeologyUnit unit)
        {
            string name = unit.ToString();
            var text = new System.Text.StringBuilder(name.Length + 2);
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i])) text.Append('-');
                text.Append(char.ToLowerInvariant(name[i]));
            }

            return text.ToString();
        }

        /// <summary>Reads one file's text; null, with the reason in <paramref name="errors"/>, when it is not sound.</summary>
        public static Landform Parse(string where, string text, List<string> errors)
        {
            Landform Fail(string why)
            {
                errors?.Add($"{where}: {why}");
                return null;
            }

            Dictionary<string, object> root;
            try
            {
                root = TomlLite.Parse(text);
            }
            catch (TomlLite.ParseException e)
            {
                return Fail(e.Message);
            }

            foreach (string key in root.Keys)
            {
                if (!s_Keys.Contains(key)) return Fail($"unknown key '{key}'");
            }

            var landform = new Landform();
            if (!(root.TryGetValue("id", out object id) && id is string idText && Regions.RegionKit.IsId(idText)))
                return Fail("'id' must be 1 to 40 lower case letters, digits and '-', such as \"desert-dunes\"");
            landform.Id = idText;
            if (!(root.TryGetValue("name", out object name) && name is string nameText && nameText.Length > 0 && nameText.Length <= 80))
                return Fail("'name' must be a text of 1 to 80 characters");
            landform.Name = nameText;
            int form = root.TryGetValue("form", out object word) && word is string formText ? Array.IndexOf(FormWords, formText) : -1;
            if (form < 0) return Fail("'form' must be one of " + string.Join(", ", FormWords));
            landform.Form = (LandformForm)form;
            if (root.TryGetValue("priority", out object priority))
            {
                if (!(priority is long p) || p < -1000 || p > 1000) return Fail("'priority' must be a whole number from -1000 to 1000");
                landform.Priority = (int)p;
            }

            if (!Range(root, "annual", -60f, 60f, ref landform.AnnualMin, ref landform.AnnualMax)) return Fail("'annual' must be [lowest, highest], °C from -60 to 60");
            if (!Range(root, "warmest", -60f, 60f, ref landform.WarmestMin, ref landform.WarmestMax)) return Fail("'warmest' must be [lowest, highest], °C from -60 to 60");
            if (!Range(root, "rain", 0f, 20000f, ref landform.RainMin, ref landform.RainMax)) return Fail("'rain' must be [least, most], mm a year from 0 to 20000");
            if (root.TryGetValue("units", out object units))
            {
                if (!(units is List<object> list)) return Fail("'units' must be a list of geology units, such as [\"limestone\"]");
                var known = new int[list.Count];
                for (int k = 0; k < known.Length; k++)
                {
                    GeologyUnit unit = list[k] is string unitText ? UnitOf(unitText) : GeologyUnit.Unknown;
                    if (unit == GeologyUnit.Unknown) return Fail($"'units' names no geology unit: '{list[k]}'");
                    known[k] = (int)unit;
                }

                landform.Units = known;
            }

            if (!Value(root, "share", 0f, 1f, ref landform.Share)) return Fail("'share' must be a number from 0 to 1");
            if (!Value(root, "size", 0f, MaxSize, ref landform.Size)) return Fail("'size' must be a number from 0 to 20000");
            if (!Value(root, "height", 0f, MaxHeight, ref landform.Height)) return Fail("'height' must be a number from 0 to 2000");
            if (!Value(root, "cooling", 0f, 20f, ref landform.Cooling)) return Fail("'cooling' must be °C from 0 to 20");
            if (!Value(root, "widen", 0.5f, 4f, ref landform.Widen)) return Fail("'widen' must be a number from 0.5 to 4");
            return landform;
        }

        /// <summary>What a map keeps of it: a copy with its numbers in steps that any text form gives back exactly, and within their ranges.</summary>
        internal Landform Kept() => new Landform
        {
            Id = Id ?? string.Empty, Form = Form, Units = Units != null ? (int[])Units.Clone() : Array.Empty<int>(),
            Share = Step(Share, 0f, 1f, 1024f), Size = Step(Size, 0f, MaxSize, 16f), Height = Step(Height, 0f, MaxHeight, 16f),
            Cooling = Step(Cooling, 0f, 20f, 16f), Widen = Step(Widen, 0.5f, 4f, 256f), Name = Name, Priority = Priority,
        };

        internal static float Step(float v, float lo, float hi, float steps)
        {
            if (float.IsNaN(v)) return lo;
            v = v < lo ? lo : v > hi ? hi : v;
            return (float)Math.Floor(v * steps + 0.5f) / steps;
        }

        static bool Range(Dictionary<string, object> root, string key, float lo, float hi, ref float min, ref float max)
        {
            if (!root.TryGetValue(key, out object value)) return true;
            if (!(value is List<object> list && list.Count == 2 && Number(list[0], out float a) && Number(list[1], out float b))) return false;
            if (!(a >= lo && b <= hi && a <= b)) return false;
            min = a;
            max = b;
            return true;
        }

        static bool Value(Dictionary<string, object> root, string key, float lo, float hi, ref float number)
        {
            if (!root.TryGetValue(key, out object value)) return true;
            if (!Number(value, out float v) || !(v >= lo && v <= hi)) return false;
            number = v;
            return true;
        }

        static bool Number(object value, out float number)
        {
            switch (value)
            {
                case long l:
                    number = l;
                    return true;
                case double d when !double.IsNaN(d) && !double.IsInfinity(d):
                    number = (float)d;
                    return true;
                default:
                    number = 0f;
                    return false;
            }
        }
    }

    /// <summary>
    /// The landforms a map was made with (issue #961): its own copy of the ones that fitted its climate, and that
    /// climate, kept in <c>map.json</c>. So a package changed later never moves the ground of a map made before.
    /// </summary>
    [Serializable]
    public sealed class LandformSet
    {
        public Landform[] Forms = Array.Empty<Landform>();

        /// <summary>The climate the map was made with: annual mean and warmest month, °C, yearly rain, mm, and the station's height, metres.</summary>
        public float Annual, Warmest, Rain, StationHeight;

        /// <summary>The way the prevailing wind blows to, east and north (not of length 1); both 0 when unknown.</summary>
        public float WindX, WindZ;

        /// <summary>
        /// Whether the map's dunes, salt pans and fresh lava are bare to the simulation too: no stands of trees, no
        /// canopy, no roots (issue #1651). False in every map made before, whose games keep the woods they had there.
        /// </summary>
        public bool TreelessGround;

        public bool IsEmpty => Forms == null || Forms.Length == 0;

        public CoverClimate Climate => new CoverClimate(Annual, Warmest, Rain, StationHeight);

        /// <summary>The landform with a shape, or null.</summary>
        public Landform Of(LandformForm form)
        {
            if (Forms == null) return null;
            foreach (Landform f in Forms)
            {
                if (f != null && f.Form == form) return f;
            }

            return null;
        }

        /// <summary>
        /// The landforms of a climate: for each shape the one of <paramref name="catalog"/> that fits
        /// (<see cref="Landform.Fits"/>) with the highest priority, the later loaded of two alike. Null when none fits.
        /// Only new maps are made from it, so it sets what holds from now on (<see cref="TreelessGround"/>).
        /// </summary>
        public static LandformSet For(LandformCatalog catalog, Sky.Climate climate)
        {
            if (catalog == null || climate == null) return null;
            CoverClimate c = CoverClimate.From(climate);
            var best = new Landform[Landform.FormWords.Length];
            foreach (Landform f in catalog.All)
            {
                if (!f.Fits(c)) continue;
                Landform had = best[(int)f.Form];
                if (had == null || f.Priority >= had.Priority) best[(int)f.Form] = f;
            }

            var kept = new List<Landform>();
            foreach (Landform f in best)
            {
                if (f != null) kept.Add(f.Kept());
            }

            if (kept.Count == 0) return null;

            // The year's wind: each month's, by its speed. The direction is worked out here once and kept, not on every machine.
            double wx = 0, wz = 0;
            for (int m = 0; m < 12; m++)
            {
                double from = climate.WindFrom[m] * Math.PI / 180.0;
                wx -= Math.Sin(from) * climate.WindSpeed[m];
                wz -= Math.Cos(from) * climate.WindSpeed[m];
            }

            double length = Math.Sqrt(wx * wx + wz * wz);
            if (!(length > 1e-3)) length = 1;
            return new LandformSet
            {
                Forms = kept.ToArray(),
                Annual = Landform.Step(c.MeanTemperature, -60f, 60f, 16f), Warmest = Landform.Step(c.WarmestMonth, -60f, 60f, 16f),
                Rain = Landform.Step(c.Precipitation, 0f, 20000f, 16f), StationHeight = Landform.Step(c.StationHeight, -500f, 9000f, 16f),
                WindX = Landform.Step((float)(wx / length), -1f, 1f, 256f), WindZ = Landform.Step((float)(wz / length), -1f, 1f, 256f),
                TreelessGround = true,
            };
        }

        /// <summary>
        /// The landforms a new invented map takes from the loaded packages (<see cref="LandformCatalog.Current"/>):
        /// those of its climate, named as the map names it (null: the default). Null when the settings ask for none.
        /// The menu, where no game's packages are loaded, gives the <paramref name="catalog"/> of those a game would load.
        /// </summary>
        public static LandformSet ForNewMap(in ProceduralSettings settings, string climateName, LandformCatalog catalog = null) =>
            settings.Landforms != LandformsChoice.On ? null
                : For(catalog ?? LandformCatalog.CurrentOrShipped(), Sky.ClimateCatalog.ForMap(null, climateName, Sky.ClimateCatalog.DefaultLatitude, Sky.ClimateCatalog.DefaultLongitude));

        /// <summary>A set read from a file, with what is not known left out and every number within its range; null when nothing is left.</summary>
        public static LandformSet Clean(LandformSet read)
        {
            if (read == null || read.IsEmpty) return null;
            var kept = new List<Landform>();
            var seen = new HashSet<LandformForm>();
            foreach (Landform f in read.Forms)
            {
                if (f == null || (int)f.Form < 0 || (int)f.Form >= Landform.FormWords.Length || !seen.Add(f.Form)) continue;
                kept.Add(f.Kept());
            }

            if (kept.Count == 0) return null;
            return new LandformSet
            {
                Forms = kept.ToArray(), Annual = Landform.Step(read.Annual, -60f, 60f, 16f), Warmest = Landform.Step(read.Warmest, -60f, 60f, 16f),
                Rain = Landform.Step(read.Rain, 0f, 20000f, 16f), StationHeight = Landform.Step(read.StationHeight, -500f, 9000f, 16f),
                WindX = Landform.Step(read.WindX, -1f, 1f, 256f), WindZ = Landform.Step(read.WindZ, -1f, 1f, 256f),
                TreelessGround = read.TreelessGround,
            };
        }
    }

    /// <summary>The landforms of the loaded packages (issue #961): a later package's replaces an earlier one of the same id.</summary>
    public sealed class LandformCatalog
    {
        readonly List<Landform> m_Order = new List<Landform>();

        /// <summary>The running game's landforms; empty until its packages are loaded.</summary>
        public static LandformCatalog Current { get; set; } = new LandformCatalog();

        static LandformCatalog s_Shipped;

        /// <summary>
        /// The running game's landforms, or before any game's packages are loaded (a map opened from the command line)
        /// the ones the game ships.
        /// </summary>
        public static LandformCatalog CurrentOrShipped()
        {
            if (Current != null && Current.Count > 0) return Current;
            if (s_Shipped != null) return s_Shipped;
            List<ModPackage> packages = ModSigning.DropInvalid(InstalledPackages.Open(null), ModTrust.Current, new List<string>());
            return s_Shipped = Load(packages.FindAll(p => p.Manifest.IsCore), null);
        }

        public int Count => m_Order.Count;

        public IReadOnlyList<Landform> All => m_Order;

        public void Add(Landform landform)
        {
            if (landform == null) return;
            m_Order.RemoveAll(f => f.Id == landform.Id);
            m_Order.Add(landform);
        }

        /// <summary>Every <c>landforms/*.toml</c> of the packages in load order; a broken file is left out and reported.</summary>
        public static LandformCatalog Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var catalog = new LandformCatalog();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(Landform.Folder, StringComparison.Ordinal) || !path.EndsWith(".toml", StringComparison.Ordinal)) continue;
                    catalog.Add(Landform.Parse($"{package.Id}: {path}", package.ReadText(path), errors));
                }
            }

            return catalog;
        }
    }
}
