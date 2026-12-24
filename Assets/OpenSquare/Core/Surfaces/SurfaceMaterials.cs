using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>One thing an area or strip can be made of.</summary>
    public sealed class SurfaceMaterial
    {
        /// <summary>Its key in saves and commands: "surface.setts", "paint.white". Never changes.</summary>
        public string Key;

        /// <summary>Its name, marked for translation.</summary>
        public string Name;

        /// <summary>Its Lucide pictogram.</summary>
        public string Icon;

        /// <summary>Drawn as roads laid in this surface are; null for a flat colour.</summary>
        public Surface? Surface;

        /// <summary>The flat colour (red, green, blue, opacity) and gloss, without a <see cref="Surface"/>.</summary>
        public float4 Colour = new float4(1f, 1f, 1f, 1f);
        public float Gloss = 0.1f;

        /// <summary>Cents a square metre, without a <see cref="Surface"/> (whose road price is used).</summary>
        public long CentsPerSquareMetre;

        /// <summary>Whether a plaza may be paved with it: hard enough to walk on in a crowd.</summary>
        public bool PavesPlazas;

        /// <summary>Whether the area and strip tools offer it (paints for road markings are the marking tool's).</summary>
        public bool Offered = true;
    }

    /// <summary>
    /// What the surface layer can lay, by key. The eight surfaces of the paint tool are here; road
    /// marking paints are registered by the marking tool.
    /// </summary>
    public static class SurfaceMaterials
    {
        public const string Asphalt = "surface.asphalt", Concrete = "surface.concrete", Setts = "surface.setts", Calcada = "surface.calcada",
            Pavers = "surface.pavers", Gravel = "surface.gravel", Dirt = "surface.dirt", Grass = "surface.grass";

        static readonly List<SurfaceMaterial> s_All = new List<SurfaceMaterial>();
        static readonly Dictionary<string, SurfaceMaterial> s_ByKey = new Dictionary<string, SurfaceMaterial>();

        static SurfaceMaterials()
        {
            void Add(string key, Surface surface, [Localised] string name, string icon, bool plaza) =>
                Register(new SurfaceMaterial { Key = key, Surface = surface, Name = name, Icon = icon, PavesPlazas = plaza });

            // TRANSLATORS: A surface to paint the ground with (#702). Short text: keep the translation short too
            Add(Pavers, Surface.Pavers, Translations.Mark("Block pavers"), "brick-wall", true);
            // TRANSLATORS: A surface to paint the ground with (#702): small granite cobbles. Short text: keep the translation short too
            Add(Setts, Surface.Setts, Translations.Mark("Setts"), "grid-3x3", true);
            // TRANSLATORS: A surface to paint the ground with (#702): Portuguese pavement of small limestone cubes. Short text: keep the translation short too
            Add(Calcada, Surface.Calcada, Translations.Mark("Calçada"), "gem", true);
            // TRANSLATORS: A surface to paint the ground with (#702). Short text: keep the translation short too
            Add(Concrete, Surface.Concrete, Translations.Mark("Concrete"), "rectangle-horizontal", true);
            // TRANSLATORS: A surface to paint the ground with (#702). Short text: keep the translation short too
            Add(Asphalt, Surface.Asphalt, Translations.Mark("Asphalt"), "route", true);
            // TRANSLATORS: A surface to paint the ground with (#702). Short text: keep the translation short too
            Add(Gravel, Surface.Gravel, Translations.Mark("Gravel"), "mountain", true);
            // TRANSLATORS: A surface to paint the ground with (#702). Short text: keep the translation short too
            Add(Dirt, Surface.Dirt, Translations.Mark("Dirt"), "shovel", false);
            // TRANSLATORS: A surface to paint the ground with (#702). Short text: keep the translation short too
            Add(Grass, Surface.Grass, Translations.Mark("Grass"), "sprout", false);
            Roads.Paint.RoadPaints.Register(); // road marking paints (#1406)
        }

        /// <summary>In the order the tools offer them.</summary>
        public static IReadOnlyList<SurfaceMaterial> All => s_All;

        /// <summary>Adds a material, or replaces the one with the same key.</summary>
        public static void Register(SurfaceMaterial material)
        {
            if (string.IsNullOrEmpty(material?.Key)) throw new ArgumentException("A surface material needs a key.", nameof(material));
            int at = s_All.FindIndex(m => m.Key == material.Key);
            if (at < 0) s_All.Add(material);
            else s_All[at] = material;
            s_ByKey[material.Key] = material;
        }

        /// <summary>The material with this key, or null (a save made with a mod's).</summary>
        public static SurfaceMaterial Of(string key) => key != null && s_ByKey.TryGetValue(key, out SurfaceMaterial m) ? m : null;

        /// <summary>What a square metre costs to lay, cents: a surface's price in the road rules, else the material's own.</summary>
        public static long CentsPerSquareMetre(string key)
        {
            SurfaceMaterial m = Of(key);
            if (m == null) return 0;
            return m.Surface.HasValue ? RoadCostRules.Current.SurfacePerSquareMetreCents[(int)m.Surface.Value] : m.CentsPerSquareMetre;
        }

        /// <summary>What a square metre costs to keep up, cents a year (plazas only; painted ground costs nothing to keep).</summary>
        public static long UpkeepCentsPerSquareMetre(string key) =>
            Of(key)?.Surface is Surface s ? RoadCostRules.Current.SurfaceUpkeepPerSquareMetreCents[(int)s] : 0L;
    }
}
