using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The line tool for railway lines with both ends beyond the map (issue #1414, <see cref="ThroughLines"/>): instead of a depot,
    /// the first click is on a railway end at the edge of the map; then the stations it calls at, or none, and the railway
    /// end it goes out at, which opens it. Goods trains (a kind of their own in the menu) call at no station. The railway
    /// ends are marked while a kind of line that may run through is chosen.
    /// </summary>
    public sealed partial class TransportTool
    {
        /// <summary>How near a railway end the cursor picks it, metres.</summary>
        const float RailwayEndReach = 60f;

        /// <summary>How long the railway ends at the map edge are kept before they are read again, seconds.</summary>
        const float RailwayEndsSeconds = 1f;

        float3? m_Near;
        List<(long id, float x, float z)> m_RailwayEnds = new List<(long id, float x, float z)>();
        float m_RailwayEndsAt = float.NegativeInfinity;
        bool m_OverEnd;

        bool GoodsThrough => LineKind.HasValue && TransitSystems.Of(LineKind.Value).Freight;

        /// <summary>The kind of line drawn from edge to edge: the one chosen, else intercity.</summary>
        TransitMode ThroughKind => LineKind ?? TransitMode.HeavyRail;

        /// <summary>Whether a line drawn now may start at the edge of the map: no depot clicked, and a kind of train that runs through.</summary>
        bool MayRunThrough => CurrentMode == Mode.Line && !m_Depot.HasValue && !m_To.HasValue && (!LineKind.HasValue || TransportEditor.RunsThrough(LineKind.Value));

        /// <summary>Another kind of line was chosen: goods trains need no depot or stops, and a kind that does not run through no edge.</summary>
        void ThroughKindChosen()
        {
            if (GoodsThrough)
            {
                m_Depot = null;
                m_Stops.Clear();
            }
            else if (LineKind.HasValue && !TransportEditor.RunsThrough(LineKind.Value) && m_Near.HasValue)
            {
                m_Near = null;
                m_Stops.Clear();
            }
        }

        /// <summary>The pointer while a line through the map is drawn, or could be started here; false leaves it to the depot and the wizard.</summary>
        bool ThroughPointer(EntityManager em, Vector2 pointer, float3 ground, bool click)
        {
            m_OverEnd = false;
            if (!MayRunThrough) return false;
            if (Time.unscaledTime >= m_RailwayEndsAt + RailwayEndsSeconds)
            {
                m_RailwayEndsAt = Time.unscaledTime;
                m_RailwayEnds = TransportEditor.MapEdgeEndsFor(em, ThroughKind);
            }

            int end = CoachLinks.Nearest(m_RailwayEnds, ground.x, ground.z, RailwayEndReach);
            if (end >= 0 && (m_Near.HasValue || GoodsThrough || TransportEditor.FindFacility(em, ground, TransportEditor.LinePickRadius, t => t.IsDepot) == Entity.Null))
            {
                m_OverEnd = true;
                m_Hover = new float3(m_RailwayEnds[end].x, 0f, m_RailwayEnds[end].z);
                bool same = m_Near.HasValue && ThroughLines.SameEnd(m_Near.Value.x, m_Near.Value.z, m_Hover.x, m_Hover.z);
                m_Reason = same ? Translations.Mark("Trains through the map come in at one railway end and go out at another: choose two.") : null;
                m_Valid = m_Reason == null;
                if (!click || !m_Valid) return true;
                if (!m_Near.HasValue)
                {
                    m_Near = m_Hover;
                    LastMessage = null;
                }
                else
                {
                    Send(new AddThroughLineCommand(m_Near.Value, m_Hover, m_Stops, ThroughKind, math.min(Buses, ThroughLines.MaxTrains)));
                    m_Near = null;
                    m_Stops.Clear();
                }

                return true;
            }

            if (!m_Near.HasValue && !GoodsThrough) return false;
            if (GoodsThrough)
            {
                m_Valid = false;
                m_Reason = Translations.Mark("Click a railway end at the edge of the map.");
                return true;
            }

            float3 deck = StopCursor(em, pointer, ground, out bool onDeck);
            LineStopPick pick = StopUnder(em, ground, onDeck ? deck : (float3?)null);
            m_Reason = pick.Reason;
            m_Valid = m_Reason == null;
            if (pick.Stop != Entity.Null) m_Hover = pick.At;
            if (click && m_Valid) m_Stops.Add(m_Hover);
            return true;
        }

        /// <summary>The railway ends a line may come in and go out at, and the way from the last place clicked to the one under the cursor.</summary>
        void ThroughPreview(int bucket)
        {
            if (!MayRunThrough || (!m_Near.HasValue && !LineKind.HasValue)) return;
            foreach ((long _, float x, float z) in m_RailwayEnds) m_Builder.AddDisc(2, new float3(x, 0f, z), 8f, 0.8f);
            if (!m_Near.HasValue || !m_HasHover || !m_OverEnd) return;
            m_Builder.AddRibbon(bucket, m_Stops.Count > 0 ? m_Stops[m_Stops.Count - 1] : m_Near.Value, m_Hover, 0.8f, 1f);
        }

        /// <summary>What to do next with a line through the map, or null when none is drawn.</summary>
        string ThroughHint()
        {
            if (!MayRunThrough || (!m_Near.HasValue && !GoodsThrough)) return null;
            // TRANSLATORS: the line tool's instruction for goods trains that cross the map, before the first click
            string what = !m_Near.HasValue ? Translations.T("Click the railway end at the edge of the map where the goods trains come in.")
                // TRANSLATORS: the line tool's instruction for goods trains that cross the map, after the first click
                : GoodsThrough ? Translations.T("Click the railway end at the edge of the map where they go out: that opens the line.")
                // TRANSLATORS: the line tool's instruction for a passenger railway line that crosses the map. {0} is how many stations were clicked so far
                : Translations.N(m_Stops.Count, "Click the stations it calls at, or none ({0} so far), then the railway end where it leaves the map: that opens the line.",
                    "Click the stations it calls at, or none ({0} so far), then the railway end where it leaves the map: that opens the line.", m_Stops.Count);
            int trains = math.min(Buses, ThroughLines.MaxTrains);
            // TRANSLATORS: part of the line tool's instruction. {0} is how many trains the line will run; [ and ] are keys
            what += " " + Translations.N(trains, "{0} train ([ and ] change it).", "{0} trains ([ and ] change it).", trains);
            return what + " " + Translations.T(LineKinds.Name(ThroughKind));
        }
    }
}
