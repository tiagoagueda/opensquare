using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Command-line tools that end a run with a city open quit through <see cref="UI.GameFlow.Quit(int)"/>: a bare
    /// Application.Quit asks first about unsaved changes, and a windowed player then waits on that question for ever
    /// (the junction grid refusing a map too small for it hung so, wave 12 checks, #1348).
    /// </summary>
    public class DevToolQuitTests
    {
        [TestCase("UI/JunctionGrid.cs")]
        [TestCase("UI/NetworkAudit.cs")]
        [TestCase("UI/ScenarioTownBuilder.cs")]
        public void AToolThatQuitsWithACityOpenGoesPastTheSaveQuestion(string file)
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "OpenSquare", file));
            Assert.That(text, Does.Not.Contain("Application.Quit("), file + " quits round GameFlow, so the player may ask about saving and never quit");
            Assert.That(text, Does.Contain("GameFlow.Quit("));
        }
    }
}
