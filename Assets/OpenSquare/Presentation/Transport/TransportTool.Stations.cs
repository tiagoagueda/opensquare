using System.Collections.Generic;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The line tool at stations drawn with the station tool (#1764, #1392): a drawn platform under the cursor is its station,
    /// every platform of which is outlined before the click, green where the line can call and red where it cannot (the hint
    /// says why). What is picked is <see cref="TransportEditor.PickLineStop"/>'s to say.
    /// </summary>
    public sealed partial class TransportTool
    {
        /// <summary>How long an answer about the station under the cursor is kept, seconds: a platform may be built or taken away meanwhile.</summary>
        const float StationCheckSeconds = 0.5f;

        readonly LineStopCheck m_StationCheck = new LineStopCheck();
        float m_StationCheckAt;

        /// <summary>The outlines of the platforms of the drawn station under the cursor, on the ground.</summary>
        readonly List<List<float2>> m_StationOutlines = new List<List<float2>>();
        Entity m_OutlinedStation;

        /// <summary>The stop a click takes, for the line being drawn: the town's, or one asked of the state.</summary>
        LineStopPick StopUnder(EntityManager em, float3 ground, float3? deck)
        {
            if (Time.unscaledTime >= m_StationCheckAt + StationCheckSeconds)
            {
                m_StationCheck.Forget();
                m_OutlinedStation = Entity.Null;
                m_StationCheckAt = Time.unscaledTime;
            }

            LineStopPick pick = TransportEditor.PickLineStop(em, m_Depot ?? m_Near.Value, m_Near.HasValue ? ThroughKind : StateLineDrawn ? m_StateKind : LineKind,
                m_Near.HasValue ? m_Stops.Count + 1 : m_Stops.Count, ground, deck, m_StationCheck);
            Entity station = pick.Platform != Entity.Null ? pick.Stop : Entity.Null;
            if (station == m_OutlinedStation && station != Entity.Null) return pick;
            m_OutlinedStation = station;
            m_StationOutlines.Clear();
            if (station != Entity.Null)
            {
                foreach (Entity platform in StationQueries.PlatformsOf(em, station)) m_StationOutlines.Add(StationQueries.Outline(em, platform));
            }

            return pick;
        }

        /// <summary>The station under the cursor, outlined platform by platform.</summary>
        void StationPreview(int bucket)
        {
            if (!m_HasHover || (!m_Near.HasValue && (!m_Depot.HasValue || WizardOn)) || m_OverEnd) return;
            foreach (List<float2> outline in m_StationOutlines)
            {
                for (int i = 0; i < outline.Count; i++)
                {
                    float2 a = outline[i], b = outline[(i + 1) % outline.Count];
                    m_Builder.AddRibbon(bucket, new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y), 0.5f, 1.4f);
                }
            }
        }
    }
}
