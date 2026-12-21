using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.UI
{
    /// <summary>
    /// The wind map mode (issue #836): the wind at a turbine's hub over the land and the sea, from grey where the
    /// rotor would not turn to deep green at full power (3, 12 and 25 m/s are the marks), with arrows for the
    /// direction it blows (<see cref="WindView"/> draws them), the wakes of the turbines standing, the ground that
    /// cannot take a turbine, and the one under the cursor. The player picks the wind now or the year's typical
    /// wind. It shows by itself while a wind farm tool is in hand (<see cref="LensRules"/>). The maths is
    /// <see cref="WindMap"/> over <see cref="WindFarms"/>; this only reads and draws it.
    /// </summary>
    public static class WindOverlay
    {
        public const string Id = "wind";
        public const string LayerName = "wind";

        /// <summary>A turbine standing, as the view draws it.</summary>
        internal readonly struct Turbine
        {
            public readonly FacilityType Type;
            public readonly float X, Z, Relief;
            public readonly bool Uncabled;

            public Turbine(FacilityType type, float x, float z, float relief, bool uncabled)
            {
                Type = type;
                X = x;
                Z = z;
                Relief = relief;
                Uncabled = uncabled;
            }
        }

        static readonly NumberRamp s_Ramp = NumberRamp.Of(-2f, WindMap.RampStops);
        static MapLegend s_Legend;
        static WindView s_View;
        static UtilityTool s_Tool;
        static bool s_Wanted;
        static bool s_Typical;
        static string s_EntriesKey;

        // What the layer was last filled for.
        static TerrainMap s_Map;
        static uint s_Terrain = uint.MaxValue;
        static long s_Hour = long.MinValue;
        static bool s_FilledTypical;
        static float s_FilledSpeed = float.NaN;
        static float[] s_Relief, s_Depth;
        static bool[] s_Sea;

        static readonly List<Turbine> s_Turbines = new List<Turbine>();

        /// <summary>Whether the map mode is on and its layer is the one on the ground.</summary>
        public static bool Shown =>
            s_Wanted && MapSession.HasMap && TerrainRenderer.Overlay == null
            && TerrainRenderer.NumberOverlay != null && TerrainRenderer.NumberOverlay.Name == LayerName;

        /// <summary>The wind the lens shows: the year's typical wind, or the hour's.</summary>
        internal static WeatherState Wind => WindFor(s_Typical);

        static WeatherState WindFor(bool typical) =>
            typical ? WindMap.Typical(WeatherReport.Climate)
            : WeatherReport.HasWeather ? WeatherReport.Current : WindFarms.StandInWind;

        /// <summary>The turbines standing, refreshed while the map mode is shown.</summary>
        internal static List<Turbine> Turbines => s_Turbines;

        /// <summary>The ground under the cursor, or false when it points at no ground.</summary>
        internal static bool Cursor(out float2 at)
        {
            at = default;
            Camera camera = Camera.main;
            Mouse mouse = Mouse.current;
            if (camera == null || mouse == null || !MapSession.HasMap) return false;
            Ray ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return false;
            at = hit.xz;
            return true;
        }

        /// <summary>The turbine model in hand, or null when no wind turbine is chosen.</summary>
        internal static FacilityType ModelInHand()
        {
            if (s_Tool == null) s_Tool = UnityEngine.Object.FindFirstObjectByType<UtilityTool>();
            if (s_Tool == null || s_Tool.CurrentMode != UtilityTool.Mode.Facility) return null;
            FacilityType type = UtilityCatalog.Facility(s_Tool.TypeId);
            return WindFarms.IsTurbine(type) ? type : null;
        }

        /// <summary>Lists the map mode with the overlays and hosts its legend over the city.</summary>
        public static void Register()
        {
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the wind overlay, beside the wind icon. Short text: keep the translation short too
                Id = "wind", Name = "Wind", Icon = IconKind.Wind,
                IsShown = () => Shown,
                Show = Show,
            });

            s_Legend?.Root.RemoveFromHierarchy();
            // TRANSLATORS: A map lens title in the wind overlay, beside the wind icon. Short text: keep the translation short too
            s_Legend = new MapLegend(IconKind.Wind, "Wind", () => Show(false), lens: "wind");
            s_Legend.Root.schedule.Execute(Refresh).Every(250);
            s_Legend.Root.SetShown(false);
            s_EntriesKey = null;
            HudRegistry.Register(new HudPanel { Id = "wind.legend", Root = s_Legend.Root });
        }

        static NumberLayer Layer() =>
            MapSession.HasMap
                ? MapSession.Current.NumberLayers.GetOrCreateMetres(LayerName, NumberLayerKind.Derived, WindMap.CellMetres, 0f, WindMap.Blocked, 60f, 1e-3f)
                : null;

        static void Show(bool shown)
        {
            if (shown)
            {
                if (!MapSession.HasMap) return;
                s_Wanted = true;
                TerrainRenderer.Overlay = null;
                Fill(true);
                TerrainRenderer.ShowNumbers(Layer(), s_Ramp);
                if (s_View == null) s_View = new GameObject("Wind view").AddComponent<WindView>();
            }
            else
            {
                bool wasShown = Shown;
                s_Wanted = false;
                if (wasShown) TerrainRenderer.HideNumbers(Layer());
            }

            Refresh();
        }

        static void SetTypical(bool typical)
        {
            s_Typical = typical;
            Fill(false);
            s_EntriesKey = null;
        }

        static void Refresh()
        {
            if (s_Legend == null) return;
            NumberLayer layer = s_Wanted ? Layer() : null;
            if (s_Wanted && layer != null && TerrainRenderer.Overlay == null && TerrainRenderer.NumberOverlay != layer
                && (TerrainRenderer.NumberOverlay == null || TerrainRenderer.NumberOverlay.Name == LayerName))
            {
                TerrainRenderer.ShowNumbers(layer, s_Ramp);
            }

            if (s_Wanted && !Shown) s_Wanted = false;   // another map mode took the ground
            bool shown = Shown;
            s_Legend.Root.SetShown(shown);
            if (!shown) return;

            Fill(false);
            Gather();
            string key = Translations.Language + "|" + DisplayUnits.System;
            if (key != s_EntriesKey)
            {
                s_EntriesKey = key;
                s_Legend.SetEntries(Entries());
            }

            s_Legend.SetNote(Note());
            s_Legend.Refresh();
        }

        // ---------------------------------------------------------------- the layer

        /// <summary>Fills the layer when the wind it shows, the map or the ground has changed since.</summary>
        static void Fill(bool force)
        {
            NumberLayer layer = Layer();
            if (layer == null) return;
            TerrainMap map = MapSession.Current;
            WeatherState w = WindFor(s_Typical);
            long hour = s_Typical ? 0L : w.HourNumber;
            bool same = !force && s_Map == map && s_Terrain == map.DeltaRevision && s_Hour == hour && s_FilledTypical == s_Typical
                && s_FilledSpeed.Equals(w.WindSpeed);
            if (same) return;

            if (s_Map != map || s_Terrain != map.DeltaRevision || s_Sea == null || s_Sea.Length != layer.CellsX * layer.CellsZ) Survey(map, layer);
            s_Map = map;
            s_Terrain = map.DeltaRevision;
            s_Hour = hour;
            s_FilledTypical = s_Typical;
            s_FilledSpeed = w.WindSpeed;

            FacilityType onshore = WindMap.Reference(false), offshore = WindMap.Reference(true);
            layer.Fill((x, z) =>
            {
                layer.CellOf(x, z, out int i, out int j);
                int n = j * layer.CellsX + i;
                return WindMap.CellValue(w, onshore, offshore, s_Sea[n], s_Depth[n], s_Relief[n]);
            });
        }

        /// <summary>Reads the ground once for every cell: sea or land, the depth of the sea, and the height over the land round it.</summary>
        static void Survey(TerrainMap map, NumberLayer layer)
        {
            int cells = layer.CellsX * layer.CellsZ;
            s_Relief = new float[cells];
            s_Depth = new float[cells];
            s_Sea = new bool[cells];
            Func<float, float, float> ground = (x, z) => map.HeightAt(new float2(x, z));
            for (int j = 0; j < layer.CellsZ; j++)
            {
                float z = layer.CellZ(j);
                for (int i = 0; i < layer.CellsX; i++)
                {
                    float x = layer.CellX(i);
                    int n = j * layer.CellsX + i;
                    var at = new float2(x, z);
                    if (map.IsWater(at))
                    {
                        float surface = map.WaterSurfaceAt(at);
                        if (map.Definition.IsTidal(surface))
                        {
                            s_Sea[n] = true;
                            s_Depth[n] = math.max(0f, surface - ground(x, z));
                            continue;
                        }
                    }

                    s_Relief[n] = WindFarms.Relief(ground, x, z);
                }
            }
        }

        // ---------------------------------------------------------------- the turbines

        static void Gather()
        {
            s_Turbines.Clear();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityFacility> facilities = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp);
            for (int i = 0; i < facilities.Length; i++)
            {
                FacilityType type = UtilityCatalog.Facility(facilities[i].Type.ToString());
                if (!WindFarms.IsTurbine(type)) continue;
                float3 p = facilities[i].Position;
                float relief = 0f;
                bool uncabled = false;
                if (UtilityStatus.WindTurbines.TryGetValue(entities[i], out WindTurbineStatus status))
                {
                    relief = status.ReliefMetres;
                    uncabled = status.Farm == Entity.Null;
                }
                else if (!WindFarms.IsOffshore(type) && MapSession.HasMap)
                {
                    relief = WindFarms.Relief((x, z) => MapSession.GroundHeight(x, z), p.x, p.z);
                }

                s_Turbines.Add(new Turbine(type, p.x, p.z, relief, uncabled));
            }
        }

        // ---------------------------------------------------------------- the legend

        static IEnumerable<MapLegend.Entry> Entries()
        {
            Color Of(float speed) => NumberLegend.ColourOf(s_Ramp.Rgb(speed));

            yield return new MapLegend.Entry
            {
                Colour = NumberLegend.ColourOf(0x7FB0E8), Name = Translations.T("The wind now"), Id = "wind-now",
                IsPicked = () => !s_Typical, Pick = () => SetTypical(false),
            };
            yield return new MapLegend.Entry
            {
                Colour = NumberLegend.ColourOf(0xC9A66B), Name = Translations.T("The typical wind of the year"), Id = "wind-typical",
                IsPicked = () => s_Typical, Pick = () => SetTypical(true),
            };
            // TRANSLATORS: A map lens title in the wind overlay. {0} is a wind speed
            yield return new MapLegend.Entry { Colour = Of(WindField.CutOutSpeed), Name = Translations.T("Stopped, too strong: from {0}", DisplayUnits.WindSpeed(WindField.CutOutSpeed)) };
            // TRANSLATORS: A map lens title in the wind overlay. {0} is a wind speed
            yield return new MapLegend.Entry { Colour = Of(WindField.RatedSpeed), Name = Translations.T("Full power: from {0}", DisplayUnits.WindSpeed(WindField.RatedSpeed)) };
            // TRANSLATORS: A map lens title in the wind overlay. {0} is a wind speed
            yield return new MapLegend.Entry { Colour = Of(7.5f), Name = Translations.T("Turning: from {0}", DisplayUnits.WindSpeed(WindField.CutInSpeed)) };
            // TRANSLATORS: A map lens title in the wind overlay. {0} is a wind speed
            yield return new MapLegend.Entry { Colour = Of(0f), Name = Translations.T("Too little to turn: under {0}", DisplayUnits.WindSpeed(WindField.CutInSpeed)) };
            yield return new MapLegend.Entry { Colour = Of(WindMap.Blocked), Name = Translations.T("Sea too deep for a foundation") };
            yield return new MapLegend.Entry { Colour = WindView.Colours[WindView.WakeBucket], Name = Translations.T("Wake of a turbine") };
            yield return new MapLegend.Entry { Colour = WindView.Colours[WindView.TooCloseBucket], Name = Translations.T("Too close to a turbine") };
            yield return new MapLegend.Entry { Colour = WindView.Colours[WindView.UncabledBucket], Name = Translations.T("Turbine not yet cabled") };
        }

        static string Direction(float degrees)
        {
            switch (AirPollution.CompassPoint(degrees) / 2 % 8)
            {
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                case 0: return Translations.T("north");
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                case 1: return Translations.T("north-east");
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                case 2: return Translations.T("east");
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                case 3: return Translations.T("south-east");
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                case 4: return Translations.T("south");
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                case 5: return Translations.T("south-west");
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                case 6: return Translations.T("west");
                // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
                default: return Translations.T("north-west");
            }
        }

        static string ClassName(WindClass c) => c switch
        {
            WindClass.Idle => Translations.T("too little to turn"),
            WindClass.Light => Translations.T("turning, under half power"),
            WindClass.Good => Translations.T("good, over half power"),
            // TRANSLATORS: A text in the wind overlay. Short text: keep the translation short too
            WindClass.Full => Translations.T("full power"),
            _ => Translations.T("stopped, too strong"),
        };

        static string Megawatts(long watts) => DisplayUnits.Number(watts / 1_000_000.0, "0.0") + " MW";

        static string Note()
        {
            WeatherState w = WindFor(s_Typical);
            string note = s_Typical
                // TRANSLATORS: A text in the wind overlay. {0} is the direction
                ? Translations.T("The year's typical wind at a turbine's hub, from the {0}.", Direction(w.WindFrom))
                // TRANSLATORS: A text in the wind overlay. {0} is the direction
                : Translations.T("The wind now at a turbine's hub, from the {0}.", Direction(w.WindFrom));

            NumberLayer layer = Layer();
            if (layer == null || !Cursor(out float2 at)) return note;
            float here = layer.Sample(at.x, at.y);
            if (here <= WindMap.Blocked + 0.01f)
            {
                return note + "\n" + Translations.T("Under the cursor: the sea is too deep for a foundation.");
            }

            // TRANSLATORS: A text in the wind overlay. {0} is a wind speed; {1} is the class name
            note += "\n" + Translations.T("Under the cursor: {0}, {1}.", DisplayUnits.WindSpeed(here, "0.0"), ClassName(WindMap.ClassOf(here)));

            FacilityType model = ModelInHand();
            if (model != null) note += "\n" + TurbineNote(model, at);
            return note;
        }

        /// <summary>What the turbine in hand would give where the cursor is, in both winds, with its wake and what it would take.</summary>
        static string TurbineNote(FacilityType model, float2 at)
        {
            bool sea = false;
            float depth = 0f, relief = 0f;
            bool water = false;
            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                water = map.IsWater(at);
                if (water)
                {
                    float surface = map.WaterSurfaceAt(at);
                    sea = map.Definition.IsTidal(surface);
                    depth = math.max(0f, surface - map.HeightAt(at));
                }
                else
                {
                    relief = WindFarms.Relief((x, z) => MapSession.GroundHeight(x, z), at.x, at.y);
                }
            }

            var others = new List<(FacilityType, float, float)>(s_Turbines.Count);
            var types = new List<FacilityType>(s_Turbines.Count);
            var sites = new List<WindTurbineSite>(s_Turbines.Count);
            var reliefs = new List<float>(s_Turbines.Count);
            foreach (Turbine t in s_Turbines)
            {
                others.Add((t.Type, t.X, t.Z));
                types.Add(t.Type);
                sites.Add(new WindTurbineSite(t.X, t.Z, t.Type.RotorDiameterM, WindFarms.IsOffshore(t.Type)));
                reliefs.Add(t.Relief);
            }

            string refusal = WindFarms.PlacementRefusal(model, at.x, at.y, water, sea, depth, others);
            if (refusal != null) return Translations.T(refusal);

            WindSiteReading typical = WindMap.Assess(WindFor(true), model, at.x, at.y, relief, types, sites, reliefs);
            WindSiteReading now = WindMap.Assess(WindFor(false), model, at.x, at.y, relief, types, sites, reliefs);
            WindSiteReading main = s_Typical ? typical : now;
            // TRANSLATORS: A text in the wind overlay. {0} is the megawatts; {1} is the megawatts; {2} is the megawatts
            string text = Translations.T("A turbine of this model here: {0} typically, {1} now, of {2}.", Megawatts(typical.OutputWatts), Megawatts(now.OutputWatts), Megawatts(model.Capacity));
            if (main.WakePermille < 1000)
            {
                // TRANSLATORS: A text in the wind overlay. {0} is a number
                text += " " + Translations.T("It would stand in the wake of others and lose {0} % of its wind.", DisplayUnits.Number((1000 - main.WakePermille) / 10.0, "0.#"));
            }

            if (main.TakenWatts > 0)
            {
                // TRANSLATORS: A text in the wind overlay. {0} is the megawatts
                text += " " + Translations.T("It would take {0} from the turbines downwind.", Megawatts(main.TakenWatts));
            }

            return text;
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Legend = null;
            s_View = null;
            s_Tool = null;
            s_Wanted = false;
            s_Typical = false;
            s_EntriesKey = null;
            s_Map = null;
            s_Terrain = uint.MaxValue;
            s_Hour = long.MinValue;
            s_FilledSpeed = float.NaN;
            s_Relief = null;
            s_Depth = null;
            s_Sea = null;
            s_Turbines.Clear();
        }
    }
}
