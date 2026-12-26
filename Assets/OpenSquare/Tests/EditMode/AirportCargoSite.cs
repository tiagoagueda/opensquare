using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Where a player would add air cargo to a ready-made airport (issue #1703): an apron on from the outermost of what it
    /// has, a shed with its front on it, a freighter stand before the shed, truck docks at its back, a lorry yard and a road
    /// behind them. The same places for the checks without a world (<c>AirportGroundTests</c>) and for the commands in one
    /// (<c>AirportBuildTests</c>).
    /// </summary>
    internal sealed class AirportCargoSite
    {
        /// <summary>The apron's length along the runway and its depth, metres.</summary>
        const float Long = 240f, Deep = 110f;

        readonly Airport m_Airport;
        readonly float m_From, m_Near;

        public AirportCargoSite(Airport airport)
        {
            m_Airport = airport;
            m_Near = float.MaxValue;
            m_From = float.MinValue;
            List<TakenGround> ground = TakenGround.Of(airport.WholeLayout);
            foreach (TakenGround g in ground)
            {
                if (g.Use == GroundUse.Apron) m_Near = Math.Min(m_Near, Bounds(g).minAcross);
            }

            foreach (TakenGround g in ground)
            {
                (float maxAlong, float _, float maxAcross) = Bounds(g);
                if (g.Use != GroundUse.Runway && maxAcross > m_Near + 20f) m_From = Math.Max(m_From, maxAlong + 30f);
            }
        }

        /// <summary>A place so far along the runway from its middle, and so far from it on the buildings' side.</summary>
        public (float x, float z) At(float along, float across)
        {
            m_Airport.Runway.ToWorld(along, across * m_Airport.Side, out float x, out float z);
            return (x, z);
        }

        (float maxAlong, float minAcross, float maxAcross) Bounds(TakenGround g)
        {
            (float a1, float c0, float c1) = (float.MinValue, float.MaxValue, float.MinValue);
            foreach ((float x, float z) in g.Points)
            {
                m_Airport.Runway.ToLocal(x, z, out float along, out float right);
                a1 = Math.Max(a1, along + g.HalfM);
                c0 = Math.Min(c0, right * m_Airport.Side - g.HalfM);
                c1 = Math.Max(c1, right * m_Airport.Side + g.HalfM);
            }

            return (a1, c0, c1);
        }

        /// <summary>A road along the runway just outside the airport's ground and behind its car parks, at the terminal: where a player lays one first.</summary>
        public ((float x, float z) from, (float x, float z) to) ForecourtRoad()
        {
            AirportArea g = m_Airport.WholeLayout.Area;
            (float fx, float fz) = m_Airport.WholeLayout.Forecourt;
            m_Airport.Runway.ToLocal(fx, fz, out float along, out float _);
            m_Airport.Runway.ToLocal(g.CentreX, g.CentreZ, out float _, out float middle);
            float edge = middle * m_Airport.Side + g.HalfWidth;
            foreach (TakenGround t in m_Airport.Taken) edge = Math.Max(edge, Bounds(t).maxAcross);
            edge += 14f;
            return (At(along - 200f, edge), At(along + 200f, edge));
        }

        public AirportPart Apron() => new AirportPart
        {
            Kind = AirportPartKind.Apron,
            Points = { At(m_From, m_Near), At(m_From + Long, m_Near), At(m_From + Long, m_Near + Deep), At(m_From, m_Near + Deep) },
        };

        /// <summary>A road across the middle of that apron before it is laid: on empty ground, clear of the taxiway its near side joins.</summary>
        public ((float x, float z) from, (float x, float z) to) RoadOverApron() =>
            (At(m_From, m_Near + Deep * 0.5f), At(m_From + Long, m_Near + Deep * 0.5f));

        public AirportPart Shed() => AirportCargoPlacing.Draw(m_Airport.WholeLayout, new AirportPart { Kind = AirportPartKind.CargoShed, Value = 1 },
            new[] { At(m_From + 15f, m_Near + Deep), At(m_From + 105f, m_Near + Deep), At(m_From + 60f, m_Near + Deep + 36f) });

        public AirportPart Stand(CodeLetter letter)
        {
            AirportPart stand = AirportCargoPlacing.FreighterStand(letter, false, 0f, 0f, m_Airport.Runway.HeadingDeg + 90f * m_Airport.Side);
            stand.Points[0] = At(m_From + 60f, m_Near + Deep - 8f - AirportPartCatalog.StandSize(stand).depth * 0.5f);
            return stand;
        }

        public AirportPart Docks(AirportPart shed) => AirportCargoPlacing.DocksAt(m_Airport.Plan, shed, 0f, 0);

        public AirportPart Yard() => AirportCargoPlacing.Yard(m_Airport.WholeLayout, 20, new[] { At(m_From + 60f, m_Near + Deep + 73f) });

        /// <summary>A straight road of 80 m over a part, at least <paramref name="clear"/> metres from everything that stops roads (issue #1728) 10 more from fuel, and 25 m from the forecourt's road, which it would cross or crowd; null where there is none.</summary>
        public static ((float x, float z) from, (float x, float z) to)? RoadOver(Airport airport, AirportPart part, float clear = 9f)
        {
            ((float x, float z) from, (float x, float z) to) street = new AirportCargoSite(airport).ForecourtRoad();
            foreach (TakenGround own in TakenGround.Of(airport.WholeLayout, part.Id))
            {
                for (float z = own.MinZ + 3f; z < own.MaxZ; z += 6f)
                {
                    for (float x = own.MinX + 3f; x < own.MaxX; x += 6f)
                    {
                        if (own.DistanceTo(x, z) > 0f) continue;
                        for (int turn = 0; turn < 8; turn++)
                        {
                            float dx = (float)Math.Sin(turn * Math.PI / 8) * 40f, dz = (float)Math.Cos(turn * Math.PI / 8) * 40f;
                            bool free = true;
                            for (int i = -20; i <= 20 && free; i++)
                            {
                                (float x, float z) q = (x + dx * i / 20f, z + dz * i / 20f);
                                free = TaxiNetwork.Distance(q, street.from, street.to, out float _) > 25f;
                                foreach (TakenGround g in airport.Taken)
                                {
                                    AirportPartKind? kind = airport.Plan?.Find(g.PartId)?.Kind;
                                    bool fuel = kind == AirportPartKind.FuelFarm || kind == AirportPartKind.FuelRack || kind == AirportPartKind.BowserBay;
                                    free &= !g.StopsRoads || !g.Reaches(q.x, q.z, fuel ? clear + 10f : clear);
                                }
                            }

                            if (free) return ((x - dx, z - dz), (x + dx, z + dz));
                        }
                    }
                }
            }

            return null;
        }

        /// <summary>The lorries' road, behind the yard.</summary>
        public ((float x, float z) from, (float x, float z) to) CargoRoad()
        {
            float edge = m_Near + Deep + 114f;
            return (At(m_From - 20f, edge), At(m_From + Long, edge));
        }

        /// <summary>Two runway lengths, one on each side, of every ready-made airport with a terminal.</summary>
        public static IEnumerable<(string preset, int length, int side)> Presets()
        {
            foreach (AirportPreset p in AirportPresets.All)
            {
                if (AirportTerminals.MainBuilding(AirportPresets.Build(p, new AirportRunway(0f, 0f, 90f, p.DefaultRunwayM, 45f, 20f, 20f), 1)) == null) continue;
                yield return (p.Id, p.DefaultRunwayM, 1);
                yield return (p.Id, p.MaxRunwayM, -1);
            }
        }
    }
}
