using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a drawn pipe, cable or wire (issue #435): what it is, how long,
    /// buried or overhead, who owns it, what flows through it now against what
    /// it can carry, the water pressure, and whether a district hangs on it
    /// alone. Edit takes the utility tool with this line's type, to draw more
    /// of it; the Upgrade page changes the line, its run or a stretch of it to
    /// another type or voltage where it lies (<see cref="ChangeUtilityLinesCommand"/>); Remove takes it out
    /// through the same command the remove tool sends (<see cref="RemoveUtilityCommand"/>).
    /// Lines laid under a street are part of the street's card.
    /// </summary>
    public sealed class UtilityLineInspector : IInspector
    {
        public static readonly UtilityLineInspector Instance = new UtilityLineInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>How far from a line a click on the ground still picks it, metres.</summary>
        const float PickRadius = 3f;

        /// <summary>How near the line's middle the remove command is aimed, metres: only this line is in reach there.</summary>
        const float RemoveRadius = 1f;

        /// <summary>The last remove sent from the card, and the line it was for: its refusal is shown.</summary>
        RemoveUtilityCommand m_Sent;
        InspectTarget m_SentFor;

        /// <summary>The last change of type or voltage sent from the card, and the line it was for: its refusal is shown.</summary>
        ChangeUtilityLinesCommand m_Changed;
        InspectTarget m_ChangedFor;

        // The Upgrade page, kept across refreshes (#435), its buttons, and where a click aims.
        KeptPage m_Upgrade;
        readonly List<(LineType to, Button button)> m_Options = new List<(LineType, Button)>();
        float3[] m_Middles = Array.Empty<float3>();
        InspectTarget m_UpgradeFor;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            Vector3 p = ray.GetPoint(groundDistance);
            Entity line = UtilityEditor.FindLine(em, new float3(p.x, p.y, p.z), PickRadius);
            if (line == Entity.Null) return false;
            target = new InspectTarget(line);
            // Behind a road (0.5) and a junction (0.25): a line drawn along a street leaves the street its clicks.
            distance = groundDistance + 0.75f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            target.Entity != Entity.Null && em.Exists(target.Entity) && em.HasComponent<UtilityLine>(target.Entity);

        /// <summary>The line's two ends.</summary>
        internal static bool Ends(EntityManager em, Entity line, out float3 a, out float3 b)
        {
            a = b = default;
            if (!em.HasComponent<UtilityLine>(line)) return false;
            UtilityLine data = em.GetComponentData<UtilityLine>(line);
            if (!em.HasComponent<UtilityPoint>(data.A) || !em.HasComponent<UtilityPoint>(data.B)) return false;
            a = em.GetComponentData<UtilityPoint>(data.A).Position;
            b = em.GetComponentData<UtilityPoint>(data.B).Position;
            return true;
        }

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity line = target.Entity;
            UtilityLine data = em.GetComponentData<UtilityLine>(line);
            string typeId = data.Type.ToString();
            LineType type = UtilityCatalog.Line(typeId);
            UtilityKind kind = type?.Kind ?? UtilityKind.None;
            view.Title(NetworkPieceCard.KindIcon(kind), type != null ? type.ShownName : NetworkPieceCard.KindName(kind), NetworkPieceCard.KindName(kind));
            Ends(em, line, out float3 a, out float3 b);
            float3 middle = (a + b) * 0.5f;
            view.GoTo(middle);
            if (NetworkPieceCard.KindLens(kind) is string lens) view.Lens(lens);

            // Edit: the tool, with this type, to draw more of it (#435; a bigger type is a step of [ ]).
            string family = UtilityFamilies.FamilyOfType(typeId);
            if (family != null)
            {
                string toolId = UtilityFamilies.IsKnown(family) ? family : "utility.family." + family;
                view.Edit(toolId, () => UnityEngine.Object.FindAnyObjectByType<UtilityTool>()?.SelectVariant(typeId));
                view.Role(toolId);
            }

            // TRANSLATORS: A row in a panel in the utility line inspector, beside the ruler icon. {0} is a length
            view.Row(IconKind.Ruler, Translations.T("{0} long", DisplayUnits.Length(data.Length)));
            if (type != null)
            {
                view.Row(type.Overhead ? IconKind.PowerLine : IconKind.Underground,
                    // TRANSLATORS: A row in a panel in the utility line inspector, beside the power line icon. Short text: keep the translation short too
                    type.Overhead ? Translations.T("Overhead, on poles or pylons") : Translations.T("Buried"));
                if (!UtilityFacilityInspector.LinkCompanyRow(em, line, view))
                {
                    NetworkPieceCard.OwnerRow(view, Transmission.StateOwns(UtilityRules.Current, type),
                        Translations.T("Part of the state's network: the state builds and runs it."));
                }
            }

            // What flows through it now, at the last solve.
            if (UtilityStatus.Lines.TryGetValue(line, out LineStatus status))
            {
                if (!status.Live)
                {
                    view.Row(IconKind.Warning, Translations.T("Nothing flows through it: it is not joined to a supply."), null, FactTone.Warning);
                }
                else
                {
                    // TRANSLATORS: A row in a panel in the utility line inspector, beside the statistics icon. {0} is a percentage
                    view.Row(IconKind.Statistics, Translations.T("{0} of what it can carry", DisplayUnits.Permille(status.LoadPermille)),
                        type != null && Measured(kind) ? Flow(kind, status.Flow) + " / " + Flow(kind, type.Capacity) : null,
                        status.LoadPermille >= 1000 ? FactTone.Bad : status.LoadPermille >= 850 ? FactTone.Warning : FactTone.Normal);
                }

                if (kind == UtilityKind.Water && status.PressureKpa > 0)
                {
                    // TRANSLATORS: A row in a panel in the utility line inspector, beside the water icon. {0} is a number
                    view.Row(IconKind.Water, Translations.T("Pressure {0} kPa", DisplayUnits.Number(status.PressureKpa)));
                }

                if (status.Tripped) view.Row(IconKind.Warning, Translations.T("Tripped: more passed through it than it can carry."), null, FactTone.Bad);
                if (status.NoFall) view.Row(IconKind.Warning, Translations.T("It cannot drain: the ground rises too much for its fall."), null, FactTone.Warning);
            }

            UtilityFacilityInspector.SinglePointRows(line, view);

            // Remove: the remove tool's command, aimed at the middle of this line.
            InspectTarget shown = target;
            bool landmark = em.HasComponent<Simulation.Roads.LandmarkUtilityRun>(line);
            if (!landmark)
            {
                // TRANSLATORS: A button label in the utility line inspector. Short text: keep the translation short too
                var remove = Ui.Button("Remove", () =>
                {
                    m_Sent = new RemoveUtilityCommand(middle, RemoveRadius);
                    m_SentFor = shown;
                    SentCommands.Send(m_Sent);
                });
                remove.tooltip = Translations.T("Take this line out");
                var row = Ui.Box("os-row", "os-inspect-row");
                row.Add(remove);
                view.Add(row);
            }
            else
            {
                view.Note(Translations.T("This line belongs to a landmark: it goes only with the landmark."));
            }

            if (m_Sent != null && m_SentFor.Same(shown) && SentCommands.Result(m_Sent) is RemoveUtilityCommand result && result.Reason != null)
            {
                view.Note(Translations.T(result.Reason));
            }

            if (!landmark) FillUpgrade(em, line, type, kind, shown, view);
            NetworkPieceCard.FillPages(NetworkPiece.UtilityLine, em, target, view);
        }

        /// <summary>
        /// The Upgrade page (#435): the types this line may become where it
        /// lies, then, for a power line, the other voltages it may take, each
        /// a button with what it carries and costs on mouse-over, sent as
        /// <see cref="ChangeUtilityLinesCommand"/> for the pieces the scope row
        /// takes (<see cref="NetworkEditScope"/>: this line, its run, or a
        /// stretch dragged along it); greyed with the reason where the
        /// municipality may not lay it. Undone within the undo minute. The
        /// page is kept across refreshes (<see cref="KeptPage"/>): its buttons
        /// are made again only when the line or its choices change.
        /// </summary>
        void FillUpgrade(EntityManager em, Entity line, LineType type, UtilityKind kind, InspectTarget shown, InspectView view)
        {
            List<LineType> sizes = UtilityLineChange.Options(em, line);
            List<LineType> voltages = UtilityLineChange.VoltageOptions(em, line);
            if (type == null || sizes.Count + voltages.Count == 0) return;

            // TRANSLATORS: A text in the utility line inspector. Short text: keep the translation short too
            view.Tab("Upgrade");
            NetworkEditScope.For(em, line);
            List<Entity> pieces = NetworkEditScope.Pieces();
            m_Middles = NetworkEditScope.Middles(em);
            m_UpgradeFor = shown;

            m_Upgrade ??= new KeptPage();
            if (m_Upgrade.Reshape(line.Index + "." + line.Version + ":" + type.Id + ":" + Ids(sizes) + "|" + Ids(voltages)))
            {
                m_Options.Clear();
                if (sizes.Count > 0) m_Upgrade.Body.Add(Options(sizes, type, kind, false));
                if (voltages.Count > 0) m_Upgrade.Body.Add(Options(voltages, type, kind, true));
            }

            bool editor = Core.GameSession.IsScenarioEditor;
            foreach ((LineType to, Button button) in m_Options)
            {
                string refusal = null;
                long cents = 0;
                foreach (Entity piece in pieces)
                {
                    refusal ??= UtilityLineChange.Check(em, piece, to, editor, false);
                    if (!editor) cents += UtilityLineChange.CostCents(em, piece, to);
                }

                // TRANSLATORS: A text in the utility line inspector. {0} is a flow
                string carries = Measured(kind) ? Translations.T("Carries {0}", Flow(kind, to.Capacity)) : to.ShownName;
                // TRANSLATORS: A tooltip in the utility line inspector. {0} is the carries; {1} is an amount of money
                button.tooltip = refusal != null ? Translations.T(refusal) : Translations.T("{0}; costs {1}", carries, DisplayUnits.Money(cents / 100.0));
                button.SetEnabled(refusal == null);
            }

            string note = m_Changed != null && m_ChangedFor.Same(shown) && SentCommands.Result(m_Changed) is ChangeUtilityLinesCommand result && result.Reason != null
                ? Translations.T(result.Reason) : null;
            m_Upgrade.Show(em, view, note);
        }

        static string Ids(List<LineType> types)
        {
            var ids = new List<string>(types.Count);
            foreach (LineType t in types) ids.Add(t.Id);
            return string.Join(",", ids);
        }

        /// <summary>A row of the types the pieces may become; a voltage's row starts with the transformer's picture. Made once; <see cref="FillUpgrade"/> updates it.</summary>
        VisualElement Options(List<LineType> options, LineType type, UtilityKind kind, bool voltage)
        {
            var buttons = Ui.Box("os-row", "os-inspect-row");
            if (voltage)
            {
                var lead = new Icon(IconKind.Transformer).Classes("os-icon-md", "os-lead-sm");
                lead.tooltip = Translations.T("Another voltage: where it meets anything at its old voltage, a transformer joins it again");
                buttons.Add(lead);
            }

            foreach (LineType option in options)
            {
                LineType to = option;
                var button = new Button(() => Send(to));
                IconKind icon = voltage ? (to.Rating > type.Rating ? IconKind.MoveUp : IconKind.MoveDown)
                    : to.Capacity > type.Capacity ? IconKind.RoadUpgrade : NetworkPieceCard.KindIcon(kind);
                button.Add(new Icon(icon).Classes("os-icon-md", "os-lead-sm"));
                button.Add(Ui.Raw(to.ShownName));
                buttons.Add(button);
                m_Options.Add((to, button));
            }

            return buttons;
        }

        void Send(LineType to)
        {
            m_Changed = new ChangeUtilityLinesCommand(m_Middles, to.Id);
            m_ChangedFor = m_UpgradeFor;
            SentCommands.Send(m_Changed);
        }

        /// <summary>Whether a utility's flow is in watts (power) or millilitres a second (water, sewage, storm water).</summary>
        static bool Measured(UtilityKind kind) => kind is UtilityKind.Power or UtilityKind.Water or UtilityKind.Sewage or UtilityKind.Storm;

        /// <summary>A flow in the utility's units: megawatts for power, litres a second for water, sewage and storm water.</summary>
        static string Flow(UtilityKind kind, long amount) => kind == UtilityKind.Power
            ? DisplayUnits.Number(Math.Abs(amount) / 1_000_000.0, "0.0") + " MW"
            : DisplayUnits.SmallFlow(Math.Abs(amount) / 1000.0, "0.0");
    }
}
