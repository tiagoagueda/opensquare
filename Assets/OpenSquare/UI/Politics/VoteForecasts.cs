using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// An elected body's seats as a half circle of dots (issue #1791): the good colour for those expected to vote
    /// for, the bad one for those against, faint for the undecided between them.
    /// </summary>
    public sealed class SeatArc : VisualElement
    {
        /// <summary>The most dots drawn: a bigger body is drawn to scale.</summary>
        public const int MaxDots = 60;

        int m_For, m_Against, m_Total;

        public SeatArc(int seatsFor, int seatsAgainst, int seatsTotal)
        {
            AddToClassList("os-seat-arc");
            Set(seatsFor, seatsAgainst, seatsTotal);
            generateVisualContent += Draw;
        }

        public void Take(SeatArc other) => Set(other.m_For, other.m_Against, other.m_Total);

        void Set(int seatsFor, int seatsAgainst, int seatsTotal)
        {
            if (seatsFor == m_For && seatsAgainst == m_Against && seatsTotal == m_Total) return;
            (m_For, m_Against, m_Total) = (seatsFor, seatsAgainst, seatsTotal);
            MarkDirtyRepaint();
        }

        /// <summary>The dots for, undecided and against that <paramref name="seatsTotal"/> seats are drawn with: at most <see cref="MaxDots"/>, a side with seats always at least one.</summary>
        internal static (int yes, int none, int no) Dots(int seatsFor, int seatsAgainst, int seatsTotal)
        {
            if (seatsTotal <= 0) return (0, 0, 0);
            if (seatsTotal <= MaxDots) return (seatsFor, seatsTotal - seatsFor - seatsAgainst, seatsAgainst);
            int Scale(int seats) => seats == 0 ? 0 : Math.Max(1, (int)Math.Round(seats * (double)MaxDots / seatsTotal));
            int yes = Scale(seatsFor), no = Scale(seatsAgainst);
            return (yes, Math.Max(0, MaxDots - yes - no), no);
        }

        void Draw(MeshGenerationContext context)
        {
            Rect r = contentRect;
            (int yes, int none, int no) = Dots(m_For, m_Against, m_Total);
            int count = yes + none + no;
            if (count == 0 || r.width <= 0f || r.height <= 0f) return;

            // Rows from the outside in, each with seats in proportion to its length.
            int rows = count <= 8 ? 1 : count <= 25 ? 2 : 3;
            float outer = Mathf.Min(r.width * 0.5f, r.height) - 2f;
            float gap = outer * 0.27f;
            var centre = new Vector2(r.center.x, r.yMax - 2f);
            float length = 0f;
            for (int i = 0; i < rows; i++) length += outer - i * gap;
            var dots = new List<(float angle, float radius)>(count);
            int left = count;
            for (int i = 0; i < rows; i++)
            {
                float radius = outer - i * gap;
                int n = i == rows - 1 ? left : Mathf.Min(left, Mathf.RoundToInt(count * radius / length));
                left -= n;
                for (int k = 0; k < n; k++) dots.Add((n == 1 ? 90f : 180f * k / (n - 1), radius));
            }

            dots.Sort((a, b) => a.angle != b.angle ? a.angle.CompareTo(b.angle) : b.radius.CompareTo(a.radius));
            float size = Mathf.Clamp(Mathf.PI * outer / (count / (float)rows + 1f) * 0.42f, 1.2f, gap * 0.45f);
            Painter2D p = context.painter2D;
            for (int i = 0; i < dots.Count; i++)
            {
                float a = (180f - dots[i].angle) * Mathf.Deg2Rad; // those for on the left
                p.fillColor = UiColours.Tone(i < yes ? UiTone.Good : i < yes + none ? UiTone.Faint : UiTone.Bad);
                p.BeginPath();
                p.Arc(centre + new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * dots[i].radius, size, 0f, 360f);
                p.Fill();
            }
        }
    }

    /// <summary>
    /// How a proposal is expected to fare, before it is put and while it is open (issue #1791): the seats as a half
    /// circle, who decides, what it costs, and in words on mouse-over. From <see cref="PoliticsWorld.Preview"/> and
    /// <see cref="PoliticsWorld.Forecast"/>; looking changes nothing.
    /// </summary>
    public static class VoteForecasts
    {
        sealed class Kept
        {
            public long Day;
            public Vote? PlayerVote;
            public ProposalStage Stage;
            public VotePreview Preview;
        }

        // Counting asks every household, so an open proposal's count is kept for the day.
        static readonly ConditionalWeakTable<Proposal, Kept> s_Kept = new ConditionalWeakTable<Proposal, Kept>();

        /// <summary>An open proposal's forecast, counted once a day (and when the player's party changes its vote).</summary>
        public static VotePreview Of(PoliticsWorld w, Proposal p)
        {
            Kept k = s_Kept.GetValue(p, _ => new Kept());
            if (k.Preview == null || k.Day != w.Day || k.PlayerVote != p.PlayerVote || k.Stage != p.Stage)
            {
                k.Day = w.Day;
                k.PlayerVote = p.PlayerVote;
                k.Stage = p.Stage;
                k.Preview = w.Forecast(p);
            }

            return k.Preview;
        }

        /// <summary>
        /// What a click would ask, in words, for its tooltip: who decides and how they would vote today. Null when
        /// it is done at once or no politics runs. What was turned down not long ago says first how long it waits
        /// (issue #1789). Built when the tooltip shows (<see cref="Tooltips.SetExtra"/>).
        /// </summary>
        public static string Words(Func<PoliticsWorld, ProposalRequest> ask)
        {
            using IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality); // a neighbour's player: its own politics
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null || !w.Started) return null;
            ProposalRequest r = ask(w);
            if (r.Kind == null || w.DecidedAtOnce(r)) return null;
            VotePreview f = w.Preview(r, 0);
            return f.RetryDay > w.Day ? PoliticsSession.WaitWords(f.RetryDay - w.Day) + "\n" + Words(f) : Words(f);
        }

        /// <summary>A forecast's row for something not yet asked, or null when it would be done at once.</summary>
        public static VisualElement Row(PoliticsWorld w, in ProposalRequest r)
        {
            if (w == null || !w.Started || w.DecidedAtOnce(r)) return null;
            VotePreview f = w.Preview(r, 0);
            VisualElement row = Row(f, r.CostCents);
            if (f.RetryDay > w.Day)
            {
                long days = f.RetryDay - w.Day;
                // TRANSLATORS: How long until a proposal's vote or decision. {0} is the count
                Label wait = Ui.Raw(Translations.N(days, "{0} day", "{0} days"), "os-tiny", "os-forecast-fail");
                wait.name = "forecast.wait";
                wait.tooltip = PoliticsSession.WaitWords(days);
                wait.pickingMode = PickingMode.Position;
                row.Insert(0, wait);
            }

            return row;
        }

        public static string Words(VotePreview f)
        {
            switch (f.DecidedBy)
            {
                case Approver.Body:
                    return (f.WouldPass
                            // TRANSLATORS: A vote's forecast, on mouse-over. {0} seats for, {1} against, {2} in all
                            ? Translations.T("The assembly would pass it today: {0} seats for, {1} against, of {2}.", f.SeatsFor, f.SeatsAgainst, f.SeatsTotal)
                            // TRANSLATORS: A vote's forecast, on mouse-over. {0} seats for, {1} against, {2} in all
                            : Translations.T("The assembly would reject it today: {0} seats for, {1} against, of {2}.", f.SeatsFor, f.SeatsAgainst, f.SeatsTotal));
                case Approver.Referendum:
                {
                    long counted = Math.Max(1, f.TownFor + f.TownAgainst);
                    // TRANSLATORS: A referendum's forecast, on mouse-over. {0} is a number, the share of voters for it
                    return Translations.T("A referendum decides: {0} % of those with a view would vote for it today.", DisplayUnits.Number(f.TownFor * 100.0 / counted, "0"));
                }

                case Approver.State:
                    // TRANSLATORS: Who decides a proposal, on mouse-over
                    return Translations.T("The state decides it.");
                case Approver.Region:
                    // TRANSLATORS: Who decides a proposal, on mouse-over
                    return Translations.T("The region decides it.");
                default:
                    // TRANSLATORS: Who decides a proposal, on mouse-over
                    return Translations.T("The mayor decides it.");
            }
        }

        static IconKind DeciderIcon(Approver by) => by switch
        {
            Approver.Body => IconKind.Seat,
            Approver.Referendum => IconKind.Vote,
            Approver.State => IconKind.Politics,
            Approver.Region => IconKind.Globe,
            _ => IconKind.Mayor,
        };

        /// <summary>The seats' half circle alone (or the decider's picture when no body votes), with the words on mouse-over.</summary>
        public static VisualElement Picture(VotePreview f)
        {
            VisualElement picture;
            if (f.DecidedBy == Approver.Body && f.SeatsTotal > 0) picture = new SeatArc(f.SeatsFor, f.SeatsAgainst, f.SeatsTotal);
            else picture = new Icon(DeciderIcon(f.DecidedBy)).Classes("os-icon-sm", "os-lead");
            picture.pickingMode = PickingMode.Position;
            picture.tooltip = Words(f);
            return picture;
        }

        /// <summary>Who decides, the seats, whether it would pass, and the cost.</summary>
        public static VisualElement Row(VotePreview f, long costCents)
        {
            var row = Ui.Box("os-row", "os-vote-forecast"); // not the weather panel's os-forecast (#1993)
            row.name = "forecast";
            row.tooltip = Words(f);
            row.Add(new Icon(DeciderIcon(f.DecidedBy)).Classes("os-icon-sm", "os-lead"));
            bool votes = f.DecidedBy == Approver.Body || f.DecidedBy == Approver.Referendum;
            if (f.DecidedBy == Approver.Body && f.SeatsTotal > 0)
            {
                row.Add(new SeatArc(f.SeatsFor, f.SeatsAgainst, f.SeatsTotal) { pickingMode = PickingMode.Ignore });
                row.Add(Ui.Raw(DisplayUnits.Number(f.SeatsFor) + " : " + DisplayUnits.Number(f.SeatsAgainst), "os-stat-value"));
            }

            if (votes) row.Add(new Icon(f.WouldPass ? IconKind.Check : IconKind.Close).Classes("os-icon-sm", "os-lead", f.WouldPass ? "os-forecast-pass" : "os-forecast-fail"));
            row.Add(Ui.Box("os-grow"));
            if (costCents > 0)
            {
                var cost = Ui.Box("os-stat");
                cost.Add(new Icon(IconKind.Money));
                cost.Add(Ui.Raw(DisplayUnits.Money(costCents / 100.0), "os-stat-value"));
                // TRANSLATORS: The tooltip of a proposal's price
                Ui.LocaliseTooltip(cost, "What it costs the city");
                row.Add(cost);
            }

            return row;
        }

        /// <summary>
        /// What residents would feel: a picture per topic with an arrow up (better) or down (worse), two for a strong
        /// effect; null when nothing is felt. <paramref name="local"/> is felt where it holds, <paramref name="city"/> across the town.
        /// </summary>
        public static VisualElement Felt(IReadOnlyList<int> city, IReadOnlyList<int> local)
        {
            VisualElement row = null;
            foreach (Topic topic in Topics.All)
            {
                int t = (int)topic;
                int near = local != null && t < local.Count ? local[t] : 0;
                int town = city != null && t < city.Count ? city[t] : 0;
                int felt = near != 0 ? near : town;
                if (felt == 0) continue;
                row ??= Ui.Box("os-row", "os-wrap", "os-felt");
                var item = Ui.Box("os-row", "os-felt-topic");
                item.Add(new Icon(PoliticsHud.TopicIcon(topic)).Classes("os-icon-sm"));
                int arrows = Math.Abs(felt) >= StrongBp ? 2 : 1;
                for (int i = 0; i < arrows; i++) item.Add(new Icon(felt > 0 ? IconKind.MoveUp : IconKind.MoveDown).Classes("os-felt-arrow", felt > 0 ? "os-forecast-pass" : "os-forecast-fail"));
                string name = Translations.T(Topics.Name(topic));
                item.tooltip = felt > 0
                    // TRANSLATORS: What residents feel of a policy, on mouse-over. {0} is a topic, such as "Noise"
                    ? Translations.T("{0}: residents would find it better", name)
                    // TRANSLATORS: What residents feel of a policy, on mouse-over. {0} is a topic, such as "Noise"
                    : Translations.T("{0}: residents would find it worse", name);
                row.Add(item);
            }

            return row;
        }

        /// <summary>From this effect on a topic, in basis points, two arrows.</summary>
        internal const int StrongBp = 1_000;

        /// <summary>
        /// What is asked beside what is in force: the vote mark, the value asked, the seats, the days left and a way to
        /// take it back.
        /// </summary>
        public static VisualElement Pending(PoliticsWorld w, Proposal p, string value, Action<OpenSquare.Commands.ISimCommand> send)
        {
            var row = Ui.Box("os-row", "os-pending");
            row.name = "pending." + p.Id;
            row.tooltip = p.Title + "\n" + PoliticsHud.StageName(p);
            row.Add(new Icon(IconKind.Vote).Classes("os-icon-sm", "os-lead"));
            if (!string.IsNullOrEmpty(value)) row.Add(Ui.Raw(value, "os-stat-value"));
            if (p.Stage <= ProposalStage.AwaitingDecision) row.Add(Picture(Of(w, p)));
            row.Add(Ui.Box("os-grow"));
            if (p.StageEndsDay > w.Day)
            {
                // TRANSLATORS: How long until a proposal's vote or decision. {0} is the count
                row.Add(Ui.Raw(Translations.N(p.StageEndsDay - w.Day, "{0} day", "{0} days"), "os-tiny", "os-dim"));
            }

            if (p.SponsorParty == w.PlayerPartyId && p.Stage < ProposalStage.ChallengeWindow)
            {
                int id = p.Id;
                Button back = Ui.IconButton(IconKind.Restore, "Withdraw it", () => send(new OpenSquare.Commands.WithdrawProposalCommand(id)), "os-quiet", "os-econ-small");
                back.name = "pending.withdraw." + id;
                row.Add(back);
            }

            return row;
        }
    }
}
