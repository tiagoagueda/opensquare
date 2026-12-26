using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The dock's options card (issue #1703): no button, read-out or name lies over another, each stays inside its own
    /// row, and a long name leaves room for the buttons, at the screen sizes where text and pixels round differently.
    /// </summary>
    [Category(TestCategories.Text)]
    public class DockCardLayoutTests
    {
        const float Tolerance = 1f;

        GameObject m_Host;
        PanelSettings m_Panel;
        RenderTexture m_Target;

        [Category(TestCategories.Slow)]
        [Timeout(TestTimeouts.Slow)] // may be the first to start the UI, see UiLayoutTests
        [UnityTest] public IEnumerator At1366x768() => Check(1366, 768);
        [Category(TestCategories.Slow)]
        [UnityTest] public IEnumerator At1600x900() => Check(1600, 900);
        [Category(TestCategories.Slow)]
        [UnityTest] public IEnumerator At1920x1080() => Check(1920, 1080);

        IEnumerator Check(int width, int height)
        {
            m_Panel = ScriptableObject.CreateInstance<PanelSettings>();
            m_Panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>(Ui.ResourceFolder + "Theme");
            m_Panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            m_Panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            m_Panel.match = 1f;
            m_Panel.referenceResolution = Ui.ReferenceResolution;
            m_Target = new RenderTexture(width, height, 0);
            m_Target.Create();
            m_Panel.targetTexture = m_Target;
            m_Host = new GameObject("Dock card layout test");
            var document = m_Host.AddComponent<UIDocument>();
            document.panelSettings = m_Panel;
            VisualElement root = document.rootVisualElement;
            root.AddToClassList("os-root");
            Ui.AddStyles(root);

            var failures = new List<string>();
            // Two to nine buttons a row, beside names of several lengths, so that some rows just fill the card.
            for (int count = 2; count <= 9; count++)
            {
                root.Clear();
                var body = Ui.Box("os-dock-body");
                var tiles = new ScrollView(ScrollViewMode.Horizontal);
                tiles.AddToClassList("os-dock-tiles");
                body.Add(tiles);
                var rows = new List<List<HudMenuOption>>
                {
                    Choice(count, "Open"),
                    Choice(count, "The buildings on the left of the runway"),
                    Figures(count),
                    Switch(),
                    Choice(count, "Terminal"),
                    Valued(count),
                };
                body.Add(OptionsCard.Build(rows, Element, true, () => { }, out ScrollView scroll));
                root.Add(body);
                for (int i = 0; i < 10; i++) { EditorApplication.QueuePlayerLoopUpdate(); yield return null; }

                List<VisualElement> shown = scroll.Query(className: "os-dock-option-row").ToList();
                Assert.That(shown.Count, Is.EqualTo(rows.Count));
                Assert.That(shown[0].worldBound.height, Is.GreaterThan(0f), "The offscreen panel must have laid out.");
                var options = new List<VisualElement>();
                for (int i = 0; i < shown.Count; i++)
                {
                    VisualElement row = shown[i];
                    List<VisualElement> buttons = row.Query(className: "os-option").ToList();
                    // A long name must not squeeze the buttons into a column.
                    if (rows[i].Count > 1 && rows[i][0].Value == null)
                    {
                        int abreast = buttons.FindAll(b => Mathf.Abs(b.worldBound.yMin - buttons[0].worldBound.yMin) <= Tolerance).Count;
                        if (abreast < Mathf.Min(3, count)) failures.Add($"{count} a row: only {abreast} abreast beside \"{rows[i][0].Name}\"");
                    }

                    foreach (VisualElement name in row.Query(className: "os-dock-option-name").ToList())
                    {
                        name.name = "name " + i;
                        buttons.Add(name);
                    }

                    foreach (VisualElement option in buttons)
                    {
                        Rect o = option.worldBound, r = row.worldBound;
                        if (o.xMin < r.xMin - Tolerance || o.xMax > r.xMax + Tolerance || o.yMin < r.yMin - Tolerance || o.yMax > r.yMax + Tolerance)
                            failures.Add($"{count} a row: {option.name} {o} outside its row {r}");
                        options.Add(option);
                    }
                }

                for (int a = 0; a < options.Count; a++)
                {
                    for (int b = a + 1; b < options.Count; b++)
                    {
                        Rect x = options[a].worldBound, y = options[b].worldBound;
                        if (Mathf.Min(x.xMax, y.xMax) - Mathf.Max(x.xMin, y.xMin) > Tolerance && Mathf.Min(x.yMax, y.yMax) - Mathf.Max(x.yMin, y.yMin) > Tolerance)
                            failures.Add($"{count} a row: {options[a].name} {x} over {options[b].name} {y}");
                    }
                }
            }

            Assert.That(failures, Is.Empty, $"{width}x{height}\n" + string.Join("\n", failures));
        }

        static List<HudMenuOption> Choice(int count, string selected)
        {
            var row = new List<HudMenuOption>();
            for (int i = 0; i < count; i++)
            {
                bool lit = i == 0;
                row.Add(new HudMenuOption { Id = selected + "." + i, Name = lit ? selected : "Other", IsSelected = () => lit, Select = () => { } });
            }

            return row;
        }

        /// <summary>Settings that show their value under the pictogram, none of them lit: the airport tools' rows, which overlapped.</summary>
        static List<HudMenuOption> Valued(int count)
        {
            string[] values = { "right", "20 m", "ramp", "13 m", "heliport", "350 kW", "no cap", "check-in desk", "2" };
            var row = new List<HudMenuOption>();
            for (int i = 0; i < count; i++)
            {
                string value = values[i % values.Length];
                row.Add(new HudMenuOption { Id = "valued." + i, Name = "Setting", IsSelected = () => false, Value = () => value, Select = () => { } });
            }

            return row;
        }

        static List<HudMenuOption> Figures(int count)
        {
            var row = new List<HudMenuOption>();
            for (int i = 0; i < count; i++) row.Add(new HudMenuOption { Id = "figure." + i, Name = "Jobs at the airport in view: employer " + i, Value = () => "1 234" });
            return row;
        }

        static List<HudMenuOption> Switch() =>
            new List<HudMenuOption> { new HudMenuOption { Id = "switch", Name = "Level the ground", IsSelected = () => true, Select = () => { } } };

        /// <summary>An option as the HUD builds it (<c>Hud.OptionElement</c>), with the classes that size it.</summary>
        static VisualElement Element(HudMenuOption o)
        {
            VisualElement e;
            if (o.Select != null)
            {
                e = new Button();
                e.AddToClassList("os-tool");
                e.AddToClassList("os-option");
                e.EnableInClassList("os-option-valued", o.Value != null);
            }
            else
            {
                e = Ui.Box("os-option", "os-option-readout");
            }

            e.name = o.Id;
            e.Add(new Icon(o.Icon));
            if (o.Value != null) e.Add(Ui.Raw(o.Value(), "os-option-value"));
            return e;
        }

        [TearDown]
        public void TearDown()
        {
            if (m_Host != null) Object.DestroyImmediate(m_Host);
            if (m_Panel != null) Object.DestroyImmediate(m_Panel);
            if (m_Target != null) { m_Target.Release(); Object.DestroyImmediate(m_Target); }
        }
    }
}
