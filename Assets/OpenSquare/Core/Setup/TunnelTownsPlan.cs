using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Setup
{
    /// <summary>What runs on a <see cref="TunnelRoute"/>, which says how the builder lays it.</summary>
    public enum TunnelRouteKind : byte
    {
        /// <summary>The double-track main line in the open, laid at the planned heights.</summary>
        Railway,

        /// <summary>The same line in the bored tunnel, laid at the planned heights.</summary>
        Tunnel,

        /// <summary>A motorway, laid at the planned heights.</summary>
        Motorway,

        /// <summary>A two-lane road that follows the ground.</summary>
        Street,
    }

    /// <summary>A point a route's pieces join at: where it is on the map, how high the rails or the road run, the ground (the bed at sea) there, metres, and the way it heads, degrees from +x towards +z.</summary>
    public readonly struct TunnelRoutePoint
    {
        public readonly float X, Z, Height, Ground, Heading;

        public TunnelRoutePoint(float x, float z, float height, float ground, float heading)
        {
            X = x;
            Z = z;
            Height = height;
            Ground = ground;
            Heading = heading;
        }

        /// <summary>Metres of ground over the rails or the road; negative above the ground.</summary>
        public float Depth => Ground - Height;
    }

    /// <summary>One road or railway of a <see cref="TunnelTownsPlan"/>: the points its pieces join at, in order.</summary>
    public sealed class TunnelRoute
    {
        const int Figures = 5;

        public readonly string Id;
        public readonly TunnelRouteKind Kind;
        public readonly IReadOnlyList<TunnelRoutePoint> Points;

        /// <summary><paramref name="figures"/>: x, z, height, ground and heading of each point.</summary>
        public TunnelRoute(string id, TunnelRouteKind kind, float[] figures)
        {
            if (figures == null || figures.Length < 2 * Figures || figures.Length % Figures != 0) throw new ArgumentException("five figures a point, two points at least", nameof(figures));
            Id = id;
            Kind = kind;
            var points = new TunnelRoutePoint[figures.Length / Figures];
            for (int i = 0; i < points.Length; i++)
            {
                int f = i * Figures;
                points[i] = new TunnelRoutePoint(figures[f], figures[f + 1], figures[f + 2], figures[f + 3], figures[f + 4]);
            }

            Points = points;
        }

        /// <summary>How many pieces it is laid in: one track piece is one signal block.</summary>
        public int Pieces => Points.Count - 1;

        /// <summary>Piece <paramref name="i"/>: from its point to the next, leaving and arriving along their headings, at one grade.</summary>
        public Bezier3 Curve(int i)
        {
            TunnelRoutePoint a = Points[i], d = Points[i + 1];
            float3 from = new float3(a.X, a.Height, a.Z), to = new float3(d.X, d.Height, d.Z);
            float third = math.distance(from.xz, to.xz) / 3f, rise = (d.Height - a.Height) / 3f;
            float h = math.radians(a.Heading), k = math.radians(d.Heading);
            return new Bezier3(from, from + new float3(math.cos(h) * third, rise, math.sin(h) * third),
                to - new float3(math.cos(k) * third, rise, math.sin(k) * third), to);
        }

        /// <summary>The grade of piece <paramref name="i"/>, percent, up or down.</summary>
        public float GradePercent(int i) =>
            100f * math.abs(Points[i + 1].Height - Points[i].Height) / math.max(1f, Curve(i).Length());
    }

    /// <summary>One town of the plan: its grid and residents as any starting town's, at a fixed place, with its own connections.</summary>
    public sealed class TunnelTown
    {
        /// <summary>The place's name, as its country writes it.</summary>
        public string Name;

        /// <summary>The town's streets, zones and residents. Its blocks and zones are the game's ruleset's on both sides.</summary>
        public ScenarioTownPlan Town;

        /// <summary>The grid's middle, map metres; its sides run along the map's.</summary>
        public float X, Z;

        /// <summary>The municipality it stands in, as the map numbers them.</summary>
        public byte Municipality;

        /// <summary>The grid connection, the transformer by a corner of the grid that feeds the streets, and the water connection by another corner.</summary>
        public float2 PowerAt, TransformerAt, WaterAt;

        public StreetGrid Grid => new StreetGrid(X, Z, 0f, Town.Columns, Town.Rows, Town.BlockSize);
    }

    /// <summary>A transport facility and a point on the side of the railway it stands on: the builder puts it beside the track there.</summary>
    public readonly struct TunnelFacility
    {
        public readonly string Type;
        public readonly float2 Beside;

        /// <summary>Whether the shuttle company owns it.</summary>
        public readonly bool Company;

        public TunnelFacility(string type, float x, float z, bool company)
        {
            Type = type;
            Beside = new float2(x, z);
            Company = company;
        }
    }

    /// <summary>A line of the shuttle company between the two terminals: its train, how many of them, and the minutes between departures.</summary>
    public readonly struct TunnelShuttle
    {
        public readonly string Train;
        public readonly int Trains, Minutes;

        public TunnelShuttle(string train, int trains, int minutes)
        {
            Train = train;
            Trains = trains;
            Minutes = minutes;
        }
    }

    /// <summary>
    /// The starting city of the Channel Tunnel scenario (#1414), as the
    /// scripted builder lays it (<c>-osscenariotown channel-tunnel</c>,
    /// docs/RULESETS.md "The shipped scenarios' towns"): a real map with
    /// nothing built on it, a town and a shuttle terminal on each shore, a
    /// motorway and a railway from the map's edge to each, and the tunnel
    /// between them. Data, without Unity, so that it can be tested without
    /// the map: every point carries the ground's height there, read from the
    /// map "Channel Tunnel depths" on 24 December 2026.
    ///
    /// Britain drives on the left: its municipalities have sides of their own
    /// (<see cref="LeftHandAreas"/>, #1729), and what is built in them follows.
    /// Other companies' trains from edge to edge wait for work elsewhere and
    /// need nothing here but their place (<see cref="RailEdges"/>).
    /// </summary>
    public sealed class TunnelTownsPlan
    {
        /// <summary>The scenario's id, which names its map, city and picture.</summary>
        public const string ChannelTunnelId = "channel-tunnel";

        /// <summary>The operator that runs the shuttles and owns both terminals and the tunnel: an id the scenario's own <c>rules</c> must have, for the save names it.</summary>
        public const string CompanyId = "shuttle";

        /// <summary>The map's folder in the player's maps, unless <c>-osscenariotownmap</c> names another.</summary>
        public string MapFolder;

        /// <summary>The map's size, metres: a map of another size is refused.</summary>
        public float Width, Length;

        /// <summary>The pace the city is run at, the scenario's own.</summary>
        public CalendarPace Pace;

        /// <summary>The towns; the first is the governed one, whose plan names the city, its ruleset, money and dates.</summary>
        public IReadOnlyList<TunnelTown> Towns;

        /// <summary>The roads and railways in the order they are laid: a route that starts at another's point comes after it.</summary>
        public IReadOnlyList<TunnelRoute> Routes;

        /// <summary>Both terminals first, the British one before the French, then the depot and the two towns' stations.</summary>
        public IReadOnlyList<TunnelFacility> Facilities;

        /// <summary>The company's lines, all of them from the one depot.</summary>
        public IReadOnlyList<TunnelShuttle> Shuttles;

        /// <summary>The municipalities whose traffic keeps to the left, as the map numbers them: the British ones. The others keep to the map's side, the right.</summary>
        public IReadOnlyList<byte> LeftHandAreas;

        public ScenarioTownPlan Main => Towns[0].Town;

        public TunnelRoute Route(string id)
        {
            foreach (TunnelRoute r in Routes)
            {
                if (r.Id == id) return r;
            }

            throw new ArgumentException($"no route '{id}'", nameof(id));
        }

        /// <summary>The tunnel's middle, for the company to be given it.</summary>
        public float3 TunnelMiddle
        {
            get
            {
                TunnelRoute t = Route("tunnel");
                return t.Curve(t.Pieces / 2).Position(0.5f);
            }
        }

        /// <summary>
        /// Where the two railways leave the map, the British end first: the two ends of a line of through trains.
        /// A line has one end beyond the map at most today (step 10 of #1414), so the builder opens none.
        /// </summary>
        public (float2 british, float2 french) RailEdges
        {
            get
            {
                TunnelRoutePoint a = Route("uk-railway").Points[0];
                IReadOnlyList<TunnelRoutePoint> f = Route("fr-railway").Points;
                TunnelRoutePoint b = f[f.Count - 1];
                return (new float2(a.X, a.Z), new float2(b.X, b.Z));
            }
        }

        /// <summary>The plan with this id, or null.</summary>
        public static TunnelTownsPlan Find(string id) => string.Equals(id, ChannelTunnelId, StringComparison.Ordinal) ? ChannelTunnel : null;

        public static readonly TunnelTownsPlan ChannelTunnel = new TunnelTownsPlan
        {
            MapFolder = "Channel Tunnel depths",
            Width = 69392f,
            Length = 34408f,
            Pace = CalendarPace.MonthPerHour,
            LeftHandAreas = new byte[] { 1, 32, 33 }, // Folkestone and Hythe, Ashford, Dover
            Towns = new[]
            {
                // On the plain below the downs, east of Cheriton, where Folkestone is.
                new TunnelTown
                {
                    Town = new ScenarioTownPlan
                    {
                        Id = ChannelTunnelId, MapName = "Channel Tunnel", RulesetId = "core.rules-uk/district", Seed = 1_414_101,
                        Residents = 8000, Columns = 11, Rows = 10, DenseShare = 0.9, MoneyCents = 400_000_000,
                        BuildYear = 1997, BuildMonth = 12, SaveYear = 1998, SaveMonth = 1,
                    },
                    Name = "Folkestone and Hythe", X = -23250f, Z = 8200f, Municipality = 1,
                    TransformerAt = new float2(-23868f, 8739f), PowerAt = new float2(-23897f, 8739f), WaterAt = new float2(-22632f, 8761f),
                },
                // On the flat land north-west of the terminal, by Coquelles.
                new TunnelTown
                {
                    Town = new ScenarioTownPlan
                    {
                        Id = "coquelles", MapName = "Coquelles", RulesetId = "core.rules-uk/district", Seed = 1_414_102,
                        Residents = 3000, Columns = 8, Rows = 5, DenseShare = 0.9,
                        BuildYear = 1997, BuildMonth = 12, SaveYear = 1998, SaveMonth = 1,
                    },
                    Name = "Coquelles", X = 22420f, Z = -8720f, Municipality = 16,
                    TransformerAt = new float2(21967f, -9006f), PowerAt = new float2(21938f, -9006f), WaterAt = new float2(22873f, -9006f),
                },
            },
            Facilities = new[]
            {
                new TunnelFacility("rail.shuttle.terminal", -25400f, 9220f, company: true),
                new TunnelFacility("rail.shuttle.terminal", 22841f, -9792f, company: true),
                // On the far side of the British terminal's tail track, away from its lanes.
                new TunnelFacility("rail.shuttle.depot", -25975f, 9275f, company: false),
                new TunnelFacility("rail.station.main", -23632f, 9330f, company: false),
                new TunnelFacility("rail.station.main", 22716f, -12087f, company: false),
            },
            Shuttles = new[]
            {
                // Five of the depot's six places: a car train an hour and a lorry train every half hour each way. The trains
                // of 1994, which the tunnel opened with: the later lorry shuttles are not on sale yet.
                new TunnelShuttle("ct-pax-shuttle", 2, 60),
                new TunnelShuttle("ct-hgv-shuttle-breda", 3, 30),
            },
            Routes = Layout(),
        };

        // Worked out from the map's heights: least earthworks within the grades of the two railways and motorways. Each
        // line of figures is points of x, z, height, ground, heading.
        static TunnelRoute[] Layout() => new[]
        {
            new TunnelRoute("uk-railway", TunnelRouteKind.Railway, new[]
            {
                -34686.0f, 10137.0f, 64.6f, 64.4f, -14.69f, -34353.4f, 10049.8f, 66.7f, 66.6f, -14.69f, -34020.7f, 9962.6f, 67.9f, 67.9f, -14.69f, -33688.1f, 9875.3f, 68.5f, 69.9f, -14.69f,
                -33355.4f, 9788.1f, 67.0f, 67.4f, -14.69f, -33022.8f, 9700.9f, 67.5f, 68.3f, -14.69f, -32690.5f, 9612.4f, 68.3f, 68.1f, -15.07f, -32358.4f, 9523.1f, 69.6f, 69.3f, -15.07f,
                -32026.4f, 9433.7f, 71.1f, 70.6f, -15.07f, -31694.3f, 9344.3f, 72.9f, 72.2f, -15.07f, -31362.2f, 9254.9f, 74.7f, 75.3f, -15.07f, -31030.2f, 9165.5f, 75.3f, 75.5f, -15.07f,
                -30698.1f, 9076.1f, 76.1f, 77.0f, -15.07f, -30366.0f, 8986.7f, 77.8f, 77.9f, -15.07f, -30033.9f, 8897.5f, 77.9f, 77.3f, -14.29f, -29694.0f, 8850.6f, 78.4f, 80.6f, -1.10f,
                -29350.1f, 8850.6f, 82.3f, 81.9f, 0.07f, -29006.2f, 8851.0f, 84.7f, 87.5f, 0.07f, -28662.4f, 8851.4f, 81.8f, 86.6f, 0.07f, -28318.5f, 8852.2f, 77.6f, 79.9f, 1.22f,
                -27978.6f, 8899.6f, 73.7f, 70.1f, 14.35f, -27651.6f, 9005.6f, 69.7f, 67.5f, 18.60f, -27327.8f, 9121.2f, 65.9f, 63.6f, 23.60f, -27012.9f, 9259.4f, 64.2f, 66.5f, 23.70f,
                -26698.1f, 9397.6f, 62.6f, 60.1f, 23.70f, -26380.3f, 9528.6f, 64.0f, 71.6f, 18.51f, -26046.6f, 9610.1f, 65.5f, 63.7f, 8.72f, -25703.9f, 9633.3f, 68.2f, 67.1f, -1.07f,
                -25362.2f, 9598.1f, 70.8f, 71.3f, -9.43f, -25023.0f, 9541.8f, 68.8f, 66.2f, -9.43f, -24683.7f, 9485.5f, 64.8f, 64.7f, -9.43f, -24344.5f, 9429.2f, 60.9f, 62.7f, -9.43f,
                -24004.8f, 9376.1f, 56.9f, 59.9f, -6.17f, -23801.1f, 9362.9f, 54.6f, 51.4f, -2.62f, -23470.2f, 9352.5f, 50.8f, 50.3f, 2.27f, -23230.9f, 9384.4f, 48.0f, 58.2f, 12.92f,
            }),
            new TunnelRoute("tunnel", TunnelRouteKind.Tunnel, new[]
            {
                -23230.9f, 9384.4f, 48.0f, 58.2f, 12.92f, -22856.2f, 9516.4f, 43.4f, 95.9f, 19.89f, -22468.5f, 9599.8f, 38.7f, 56.7f, 4.59f, -22072.5f, 9578.5f, 38.9f, 88.5f, -10.71f,
                -21694.4f, 9457.7f, 38.8f, 78.3f, -21.80f, -21325.0f, 9310.0f, 34.3f, 70.8f, -21.80f, -20954.7f, 9164.9f, 29.7f, 76.9f, -18.36f, -20565.1f, 9091.3f, 25.2f, 99.6f, -3.07f,
                -20169.7f, 9122.3f, 20.6f, 102.5f, 12.23f, -19796.3f, 9255.9f, 16.0f, 48.2f, 27.14f, -19453.6f, 9457.8f, 11.4f, 52.5f, 30.96f, -19109.1f, 9656.3f, 6.9f, 48.4f, 25.86f,
                -18735.0f, 9789.0f, 2.3f, 39.7f, 13.09f, -18341.3f, 9843.1f, -2.3f, 30.4f, 5.43f, -17945.4f, 9880.7f, -6.9f, 23.0f, 5.43f, -17549.4f, 9918.3f, -11.4f, 19.9f, 5.43f,
                -17153.4f, 9955.9f, -16.0f, 57.5f, 5.43f, -16757.4f, 9993.5f, -20.6f, 69.0f, 5.43f, -16361.5f, 10031.2f, -25.1f, 2.7f, 5.43f, -15965.5f, 10068.8f, -29.7f, 0.9f, 5.43f,
                -15568.4f, 10086.5f, -34.3f, 12.0f, -1.27f, -15172.4f, 10052.1f, -38.9f, -8.8f, -8.73f, -14784.5f, 9965.6f, -43.4f, -20.3f, -16.38f, -14411.4f, 9828.6f, -48.0f, -27.9f, -24.03f,
                -14059.7f, 9643.4f, -52.6f, -29.5f, -31.49f, -13722.5f, 9432.4f, -57.2f, -27.7f, -32.07f, -13385.5f, 9221.2f, -61.7f, -29.3f, -32.07f, -13048.4f, 9010.0f, -63.7f, -22.7f, -32.07f,
                -12711.3f, 8798.9f, -66.8f, -28.5f, -32.07f, -12374.2f, 8587.7f, -64.7f, -23.8f, -32.07f, -12037.1f, 8376.5f, -66.1f, -26.4f, -32.07f, -11700.1f, 8165.4f, -70.0f, -30.0f, -32.07f,
                -11363.0f, 7954.2f, -71.1f, -31.0f, -32.07f, -11025.9f, 7743.0f, -72.4f, -32.3f, -32.07f, -10688.8f, 7531.9f, -73.9f, -34.0f, -32.07f, -10351.8f, 7320.7f, -73.7f, -34.8f, -32.07f,
                -10014.7f, 7109.5f, -70.3f, -28.9f, -32.07f, -9677.6f, 6898.4f, -69.5f, -29.4f, -32.07f, -9340.5f, 6687.2f, -69.3f, -29.1f, -32.07f, -9003.5f, 6476.0f, -69.4f, -29.2f, -32.07f,
                -8666.4f, 6264.9f, -69.9f, -30.0f, -32.07f, -8329.3f, 6053.7f, -71.1f, -30.7f, -32.07f, -7992.2f, 5842.5f, -73.0f, -33.1f, -32.07f, -7655.2f, 5631.4f, -73.5f, -33.4f, -32.07f,
                -7318.1f, 5420.2f, -73.9f, -34.6f, -32.07f, -6981.0f, 5209.0f, -74.0f, -33.7f, -32.07f, -6643.9f, 4997.9f, -74.7f, -33.8f, -32.07f, -6306.9f, 4786.7f, -75.9f, -35.6f, -32.07f,
                -5969.8f, 4575.5f, -75.5f, -35.7f, -32.07f, -5632.7f, 4364.4f, -73.8f, -33.5f, -32.07f, -5295.6f, 4153.2f, -72.5f, -32.0f, -32.07f, -4958.6f, 3942.0f, -71.9f, -31.9f, -32.07f,
                -4621.5f, 3730.9f, -73.4f, -33.3f, -32.07f, -4284.4f, 3519.7f, -77.2f, -35.3f, -32.07f, -3947.3f, 3308.5f, -81.9f, -42.2f, -32.07f, -3610.2f, 3097.4f, -86.5f, -46.4f, -32.07f,
                -3273.2f, 2886.2f, -91.1f, -52.2f, -32.07f, -2936.1f, 2675.0f, -92.0f, -52.7f, -32.07f, -2599.0f, 2463.9f, -89.1f, -49.1f, -32.07f, -2261.9f, 2252.7f, -90.3f, -50.6f, -32.07f,
                -1924.9f, 2041.5f, -93.1f, -52.2f, -32.07f, -1587.8f, 1830.4f, -95.1f, -56.1f, -32.07f, -1250.7f, 1619.2f, -94.7f, -54.7f, -32.07f, -913.6f, 1408.0f, -94.9f, -55.4f, -32.07f,
                -576.6f, 1196.9f, -94.8f, -55.4f, -32.07f, -239.5f, 985.7f, -94.5f, -54.7f, -32.07f, 97.6f, 774.6f, -95.1f, -55.8f, -32.07f, 434.7f, 563.4f, -95.1f, -56.5f, -32.07f,
                771.7f, 352.2f, -95.1f, -57.5f, -32.07f, 1109.7f, 142.5f, -95.0f, -54.8f, -30.46f, 1460.5f, -44.9f, -95.1f, -65.0f, -27.26f, 1814.1f, -227.1f, -95.1f, -60.3f, -27.26f,
                2167.6f, -409.3f, -95.1f, -56.8f, -27.26f, 2521.2f, -591.4f, -95.2f, -58.2f, -27.26f, 2874.8f, -773.6f, -94.4f, -58.0f, -27.26f, 3228.4f, -955.8f, -90.2f, -50.1f, -27.26f,
                3582.0f, -1137.9f, -85.4f, -45.0f, -27.26f, 3935.6f, -1320.1f, -82.9f, -43.3f, -27.26f, 4289.2f, -1502.3f, -84.8f, -40.9f, -27.26f, 4642.8f, -1684.4f, -88.4f, -48.1f, -27.26f,
                4996.4f, -1866.6f, -91.7f, -55.0f, -27.26f, 5350.0f, -2048.8f, -91.0f, -51.5f, -27.26f, 5703.5f, -2231.0f, -88.4f, -48.0f, -27.26f, 6057.1f, -2413.1f, -88.0f, -47.8f, -27.26f,
                6410.7f, -2595.3f, -88.7f, -48.9f, -27.26f, 6764.3f, -2777.5f, -87.1f, -47.8f, -27.26f, 7117.9f, -2959.6f, -86.1f, -46.3f, -27.26f, 7471.5f, -3141.8f, -84.1f, -42.6f, -27.26f,
                7825.1f, -3324.0f, -81.7f, -42.8f, -27.26f, 8178.7f, -3506.1f, -81.0f, -38.4f, -27.26f, 8532.3f, -3688.3f, -85.5f, -46.6f, -27.26f, 8885.8f, -3870.5f, -89.9f, -51.3f, -27.26f,
                9239.4f, -4052.6f, -88.1f, -50.2f, -27.26f, 9593.0f, -4234.8f, -83.3f, -41.0f, -27.26f, 9946.6f, -4417.0f, -79.6f, -40.9f, -27.26f, 10300.2f, -4599.2f, -78.4f, -39.8f, -27.26f,
                10653.8f, -4781.3f, -75.2f, -33.8f, -27.26f, 11007.4f, -4963.5f, -74.4f, -33.7f, -27.26f, 11361.0f, -5145.7f, -74.7f, -34.6f, -27.26f, 11714.6f, -5327.8f, -73.0f, -33.3f, -27.26f,
                12068.2f, -5510.0f, -71.3f, -30.3f, -27.26f, 12421.7f, -5692.2f, -71.0f, -33.4f, -27.26f, 12775.3f, -5874.3f, -69.1f, -28.4f, -27.26f, 13128.9f, -6056.5f, -67.6f, -27.4f, -27.26f,
                13482.5f, -6238.7f, -66.9f, -27.0f, -27.26f, 13836.1f, -6420.8f, -63.7f, -24.6f, -27.26f, 14189.7f, -6603.0f, -59.7f, -19.1f, -27.26f, 14543.3f, -6785.2f, -57.9f, -17.5f, -27.26f,
                14896.9f, -6967.4f, -55.8f, -15.8f, -27.26f, 15250.5f, -7149.5f, -53.5f, -13.7f, -27.26f, 15604.1f, -7331.7f, -49.6f, -8.7f, -27.26f, 15957.6f, -7513.9f, -46.6f, -11.3f, -27.26f,
                16311.2f, -7696.0f, -42.3f, -9.5f, -27.26f, 16664.8f, -7878.2f, -37.6f, -4.4f, -27.26f, 17018.4f, -8060.4f, -33.1f, -4.4f, -27.26f, 17372.0f, -8242.5f, -28.5f, 29.9f, -27.26f,
                17725.6f, -8424.7f, -23.9f, 39.6f, -27.26f, 18079.2f, -8606.9f, -19.4f, 49.7f, -27.26f, 18432.8f, -8789.0f, -14.8f, 44.7f, -27.26f, 18786.4f, -8971.2f, -10.2f, 84.8f, -27.26f,
                19139.9f, -9153.4f, -5.6f, 81.5f, -27.26f, 19493.5f, -9335.6f, -0.9f, 66.5f, -27.26f, 19847.1f, -9517.7f, 0.5f, 41.8f, -27.26f, 20196.6f, -9707.5f, -0.9f, 34.8f, -30.58f,
                20536.4f, -9914.2f, 3.4f, 3.7f, -31.38f,
            }),
            new TunnelRoute("fr-railway", TunnelRouteKind.Railway, new[]
            {
                20536.4f, -9914.2f, 3.4f, 3.7f, -31.38f, 20799.1f, -10074.4f, 5.3f, 5.8f, -31.38f, 21061.7f, -10234.6f, 5.5f, 4.5f, -31.38f, 21319.1f, -10402.9f, 7.7f, 6.4f, -36.01f,
                21560.0f, -10594.1f, 9.8f, 10.9f, -39.47f, 21827.2f, -10820.7f, 12.3f, 12.9f, -40.64f, 22093.0f, -11048.9f, 15.0f, 15.6f, -40.64f, 22325.4f, -11308.6f, 15.3f, 13.9f, -58.85f,
                22476.5f, -11624.5f, 17.9f, 16.2f, -65.36f, 22622.5f, -11942.9f, 21.8f, 22.7f, -65.36f, 22764.3f, -12251.9f, 24.7f, 24.2f, -65.36f, 22906.2f, -12561.3f, 28.6f, 28.4f, -65.36f,
                23020.1f, -12881.3f, 32.2f, 33.2f, -76.60f, 23098.3f, -13212.5f, 32.7f, 34.0f, -76.70f, 23176.6f, -13543.7f, 29.9f, 28.0f, -76.70f, 23264.1f, -13872.4f, 29.4f, 30.6f, -70.16f,
                23414.4f, -14176.9f, 26.6f, 29.3f, -57.08f, 23611.1f, -14454.6f, 22.4f, 21.8f, -54.39f, 23809.3f, -14731.3f, 20.5f, 14.8f, -54.39f, 24007.5f, -15008.0f, 20.8f, 22.2f, -54.39f,
                24205.7f, -15284.6f, 21.9f, 19.6f, -54.39f, 24394.2f, -15567.6f, 25.8f, 26.0f, -61.66f, 24521.4f, -15882.5f, 29.8f, 32.1f, -74.67f, 24574.5f, -16217.9f, 33.7f, 34.9f, -87.68f,
                24550.9f, -16556.7f, 37.6f, 35.8f, -100.31f, 24451.6f, -16881.5f, 41.3f, 39.8f, -113.23f, 24316.8f, -17194.0f, 45.2f, 47.4f, -113.33f,
            }),
            new TunnelRoute("uk-terminal", TunnelRouteKind.Railway, new[]
            {
                -24004.8f, 9376.1f, 57.0f, 59.9f, -177.17f, -24324.1f, 9360.3f, 60.0f, 61.1f, -176.99f, -24634.7f, 9289.3f, 59.8f, 56.6f, -162.58f, -24950.0f, 9250.0f, 63.0f, 60.0f, 180.00f,
                -25850.0f, 9250.0f, 63.3f, 64.8f, 180.00f, -26100.0f, 9250.0f, 63.2f, 61.9f, 180.00f,
            }),
            new TunnelRoute("fr-terminal", TunnelRouteKind.Railway, new[]
            {
                21560.0f, -10594.1f, 9.8f, 10.9f, -30.47f, 21830.0f, -10752.9f, 11.0f, 10.9f, -30.23f, 22129.1f, -10832.7f, 7.8f, 6.2f, 0.69f, 22427.5f, -10750.1f, 4.8f, 4.4f, 30.89f,
                22642.9f, -10527.7f, 3.2f, 2.7f, 61.08f, 22744.0f, -10232.0f, 3.5f, 3.6f, 73.74f, 22996.0f, -9368.0f, 3.5f, 3.1f, 73.74f, 23066.0f, -9128.0f, 3.5f, 3.6f, 73.74f,
            }),
            new TunnelRoute("uk-motorway", TunnelRouteKind.Motorway, new[]
            {
                -34686.0f, 9060.0f, 71.0f, 74.7f, -4.92f, -34470.3f, 9041.4f, 68.4f, 61.3f, -4.92f, -34254.5f, 9022.9f, 74.7f, 77.2f, -4.92f, -34038.8f, 9004.3f, 80.8f, 82.0f, -4.92f,
                -33823.0f, 8985.8f, 79.4f, 79.2f, -4.92f, -33607.3f, 8967.2f, 78.4f, 79.3f, -4.92f, -33391.5f, 8948.7f, 73.7f, 73.4f, -4.92f, -33175.8f, 8930.1f, 69.4f, 69.6f, -4.92f,
                -32960.0f, 8911.5f, 69.1f, 69.8f, -4.92f, -32744.3f, 8893.0f, 69.2f, 68.7f, -4.92f, -32528.6f, 8874.4f, 70.3f, 71.0f, -4.92f, -32312.8f, 8855.9f, 71.1f, 71.7f, -4.92f,
                -32097.1f, 8837.3f, 71.0f, 71.0f, -4.92f, -31881.3f, 8818.7f, 70.4f, 70.0f, -4.92f, -31665.6f, 8800.2f, 75.7f, 77.5f, -4.92f, -31449.8f, 8781.6f, 82.4f, 81.5f, -4.92f,
                -31234.1f, 8763.1f, 86.9f, 90.9f, -4.92f, -31018.3f, 8744.5f, 81.6f, 82.0f, -4.92f, -30802.6f, 8726.0f, 74.8f, 72.2f, -4.86f, -30651.9f, 8717.6f, 70.5f, 68.7f, -1.46f,
                -30500.9f, 8718.3f, 68.9f, 66.7f, 1.95f, -30308.0f, 8725.0f, 73.6f, 73.3f, 2.00f, -30115.1f, 8731.8f, 78.9f, 81.6f, 2.00f, -29922.2f, 8738.5f, 77.5f, 74.7f, 2.00f,
                -29729.3f, 8745.3f, 78.5f, 77.4f, 1.97f, -29516.7f, 8747.1f, 82.9f, 75.6f, -1.01f, -29308.2f, 8743.3f, 89.1f, 77.4f, -1.04f, -29099.8f, 8739.5f, 95.6f, 90.6f, -1.04f,
                -28891.4f, 8735.7f, 100.1f, 102.0f, -1.04f, -28683.0f, 8731.9f, 97.8f, 98.2f, -1.04f, -28474.5f, 8728.1f, 94.6f, 94.4f, -1.04f, -28266.1f, 8724.3f, 89.9f, 93.4f, -0.92f,
                -28110.3f, 8731.6f, 85.2f, 89.8f, 6.25f, -27956.8f, 8759.1f, 80.5f, 83.0f, 14.03f, -27808.1f, 8806.2f, 75.8f, 69.9f, 21.19f, -27613.4f, 8882.2f, 69.4f, 65.7f, 21.32f,
                -27418.7f, 8958.1f, 66.0f, 65.4f, 21.32f, -27224.0f, 9034.1f, 63.7f, 63.6f, 21.32f, -27029.4f, 9110.1f, 57.7f, 57.1f, 21.32f, -26834.7f, 9186.0f, 59.6f, 59.8f, 21.32f,
                -26640.0f, 9262.0f, 61.3f, 61.2f, 21.32f,
            }),
            new TunnelRoute("fr-motorway", TunnelRouteKind.Motorway, new[]
            {
                18647.7f, -17194.0f, 137.3f, 137.2f, 83.20f, 18672.8f, -16983.1f, 137.6f, 137.8f, 83.20f, 18698.0f, -16772.2f, 132.8f, 132.7f, 83.20f, 18723.1f, -16561.3f, 128.3f, 128.3f, 83.20f,
                18748.3f, -16350.4f, 124.3f, 124.1f, 83.20f, 18773.4f, -16139.5f, 121.0f, 120.8f, 83.20f, 18798.6f, -15928.6f, 117.5f, 118.6f, 83.20f, 18823.8f, -15717.7f, 113.9f, 113.4f, 83.20f,
                18848.9f, -15506.8f, 118.4f, 118.3f, 83.20f, 18874.1f, -15295.9f, 121.0f, 121.1f, 83.20f, 18899.2f, -15085.0f, 121.5f, 121.2f, 83.20f, 18924.4f, -14874.1f, 121.5f, 122.1f, 83.20f,
                18949.6f, -14663.2f, 115.7f, 117.1f, 83.20f, 18974.7f, -14452.3f, 109.7f, 107.9f, 83.20f, 18999.9f, -14241.3f, 105.6f, 109.2f, 83.20f, 19025.0f, -14030.4f, 99.2f, 103.7f, 83.10f,
                19058.5f, -13847.5f, 93.6f, 92.0f, 75.93f, 19114.3f, -13670.0f, 88.0f, 85.7f, 69.05f, 19191.7f, -13500.9f, 82.4f, 85.6f, 61.79f, 19289.4f, -13342.6f, 76.8f, 77.9f, 54.91f,
                19405.9f, -13197.6f, 71.2f, 68.0f, 47.75f, 19527.0f, -13064.8f, 65.8f, 62.9f, 47.65f, 19648.2f, -12931.9f, 60.4f, 60.1f, 47.65f, 19769.3f, -12799.0f, 55.0f, 53.7f, 47.77f,
                19883.3f, -12652.6f, 49.3f, 47.5f, 56.75f, 19973.4f, -12490.5f, 43.9f, 42.1f, 65.38f, 20037.4f, -12316.4f, 45.2f, 44.3f, 74.48f, 20073.8f, -12134.6f, 49.5f, 51.3f, 83.11f,
                20081.7f, -11949.3f, 47.5f, 44.7f, 91.73f, 20061.1f, -11765.0f, 50.6f, 52.4f, 100.72f, 20020.2f, -11551.5f, 48.4f, 51.0f, 100.84f, 19979.3f, -11338.1f, 42.7f, 37.9f, 100.84f,
                19938.5f, -11124.6f, 42.7f, 43.3f, 100.84f, 19897.6f, -10911.2f, 40.0f, 38.0f, 100.84f, 19856.8f, -10697.7f, 43.5f, 37.1f, 100.84f, 19815.9f, -10484.3f, 50.4f, 50.6f, 100.68f,
                19800.7f, -10276.5f, 54.7f, 56.2f, 87.46f, 19833.7f, -10070.8f, 51.8f, 52.4f, 74.09f, 19913.0f, -9878.2f, 46.1f, 47.2f, 60.72f, 20034.6f, -9709.0f, 39.6f, 39.2f, 47.35f,
                20191.7f, -9572.3f, 33.6f, 32.7f, 34.61f, 20376.1f, -9475.3f, 34.4f, 34.6f, 21.24f, 20577.9f, -9423.4f, 40.4f, 38.9f, 7.87f, 20786.2f, -9419.2f, 46.2f, 48.1f, -5.34f,
                20970.8f, -9423.0f, 45.3f, 45.1f, 4.29f, 21152.9f, -9393.0f, 41.4f, 41.2f, 14.51f, 21335.3f, -9345.4f, 38.3f, 38.1f, 14.65f, 21517.6f, -9297.7f, 34.9f, 34.6f, 14.65f,
                21700.0f, -9250.0f, 30.5f, 30.3f, 14.65f,
            }),
            new TunnelRoute("uk-approach", TunnelRouteKind.Street, new[]
            {
                -26640.0f, 9262.0f, 61.2f, 61.2f, 21.35f, -26458.6f, 9331.0f, 58.5f, 58.5f, 13.59f, -26275.8f, 9280.0f, 61.6f, 61.8f, -25.24f, -26100.1f, 9197.2f, 60.8f, 60.8f, -25.24f,
                -25914.4f, 9149.3f, 66.5f, 66.4f, -0.48f, -25720.2f, 9147.7f, 66.9f, 67.2f, -0.48f, -25526.0f, 9146.0f, 63.9f, 63.9f, -0.48f, -25331.8f, 9145.0f, 63.6f, 63.6f, 0.00f,
                -25137.6f, 9145.0f, 56.8f, 56.8f, 0.00f, -24943.4f, 9144.6f, 54.8f, 54.8f, -2.04f, -24752.1f, 9113.0f, 53.8f, 53.8f, -12.23f, -24565.3f, 9061.8f, 49.3f, 49.3f, -25.72f,
                -24392.4f, 8973.3f, 48.9f, 48.9f, -27.22f, -24218.1f, 8887.9f, 46.4f, 46.3f, -20.79f, -24036.6f, 8818.9f, 45.1f, 44.9f, -20.79f, -23855.0f, 8750.0f, 44.8f, 44.8f, -20.79f,
            }),
            new TunnelRoute("uk-station", TunnelRouteKind.Street, new[]
            {
                -23635.0f, 8750.0f, 40.7f, 40.7f, 89.80f, -23634.4f, 8936.7f, 42.9f, 42.8f, 89.80f, -23633.7f, 9123.5f, 42.9f, 43.0f, 89.80f, -23633.1f, 9310.2f, 48.6f, 48.6f, 89.80f,
            }),
            new TunnelRoute("fr-approach", TunnelRouteKind.Street, new[]
            {
                21700.0f, -9250.0f, 30.3f, 30.3f, 9.46f, 21895.2f, -9217.5f, 24.0f, 24.0f, 9.46f, 22090.3f, -9184.9f, 19.6f, 19.6f, 9.46f, 22285.6f, -9153.1f, 16.4f, 16.3f, 6.06f,
                22482.0f, -9174.1f, 16.4f, 16.4f, -7.55f, 22678.1f, -9200.1f, 9.8f, 9.8f, -7.55f, 22862.7f, -9255.6f, 8.0f, 8.0f, -47.04f, 22864.8f, -9442.8f, 9.9f, 9.7f, -106.26f,
                22809.4f, -9632.8f, 7.1f, 7.8f, -106.26f, 22754.0f, -9822.7f, 2.8f, 2.8f, -106.26f, 22698.6f, -10012.7f, 5.0f, 5.0f, -106.26f, 22643.2f, -10202.6f, 4.3f, 4.3f, -106.26f,
            }),
            new TunnelRoute("fr-town", TunnelRouteKind.Street, new[]
            {
                22200.0f, -8995.0f, 11.7f, 11.7f, -90.00f, 22200.0f, -9166.6f, 18.9f, 18.9f, -90.00f,
            }),
            new TunnelRoute("fr-station", TunnelRouteKind.Street, new[]
            {
                22872.2f, -9268.1f, 8.2f, 8.2f, 61.54f, 22963.8f, -9099.1f, 5.8f, 5.7f, 61.54f, 23130.0f, -9076.4f, 2.5f, 2.5f, -56.67f, 23164.4f, -9264.9f, 2.2f, 2.2f, -80.91f,
                23143.7f, -9454.7f, 4.2f, 4.3f, -99.65f, 23111.5f, -9644.1f, 1.6f, 1.6f, -99.65f, 23079.3f, -9833.6f, 4.2f, 4.2f, -99.65f, 23047.1f, -10023.0f, 1.3f, 1.3f, -99.65f,
                23014.9f, -10212.5f, 3.5f, 3.5f, -99.65f, 22960.1f, -10395.7f, 2.7f, 2.6f, -112.62f, 22886.2f, -10573.1f, 5.2f, 5.2f, -112.62f, 22812.3f, -10750.4f, 7.6f, 7.6f, -112.62f,
                22754.4f, -10932.5f, 13.5f, 13.3f, -94.48f, 22764.0f, -11124.3f, 14.4f, 14.4f, -86.42f, 22776.0f, -11316.1f, 12.2f, 12.1f, -86.42f, 22788.0f, -11507.9f, 16.0f, 16.0f, -86.42f,
                22797.9f, -11699.7f, 20.3f, 20.3f, -92.17f, 22767.2f, -11889.3f, 25.0f, 25.1f, -99.84f, 22734.3f, -12078.7f, 27.5f, 27.5f, -99.84f,
            }),
        };
    }
}
