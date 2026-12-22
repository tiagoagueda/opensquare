using System.Collections.Generic;
using OpenSquare.Core.Goals;
using OpenSquare.Scripting;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// The budget's challenges (issue #651), under the grants: the offers with
    /// a tick and a cross, those under way with their progress, and those
    /// settled (met, missed, declined or lapsed), latest first.
    /// </summary>
    public sealed partial class EconomyPanels
    {
        /// <summary>Settled challenges the panel lists.</summary>
        const int SettledShown = 6;

        void BuildChallenges()
        {
            if (!ChallengeSystem.On()) return;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            ChallengeBook book = ChallengeBookState.Find(world.EntityManager);
            if (book == null || book.Open.Count == 0 && book.History.Count == 0) return;

            m_Body.Add(Section(IconKind.Grant, "State challenges: goals the state pays for in full when they are met"));
            foreach (ChallengeEntry e in book.Open)
            {
                VisualElement row = ChallengeViews.Row(book, e);
                row.name = "challenge-" + e.Id; // another challenge in the same place is another row
                m_Body.Add(row);
            }

            IReadOnlyList<ChallengeEntry> history = book.History;
            for (int i = history.Count - 1, shown = 0; i >= 0 && shown < SettledShown; i--, shown++)
            {
                ChallengeEntry e = history[i];
                IconKind mark = e.State == ChallengeState.Met ? IconKind.Check : e.State == ChallengeState.Missed ? IconKind.Close : IconKind.Minus;
                VisualElement row = Line(new Icon(mark), ChallengeViews.Tooltip(e),
                    Cell(ChallengeViews.Words(e.Id), "os-grow"), Cell(Money(e.RewardCents), e.State == ChallengeState.Met ? "os-econ-strong" : "os-dim"));
                row.name = "challenge-done-" + e.Id + "-" + e.ClosedMonth;
                m_Body.Add(row);
            }
        }
    }
}
