using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Pictures;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Colour in the interface follows the palette (issue #487), so do the 3D views (issue #907), and glyphs are
    /// ids (issue #469). Unity-free: the first tests read the sources under <c>UI/</c> and <c>Presentation/</c>
    /// and fail when a literal colour appears outside the allow lists below.
    /// </summary>
    public class UiColourRulesTests
    {
        // Colours that are art, not meaning, and so are written as literals. A new file or a bigger count fails the test:
        // route the colour through UiColours / ColourPalettes or a token, or add it here with its reason.
        static readonly Dictionary<string, (int count, string why)> AllowedCs = new Dictionary<string, (int, string)>
        {
            ["Common/UiColours.cs"] = (9, "the one place that builds a Unity colour from data, a tone or a number"),
            ["Menu/MapCreation.cs"] = (8, "the new-map preview's relief colours (water, lowland, upland, snow), a picture of ground"),
            ["Menu/CreditsPage.cs"] = (2, "the QR code's two pixel values: white on transparent"),
        };

        // The views' colours that are art or data, not meaning (issue #907), by file and by the line as written (comments
        // left out, spaces squeezed): a new literal fails even in a file listed here. A colour that means something (a tool's
        // preview, a highlight, good or bad) goes through ViewColours and a ViewTone instead, so it follows the palette.
        static readonly Dictionary<string, (string why, string[] lines)> ArtInViews = new Dictionary<string, (string, string[])>
        {
            ["Transport/StationPartsView.cs"] = ("station parts' placeholder boxes until their models land (#1390): concrete grey, glass", new[]
            {
                @"if (s_Placeholder == null) s_Placeholder = CityMaterials.Lit(new Color(0.62f, 0.64f, 0.66f));",
                @"if (s_Glass == null) s_Glass = CityMaterials.Lit(new Color(0.55f, 0.7f, 0.78f), 0.6f);",
            }),
            ["Assets/AssetModels.cs"] = ("lamp and beacon halos; a model's default material and emission off", new[]
            {
                @"s_LampHalo = Halo(glow, ""Lamp halo"", new Color(1f, 0.86f, 0.66f), 1.6f);",
                @"s_BeaconHalo = Halo(glow, ""Beacon halo"", new Color(1f, 0.12f, 0.06f), 2.5f);",
                @"public Material GetDefaultMaterial(bool pointsSupport = false) => Make(Color.white, null, false, 0.5f, 0f, ""Default"");",
                @"Color colour = pbr != null ? pbr.BaseColor.gamma : Color.white;",
                @"m.SetColor(""_EmissionColor"", Color.black);",
            }),
            ["Assets/FountainView.cs"] = ("the fountain's water", new[]
            {
                @"if (s_Material == null) s_Material = Rendering.CityMaterials.Lit(new Color(0.80f, 0.89f, 0.96f), 0.9f);",
            }),
            ["Assets/PlacedAssetPresenter.cs"] = ("a model's own vertex colours, copied when it is cut at the map edge", new[]
            {
                @"if (hasColours) outColours[i] = new Color(r[k], r[k + 1], r[k + 2], r[k + 3]);",
            }),
            ["Assets/ServiceBuildingPresenter.cs"] = ("a stand-in building's stone", new[]
            {
                @"m_StandInMaterial = CityMaterials.Lit(new Color(0.78f, 0.76f, 0.72f));",
            }),
            ["Assets/WeatheredMaterials.cs"] = ("weathered and marked copies of a model's own colours; emission off", new[]
            {
                @"worn.SetColor(BaseColorId, new Color(r, g, b, c.a));",
                @"worn.SetColor(EmissionColorId, Color.black);",
                @"marked.SetColor(BaseColorId, new Color(r, g, b, c.a));",
                @"marked.SetColor(EmissionColorId, Color.black);",
                @"s_Boards.SetColor(BaseColorId, new Color(r, g, b));",
            }),
            ["Buildings/BuildingMeshBuilder.cs"] = ("walls, roofs, glass and building-site materials", new[]
            {
                @"new Color(0.95f, 0.94f, 0.90f), new Color(0.93f, 0.86f, 0.70f), new Color(0.86f, 0.70f, 0.45f),",
                @"new Color(0.80f, 0.52f, 0.40f), new Color(0.78f, 0.79f, 0.80f), new Color(0.72f, 0.80f, 0.86f),",
                @"new Color(0.20f, 0.27f, 0.33f), new Color(0.66f, 0.28f, 0.20f), new Color(0.45f, 0.46f, 0.48f),",
                @"new Color(0.70f, 0.74f, 0.78f), new Color(0.74f, 0.73f, 0.70f), new Color(0.42f, 0.33f, 0.25f),",
                @"new Color(0.95f, 0.75f, 0.15f), new Color(0.28f, 0.34f, 0.40f),",
                @"new Color(0.20f, 0.36f, 0.30f), new Color(0.62f, 0.64f, 0.66f), new Color(0.30f, 0.48f, 0.42f),",
                @"new Color(0.55f, 0.52f, 0.48f),",
            }),
            ["Buildings/BuildingPresenter.cs"] = ("a building style's own wall and roof colours (data)", new[]
            {
                @"return new Color(r, g, b);",
            }),
            ["Buildings/DamageView.cs"] = ("flood marks on walls, in DamageMarks' colours", new[]
            {
                @"m.SetColor(""_BaseColor"", new Color(colour.r, colour.g, colour.b));",
            }),
            ["Buildings/FieldPresenter.cs"] = ("crops, grass and earth through the year", new[]
            {
                @"static Color Quantise(Color c) => new Color(Mathf.Round(c.r * 20f) / 20f, Mathf.Round(c.g * 20f) / 20f, Mathf.Round(c.b * 20f) / 20f, 1f);",
                @"static readonly Color Grass = new Color(0.40f, 0.55f, 0.26f);",
                @"static readonly Color Fallow = new Color(0.52f, 0.52f, 0.32f);",
                @"static readonly Color Stubble = new Color(0.74f, 0.64f, 0.42f);",
                @"static readonly Color Earth = new Color(0.42f, 0.32f, 0.22f);",
                @"static readonly Color Young = new Color(0.50f, 0.60f, 0.30f);",
                @"static readonly Color Watered = new Color(0.20f, 0.50f, 0.16f);",
                @"CropKind.Potatoes => new Color(0.22f, 0.40f, 0.18f),",
                @"CropKind.Vegetables => new Color(0.30f, 0.52f, 0.22f),",
                @"CropKind.Maize or CropKind.Sorghum => new Color(0.30f, 0.46f, 0.16f),",
                @"CropKind.Clover => new Color(0.36f, 0.52f, 0.28f),",
                @"_ => new Color(0.34f, 0.50f, 0.18f),",
                @"CropKind.WinterWheat or CropKind.SpringBarley => new Color(0.86f, 0.74f, 0.38f),",
                @"CropKind.Maize or CropKind.Sorghum => new Color(0.70f, 0.60f, 0.32f),",
                @"CropKind.Potatoes => new Color(0.46f, 0.44f, 0.26f),",
                @"CropKind.Clover => new Color(0.48f, 0.50f, 0.34f),",
                @"CropKind.Grass => new Color(0.52f, 0.60f, 0.30f),",
                @"_ => new Color(0.32f, 0.55f, 0.24f),",
            }),
            ["Buildings/HomeImprovementsView.cs"] = ("the leaves, flowers, wood, stone and railings of improved homes (#660)", new[]
            {
                @"CityMaterials.Lit(new Color(0.24f, 0.40f, 0.18f)),",
                @"CityMaterials.Lit(new Color(0.80f, 0.30f, 0.34f)),",
                @"CityMaterials.Lit(new Color(0.42f, 0.32f, 0.24f)),",
                @"CityMaterials.Lit(new Color(0.78f, 0.77f, 0.74f)),",
                @"CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f), 0.4f),",
            }),
            ["Debugging/CameraDemoTargets.cs"] = ("a debug scene's paint", new[]
            {
                @"Color[] paint = { new Color(0.75f, 0.12f, 0.1f), new Color(0.1f, 0.3f, 0.7f), new Color(0.9f, 0.85f, 0.8f) };",
                @"Color[] clothes = { new Color(0.85f, 0.55f, 0.2f), new Color(0.3f, 0.6f, 0.35f), new Color(0.55f, 0.35f, 0.6f), new Color(0.2f, 0.2f, 0.25f) };",
                @"Paint(tower, new Color(0.7f, 0.68f, 0.62f));",
            }),
            ["Districts/DistrictBannersView.cs"] = ("the pale emblems of a focus district's banners (#751)", new[]
            {
                @"void Awake() => m_Pale = CityMaterials.Lit(new Color(0.94f, 0.93f, 0.89f));",
            }),
            ["Rendering/ViewColours.cs"] = ("the one place in the views that builds a Unity colour from a palette colour", new[]
            {
                @"public static Color Of(Rgb colour, float alpha = 1f) => new Color(colour.R, colour.G, colour.B, alpha);",
            }),
            ["Roads/NoiseWallPresenter.cs"] = ("noise wall panels and posts", new[]
            {
                @"m_PanelMaterial = CityMaterials.Lit(new Color(0.47f, 0.55f, 0.50f));",
                @"m_PostMaterial = CityMaterials.Lit(new Color(0.35f, 0.37f, 0.38f));",
            }),
            ["Roads/OverheadWirePresenter.cs"] = ("overhead wires and masts", new[]
            {
                @"m_WireMaterial = CityMaterials.Lit(new Color(0.16f, 0.16f, 0.17f));",
                @"m_MastMaterial = CityMaterials.Lit(new Color(0.42f, 0.45f, 0.46f));",
            }),
            ["Roads/RailSwitchPresenter.cs"] = ("a switch's blades and check rails, its cast frog and point machine", new[]
            {
                @"m_Materials[Steel] = CityMaterials.Lit(new Color(0.62f, 0.60f, 0.58f));",
                @"m_Materials[Frog] = CityMaterials.Lit(new Color(0.33f, 0.31f, 0.30f));",
                @"m_Materials[Machine] = CityMaterials.Lit(new Color(0.52f, 0.53f, 0.50f));",
                @"m_TubeMaterial = CityMaterials.Lit(new Color(0.55f, 0.56f, 0.58f), 0.7f);",
            }),
            ["Roads/RoadMeshPresenter.cs"] = ("asphalt, kerbs, markings, ballast, rails, paving and snow", new[]
            {
                @"static Material LanePaint(float4 c) => CityMaterials.Lit(new Color(c.x, c.y, c.z, c.w), 0.1f);", // the lane colours of RoadPaints
                @"CityMaterials.Lit(new Color(0.95f, 0.78f, 0.12f), 0.3f),",
                @"CityMaterials.Lit(new Color(0.22f, 0.22f, 0.24f)),",
                @"CityMaterials.Lit(new Color(0.62f, 0.61f, 0.58f)),",
                @"CityMaterials.Lit(new Color(0.92f, 0.92f, 0.88f), 0.3f),",
                @"CityMaterials.Lit(new Color(0.43f, 0.40f, 0.36f)),",
                @"CityMaterials.Lit(new Color(0.55f, 0.56f, 0.58f), 0.7f),",
                @"CityMaterials.Lit(new Color(0.36f, 0.52f, 0.28f)),",
                @"CityMaterials.Lit(new Color(0.74f, 0.75f, 0.76f)),",
                @"CityMaterials.Lit(new Color(0.37f, 0.33f, 0.30f)),",
                @"CityMaterials.Lit(new Color(0.56f, 0.52f, 0.45f)),",
                @"CityMaterials.Lit(new Color(0.46f, 0.36f, 0.26f)),",
                @"CityMaterials.Lit(new Color(0.60f, 0.56f, 0.52f)),",
                @"CityMaterials.Lit(new Color(0.86f, 0.84f, 0.79f)),",
                @"static readonly Color AsphaltColor = new Color(0.22f, 0.22f, 0.24f);",
                @"static readonly Color SnowColor = new Color(0.86f, 0.88f, 0.92f);",
                @"if (shader == null) return CityMaterials.Lit(new Color(0.62f, 0.74f, 0.80f), 0.9f);",
            }),
            ["Sky/CursorSpotlight.cs"] = ("the light round the pointer at night", new[]
            {
                @"m_Material.SetColor(""_Color"", new Color(0.82f, 0.88f, 1f));",
            }),
            ["Sky/FireworksPresenter.cs"] = ("fireworks", new[]
            {
                @"new Color(1f, 0.85f, 0.55f), new Color(1f, 0.3f, 0.22f), new Color(0.35f, 1f, 0.45f),",
                @"new Color(0.35f, 0.6f, 1f), new Color(0.9f, 0.4f, 1f),",
            }),
            ["Sky/SkyLayersPresenter.cs"] = ("cloud light and cloud pixels", new[]
            {
                @"Color blue = new Color(0.72f, 0.82f, 1f), white = Color.white, orange = new Color(1f, 0.8f, 0.58f);",
                @"m_Pixels[y * size + x] = new Color32(light, light, light, (byte)(density * 255f + 0.5f));",
            }),
            ["Sky/SkyPresenter.cs"] = ("sky, sun, moon, ambient light and the season's tint", new[]
            {
                @"Color moonColor = new Color(0.62f, 0.72f, 1f);",
                @"Color daySky = new Color(0.55f, 0.68f, 0.88f);",
                @"Color overcast = new Color(0.62f, 0.64f, 0.67f);",
                @"Color nightSky = new Color(0.035f, 0.045f, 0.08f);",
                @"Color dusk = new Color(0.85f, 0.55f, 0.42f);",
                @"Color equator = Color.Lerp(ambientSky, new Color(0.5f, 0.5f, 0.48f) * ambientDaylight, 0.4f) * (0.8f + flash);",
                @"Color ground = Color.Lerp(new Color(0.01f, 0.01f, 0.015f), new Color(0.3f, 0.29f, 0.26f), ambientDaylight) * (1f + flash);",
                @"m_Skybox.SetColor(""_SkyTint"", Color.Lerp(new Color(0.5f, 0.5f, 0.5f), new Color(0.6f, 0.6f, 0.6f), m_Cloud));",
                @"m_Skybox.SetColor(""_GroundColor"", Color.Lerp(new Color(0.37f, 0.35f, 0.34f), overcast, m_Cloud));",
                @"Color horizon = new Color(1f, 0.42f, 0.18f);",
                @"Color low = new Color(1f, 0.78f, 0.58f);",
                @"Color high = new Color(1f, 0.97f, 0.93f);",
                @"Color straw = new Color(1.3f, 1.08f, 0.62f);",
                @"Color lush = new Color(0.92f, 1.1f, 0.86f);",
                @"Color dull = new Color(0.95f, 0.92f, 0.85f);",
            }),
            ["Roads/ThirdRailPresenter.cs"] = ("the third rail's steel, its insulators and cover board, jumper cables and fences", new[]
            {
                @"m_Materials[Rail] = CityMaterials.Lit(new Color(0.46f, 0.40f, 0.36f));",
                @"m_Materials[Insulator] = CityMaterials.Lit(new Color(0.78f, 0.77f, 0.72f));",
                @"m_Materials[Cover] = CityMaterials.Lit(new Color(0.20f, 0.16f, 0.12f));",
                @"m_Materials[Jumper] = CityMaterials.Lit(new Color(0.08f, 0.08f, 0.09f));",
                @"m_Materials[Fence] = CityMaterials.Lit(new Color(0.42f, 0.44f, 0.46f));",
            }),
            ["Sky/StreetLampPresenter.cs"] = ("street lamp poles, heads and pools of light", new[]
            {
                @"m_PoleMaterial = CityMaterials.Lit(new Color(0.24f, 0.25f, 0.27f), 0.3f);",
                @"m_PoolMaterial.SetColor(""_Color"", new Color(1f, 0.78f, 0.52f));",
                @"m_HeadMaterial.SetColor(""_Color"", new Color(1f, 0.86f, 0.66f));",
            }),
            ["Sky/WeatherParticles.cs"] = ("rain and snow", new[]
            {
                @"main.startColor = rain ? new Color(0.75f, 0.8f, 0.88f, 0.45f) : new Color(1f, 1f, 1f, 0.9f);",
            }),
            ["Surfaces/SurfaceMeshes.cs"] = ("a painted surface's own flat colour (data, #702)", new[]
            {
                @"if (!m.Surface.HasValue) return CityMaterials.Lit(new Color(m.Colour.x, m.Colour.y, m.Colour.z, m.Colour.w), m.Gloss);",
            }),
            ["Terrain/GroundLookPresenter.cs"] = ("the ground's own colour by climate and rock, from GroundLook (data, #961)", new[]
            {
                @"m_Pixels[m_Row * w + i] = new Color32(t.R, t.G, t.B, t.A);",
            }),
            ["Terrain/TerrainRenderer.cs"] = ("a lens overlay's packed colours (data)", new[]
            {
                @"pixels[j * OverlayTexels + i] = new Color32((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);",
            }),
            ["Terrain/WoodsPresenter.cs"] = ("the canopy's colour from afar, woods, heath, marsh and rock (#956)", new[]
            {
                @"LandCoverKind.Woods => broadleaf ? new Color32(62, 96, 40, 230) : new Color32(34, 64, 38, 235),",
                @"LandCoverKind.Heath => new Color32(96, 92, 62, 150),",
                @"LandCoverKind.Wetland => new Color32(88, 104, 64, 140),",
                @"LandCoverKind.Rock => new Color32(122, 118, 110, 150),",
                @"_ => new Color32(0, 0, 0, 0),",
            }),
            ["Thumbnails/ThumbnailRenderer.cs"] = ("the picture studio's light and clear background", new[]
            {
                @"static readonly Color SunColour = new Color(1f, 0.96f, 0.9f);",
                @"static readonly Color AmbientSky = new Color(0.62f, 0.68f, 0.78f);",
                @"static readonly Color AmbientEquator = new Color(0.55f, 0.56f, 0.56f);",
                @"static readonly Color AmbientGround = new Color(0.32f, 0.3f, 0.27f);",
                @"m_Camera.backgroundColor = new Color(0f, 0f, 0f, 0f);",
            }),
            ["Thumbnails/ThumbnailService.cs"] = ("a picture's soft shadow", new[]
            {
                @"pixels[y * n + x] = new Color32(128, 128, 128, (byte)(64 * edge));",
            }),
            ["Thumbnails/ToolThumbnails.cs"] = ("a tool picture's own colours (data)", new[]
            {
                @"var colour = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);",
            }),
            ["Tools/ZoningTool.cs"] = ("a zone's own colour, and none (data)", new[]
            {
                @"if (zone == null) return new Color32(0, 0, 0, 0);",
                @"return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);",
            }),
            ["Traffic/TrafficPresenter.Signals.cs"] = ("traffic signal lamps: green, amber and red as in the street; the steel of mast arms", new[]
            {
                @"Draw(m_Green, CityMaterials.UnlitInFog(new Color(0.1f, 0.9f, 0.2f)));",
                @"Draw(m_Amber, CityMaterials.UnlitInFog(new Color(1f, 0.7f, 0.1f)));",
                @"Draw(m_Red, CityMaterials.UnlitInFog(new Color(0.95f, 0.1f, 0.1f)));",
                @"Material steel = CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f));",
            }),
            ["Traffic/TrafficPresenter.StopSignals.cs"] = ("the steel of a tram stop signal's mast (#1561)", new[]
            {
                @"m_StopSignalSteel.Draw(new RenderParams(CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f)))",
            }),
            ["Traffic/TrafficPresenter.TramSignals.cs"] = ("tram signal heads (#1259, #1297): a black plate, white, yellow or red lamps as in the street", new[]
            {
                @"Draw(m_TramPlates, CityMaterials.Lit(new Color(0.06f, 0.06f, 0.07f)));",
                @"Material lit = CityMaterials.UnlitInFog(new Color(0.95f, 0.95f, 0.88f));",
                @"if (m_TramLitYellow.Count > 0) Draw(m_TramLitYellow, CityMaterials.UnlitInFog(new Color(1f, 0.78f, 0.15f)));",
                @"if (m_TramLitRed.Count > 0) Draw(m_TramLitRed, CityMaterials.UnlitInFog(new Color(0.95f, 0.1f, 0.1f)));",
            }),
            ["Transport/AirTourView.cs"] = ("balloons, airships and their landing sites", new[]
            {
                @"CityMaterials.Lit(new Color(0.42f, 0.55f, 0.33f)),",
                @"CityMaterials.Lit(new Color(0.80f, 0.80f, 0.78f), 0.3f),",
                @"CityMaterials.Lit(new Color(0.55f, 0.20f, 0.18f), 0.3f),",
                @"m_Envelope = CityMaterials.Lit(new Color(0.85f, 0.22f, 0.18f), 0.3f);",
                @"m_Basket = CityMaterials.Lit(new Color(0.55f, 0.40f, 0.22f));",
                @"m_Airship = CityMaterials.Lit(new Color(0.92f, 0.92f, 0.90f), 0.5f);",
                @"m_Gondola = CityMaterials.Lit(new Color(0.25f, 0.28f, 0.32f), 0.4f);",
            }),
            ["Transport/AircraftView.cs"] = ("a stand-in aircraft's paint", new[]
            {
                @"m_StandIn = CityMaterials.Lit(new Color(0.86f, 0.87f, 0.9f), 0.4f);",
            }),
            ["Transport/LightAircraftView.cs"] = ("a stand-in light aircraft's paint", new[]
            {
                @"m_StandIn = CityMaterials.Lit(new Color(0.86f, 0.87f, 0.9f), 0.4f);",
            }),
            ["Transport/FerryView.cs"] = ("piers, and the ferry route on the water", new[]
            {
                @"m_Pier = CityMaterials.Lit(new Color(0.55f, 0.5f, 0.44f));",
                @"m_Route = CityMaterials.UnlitInFog(new Color(0.25f, 0.55f, 0.95f));",
            }),
            ["Transport/GroundVehicleView.cs"] = ("each ground handler's own colour (data)", new[]
            {
                @"material = CityMaterials.Lit(new Color32((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour, 255), 0.5f);",
            }),
            ["Transport/LineMapView.cs"] = ("the stops' white rim, the fare zones' grey rings and each line's own colour (data)", new[]
            {
                @"m_Materials[0] = CityMaterials.Unlit(Color.white);",
                @"m_Materials[zoneBucket] = CityMaterials.Unlit(new Color(0.35f, 0.35f, 0.4f));",
                @"m_Materials[1 + i] = CityMaterials.Unlit(new Color(r, g, b));",
            }),
            ["Transport/MonorailView.cs"] = ("monorail beams and pillars, and each line's own colour (data)", new[]
            {
                @"CityMaterials.Lit(new Color(0.80f, 0.79f, 0.76f)),",
                @"CityMaterials.Lit(new Color(0.66f, 0.66f, 0.64f)),",
                @"CityMaterials.Lit(new Color(0.58f, 0.58f, 0.57f)),",
                @"Colour = new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f),",
                @"view.Colour = new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);",   // a depot's trains in their line's colour (#1145)
            }),
            ["Transport/CanalTunnelView.cs"] = ("the dark water and the towpaths in canal tunnels (#1679)", new[]
            {
                @"m_Materials = new[] { CityMaterials.Lit(new Color(0.10f, 0.20f, 0.22f), 0.9f), CityMaterials.Lit(new Color(0.55f, 0.52f, 0.47f)) };",
            }),
            ["Transport/RopewayView.cs"] = ("ropeway towers, cable and cabins, and each line's own colour (data)", new[]
            {
                @"CityMaterials.Lit(new Color(0.78f, 0.77f, 0.74f)),",
                @"CityMaterials.Lit(new Color(0.45f, 0.48f, 0.52f), 0.4f),",
                @"CityMaterials.Lit(new Color(0.12f, 0.12f, 0.13f)),",
                @"Colour = new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f),",
            }),
            ["Transport/SeaplaneView.cs"] = ("a seaplane base's orange and yellow buoys, timber docks and concrete ramps", new[]
            {
                @"CityMaterials.Lit(new Color(0.95f, 0.42f, 0.1f)), CityMaterials.Lit(new Color(0.92f, 0.8f, 0.2f)), CityMaterials.Lit(new Color(0.5f, 0.44f, 0.36f)),",
                @"CityMaterials.Lit(new Color(0.62f, 0.62f, 0.6f)), ViewColours.Lit(ViewTone.Mark),",
            }),
            ["Transport/SkiRunTool.cs"] = ("pistes in the usual difficulty colours, lifts and huts", new[]
            {
                @"CityMaterials.Lit(new Color(0.55f, 0.85f, 0.55f)), CityMaterials.Lit(new Color(0.45f, 0.62f, 0.95f)),",
                @"CityMaterials.Lit(new Color(0.92f, 0.42f, 0.40f)), CityMaterials.Lit(new Color(0.25f, 0.25f, 0.28f)),",
                @"CityMaterials.Lit(new Color(0.55f, 0.45f, 0.35f)),",
            }),
            ["Transport/TerminalView.cs"] = ("an airport terminal's plain walls, people mover tracks and floors", new[]
            {
                @"TerminalBlockKind.Wall => new Color(0.88f, 0.89f, 0.9f),",
                @"TerminalBlockKind.Track => new Color(0.4f, 0.4f, 0.42f),",
                @"_ => new Color(0.72f, 0.7f, 0.66f),",
            }),
            ["Underground/MallPresenter.cs"] = ("an underground mall's glass, floors and lights", new[]
            {
                @"CityMaterials.Lit(new Color(0.55f, 0.7f, 0.78f), 0.8f),",
                @"CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f)),",
                @"CityMaterials.Lit(new Color(0.35f, 0.55f, 0.9f), 0.6f),",
            }),
            ["Underground/TunnelPresenter.cs"] = ("tunnel walls, dark mouths and lights", new[]
            {
                @"CityMaterials.Lit(new Color(0.66f, 0.65f, 0.62f)),",
                @"CityMaterials.UnlitInFog(new Color(0.04f, 0.04f, 0.05f)),",
                @"CityMaterials.Lit(new Color(0.36f, 0.38f, 0.40f), 0.4f),",
                @"CityMaterials.UnlitInFog(new Color(1.0f, 0.86f, 0.55f)),",
                @"parts[(int)TunnelPart.Stone] = CityMaterials.Lit(new Color(0.52f, 0.48f, 0.42f));",
            }),
            ["Underground/UndergroundView.cs"] = ("each kind of works' own colour, as utility maps mark them (water blue, power yellow), and the cut's soil and rock", new[]
            {
                @"new Color(0.20f, 0.55f, 0.95f),",
                @"new Color(0.98f, 0.80f, 0.15f),",
                @"new Color(0.55f, 0.38f, 0.20f),",
                @"new Color(0.90f, 0.30f, 0.25f),",
                @"new Color(0.70f, 0.45f, 0.90f),",
                @"new Color(0.98f, 0.55f, 0.10f),",
                @"new Color(0.75f, 0.75f, 0.75f),",
                @"new Color(0.62f, 0.60f, 0.56f),",
                @"new Color(0.25f, 0.70f, 0.65f),",
                @"new Color(0.85f, 0.85f, 0.80f),",
                @"new Color(0.95f, 0.45f, 0.65f),",
                @"new Color(0.45f, 0.80f, 0.35f),",
                @"new Color(0.92f, 0.88f, 0.70f),",
                @"new Color(0.15f, 0.70f, 0.95f),",
                @"new Color(0.47f, 0.35f, 0.24f),",
                @"new Color(0.72f, 0.64f, 0.48f),",
                @"new Color(0.50f, 0.50f, 0.52f),",
                @"colour = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);",
            }),
            ["Utilities/CanalLockView.cs"] = ("lock walls of stone, timber gates, the lock-keeper's cottage and its roof, weir concrete", new[]
            {
                @"CityMaterials.Lit(new Color(0.58f, 0.55f, 0.5f)),",
                @"CityMaterials.Lit(new Color(0.3f, 0.24f, 0.18f)),",
                @"CityMaterials.Lit(new Color(0.86f, 0.83f, 0.76f)),",
                @"CityMaterials.Lit(new Color(0.45f, 0.25f, 0.2f)),",
                @"CityMaterials.Lit(new Color(0.66f, 0.65f, 0.62f)),",
            }),
            ["Utilities/DamView.cs"] = ("dam earth, concrete and crest; the reservoir's water; drowned ruins and old roads", new[]
            {
                @"CityMaterials.Lit(new Color(0.47f, 0.43f, 0.36f)),",
                @"CityMaterials.Lit(new Color(0.72f, 0.71f, 0.68f)),",
                @"CityMaterials.Lit(new Color(0.33f, 0.33f, 0.34f)),",
                @"m_PreviewWater = CityMaterials.Unlit(new Color(0.25f, 0.55f, 0.95f));",
                @"m_Ruin = CityMaterials.Lit(new Color(0.56f, 0.52f, 0.46f));",
                @"m_OldRoad = CityMaterials.Lit(new Color(0.36f, 0.34f, 0.31f));",
            }),
            ["Utilities/NetworkLinesView.cs"] = ("pipes, walls, levees, water, quays and saddles", new[]
            {
                @"CityMaterials.Lit(new Color(0.36f, 0.34f, 0.3f), 0.4f),",
                @"CityMaterials.Lit(new Color(0.68f, 0.67f, 0.64f)),",
                @"CityMaterials.Lit(new Color(0.42f, 0.53f, 0.3f)),",
                @"CityMaterials.Lit(new Color(0.2f, 0.45f, 0.75f), 0.6f),",
                @"CityMaterials.Lit(new Color(0.4f, 0.7f, 0.9f), 0.6f),",
                @"CityMaterials.Lit(new Color(0.55f, 0.52f, 0.47f)),",
                @"CityMaterials.Lit(new Color(0.6f, 0.6f, 0.58f)),",
            }),
            ["Utilities/RooftopSolarView.cs"] = ("solar panel glass and frames", new[]
            {
                @"CityMaterials.Lit(new Color(0.08f, 0.11f, 0.23f), 0.6f),",
                @"CityMaterials.Lit(new Color(0.62f, 0.63f, 0.65f)),",
            }),
            ["Utilities/SolarPlantView.cs"] = ("solar panel glass, frames and fences", new[]
            {
                @"CityMaterials.Lit(new Color(0.09f, 0.13f, 0.27f), 0.6f),",
                @"CityMaterials.Lit(new Color(0.62f, 0.63f, 0.65f)),",
                @"CityMaterials.Lit(new Color(0.42f, 0.44f, 0.42f)),",
            }),
            ["Utilities/UtilityView.cs"] = ("wires, poles, main lines and each kind of plant's own colour; the states come from the palette", new[]
            {
                @"new Color(0.18f, 0.18f, 0.2f),",
                @"new Color(0.2f, 0.45f, 0.85f),",
                @"new Color(0.95f, 0.85f, 0.35f),",
                @"new Color(0.55f, 0.78f, 0.95f),",
                @"new Color(0.85f, 0.8f, 0.7f),",
                @"new Color(0.35f, 0.3f, 0.25f),",
                @"new Color(0.62f, 0.5f, 0.36f),",
                @"new Color(0.4f, 0.7f, 0.68f),",
            }),
        };

        static readonly Regex CsColour = new Regex(@"new\s+Color(32)?\s*\(|\bColor\.(white|black|red|green|blue|yellow|grey|gray|cyan|magenta)\b", RegexOptions.Compiled);
        static readonly Regex UssColour = new Regex(@"#[0-9a-fA-F]{8}\b|#[0-9a-fA-F]{6}\b|#[0-9a-fA-F]{3}\b|rgba?\([^)]*\)", RegexOptions.Compiled);

        static string Folder(string below)
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare", below);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail(below + " not found");
            return null;
        }

        static string WithoutComments(string text) => Regex.Replace(Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline), @"//[^\n]*", string.Empty);

        [Test]
        public void NoLiteralColourInUiCodeOutsideTheAllowList()
        {
            string ui = Folder("UI");
            var found = new Dictionary<string, int>();
            foreach (string file in Directory.GetFiles(ui, "*.cs", SearchOption.AllDirectories))
            {
                // Strings are kept on purpose: a colour in a string is no colour, but none appear in these patterns.
                int n = CsColour.Matches(WithoutComments(File.ReadAllText(file))).Count;
                if (n > 0) found[Path.GetRelativePath(ui, file).Replace('\\', '/')] = n;
            }

            var problems = new List<string>();
            foreach (KeyValuePair<string, int> f in found)
            {
                if (!AllowedCs.TryGetValue(f.Key, out var allowed)) problems.Add($"{f.Key}: {f.Value} literal colour(s); use UiColours, ColourPalettes or a token");
                else if (f.Value > allowed.count) problems.Add($"{f.Key}: {f.Value} literal colours, {allowed.count} allowed ({allowed.why})");
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void NoLiteralColourInTheViewsOutsideTheArtList()
        {
            string views = Folder("Presentation");
            var problems = new List<string>();
            foreach (string file in Directory.GetFiles(views, "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(views, file).Replace('\\', '/');
                ArtInViews.TryGetValue(name, out var art);
                foreach (string line in WithoutComments(File.ReadAllText(file)).Split('\n'))
                {
                    if (!CsColour.IsMatch(line)) continue;
                    string written = Regex.Replace(line.Trim(), @"\s+", " ");
                    if (art.lines == null || !art.lines.Contains(written))
                    {
                        problems.Add($"Presentation/{name}: {written}  (a literal colour: if it means something use ViewColours with a ViewTone; if it is art add the line to ArtInViews)");
                    }
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void TheOverlaysShaderIsInResourcesAndFlat()
        {
            // #2129: a player has only the shaders a scene, a material asset or Resources bring. URP/Unlit is in none of
            // them, so every overlay was drawn lit; only the editor showed them as meant.
            Assert.That(FlatShader("OverlayPath"), Does.Not.Contain("MixFog").And.Not.Contain("multi_compile_fog"), "overlays: no fog");
        }

        /// <summary>The source of a flat shader <c>CityMaterials</c> names, without comments: in Resources, recoloured and instanced as both are used, without light.</summary>
        static string FlatShader(string constant)
        {
            string code = File.ReadAllText(Path.Combine(Folder("Presentation"), "Rendering", "CityMaterials.cs"));
            Match path = Regex.Match(code, "const string " + constant + " = \"([^\"]+)\"");
            Assert.That(path.Success, Is.True, "CityMaterials names the shader");
            string file = Path.Combine(Folder("Resources"), path.Groups[1].Value + ".shader");
            Assert.That(File.Exists(file), Is.True, file + " is missing: a player draws it lit");
            Assert.That(File.Exists(file + ".meta"), Is.True, file + ".meta");

            string shader = WithoutComments(File.ReadAllText(file));
            Assert.That(shader, Does.Contain("_BaseColor (\"").And.Contain("CBUFFER_START(UnityPerMaterial)").And.Contain("\"LightMode\" = \"UniversalForward\""));
            Assert.That(Regex.Matches(shader, "#pragma multi_compile_instancing").Count, Is.EqualTo(Regex.Matches(shader, "HLSLPROGRAM").Count), "drawn instanced");
            Assert.That(shader, Does.Not.Contain("GetMainLight"), "flat colour: no light");
            return shader;
        }

        [Test]
        public void WhatShinesInTheWorldHasFog()
        {
            // The fog keywords come with multi_compile_fog, as in the other shaders of Resources: a keyword of our own, set only by
            // code, or a shader_feature would be stripped from a player.
            string shader = FlatShader("InFogPath");
            Assert.That(shader, Does.Contain("#pragma multi_compile_fog").And.Contain("ComputeFogFactor(").And.Contain("MixFog(_BaseColor.rgb"));
            Assert.That(shader, Does.Not.Contain("shader_feature"));
        }

        // Views of things that stand in the world, always there and not only with a tool or a map mode: an overlay's material
        // would show them through the fog (#2129). Their lamps have CityMaterials.UnlitInFog, the rest is lit.
        [TestCase("Underground/TunnelPresenter.cs")]
        [TestCase("Underground/TunnelEntranceDrawer.cs")]
        [TestCase("Utilities/NetworkLinesView.cs")]
        [TestCase("Traffic/TrafficPresenter.Signals.cs")]
        [TestCase("Traffic/TrafficPresenter.TramSignals.cs")]
        [TestCase("Traffic/TrafficPresenter.Wrecks.cs")]
        [TestCase("Traffic/RailSignalPresenter.cs")]
        [TestCase("Roads/LevelCrossingPresenter.cs")]
        [TestCase("Roads/MovableBridgePresenter.cs")]
        [TestCase("Roads/LaneControlPresenter.cs")]
        [TestCase("Transport/FerryView.cs")]
        [TestCase("Transport/SeaplaneView.cs")]
        public void ThingsInTheWorldAreNoOverlays(string view)
        {
            string code = WithoutComments(File.ReadAllText(Path.Combine(Folder("Presentation"), view)));
            Assert.That(Regex.IsMatch(code, @"(CityMaterials|ViewColours)\.Unlit\("), Is.False, view);
        }

        [Test]
        public void EveryShaderTheViewsAskForIsInThePlayer()
        {
            string root = Path.GetDirectoryName(Folder("Presentation"));
            var problems = new List<string>();
            int loads = 0;
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (name.StartsWith("Editor/", StringComparison.Ordinal) || name.StartsWith("Tests/", StringComparison.Ordinal)) continue;
                string code = WithoutComments(File.ReadAllText(file));
                // URP/Lit is on the ground's material asset, so players have it; any other by name may be stripped.
                foreach (Match m in Regex.Matches(code, "Shader\\.Find\\(([^)]*)\\)"))
                {
                    if (m.Groups[1].Value != "\"Universal Render Pipeline/Lit\"") problems.Add($"{name}: {m.Value}  (put the shader in Resources/Shaders and load it from there)");
                }

                foreach (Match m in Regex.Matches(code, "Resources\\.Load<Shader>\\(\"([^\"]+)\"\\)"))
                {
                    loads++;
                    if (!File.Exists(Path.Combine(root, "Resources", m.Groups[1].Value + ".shader"))) problems.Add($"{name}: {m.Value}  (no such file)");
                }
            }

            Assert.That(loads, Is.GreaterThan(10), "the sources were read");
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void NoLiteralColourInStylesheetsOutsideTheTokens()
        {
            string ui = Folder("UI");
            string editor = Folder("AssetEditor");
            var problems = new List<string>();
            foreach (string file in Directory.GetFiles(ui, "*.uss", SearchOption.AllDirectories).Concat(Directory.GetFiles(editor, "*.uss", SearchOption.AllDirectories)))
            {
                string text = Regex.Replace(File.ReadAllText(file), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
                bool isTokenSheet = Path.GetFileName(file) == "Common.uss";
                int line = 0;
                foreach (string l in text.Split('\n'))
                {
                    line++;
                    // Only the token sheet may define a colour; a token is a line "--os-name: value;".
                    if (isTokenSheet && Regex.IsMatch(l, @"^\s*--os-[a-z0-9-]+:")) continue;
                    foreach (Match m in UssColour.Matches(l))
                    {
                        // Fully transparent is no colour.
                        if (Regex.Replace(m.Value, @"\s", string.Empty) == "rgba(0,0,0,0)") continue;
                        problems.Add($"{Path.GetFileName(file)}: {m.Value} outside a token (a stylesheet line near {line}); use var(--os-...)");
                    }
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        static readonly (ColourPalette palette, string selector)[] Palettes =
        {
            (ColourPalette.Normal, ":root"),
            (ColourPalette.Deuteranopia, ".os-root.os-pal-deuteranopia"),
            (ColourPalette.Protanopia, ".os-root.os-pal-protanopia"),
            (ColourPalette.Tritanopia, ".os-root.os-pal-tritanopia"),
            (ColourPalette.HighContrast, ".os-root.os-pal-contrast"),
        };

        static Dictionary<string, string> TokensOf(string sheet, ColourPalette palette)
        {
            var tokens = new Dictionary<string, string>();
            foreach (var (p, selector) in Palettes)
            {
                if (p != ColourPalette.Normal && p != palette) continue;
                foreach (Match block in Regex.Matches(sheet, @"([^{}]+)\{([^{}]*)\}"))
                {
                    if (!block.Groups[1].Value.Split(',').Select(s => s.Trim()).Contains(selector)) continue;
                    foreach (Match t in Regex.Matches(block.Groups[2].Value, @"(--os-[a-z0-9-]+)\s*:\s*(#[0-9a-fA-F]{6})\s*;")) tokens[t.Groups[1].Value] = t.Groups[2].Value.ToUpperInvariant();
                }
            }

            return tokens;
        }

        static string HexOf(Rgb c) => "#" + ((int)Math.Round(c.R * 255f) << 16 | (int)Math.Round(c.G * 255f) << 8 | (int)Math.Round(c.B * 255f)).ToString("X6");

        [Test]
        public void TheTokensAndColourPalettesSayTheSame()
        {
            string sheet = Regex.Replace(File.ReadAllText(Path.Combine(Folder("UI"), "Resources", "OpenSquareUI", "Common.uss")), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
            var tones = new Dictionary<UiTone, string>
            {
                [UiTone.Good] = "--os-on", [UiTone.Warn] = "--os-warn", [UiTone.Bad] = "--os-danger", [UiTone.Info] = "--os-info",
                [UiTone.Accent] = "--os-accent", [UiTone.Text] = "--os-text", [UiTone.Dim] = "--os-dim", [UiTone.Faint] = "--os-faint",
                [UiTone.Line] = "--os-line", [UiTone.Ground] = "--os-panel-2", [UiTone.Raised] = "--os-panel-3",
            };
            foreach (ColourPalette palette in Enum.GetValues(typeof(ColourPalette)))
            {
                Dictionary<string, string> tokens = TokensOf(sheet, palette);
                foreach (KeyValuePair<UiTone, string> t in tones) Assert.That(HexOf(ColourPalettes.Tone(palette, t.Key)), Is.EqualTo(tokens[t.Value]), palette + " " + t.Key);
                for (int i = 0; i < ColourPalettes.SeriesCount; i++) Assert.That(HexOf(ColourPalettes.Series(palette, i)), Is.EqualTo(tokens["--os-chart-" + (i + 1)]), palette + " series " + i);
            }
        }

        [Test]
        public void TheGamesOwnPaletteKeepsTheViewsColours()
        {
            Assert.That(ColourPalettes.View(ColourPalette.Normal, ViewTone.Valid), Is.EqualTo(new Rgb(0.35f, 0.65f, 1f)));
            Assert.That(ColourPalettes.View(ColourPalette.Normal, ViewTone.Invalid), Is.EqualTo(new Rgb(1f, 0.35f, 0.3f)));
            Assert.That(ColourPalettes.View(ColourPalette.Normal, ViewTone.Mark), Is.EqualTo(new Rgb(1f, 0.85f, 0.2f)));
        }

        [Test]
        public void TheViewsTakeTheInterfacesTonesInTheOtherPalettes()
        {
            foreach (ColourPalette palette in Enum.GetValues(typeof(ColourPalette)))
            {
                if (palette == ColourPalette.Normal) continue;
                Assert.That(ColourPalettes.View(palette, ViewTone.Invalid), Is.EqualTo(ColourPalettes.Tone(palette, UiTone.Bad)), palette + " refused is the price tag's bad");
                Assert.That(ColourPalettes.View(palette, ViewTone.Mark), Is.EqualTo(ColourPalettes.Tone(palette, UiTone.Accent)), palette + " a mark is the accent");
                Assert.That(ColourPalettes.View(palette, ViewTone.Jammed), Is.EqualTo(ColourPalettes.Ramp(palette, 1f)), palette + " jammed is the lens ramp's top");
            }
        }

        static float Apart(Rgb a, Rgb b) => (float)Math.Sqrt((a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B));

        [Test]
        public void APreviewsColoursStayApartInEveryPalette()
        {
            ViewTone[] preview = { ViewTone.Valid, ViewTone.Invalid, ViewTone.Mark, ViewTone.Special };
            ViewTone[] flow = { ViewTone.Free, ViewTone.Busy, ViewTone.Slow, ViewTone.Jammed, ViewTone.Gridlock };
            foreach (ColourPalette palette in Enum.GetValues(typeof(ColourPalette)))
            {
                foreach ((ViewTone[] set, float least) in new[] { (preview, 0.35f), (flow, 0.15f) })
                {
                    for (int i = 0; i < set.Length; i++)
                    {
                        for (int j = i + 1; j < set.Length; j++)
                        {
                            float apart = Apart(ColourPalettes.View(palette, set[i]), ColourPalettes.View(palette, set[j]));
                            Assert.That(apart, Is.GreaterThan(least), $"{palette}: {set[i]} and {set[j]}");
                        }
                    }
                }
            }
        }

        [Test]
        public void APalerToneRunsToWhite()
        {
            Rgb valid = ColourPalettes.View(ColourPalette.Deuteranopia, ViewTone.Valid);
            Rgb paler = ColourPalettes.View(ColourPalette.Deuteranopia, ViewTone.Valid, 0.4f);
            Assert.That(paler.Luminance, Is.GreaterThan(valid.Luminance));
            Assert.That(ColourPalettes.View(ColourPalette.Deuteranopia, ViewTone.Valid, 1f), Is.EqualTo(new Rgb(1f, 1f, 1f)));
        }

        [Test]
        public void ChangingThePaletteTellsTheViewsOnce()
        {
            ColourPalette before = ColourPalettes.Current;
            int told = 0;
            void Count() => told++;
            ColourPalettes.Changed += Count;
            try
            {
                ColourPalettes.Current = ColourPalette.Normal;
                told = 0;
                ColourPalettes.Current = ColourPalette.HighContrast;
                ColourPalettes.Current = ColourPalette.HighContrast;
                Assert.That(told, Is.EqualTo(1), "told once for a change, not again for the same palette");
            }
            finally
            {
                ColourPalettes.Changed -= Count;
                ColourPalettes.Current = before;
            }
        }

        [Test]
        public void TextOnAColourReadsOnBothEnds()
        {
            foreach (ColourPalette palette in Enum.GetValues(typeof(ColourPalette)))
            {
                Assert.That(Rgb.Contrast(ColourPalettes.Tone(palette, UiTone.OnDark), Rgb.Hex(0x1B3A8A)), Is.GreaterThan(4.5f), palette + " white on dark blue");
                Assert.That(Rgb.Contrast(ColourPalettes.Tone(palette, UiTone.OnLight), Rgb.Hex(0xF2F0A0)), Is.GreaterThan(4.5f), palette + " dark on pale yellow");
            }
        }

        [Test]
        public void ARampThatMeansGoodAndBadFollowsThePalette()
        {
            ColourPalette before = ColourPalettes.Current;
            try
            {
                NumberRamp bad = NumberRamp.Intensity(100f, 0f);
                NumberRamp good = NumberRamp.Goodness(100f, 0f);
                NumberRamp plain = NumberRamp.Of(0f, (0f, 0x112233), (10f, 0x445566));
                int own = bad.Rgb(100f);
                ColourPalettes.Current = ColourPalette.Normal;
                Assert.That(bad.Rgb(100f), Is.EqualTo(own), "the game's own palette keeps the ramp's colours");

                ColourPalettes.Current = ColourPalette.Deuteranopia;
                Assert.That(HexOf(ToRgb(bad.Rgb(100f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(1f))), "the worst end of a bad-in-quantity ramp");
                Assert.That(HexOf(ToRgb(bad.Rgb(0f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(0f))));
                Assert.That(HexOf(ToRgb(good.Rgb(100f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(0f))), "the best end of a good-in-quantity ramp");
                Assert.That(HexOf(ToRgb(good.Rgb(0f))), Is.EqualTo(HexOf(ColourPalettes.Ramp(1f))));
                Assert.That(plain.Rgb(10f), Is.EqualTo(0x445566), "a ramp that only tells values apart keeps its colours");
            }
            finally
            {
                ColourPalettes.Current = before;
            }
        }

        static Rgb ToRgb(int rgb) => Rgb.Hex(rgb);

        [Test]
        public void ALensSwatchThatMeansGoodAndBadFollowsThePalette()
        {
            ColourPalette before = ColourPalettes.Current;
            try
            {
                ColourPalettes.Current = ColourPalette.Normal;
                uint[] own = LensTaxonomy.SwatchOf("traffic");
                ColourPalettes.Current = ColourPalette.Tritanopia;
                uint[] moved = LensTaxonomy.SwatchOf("traffic");
                Assert.That(moved, Is.Not.EqualTo(own));
                Assert.That(moved.Length, Is.EqualTo(3));
                Assert.That(LensTaxonomy.SwatchOf("geology"), Is.EqualTo(new uint[] { 0xC9A66B, 0x8C6B4A, 0x6E7C88 }), "ground keeps its colours");
                Assert.That(LensTaxonomy.FollowsPalette("traffic"), Is.True);
                Assert.That(LensTaxonomy.FollowsPalette("geology"), Is.False);
            }
            finally
            {
                ColourPalettes.Current = before;
            }
        }

        [Test]
        public void AGlyphIsAPictureIdOfItsOwnKind()
        {
            Assert.That(PictureIds.Glyph("close"), Is.EqualTo("glyph:close"));
            Assert.That(PictureIds.TryParse("glyph:thumbs-up", out string kind, out string key), Is.True);
            Assert.That((kind, key), Is.EqualTo((PictureIds.GlyphKind, "thumbs-up")));
            Assert.That(PictureIds.ShippedPath("glyph:close"), Is.EqualTo("pictures/glyph/close"));
            Assert.That(PictureIds.ShippedPath("glyph:os-bridge-arch"), Is.EqualTo("pictures/glyph/os-bridge-arch"));
            Assert.That(ShippedPictures.Has("glyph:no-such-glyph"), Is.False, "nothing ships this one, so the package glyph is drawn");
        }
    }
}
