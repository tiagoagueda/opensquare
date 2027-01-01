using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Tools;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// Puts the public services on the toolbar (issue #278,
    /// docs/design/SERVICES.md): one button that opens a menu with place and
    /// pull down, then a row per service category listing its types (the
    /// pictogram of the category or the building, the cost beside it), and
    /// the heading with a button to turn it. Tells the tool the scenario's
    /// locks (who runs what is <see cref="ServiceOwnership"/>'s), and adds
    /// the service building inspector to the click-to-inspect panel.
    /// </summary>
    public sealed class ServicesHud : MonoBehaviour
    {
        public const string Group = "Services";
        public const int Order = 28;

        ServiceTool m_Tool;
        ServiceRegistry m_RegisteredRegistry;
        int m_RegisteredVersion = -1;
        int m_RegisteredAssets = -1;
        string m_CategoryInHand;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<ServicesHud>() != null) return;
            new GameObject("Services UI").AddComponent<ServicesHud>();
        }

        void Update()
        {
            InspectPanel.Register(ServiceBuildingInspector.Instance);
            ServiceTool.Refusal = Refusal;
            if (m_Tool == null)
            {
                m_Tool = FindAnyObjectByType<ServiceTool>();
                if (m_Tool == null) return;
            }

            // The HUD clears its entries when a city closes; a new game brings new packages and services.
            ServiceRegistry registry = ServiceRegistry.Current;
            if (!HudRegistry.Tools.Any(t => t.Group == Group) || registry != m_RegisteredRegistry ||
                registry.Version != m_RegisteredVersion || AssetCatalog.Generation != m_RegisteredAssets)
            {
                Register(registry);
            }

            // The coverage map mode comes up with the tool: on the service in hand, until the player picks another picture.
            string category = m_Tool.IsOn(ServiceTool.Mode.Place) ? m_Tool.Type?.CategoryId : null;
            if (category == m_CategoryInHand) return;
            m_CategoryInHand = category;
            ServiceCoverageOverlay.Pick(category);
        }

        void Register(ServiceRegistry registry)
        {
            ServiceTool tool = m_Tool;
            m_RegisteredRegistry = registry;
            m_RegisteredVersion = registry.Version;
            m_RegisteredAssets = AssetCatalog.Generation;
            foreach (HudTool old in HudRegistry.Tools.Where(t => t.Group == Group).ToList()) HudRegistry.Unregister(old.Id);
            foreach (HudMenuOption old in HudRegistry.Options.Where(o => o.Group == Group).ToList()) HudRegistry.UnregisterOption(old.Id);

            // TRANSLATORS: A text in the services hud, beside the hospital icon. Short text: keep the translation short too
            HudRegistry.Register(new HudMenu { Group = Group, Name = "Public services", Icon = IconKind.Hospital });
            HudRegistry.Register(new HudTool
            {
                Id = "services.place", Group = Group, Order = Order, Name = "Place a public service building", Icon = IconKind.Hospital,
                IsActive = () => tool != null && tool.IsOn(ServiceTool.Mode.Place),
                Toggle = () => tool.Toggle(ServiceTool.Mode.Place),
                Hint = () => tool.Hint(),
            });
            HudRegistry.Register(new HudTool
            {
                Id = "services.remove", Group = Group, Order = Order, Name = "Pull down a public service building", Icon = IconKind.Bulldoze,
                IsActive = () => tool != null && tool.IsOn(ServiceTool.Mode.Remove),
                Toggle = () => tool.Toggle(ServiceTool.Mode.Remove),
                Hint = () => tool.Hint(),
            });

            RegisterTypes(tool, registry);

            HudRegistry.Register(new HudMenuOption
            {
                Id = "services.turn", Group = Group, Row = "precision", Order = 100_000, Name = "Turn 15° (R; Shift+R turns 1°)",
                LucideIcon = "rotate-ccw", Value = () => tool.Yaw.ToString("0.#", CultureInfo.InvariantCulture) + "°",
                Select = () => tool.Turn(ServiceTool.CoarseTurn),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "services.face", Group = Group, Row = "precision", Order = 100_001, Name = "Face the nearest road (O)",
                LucideIcon = "signpost", IsSelected = () => tool.FacesRoad, Select = () => tool.FaceRoad(),
            });
        }

        /// <summary>A row per category, in the registry's order; each type shows what it costs to build.</summary>
        public static void RegisterTypes(ServiceTool tool, ServiceRegistry registry)
        {
            int row = 0;
            foreach ((ServiceCategory category, List<ServiceType> types) in ServicePlacement.Menu(registry))
            {
                int order = row++ * 100;
                // The dock's tab for the category (#459), named and pictured as it; a package's dock file may have made it already.
                if (Core.Dock.DockCatalog.Current.Tab(HudTaxonomy.Services, category.Id) == null && Core.Dock.DockCatalog.IsValidId(category.Id))
                {
                    Core.Dock.DockCatalog.Current.Add(new Core.Dock.DockTab
                    {
                        Category = HudTaxonomy.Services, Id = category.Id, Name = category.Name, Order = row,
                        Icon = !string.IsNullOrEmpty(category.Icon) && GlyphPictures.Has(category.Icon) ? category.Icon : "building-2",
                    });
                }

                foreach (ServiceType type in types)
                {
                    string typeId = type.Id;
                    long cost = type.BuildCostCents;
                    HudRegistry.Register(new HudMenuOption
                    {
                        Id = "services.type." + typeId, Group = Group, Row = "category." + category.Id, Order = order++,
                        Name = type.Name, LucideIcon = IconOf(type, category), Feature = FeatureOf(type),
                        // Greyed with the reason rather than refused after the click (#602); a state service also names the state's permission.
                        Refusal = EntryRefusal(type),
                        LockedWhy = LockedHint(type),
                        Permission = () => GameSession.IsScenarioEditor || ServiceOwnership.PlayerRuns(type.CategoryId) ? null : Core.Politics.Permissions.StateServices,
                        IsSelected = () => tool.TypeId == typeId && tool.IsOn(ServiceTool.Mode.Place),
                        Select = () => tool.Pick(typeId),
                        AsksState = () => ServiceTool.Asks(type, ServiceTool.AssetOf(type)),
                        // The dock's data (#600): a tab per service category.
                        Tab = category.Id, Family = "services." + category.Id, Price = () => HudPrice.Each(cost),
                        Value = () => cost > 0 ? DisplayUnits.Money(cost / 100.0) : null,
                        Package = type.Package, // the custom mark (M13 w2 B3)
                    });

                    RegisterLockedModels(type, category, ref order);
                }
            }
        }

        /// <summary>
        /// A type's models that an achievement alone keeps back, each a greyed tile with the lock and the reason on mouse-over
        /// (#828). Shown only while the type has another model on offer: a type with none left locked is greyed whole, by its own tile.
        /// </summary>
        static void RegisterLockedModels(ServiceType type, ServiceCategory category, ref int order)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return;
            foreach (string id in type.AssetIds)
            {
                CatalogAsset asset = catalog.Find(id) ?? catalog.FindLoose(id);
                if (asset == null || !Core.Achievements.AchievementContent.Current.IsAssetLocked(asset.FullId)) continue;
                string fullId = asset.FullId;
                string icon = !string.IsNullOrEmpty(asset.Definition.Icon) && GlyphPictures.Has(asset.Definition.Icon) ? asset.Definition.Icon : IconOf(type, category);
                System.Func<string> why = LockedModelHint(fullId);
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "services.model." + fullId, Group = Group, Row = "category." + category.Id, Order = order++,
                    Name = asset.Definition.Name, LucideIcon = icon, Feature = FeatureOf(type),
                    LockedWhy = why,
                    Select = () => { },
                    Shown = () => why() != null && ServiceTool.AssetOf(type) != null,
                    Tab = category.Id, Family = "services." + category.Id,
                    Package = type.Package,
                });
            }
        }

        /// <summary>What unlocks a model an achievement alone keeps back today, asked twice a second; null while nothing does.</summary>
        static System.Func<string> LockedModelHint(string fullId)
        {
            float next = 0f;
            string hint = null;
            return () =>
            {
                if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + 0.5f;
                    hint = null;
                    long? now = OpenSquare.Commands.AssetCalendar.Now();
                    CatalogAsset asset = AssetCatalog.Current?.Find(fullId);
                    if (!GameSession.IsScenarioEditor && now.HasValue && asset != null &&
                        Core.Achievements.AchievementAssetRule.HidesOnly(asset, Core.Calendar.GameCalendar.ToDate(now.Value)))
                    {
                        hint = Scripting.GameAchievements.WhyAssetLocked(fullId);
                    }
                }

                return hint;
            };
        }

        /// <summary>The type's <see cref="ServiceTool.EntryRefusal"/>, asked afresh twice a second: it looks the calendar and the assets up.</summary>
        static System.Func<string> EntryRefusal(ServiceType type)
        {
            float next = 0f;
            string reason = null;
            return () =>
            {
                if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + 0.5f;
                    reason = ServiceTool.EntryRefusal(type, GameSession.IsScenarioEditor);
                }

                return reason;
            };
        }

        /// <summary>What unlocks a type an achievement alone keeps back (<see cref="ServiceTool.LockedHint"/>), asked twice a second; null while nothing does. The tile shows a lock (#828).</summary>
        static System.Func<string> LockedHint(ServiceType type)
        {
            float next = 0f;
            string hint = null;
            return () =>
            {
                if (Time.unscaledTime >= next)
                {
                    next = Time.unscaledTime + 0.5f;
                    hint = GameSession.IsScenarioEditor ? null : ServiceTool.LockedHint(type);
                }

                return hint;
            };
        }

        /// <summary>The pictogram of a type: its building's, else its category's, else a public building.</summary>
        static string IconOf(ServiceType type, ServiceCategory category)
        {
            string asset = ServiceTool.AssetOf(type)?.Definition.Icon;
            if (!string.IsNullOrEmpty(asset) && GlyphPictures.Has(asset)) return asset;
            if (!string.IsNullOrEmpty(category.Icon) && GlyphPictures.Has(category.Icon)) return category.Icon;
            return "building-2";
        }

        /// <summary>
        /// The feature a scenario locks the type with: <c>service.</c> and its
        /// category, which is named after the ruleset's service entry
        /// ("service.police", "service.health"; docs/design/SERVICES.md).
        /// </summary>
        static string FeatureOf(ServiceType type) => Features.Service(type.CategoryId);

        /// <summary>Why the player may not build a type beyond who runs it (marked English), or null: the scenario's locks.</summary>
        static string Refusal(ServiceType type)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated && !RulesStateAccess.IsUnlocked(world.EntityManager, FeatureOf(type)))
            {
                return Translations.Mark("Not unlocked yet in this scenario.");
            }

            return null;
        }
    }
}
