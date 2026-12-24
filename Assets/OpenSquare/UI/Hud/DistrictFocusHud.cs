using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Districts;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a district specialises in (issue #751), in the districts' panel: a
    /// picture for each focus, its name and what it does on mouse-over; a click
    /// proposes it, a click on the one in force proposes giving it up. Under
    /// them the policies that go well with it, one click each. All of it goes
    /// through politics like any policy; one on its way is shown so.
    /// </summary>
    public static class DistrictFocusHud
    {
        /// <summary>How far from the district water may be for a port, metres.</summary>
        const float WaterWithin = 100f;

        /// <summary>Changes when what is shown here may have: the policies in force and the proposals open.</summary>
        public static uint Stamp
        {
            get
            {
                uint stamp = PolicySession.Book.Revision;
                PoliticsWorld politics = PoliticsSession.Current;
                if (politics == null) return stamp;
                foreach (Proposal p in politics.OpenProposals)
                {
                    if (p.Effect.Kind == PolicyRequests.EffectKind) stamp = unchecked(stamp * 31u + (uint)p.Id + 1u);
                }

                return stamp;
            }
        }

        /// <summary>The focus of a district, for its name on the map; null for none.</summary>
        public static Icon Picture(byte district)
        {
            string glyph = DistrictFocus.GlyphOf(DistrictFocus.Of(PolicySession.Book, PolicySession.Catalog, district));
            return glyph == null ? null : new Icon(glyph);
        }

        /// <summary>The row of focuses and what goes with the one in force.</summary>
        public static void Add(VisualElement into, District district, TerrainMap map)
        {
            PolicyDefinition policy = DistrictFocus.Policy(PolicySession.Catalog);
            World world = World.DefaultGameObjectInjectionWorld;
            if (policy == null || world == null || !world.IsCreated) return;
            byte id = district.Id;
            DistrictFocusKind now = DistrictFocus.Of(PolicySession.Book, PolicySession.Catalog, id);
            bool may = GovernanceSession.LocalMay(Permissions.PoliticsPropose);
            string locked = LockedWhy(world.EntityManager, policy);

            var row = Ui.Box("os-row", "os-district-row");
            // TRANSLATORS: Beside the pictures of what a district may specialise in. Short text: keep the translation short too
            row.Add(Ui.Text("Focus", "os-note", "os-grow"));
            foreach (DistrictFocusKind focus in DistrictFocus.All)
            {
                int value = (int)focus;
                bool on = focus == now;
                bool open = IsOpen(!on, policy.Id, id, value);
                var button = Ui.Plain(new Button(() =>
                {
                    if (on) CommandQueue.Enqueue(new RepealPolicyCommand(policy.Id, id));
                    else CommandQueue.Enqueue(new EnactPolicyCommand(policy.Id, id, value));
                }));
                button.AddToClassList("os-icon-button");
                button.name = "district.focus." + focus.ToString().ToLowerInvariant();
                button.Add(new Icon(DistrictFocus.GlyphOf(focus)));
                button.SetSelected(on);
                button.tooltip = Tip(focus, on, open, locked);
                // Giving a focus up is never locked.
                button.SetEnabled(may && !open && (on || locked == null) && policy.InRange(value));
                row.Add(button);
            }

            into.Add(row);
            if (now == DistrictFocusKind.Port && !NearWater(map, id))
            {
                into.Add(Ui.Text("No water near this district: a port needs a shore or a river.", "os-note", "os-wrap"));
            }

            foreach (FocusCompanion c in DistrictFocus.Companions(now)) AddCompanion(into, world.EntityManager, c, id, now, may);
        }

        static string Tip(DistrictFocusKind focus, bool on, bool open, string locked)
        {
            string text = Translations.T(DistrictFocus.NameOf(focus)) + "\n" + Translations.T(DistrictFocus.Describe(focus));
            // TRANSLATORS: Under what a district focus does, while its proposal is open
            if (open) return text + "\n" + Translations.T("Proposed: it goes through politics now.");
            // TRANSLATORS: Under what a district focus does: a click proposes ending it
            if (on) return text + "\n" + Translations.T("In force. Click to propose giving it up.");
            // TRANSLATORS: Under what a district focus does: a click proposes it
            return text + "\n" + (locked ?? Translations.T("Click to propose it."));
        }

        /// <summary>A policy that goes well with the focus and is not so yet, with a button to propose it.</summary>
        static void AddCompanion(VisualElement into, EntityManager em, FocusCompanion companion, byte district, DistrictFocusKind focus, bool may)
        {
            PolicyBook book = PolicySession.Book;
            PolicyDefinition d = PolicySession.Find(companion.PolicyId);
            if (d == null || companion.IsSo(book, district)) return;
            // Only the district's own can be repealed from here.
            if (companion.Off && !book.IsInForce(d.Id, district)) return;
            int value = companion.Value ?? d.DefaultValue;
            string name = Translations.T(d.Name);
            string text = companion.Off
                // TRANSLATORS: A policy that works against a district's focus. {0} is the policy's name
                ? Translations.T("Without: {0}", name)
                // TRANSLATORS: A policy that goes well with a district's focus. {0} is the policy's name; {1} is its value, such as "30 km/h"
                : d.Value.Has ? Translations.T("{0}: {1}", name, Translations.T(d.ValueText(value))) : name;
            string locked = companion.Off ? null : LockedWhy(em, d);
            bool open = IsOpen(!companion.Off, d.Id, district, value);

            var row = Ui.Box("os-row", "os-district-row");
            row.Add(new Icon(IconKind.Gavel).Classes("os-lead"));
            Label label = Ui.Raw(text, "os-note", "os-grow");
            // TRANSLATORS: {0} is what the district specialises in, such as "Tourism"
            label.tooltip = Translations.T("Goes well with {0}.", Translations.T(DistrictFocus.NameOf(focus)))
                + (string.IsNullOrEmpty(d.Description) ? string.Empty : "\n" + Translations.T(d.Description));
            row.Add(label);
            // TRANSLATORS: A button's tooltip: proposes a policy that goes with the district's focus. Short text: keep the translation short too
            Button propose = Ui.IconButton(IconKind.Check, "Propose it here", () =>
            {
                if (companion.Off) CommandQueue.Enqueue(new RepealPolicyCommand(d.Id, district));
                else CommandQueue.Enqueue(new EnactPolicyCommand(d.Id, district, value));
            });
            if (open) propose.tooltip = Translations.T("Proposed: it goes through politics now.");
            else if (locked != null) propose.tooltip = locked;
            propose.SetEnabled(may && !open && locked == null);
            row.Add(propose);
            into.Add(row);
        }

        /// <summary>Why a policy may not be put in force yet (a Career step, a scenario's lock), translated; null when it may.</summary>
        static string LockedWhy(EntityManager em, PolicyDefinition policy)
        {
            string career = FeatureGate.CareerReason(em, CareerMilestones.PolicyFeature(policy.Category));
            if (career != null) return career;
            string refusal = FeatureGate.PolicyRefusal(em, policy.Id, policy.Category, GameSession.IsScenarioEditor);
            return refusal == null ? null : Translations.T(refusal);
        }

        /// <summary>Whether a proposal for this is already on its way.</summary>
        static bool IsOpen(bool enact, string policyId, byte district, int value)
        {
            PoliticsWorld politics = PoliticsSession.Current;
            if (politics == null) return false;
            string target = PolicyRequests.EffectTarget(enact, policyId, district);
            foreach (Proposal p in politics.OpenProposals)
            {
                if (p.Effect.Kind == PolicyRequests.EffectKind && p.Effect.Target == target && (!enact || p.Effect.Value == value)) return true;
            }

            return false;
        }

        /// <summary>Whether there is water in or beside a district: looked for on a grid over it.</summary>
        static bool NearWater(TerrainMap map, byte district)
        {
            foreach (KeyValuePair<byte, DistrictLayer.Shape> s in DistrictLayer.Shapes(map.DistrictCells))
            {
                if (s.Key != district) continue;
                const int Steps = 24;
                float2 from = s.Value.Min - WaterWithin, to = s.Value.Max + WaterWithin;
                for (int i = 0; i <= Steps; i++)
                {
                    for (int k = 0; k <= Steps; k++)
                    {
                        if (map.IsWater(math.lerp(from, to, new float2(i, k) / Steps))) return true;
                    }
                }

                return false;
            }

            return true; // not painted yet: nothing to say
        }
    }
}
