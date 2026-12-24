using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the heliports and vertiports from parts (issue #1444), and the heliport parts in
    /// the airports' plans, with the models of #1443 where <see cref="HeliportPieces"/> puts
    /// them. A part still being built is a site: a crane, a cabin and materials where a pad or
    /// the fire station will be (<see cref="AirportWorks"/>), nothing where a stand or a charger will.
    /// The matrices are worked out again only when the heliports, the airports, the ground, the
    /// roofs under a pad or a site's stage change. Reads the simulation only.
    /// </summary>
    public sealed class HeliportView : MonoBehaviour
    {
        /// <summary>How often the roofs under the pads are looked at again, seconds: a building may go or rise under one.</summary>
        const float RoofSeconds = 5f;

        readonly ModelSet m_Models = new ModelSet();
        AssetCatalog m_Catalog;
        long m_Stamp = long.MinValue;
        int m_Roofs;
        float m_RoofsAt = float.NegativeInfinity;
        long m_RoofsFor = long.MinValue;
        readonly List<Rect2> m_RoofRects = new List<Rect2>();
        readonly List<float> m_RoofHeights = new List<float>();

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            HeliShuttleSystem system = HeliShuttleSystem.Of(world);
            if (system == null) return;
            AirportBook airports = AirportSystem.Of(world)?.Book;
            // At once when a heliport changes, so a new roof pad's columns never start out through the building.
            long built = system.Heliports.Revision * 4_294_967_296L + (airports?.Revision ?? 0);
            if (Time.unscaledTime - m_RoofsAt > RoofSeconds || built != m_RoofsFor)
            {
                m_RoofsFor = built;
                m_RoofsAt = Time.unscaledTime;
                m_Roofs = FindRoofs(world.EntityManager, system.Heliports, airports);
            }

            long day = airports?.Day ?? long.MinValue;
            int speed = ConstructionSpeeds.Permille(GameSetup.Current.ConstructionSpeed);
            long stamp = Stamp(system.Heliports, airports, day, speed);
            if (stamp != m_Stamp || AssetCatalog.Current != m_Catalog)
            {
                m_Stamp = stamp;
                m_Catalog = AssetCatalog.Current;
                Rebuild(system.Heliports, airports, day, speed);
            }

            m_Models.Draw();
        }

        static IEnumerable<AirportPlan> Plans(HeliportBook heliports, AirportBook airports)
        {
            foreach (Heliport h in heliports.All) yield return h.Plan;
            if (airports == null) yield break;
            foreach (Airport a in airports.All)
            {
                if (a.Plan != null && a.Plan.Count(AirportPartKind.HeliPad) + a.Plan.Count(AirportPartKind.HeliStand) + a.Plan.Count(AirportPartKind.HeliCharger) + a.Plan.Count(AirportPartKind.HeliFireCover) > 0) yield return a.Plan;
            }
        }

        long Stamp(HeliportBook heliports, AirportBook airports, long day, int speed)
        {
            unchecked
            {
                long stamp = heliports.Revision * 31L + (airports?.Revision ?? 0);
                stamp = stamp * 31 + (MapSession.Current?.DeltaRevision ?? 0);
                stamp = stamp * 31 + m_Roofs;
                foreach (AirportPlan plan in Plans(heliports, airports))
                {
                    foreach (AirportPart p in plan.Parts)
                    {
                        if (HeliportCatalog.IsHeliKind(p.Kind)) stamp = stamp * 31 + (int)AirportWorks.StageOf(p, day, speed);
                    }
                }

                return stamp;
            }
        }

        /// <summary>Keeps the buildings, stations and car parks under or beside the roof pads, for their columns; a stamp of them.</summary>
        int FindRoofs(EntityManager em, HeliportBook heliports, AirportBook airports)
        {
            m_RoofRects.Clear();
            m_RoofHeights.Clear();
            var near = new List<(float2 at, float reach)>();
            foreach (AirportPlan plan in Plans(heliports, airports))
            {
                foreach (AirportPart pad in plan.Of(AirportPartKind.HeliPad))
                {
                    if (!HeliportDesign.IsElevated(pad)) continue;
                    foreach (AirportPart p in plan.Parts)
                    {
                        if (p.Kind != AirportPartKind.HeliApproach && HeliportParts.PadOf(plan, p) == pad) near.Add((new float2(p.At.x, p.At.z), HeliportCatalog.Size(p).x + 10f));
                    }
                }
            }

            int stamp = 17;
            if (near.Count == 0) return stamp;
            HeliportEditor.Roofs(em, near, m_RoofRects, m_RoofHeights);
            for (int i = 0; i < m_RoofRects.Count; i++) stamp = stamp * 31 + math.hash(new float3(m_RoofRects[i].Centre, m_RoofHeights[i])).GetHashCode();
            return stamp;
        }

        static float GroundAt(float x, float z) => MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f;

        /// <summary>The top of what stands at a point: the highest roof there, else the ground.</summary>
        float TopAt(float x, float z)
        {
            float top = 0f;
            for (int i = 0; i < m_RoofRects.Count; i++)
            {
                if (m_RoofHeights[i] > top && m_RoofRects[i].Contains(new float2(x, z))) top = m_RoofHeights[i];
            }

            return GroundAt(x, z) + top;
        }

        void Rebuild(HeliportBook heliports, AirportBook airports, long day, int speed)
        {
            m_Models.Clear();
            foreach (AirportPlan plan in Plans(heliports, airports))
            {
                foreach (HeliportPiece p in HeliportPieces.Of(plan, GroundAt, TopAt, part => AirportWorks.StageOf(part, day, speed) == AirportSiteStage.Open))
                {
                    uint key = m_Catalog?.Find(p.AssetId)?.Key ?? 0;
                    if (key != 0) m_Models.Add(key, Matrix4x4.TRS(new Vector3(p.X, p.Y, p.Z), Quaternion.Euler(0f, p.YawDeg, 0f), new Vector3(p.ScaleX, p.ScaleY, p.ScaleZ)));
                }

                int site = 0;
                foreach (AirportPart p in plan.Parts)
                {
                    if (p.Kind != AirportPartKind.HeliPad && p.Kind != AirportPartKind.HeliFireCover) continue;
                    if (AirportWorks.StageOf(p, day, speed) == AirportSiteStage.Open) continue;
                    AirportPart pad = HeliportParts.PadOf(plan, p);
                    if (p.Kind == AirportPartKind.HeliFireCover && pad != null && HeliportDesign.IsElevated(pad)) continue;   // its monitors come with the deck
                    AddSite(p, site++);
                }
            }
        }

        /// <summary>The kit at a pad's or fire station's place while it is built; on a roof, on the ground beside where the core rises.</summary>
        void AddSite(AirportPart part, int index)
        {
            (float size, float _) = HeliportCatalog.Size(part);
            float yaw = math.radians(part.HeadingDeg);
            var forward = new Vector3(math.sin(yaw), 0f, math.cos(yaw));
            var right = new Vector3(forward.z, 0f, -forward.x);
            bool up = HeliportDesign.IsElevated(part) && part.Kind == AirportPartKind.HeliPad;
            Vector3 middle = new Vector3(part.At.x, 0f, part.At.z) - (up ? right * (size * 0.5f + 8f) : Vector3.zero);
            void Put(string id, Vector3 offset, float extraYaw)
            {
                uint key = m_Catalog?.Find(SiteStages.KitPackage + "/" + id)?.Key ?? 0;
                if (key == 0) return;
                Vector3 p = middle + right * offset.x + forward * offset.z;
                p.y = GroundAt(p.x, p.z);
                m_Models.Add(key, p, part.HeadingDeg + extraYaw);
            }

            Put(SiteStages.MobileCraneAsset, Vector3.zero, 30f * (index % 3));
            if (up) return;
            float edge = size * 0.35f;
            Put(SiteStages.Cabin, new Vector3(-edge, 0f, -edge), 90f);
            Put(index % 2 == 0 ? SiteStages.Rebar : SiteStages.Bricks, new Vector3(edge, 0f, -edge), 0f);
        }
    }
}
