using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// A row of service buildings (issue #704): Shift and drag, and one goes up
    /// every width and gap along the drag, or along the kerb of the road it
    /// started beside, each checked and paid for on its own; a spot that will
    /// not do is left out.
    /// </summary>
    public sealed partial class ServiceTool
    {
        /// <summary>Most buildings one drag puts up: as many as undo keeps, so that Ctrl+Z can take the whole row back.</summary>
        const int MaxRow = OpenSquare.Core.Undo.UndoHistory<PlaceServiceBuildingCommand>.DefaultCapacity;

        /// <summary>Between a kerb row's footprints and the road's edge, metres.</summary>
        const float KerbGap = 1.5f;

        /// <summary>Metres between one building of a row and the next.</summary>
        public float RowGap { get; private set; } = 4f;

        readonly struct Spot
        {
            public readonly float2 At;
            public readonly float Yaw;
            public readonly string Refused;

            public Spot(float2 at, float yaw, string refused)
            {
                At = at;
                Yaw = yaw;
                Refused = refused;
            }
        }

        float2? m_RowFrom;
        readonly RoadChain m_RowKerb = new RoadChain();
        readonly List<Spot> m_Spots = new List<Spot>();
        float2 m_PlannedTo;
        float m_PlannedGap, m_PlannedAt;
        long m_RowCost;
        int m_RowCount;

        bool DrawingRow => m_RowFrom.HasValue;

        void ClearRow()
        {
            m_RowFrom = null;
            m_RowKerb.Clear();
            m_Spots.Clear();
        }

        /// <summary>Draws and places a row; true while it has the frame.</summary>
        bool UpdateRow(EntityManager em, ServiceType type, CatalogAsset asset, Keyboard keyboard, Mouse mouse, bool editor, bool asks)
        {
            if (type == null || asks)
            {
                ClearRow();
                return false;
            }

            float3 size = SizeOf(asset);
            if (!DrawingRow)
            {
                if (keyboard == null || !keyboard.shiftKey.isPressed || !mouse.leftButton.wasPressedThisFrame) return false;
                m_RowFrom = Hover;
                m_RowKerb.Reach = RoadVerge.Reach + size.z * 0.5f + KerbGap;
                RoadFollow.Start(m_RowKerb, em, Hover);
                m_PlannedAt = float.MinValue;
            }

            if (keyboard != null)
            {
                if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) RowGap = math.max(0f, RowGap - 2f);
                if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) RowGap = math.min(200f, RowGap + 2f);
            }

            RoadFollow.Move(m_RowKerb, em, Hover);
            bool released = mouse.leftButton.wasReleasedThisFrame;
            if (released || RowGap != m_PlannedGap || math.distance(Hover, m_PlannedTo) > 0.5f && Time.unscaledTime - m_PlannedAt > 0.1f
                || Time.unscaledTime - m_PlannedAt > 1f)
            {
                PlanRow(em, type, asset, size, editor);
            }

            Reason = m_RowCount == 0 && m_Spots.Count > 0 ? m_Spots[0].Refused : null;
            // TRANSLATORS: The card by the cursor while a row of service buildings is dragged. {0} is how many will be built.
            string note = Translations.N(m_RowCount, "{0} in the row", "{0} in the row", m_RowCount);
            int skipped = m_Spots.Count - m_RowCount;
            if (skipped > 0) note += "\n" + Translations.N(skipped, "{0} skipped: something is in the way", "{0} skipped: something is in the way", skipped);
            if (PropTool.LineNote(m_LineCents) is string moved) note += "\n" + moved; // #1688
            var quote = new CostQuote { Note = note, Refusal = Reason == null ? null : Translations.T(Reason) };
            if (!editor)
            {
                quote.CostCents = m_RowCost;
                quote.UpkeepPerYearCents = Difficulty.Upkeep(type.UpkeepCentsPerMonth) * 12 * m_RowCount;
            }

            CostPreview.Show(quote, Time.frameCount);

            if (!mouse.leftButton.isPressed)
            {
                if (released) PlaceRow(type, asset, editor);
                ClearRow();
            }

            return true;
        }

        void PlanRow(EntityManager em, ServiceType type, CatalogAsset asset, float3 size, bool editor)
        {
            m_PlannedAt = Time.unscaledTime;
            m_PlannedTo = Hover;
            m_PlannedGap = RowGap;
            m_Spots.Clear();
            m_RowCount = 0;
            m_RowCost = 0;
            m_LineCents = 0;
            m_InTheWay.Clear();
            Simulation.Underground.PlacingUnderground underground = UndergroundOf(em);

            float2 from = m_RowFrom.Value;
            List<PlanarCubic> path = m_RowKerb.Beside((road, right) => road.HalfWidth + size.z * 0.5 + KerbGap, tail: false);
            bool kerb = path != null && PlanarPath.Length(path) >= 1.0;
            float spacing;
            if (kerb)
            {
                spacing = (FacesRoad ? size.x : math.max(size.x, size.z)) + RowGap;
            }
            else
            {
                path = new List<PlanarCubic> { PlanarCubic.Line(new PlanarPoint(from.x, from.y), new PlanarPoint(Hover.x, Hover.y)) };
                float2 along = math.normalizesafe(Hover - from, new float2(1f, 0f));
                ServicePlacement.Axes(Yaw, out float fx, out float fz, out float rx, out float rz);
                spacing = math.abs(math.dot(along, new float2(fx, fz))) * size.z + math.abs(math.dot(along, new float2(rx, rz))) * size.x + RowGap;
            }

            var taken = new List<Rect2>();
            MunicipalBudget budget = EconomySession.Current?.Budget;
            foreach ((PlanarPoint point, double _) in AlongPath.Row(path, math.max(1f, spacing), 0.0, MaxRow))
            {
                float2 at = math.round(new float2((float)point.X, (float)point.Z) * 10f) / 10f;
                float yaw = FacesRoad && RoadHeading(em, at, size.z) is float heading ? heading : Yaw;
                string refused = Check(em, type, asset, at, yaw, editor, out long cost, out long lines, underground, m_InTheWay);
                Rect2 footprint = Footprint(size, at, yaw);
                if (refused == null)
                {
                    foreach (Rect2 other in taken)
                    {
                        if (Rect2.Overlap(footprint, other)) refused = Translations.Mark("Another public service stands here.");
                    }
                }

                if (refused == null && !editor && budget != null && cost > 0 && !budget.CanAfford(m_RowCost + cost))
                {
                    refused = Translations.Mark("The city cannot afford it.");
                }

                if (refused == null)
                {
                    taken.Add(footprint);
                    m_RowCount++;
                    m_RowCost += cost;
                    m_LineCents += lines;
                }

                m_Spots.Add(new Spot(at, yaw, refused));
            }
        }

        void PlaceRow(ServiceType type, CatalogAsset asset, bool editor)
        {
            // As a single one: the asset's full id names both the service and the model.
            string service = asset != null && ServiceRegistry.Current.ForAsset(asset.FullId) == type ? asset.FullId : type.Id;
            foreach (Spot spot in m_Spots)
            {
                if (spot.Refused == null) Send(new PlaceServiceBuildingCommand(service, spot.At, spot.Yaw, editor));
            }
        }

        void DrawRow(CatalogAsset asset, float3 size)
        {
            foreach (Spot spot in m_Spots)
            {
                int bucket = spot.Refused == null ? Ok : No;
                Outline(bucket, spot.At, spot.Yaw, size);
                if (spot.Refused != null) continue;
                float y = BaseHeight(size, spot.At, spot.Yaw);
                if (asset == null || !AssetModels.Draw(asset.Key, new Vector3(spot.At.x, y, spot.At.y), spot.Yaw))
                {
                    m_Builder.AddBoxAt(bucket, new float3(spot.At.x, y, spot.At.y), y, math.radians(spot.Yaw), size);
                }
            }
        }
    }
}
