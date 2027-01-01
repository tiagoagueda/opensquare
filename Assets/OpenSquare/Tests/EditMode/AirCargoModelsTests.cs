using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Pictures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The models and glyphs of an airport's cargo area (issue #1421): the sheds of <c>Tools/assets/europe_airports.py</c>,
    /// the parts of <c>Tools/assets/air_cargo_parts.py</c> and the narrow-body freighter. Each part has a model of exactly
    /// the size the game stretches it from, so its walls stand on the drawn footprint and what stands side by side meets;
    /// each has a picture of its own and a glyph. Plain .NET.
    /// </summary>
    public class AirCargoModelsTests
    {
        static readonly Dictionary<string, Dictionary<string, AssetDefinition>> s_Packages = new Dictionary<string, Dictionary<string, AssetDefinition>>();

        /// <summary>How far a shed's canopy reaches beyond its front wall, metres.</summary>
        const float CanopyM = 5f;

        static string Folder(string package) => Path.Combine(BasePackDatesTests.PackagesFolder(), package);

        static AssetDefinition Asset(string fullId)
        {
            string[] id = fullId.Split('/');
            if (!s_Packages.TryGetValue(id[0], out Dictionary<string, AssetDefinition> assets))
            {
                using ModPackage package = ModPackage.Open(Folder(id[0]));
                var errors = new List<string>();
                assets = AssetDefinition.ReadAll(package, errors).ToDictionary(a => a.Id);
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
                s_Packages[id[0]] = assets;
            }

            Assert.That(assets.ContainsKey(id[1]), Is.True, fullId + " is shipped");
            return assets[id[1]];
        }

        static GltfInfo Model(string fullId)
        {
            string[] id = fullId.Split('/');
            using ModPackage package = ModPackage.Open(Folder(id[0]));
            return GltfInfo.Read(package.ReadBytes($"{AssetDefinition.Folder}/{id[1]}/{Asset(fullId).Model}"));
        }

        /// <summary>The corners of a model's faces of some materials, in its own axes (these models have no moving parts).</summary>
        static List<float[]> Points(string fullId, params string[] materials)
        {
            string[] id = fullId.Split('/');
            using ModPackage package = ModPackage.Open(Folder(id[0]));
            byte[] glb = package.ReadBytes($"{AssetDefinition.Folder}/{id[1]}/{Asset(fullId).Model}");
            int json = BitConverter.ToInt32(glb, 12), data = 20 + json + 8;
            object doc = JsonLite.Parse(System.Text.Encoding.UTF8.GetString(glb, 20, json));
            List<object> accessors = JsonLite.Arr(doc, "accessors"), views = JsonLite.Arr(doc, "bufferViews"), named = JsonLite.Arr(doc, "materials");
            var points = new List<float[]>();
            foreach (object primitive in JsonLite.Arr(doc, "meshes").SelectMany(m => JsonLite.Arr(m, "primitives")))
            {
                if (!materials.Contains(JsonLite.Str(named[JsonLite.Int(primitive, "material")], "name"))) continue;
                object accessor = accessors[JsonLite.Int(JsonLite.Obj(primitive, "attributes"), "POSITION")];
                int at = data + Math.Max(0, JsonLite.Int(views[JsonLite.Int(accessor, "bufferView")], "byteOffset", 0));
                for (int i = 0; i < JsonLite.Int(accessor, "count"); i++, at += 12)
                {
                    points.Add(new[] { BitConverter.ToSingle(glb, at), BitConverter.ToSingle(glb, at + 4), BitConverter.ToSingle(glb, at + 8) });
                }
            }

            return points;
        }

        static IEnumerable<AirportPartKind> Kinds() => Enum.GetValues(typeof(AirportPartKind)).Cast<AirportPartKind>().Where(AirportCargo.Is);

        /// <summary>Every cargo part that has a model, a shed in each grade.</summary>
        static IEnumerable<AirportPart> Parts() =>
            from kind in Kinds()
            where kind != AirportPartKind.LorryYard
            from value in kind == AirportPartKind.CargoShed ? new[] { 0, 1, 2 } : new[] { 0 }
            select new AirportPart { Kind = kind, Value = value, Count = AirportCargo.IsRoom(kind) ? 500 : 0, Points = { (0f, 0f) } };

        static string ModelOf(AirportPart p) => AirportPartCatalog.DefaultAsset(p.Kind, p);

        [Test]
        public void EachPartIsStretchedFromExactlyItsModelsSize()
        {
            foreach (AirportPart p in Parts().Where(p => AirportCargo.HasFootprint(p.Kind)))
            {
                string id = ModelOf(p);
                AssetDefinition a = Asset(id);
                (float x, float z) = AirportPartCatalog.ModelSize(p);
                Assert.That(a.WidthMetres, Is.EqualTo(x).Within(0.01), id + ": across");
                // A shed's walls are its footprint and its canopy reaches over the apron; everything else ends on its footprint.
                float canopy = p.Kind == AirportPartKind.CargoShed ? CanopyM : 0f;
                Assert.That(a.DepthMetres, Is.EqualTo(z + canopy).Within(0.01), id + ": deep");
                Bounds3 box = Model(id).Bounds;
                Assert.That(box.CentreX, Is.EqualTo(0).Within(0.01), id);
                Assert.That(box.MinZ, Is.EqualTo(-z * 0.5).Within(0.01), id + ": its back wall, where the docks stand");
                Assert.That(box.MaxZ, Is.EqualTo(z * 0.5 + canopy).Within(0.01), id + ": its front");
                Assert.That(a.HeightMetres, Is.EqualTo(AirportCargo.HeightOf(p)).Within(0.01), id + ": as high as the height checks think");
                Assert.That(Model(id).Triangles, Is.LessThanOrEqualTo(p.Kind == AirportPartKind.TruckDocks ? 300 : p.Kind == AirportPartKind.HighBay ? 1_200 : 3_000), id + ": stands many times at a large airport");
            }
        }

        /// <summary>
        /// The highest a store's bare racks may stand: under the lowest eaves of the three sheds (the manual one's, 8.4 m).
        /// Its model says so with a box of its own, the housing, which begins there and fills the bay above.
        /// </summary>
        [Test]
        public void AHighBayStoreShowsItsHousingNotItsRacksAboveAShedsRoof()
        {
            List<float[]> housing = Points(AirportCargo.RackAsset, "cladding_silver"), racks = Points(AirportCargo.RackAsset, "blue_paint", "paint_orange", "yellow_paint", "aluminium", "paint_white", "paint_silver");
            Assert.That(housing, Is.Not.Empty);
            Assert.That(housing.Min(p => p[1]), Is.LessThan(8.4f), "the housing begins below the eaves");
            Assert.That(racks.Where(p => p[1] < 13f), Is.Not.Empty);
            Assert.That(racks.Where(p => p[1] < 13f).Max(p => p[1]), Is.LessThan(8.4f), "no rack above them");
            Assert.That(housing.Concat(racks).Where(p => p[1] < 12.3f).Max(p => Math.Max(Math.Abs(p[0]), Math.Abs(p[2]))), Is.LessThan(8.95f), "clear of the plane of the shed's walls");
        }

        [Test]
        public void EveryModelPassesTheChecksAndShipsAPicture()
        {
            foreach (string id in Parts().Select(ModelOf).Append("core.europe-vehicles/narrow-body-freighter"))
            {
                AssetDefinition a = Asset(id);
                var problems = AssetChecks.Run(a, Model(id)).Where(c => c.Severity != CheckSeverity.Info).Select(c => $"{id}: {c}").ToList();
                Assert.That(problems, Is.Empty, string.Join("\n", problems));
                Assert.That(a.Description, Is.Not.Empty, id);
                Assert.That(a.Picture, Is.EqualTo("picture.png"), id);
                string[] parts = id.Split('/');
                Assert.That(File.Exists(Path.Combine(Folder(parts[0]), "assets", parts[1], "picture.png")), Is.True, id + ": its picture");
                Assert.That(a.Available.HasValue, Is.EqualTo(a.Type != BuildingType.Prop), id + ": buildings and vehicles are dated");
            }
        }

        [Test]
        public void EachGradeAndEachRoomLooksItsOwn()
        {
            List<string> ids = Parts().Select(ModelOf).ToList();
            Assert.That(ids, Is.Unique);
            Assert.That(ids.Count, Is.EqualTo(3 + 5 + 4), "three sheds, five rooms, the docks, the store, the hub and the mail centre");
            Assert.That(ModelOf(new AirportPart { Kind = AirportPartKind.CargoShed, Value = 1 }), Is.EqualTo(AirportCargo.ShedAsset));
            Assert.That(AirportCargo.DefaultAsset(AirportPartKind.CargoShed), Is.EqualTo(AirportCargo.ShedAsset), "a kind alone is the standard grade");
            foreach (AirportPart p in Parts().Where(p => AirportCargo.IsRoom(p.Kind)))
            {
                Assert.That(Asset(ModelOf(p)).Type, Is.EqualTo(BuildingType.Prop), p.Kind + ": a tool's picture, never stood on the map by the airport");
            }
        }

        [Test]
        public void TheDrawnPiecesKeepToTheirPartsFootprint()
        {
            // A model fills its size exactly, so a piece's reach is its size times its stretch; none leaves its part.
            foreach ((AirportPartKind kind, float w, float d) in new[]
            {
                (AirportPartKind.CargoShed, 90f, 36f), (AirportPartKind.CargoShed, 198f, 72f), (AirportPartKind.SortHub, 216f, 108f), (AirportPartKind.SortHub, 342f, 180f),
                (AirportPartKind.MailCentre, 54f, 36f), (AirportPartKind.MailCentre, 126f, 54f), (AirportPartKind.HighBay, 54f, 36f),
            })
            {
                Airport airport = AirportCargoTests.Field();
                AirportPart part = AirportCargoTests.Building(airport, 300f, kind, 0, w, d);
                List<AirportPiece> pieces = airport.Layout.Pieces.Where(p => p.PartId == part.Id).ToList();
                Assert.That(pieces, Is.Not.Empty, kind.ToString());
                (float mx, float mz) = AirportPartCatalog.ModelSize(part);
                double area = 0;
                foreach (AirportPiece p in pieces)
                {
                    Assert.That(p.AssetId, Is.EqualTo(ModelOf(part)));
                    Assert.That(Math.Abs(p.X - part.At.x) + mx * p.ScaleX * 0.5f, Is.LessThanOrEqualTo(w * 0.5f + 0.01f), kind + ": across");
                    Assert.That(Math.Abs(p.Z - part.At.z) + mz * p.ScaleZ * 0.5f, Is.LessThanOrEqualTo(d * 0.5f + 0.01f), kind + ": deep");
                    area += (double)mx * p.ScaleX * mz * p.ScaleZ;
                }

                Assert.That(area, Is.EqualTo((double)w * d).Within(1.0), kind + ": the pieces cover it once");
            }
        }

        [Test]
        public void TheNarrowBodyFreighterIsACodeCFreighterOfTheRulesPayload()
        {
            AssetDefinition a = Asset("core.europe-vehicles/narrow-body-freighter");
            AssetDefinition airliner = Asset("core.europe-vehicles/narrow-body-airliner");
            var type = new AircraftType
            {
                FullId = "core.europe-vehicles/narrow-body-freighter", Wingspan = a.WidthMetres, Length = a.DepthMetres, Seats = a.Passengers, CargoTonnes = a.CargoTonnes, Spec = a.Aircraft,
            };
            Assert.That(type.Design.Freighter, Is.True);
            Assert.That(type.Design.Letter, Is.EqualTo(CodeLetter.C));
            Assert.That(type.Design.Seats, Is.EqualTo(0));
            Assert.That(a.CargoTonnes, Is.EqualTo(new AirCargoRules().FreighterTNarrow), "what the rules plan for");
            Assert.That(a.WidthMetres, Is.EqualTo(airliner.WidthMetres).Within(0.01), "the airliner's airframe");
            Assert.That(a.MaxSpeedKmh, Is.GreaterThan(AircraftType.FixedWingKmh), "it flies to runways");
        }

        [Test]
        public void EveryKindAndGradeHasItsGlyphAtEverySize()
        {
            var glyphs = Kinds().Select(AirCargoGlyphs.Of).Concat(new[] { CargoGrade.Manual, CargoGrade.Standard, CargoGrade.Automated }.Select(AirCargoGlyphs.Of))
                .Append(AirCargoGlyphs.FreighterStand).ToList();
            Assert.That(glyphs, Is.Unique);
            foreach (string glyph in glyphs)
            {
                foreach (int size in GlyphNames.Sizes) Assert.That(CorePicturesTests.HasGlyph(glyph, size), Is.True, $"{glyph} at {size}");
            }

            Assert.That(AirCargoGlyphs.Of(AirportPartKind.Terminal), Is.Empty);
        }
    }
}
