using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Utilities
{
    /// <summary>
    /// A line that follows a road (issue #696): clicked beside one, it runs on
    /// that road's verge, on the cursor's side, through junctions while the
    /// cursor stays with the road, and goes straight on where the cursor leaves
    /// it. Built by the parallel command (one strand, at offset 0 along the
    /// verge path). The state's lines, and those asked of the state, go straight.
    /// </summary>
    public sealed partial class UtilityTool
    {
        /// <summary>A drag this far on screen builds on letting go, pixels.</summary>
        const float DragPixels = 24f;

        readonly RoadChain m_Chain = new RoadChain();

        /// <summary>The joints of the followed line being drawn; empty when it goes straight.</summary>
        readonly List<float3> m_Joints = new List<float3>();

        long m_FollowCost;
        int m_FollowKey;
        float m_FollowCheckedAt;
        string m_FollowReason;
        Vector2 m_DragFrom;
        bool m_Dragging;

        public bool FollowRoads
        {
            get => RoadFollow.Lines;
            set
            {
                RoadFollow.Lines = value;
                if (!value) StopFollowing();
            }
        }

        bool Following => m_Joints.Count > 1;

        void StopFollowing()
        {
            m_Chain.Clear();
            m_Joints.Clear();
            m_Dragging = false;
            m_FollowKey = 0;
        }

        /// <summary>Whether a line of this type may follow a road: one the player's office builds itself.</summary>
        bool MayFollow(LineType type, bool editor, bool asks) =>
            type != null && FollowRoads && !asks && CompanyFor(type) == null && !Transmission.IsStateWork(UtilityRules.Current, AsState, editor, type);

        /// <summary>Takes the chain on to the cursor, works out the joints and checks every span.</summary>
        void UpdateFollow(EntityManager em, LineType type, float3 ground, bool editor, bool asks)
        {
            m_Joints.Clear();
            m_FollowReason = null;
            if (!m_HasStart || !MayFollow(type, editor, asks) || !m_Chain.Active) return;
            RoadFollow.Move(m_Chain, em, ground.xz);
            bool buried = !type.Overhead;
            List<PlanarCubic> path = m_Chain.Beside((road, right) => RoadVerge.Offset(road.HalfWidth, road.Pavement(right), buried));
            if (path == null)
            {
                m_FollowReason = Translations.Mark("The road bends too tightly here to run a line beside it.");
                m_Joints.Add(m_Start);
                m_Joints.Add(m_Hover);
                ForgetCheck();
                return;
            }

            // Not moved along the road: an ordinary straight line.
            if (PlanarPath.Length(path) < UtilityEditor.MinLineLength) return;

            // The line drawn on from something built starts there.
            var from = new PlanarPoint(m_Start.x, m_Start.z);
            if (m_StartJoins && PlanarPoint.Distance(from, path[0].A) > 0.5) path.Insert(0, PlanarCubic.Line(from, path[0].A));

            foreach (PlanarPoint j in RoadFollow.Joints(path)) m_Joints.Add(RoadFollow.Flat(j));
            if (m_Joints.Count - 1 > ParallelLayout.MaxGuidePieces)
            {
                m_FollowReason = Translations.Mark("Too long to lay in one go.");
                ForgetCheck();
                return;
            }

            // Checked span by span as the build will, again only when the line changed or a moment passed.
            var hash = new System.HashCode();
            hash.Add(type.Id);
            hash.Add(m_Joints.Count);
            foreach (float3 j in m_Joints) hash.Add(math.round(j.xz));
            int key = hash.ToHashCode();
            if (key == m_FollowKey && Time.unscaledTime - m_FollowCheckedAt < 0.5f)
            {
                m_FollowReason = m_FollowLast;
                return;
            }

            m_FollowKey = key;
            m_FollowCheckedAt = Time.unscaledTime;
            m_FollowCost = 0;
            for (int i = 1; i < m_Joints.Count; i++)
            {
                float3 a = Grounded(m_Joints[i - 1]), b = Grounded(m_Joints[i]);
                m_FollowReason ??= UtilityEditor.PreviewLine(em, type, a, b, editor, AsState);
                m_FollowCost += UtilityEditor.LineCostCents(type, a, b);
            }

            m_FollowLast = m_FollowReason;
        }

        string m_FollowLast;

        /// <summary>A line refused before its spans were checked has no price, and the next one is checked afresh.</summary>
        void ForgetCheck()
        {
            m_FollowCost = 0;
            m_FollowCheckedAt = float.MinValue;
        }

        static float3 Grounded(float3 p) => new float3(p.x, MapSession.HasMap ? MapSession.GroundHeight(p.x, p.z) : 0f, p.z);

        /// <summary>A drag along a road lays the line on letting go; a click without moving waits for the next one.</summary>
        bool DragReleased(Mouse mouse)
        {
            if (!m_Dragging || !mouse.leftButton.wasReleasedThisFrame) return false;
            m_Dragging = false;
            return Following && (mouse.position.ReadValue() - m_DragFrom).sqrMagnitude > DragPixels * DragPixels;
        }

        /// <summary>Lays the followed line and carries on from its end.</summary>
        void BuildFollowed(EntityManager em, float3 ground)
        {
            var path = new List<PlanarCubic>(m_Joints.Count - 1);
            for (int i = 1; i < m_Joints.Count; i++)
            {
                path.Add(PlanarCubic.Line(new PlanarPoint(m_Joints[i - 1].x, m_Joints[i - 1].z), new PlanarPoint(m_Joints[i].x, m_Joints[i].z)));
            }

            var template = new ParallelTemplate();
            template.Strands.Add(ParallelStrand.Utility(TypeId, 0.0));
            Send(new BuildParallelCommand(path, template));
            float3 end = m_Joints[m_Joints.Count - 1];
            m_PrevDir = end - m_Joints[m_Joints.Count - 2];
            m_HasPrevDir = math.lengthsq(m_PrevDir.xz) > 1e-4f;
            m_Start = end;
            m_StartJoins = true;
            RoadFollow.Start(m_Chain, em, ground.xz);
            m_Joints.Clear();
            m_FollowKey = 0;
        }

        /// <summary>The followed line as it will stand, span by span.</summary>
        void DrawFollowed(LineType type, int bucket)
        {
            for (int i = 1; i < m_Joints.Count; i++)
            {
                if (type.Overhead)
                {
                    UtilityView.AddOverheadLine(m_Builder, bucket, m_Joints[i - 1], m_Joints[i], type.Rating, UtilityView.OverheadHeight(type.Rating),
                        bucket, 0.6f, true);
                }
                else
                {
                    m_Builder.AddRibbon(bucket, m_Joints[i - 1], m_Joints[i], 1.5f, 0.8f);
                }
            }
        }
    }
}
