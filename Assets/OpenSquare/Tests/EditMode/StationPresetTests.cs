using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Station presets (#1381): blueprint format 3 with transport facilities, stations, platforms, parts and units,
    /// read strictly and written back; formats 1 and 2 still load; the landmark block, ids and required features (#1590); never a throat (X4); only landmarks exempt (X1); the pose
    /// a preset is put down at and how its platforms meet the track; its price as the sum of its parts (X3); the five
    /// rebuilt types shipped in core.stations. Pure: runs in .NET too.
    /// </summary>
    public class StationPresetTests
    {
        static Blueprint Read(string text, List<string> problems = null)
        {
            problems ??= new List<string>();
            Blueprint b = Blueprint.Parse(text, problems);
            Assert.That(b, Is.Not.Null, string.Join("; ", problems));
            return b;
        }

        const string Small = @"{
  ""format"": 3, ""name"": ""Halt"",
  ""preset"": {""tracks"": ""fit"", ""replaces"": [""rail.station""]},
  ""stations"": [{""name"": ""Halt""}],
  ""transport"": [{""type"": ""bus.stop"", ""x"": 20, ""z"": 5, ""yaw"": 90}],
  ""platforms"": [{""a"": [0, -50], ""b"": [0, 50], ""side"": 1, ""width"": 4, ""height_mm"": 550}, {""a"": [0, -50], ""b"": [0, 50], ""side"": -1}],
  ""parts"": [
    {""kind"": ""unit_facade"", ""asset"": ""core.europe-transit/rail-station"", ""platform"": 0, ""along"": 50, ""out"": 7, ""yaw"": 180, ""length"": 13, ""width"": 18.8, ""links"": [{""platform"": 0}]},
    {""kind"": ""footbridge"", ""platform"": 0, ""along"": 30, ""on_track"": true, ""level"": 1, ""length"": 20, ""width"": 3, ""links"": [{""platform"": 0}, {""platform"": 1}]},
    {""kind"": ""stairs"", ""platform"": 1, ""along"": 30, ""out"": -2, ""rise"": 7.5, ""links"": [{""platform"": 1}, {""part"": 1}]},
    {""kind"": ""canopy"", ""platform"": 0, ""from"": 40, ""to"": 60, ""width"": 3},
    {""kind"": ""bench"", ""x"": 3, ""z"": 10, ""yaw"": 45}
  ]
}";

        // ---- the file ----

        [Test]
        public void APresetComesBackFromItsFileWithEveryPiece()
        {
            Blueprint b = Read(Small);
            Assert.That(b.Preset, Is.Not.Null);
            Assert.That(b.Preset.Tracks, Is.EqualTo(PresetTracks.Fit));
            Assert.That(b.Preset.Replaces, Is.EqualTo(new[] { "rail.station" }));
            Assert.That(b.Exempt, Is.False);
            Assert.That(b.StationNames, Is.EqualTo(new[] { "Halt" }));
            Assert.That(b.Transport.Count, Is.EqualTo(1));
            Assert.That(b.Platforms.Count, Is.EqualTo(2));
            Assert.That(b.Platforms[0].Width, Is.EqualTo(4f));
            Assert.That(b.Platforms[0].HeightMm, Is.EqualTo(550));
            Assert.That(b.Platforms[1].Side, Is.EqualTo(-1));
            Assert.That(b.Parts.Count, Is.EqualTo(5));
            Assert.That(b.Parts[0].Kind, Is.EqualTo(StationPartKind.UnitFacade));
            Assert.That(b.Parts[0].Asset, Is.EqualTo("core.europe-transit/rail-station"));
            Assert.That(b.Parts[1].OnTrack, Is.True);
            Assert.That(b.Parts[1].LinkPlatforms, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(b.Parts[2].LinkParts, Is.EqualTo(new[] { 1 }));
            Assert.That(b.Parts[3].From, Is.EqualTo(40f));
            Assert.That(b.Parts[4].Relative, Is.False);
            Assert.That(b.Parts[4].Yaw, Is.EqualTo(45f));
            Assert.That(b.PackagesUsed(), Has.Member("core.europe-transit"));
            Assert.That(b.Format, Is.EqualTo(3));

            string json = b.ToJson();
            StringAssert.Contains("\"format\": 3", json);
            Blueprint again = Read(json);
            Assert.That(again.ToJson(), Is.EqualTo(json), "written, read and written again, the file is the same");
            Assert.That(again.Parts[2].LinkParts, Is.EqualTo(new[] { 1 }));
            Assert.That(again.Parts[1].Level, Is.EqualTo(1));
        }

        [Test]
        public void AFormatOneBlueprintStillLoadsAndIsWrittenAsFormatOne()
        {
            const string old = "{\"format\": 1, \"name\": \"Lamp\", \"props\": [{\"asset\": \"core.europe-city/lamp\", \"x\": 0, \"z\": 0, \"yaw\": 0}]}";
            Blueprint b = Read(old);
            Assert.That(b.HasStation, Is.False);
            Assert.That(b.Format, Is.EqualTo(1));
            StringAssert.Contains("\"format\": 1", b.ToJson());

            // Format 1 never held station content: its keys are not read.
            Blueprint ignored = Read("{\"format\": 1, \"name\": \"x\", \"props\": [{\"asset\": \"a/b\", \"x\": 0, \"z\": 0}], \"platforms\": [{\"a\": [0, 0], \"b\": [0, 50], \"side\": 1}]}");
            Assert.That(ignored.Platforms, Is.Empty);
        }

        [Test]
        public void AFileOfANewerFormatIsRefused()
        {
            var problems = new List<string>();
            Assert.That(Blueprint.Parse("{\"format\": 4, \"name\": \"x\"}", problems), Is.Null);
            Assert.That(problems[0], Does.Contain("format 4"));
        }

        [Test]
        public void APresetWithOnlyPlatformsIsNotEmpty()
        {
            Blueprint b = Read("{\"format\": 2, \"name\": \"p\", \"platforms\": [{\"a\": [0, 0], \"b\": [0, 80], \"side\": -1}]}");
            Assert.That(b.IsEmpty, Is.False);
            Assert.That(b.HasStation, Is.True);
        }

        [Test]
        public void APresetNeverHoldsAThroat()
        {
            var problems = new List<string>();
            Blueprint b = Read("{\"format\": 2, \"name\": \"t\", \"platforms\": [{\"a\": [0, 0], \"b\": [0, 80], \"side\": 1}], \"parts\": [" +
                               "{\"kind\": \"point_end\", \"x\": 0, \"z\": 0}, {\"kind\": \"main_signal\", \"x\": 0, \"z\": 0}, {\"kind\": \"interlocking\", \"x\": 0, \"z\": 0}, {\"kind\": \"bench\", \"x\": 0, \"z\": 0}]}", problems);
            Assert.That(b.Parts.Count, Is.EqualTo(1), "only the bench is kept");
            Assert.That(problems.Count, Is.EqualTo(3));
            foreach (string p in problems) Assert.That(p, Does.Contain(Blueprint.NoThroat));
            Assert.That(StationPricing.IsThroatItem(SignallingKeys.PointEnd), Is.True);
        }

        [Test]
        public void PiecesThatCannotBeReadAreLeftOutAndTheirReferencesFollow()
        {
            var problems = new List<string>();
            Blueprint b = Read("{\"format\": 2, \"name\": \"r\", \"platforms\": [" +
                               "{\"a\": [0, 0], \"b\": [0, 0.2], \"side\": 1}, {\"a\": [0, 0], \"b\": [0, 80], \"side\": 2}, {\"a\": [0, 0], \"b\": [0, 80], \"side\": 1}]," +
                               "\"parts\": [{\"kind\": \"bench\", \"platform\": 0, \"along\": 3, \"out\": -1}, {\"kind\": \"lift\", \"platform\": 2, \"along\": 10, \"out\": -1, \"rise\": 5, \"links\": [{\"platform\": 2}, {\"part\": 0}, {\"part\": 2}]}," +
                               "{\"kind\": \"no_such_part\", \"x\": 0, \"z\": 0}, {\"kind\": \"canopy\", \"platform\": 2, \"from\": 5, \"to\": 5.1}, {\"kind\": \"unit_facade\", \"x\": 0, \"z\": 0}]}", problems);
            Assert.That(b.Platforms.Count, Is.EqualTo(1), "too short and a side of 2 are left out");
            Assert.That(b.Parts.Count, Is.EqualTo(1), "the bench's platform is gone; a stretch too short; a unit with no asset; an unknown kind");
            Blueprint.Part lift = b.Parts[0];
            Assert.That(lift.Kind, Is.EqualTo(StationPartKind.Lift));
            Assert.That(lift.Platform, Is.EqualTo(0), "platform 3 of the file is the first kept");
            Assert.That(lift.LinkPlatforms, Is.EqualTo(new[] { 0 }));
            Assert.That(lift.LinkParts, Is.Empty, "both linked parts were left out");
            Assert.That(problems.Count, Is.GreaterThanOrEqualTo(7));
        }

        [Test]
        public void OnlyALandmarkPresetIsExempt()
        {
            Assert.That(Read(Small).Exempt, Is.False, "rebuilt and generic presets keep to the region's rules (X1)");
            Blueprint landmark = Read(Small.Replace("\"tracks\": \"fit\"", "\"tracks\": \"own\"").Replace("\"name\": \"Halt\",\n", "\"name\": \"Halt\", \"landmark\": {\"exempt\": [\"platforms\"]},\n"));
            Assert.That(landmark.Exempt, Is.True);
            Assert.That(landmark.Preset.Tracks, Is.EqualTo(PresetTracks.Own));
            Assert.That(Read(Halt("\"landmark\": {\"real_name\": \"Rossio\", \"unique\": true}")).Exempt, Is.False, "a landmark that does not ask for it");
            Assert.That(Read(Halt("\"landmark\": {\"exempt\": [\"tunnels\"]}")).Exempt, Is.False, "exempt from something else");
            Assert.That(Read(Halt("\"landmark\": {\"exempt\": true}")).Landmark.Exempt, Is.EqualTo(new[] { "platforms" }));
        }

        // ---- format 3 (#1590) ----

        /// <summary>A file of one platform and one prop, with more top-level keys.</summary>
        static string Halt(string more, int format = 3) =>
            "{\"format\": " + format + ", \"name\": \"h\", " + more + ", \"props\": [{\"asset\": \"a/b\", \"x\": 0, \"z\": 0}], \"platforms\": [{\"a\": [0, 0], \"b\": [0, 80], \"side\": 1}]}";

        [Test]
        public void TheOldLandmarkFlagReadsAsAnExemptLandmarkAndIsWrittenAsTheBlock()
        {
            Blueprint old = Read(Halt("\"preset\": {\"tracks\": \"own\", \"landmark\": true}", format: 2));
            Assert.That(old.Exempt, Is.True);
            string json = old.ToJson();
            StringAssert.Contains("\"landmark\": {\"exempt\": [\"platforms\"]}", json);
            StringAssert.DoesNotContain("\"landmark\": true", json);

            Blueprint both = Read(Halt("\"landmark\": {\"real_name\": \"Rossio\"}, \"preset\": {\"landmark\": true}"));
            Assert.That(both.Exempt, Is.False, "the block wins over the old flag");
        }

        [Test]
        public void ALandmarkBlockComesBackWithEveryKey()
        {
            const string Block = "\"landmark\": {\"real_name\": \"Ponte Vasco da Gama\", \"unique\": true, \"exempt\": [\"platforms\", \"waterworks\"], " +
                "\"location\": {\"latitude\": 38.7858457, \"longitude\": -9.0880926, \"elevation_m\": 0, \"osm\": \"way/405372510\"}, " +
                "\"stands_in_for\": [\"core.landmarks-portugal/one\"], \"hold_from_release\": \"rights\", \"since\": \"1998-03\", \"until\": \"2098\", " +
                "\"attraction\": {\"kind\": \"landmark\", \"visitors\": 1200.5, \"open\": [9, 18], \"night\": false, \"note\": null, \"more\": {\"a\": \"b\"}}}";
            Blueprint b = Read(Halt(Block + ", \"former_ids\": [\"a/old\"]"));
            Assert.That(b.Landmark.Latitude, Is.EqualTo(38.7858457));
            Assert.That(b.Landmark.Since, Is.EqualTo(new AssetDate(1998, 3)));
            Assert.That(Read(Halt("\"landmark\": {\"since\": 1998, \"until\": \"\"}")).Landmark.Since, Is.EqualTo(new AssetDate(1998)), "a plain year too, as in an asset");
            Assert.That(b.FormerIds, Is.EqualTo(new[] { "a/old" }));
            string json = b.ToJson();
            StringAssert.Contains(Block, json, "every key is written back as it was, the place to the centimetre");
            StringAssert.Contains("\"former_ids\": [\"a/old\"]", json);
            StringAssert.Contains("\"requires\": [\"landmark\"]", json);
            Assert.That(Read(json).ToJson(), Is.EqualTo(json));

            Blueprint plain = Read("{\"format\": 3, \"landmark\": {\"unique\": true}, \"props\": [{\"asset\": \"a/b\", \"x\": 0, \"z\": 0}]}");
            Assert.That(plain.HasStation, Is.False);
            Assert.That(plain.Format, Is.EqualTo(3), "a landmark without a station needs format 3 too");
        }

        [Test]
        public void ABadLandmarkBlockLosesOnlyWhatCannotBeRead()
        {
            var problems = new List<string>();
            Blueprint b = Read(Halt("\"landmark\": {\"unique\": true, \"location\": {\"latitude\": 138, \"longitude\": 0}, \"since\": \"soon\"}"), problems);
            Assert.That(b.Landmark.Unique, Is.True);
            Assert.That(b.Landmark.Latitude, Is.Null);
            Assert.That(b.Landmark.Since, Is.Null);
            Assert.That(problems.Count, Is.EqualTo(2));
        }

        [Test]
        public void AFileThatNeedsAFeatureThisGameLacksIsRefusedByName()
        {
            var problems = new List<string>();
            Assert.That(Blueprint.Parse(Halt("\"requires\": [\"landmark\", \"include\", \"script\"]"), problems), Is.Null);
            Assert.That(problems.Count, Is.EqualTo(1));
            Assert.That(problems[0], Does.Contain("include, script").And.Not.Contain("landmark"));
            Assert.That(Blueprint.Parse(Halt("\"requires\": \"include\""), new List<string>()), Is.Null, "not a list");
            Read(Halt("\"requires\": [\"landmark\"]"));
            Read(Halt("\"requires\": []"));
        }

        [Test]
        public void PlatformsAndPartsMayBeNamedByIdOrIndex()
        {
            var problems = new List<string>();
            Blueprint b = Read("{\"format\": 3, \"name\": \"i\", \"platforms\": [{\"a\": [0, 0], \"b\": [0, 0], \"side\": 1}, " +
                "{\"id\": \"north\", \"a\": [0, 0], \"b\": [0, 80], \"side\": 1}, {\"id\": \"south\", \"a\": [0, 0], \"b\": [0, 80], \"side\": -1}], \"parts\": [" +
                "{\"id\": \"up\", \"kind\": \"stairs\", \"platform\": \"south\", \"along\": 30, \"rise\": 7, \"links\": [{\"platform\": 1}, {\"part\": \"over\"}, {\"part\": \"gone\"}]}, " +
                "{\"id\": \"over\", \"kind\": \"footbridge\", \"platform\": 1, \"along\": 30, \"on_track\": true, \"length\": 20, \"width\": 3, \"links\": [{\"platform\": \"north\"}, {\"platform\": \"south\"}]}, " +
                "{\"kind\": \"bench\", \"platform\": \"west\", \"along\": 3}, {\"id\": \"north\", \"kind\": \"bench\", \"x\": 3, \"z\": 1}, {\"id\": \"a/b\", \"kind\": \"bench\", \"x\": 4, \"z\": 1}]}", problems);
            Assert.That(b.Platforms.Count, Is.EqualTo(2), "the first has no length");
            Assert.That(b.Platforms[0].Id, Is.EqualTo("north"));
            Assert.That(b.Parts.Count, Is.EqualTo(4), "the bench on an unknown platform is left out");
            Assert.That(b.Parts[0].Platform, Is.EqualTo(1));
            Assert.That(b.Parts[0].LinkPlatforms, Is.EqualTo(new[] { 0 }));
            Assert.That(b.Parts[0].LinkParts, Is.EqualTo(new[] { 1 }), "a part later in the file");
            Assert.That(b.Parts[1].LinkPlatforms, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(b.Parts[2].Id, Is.Empty, "north is the platform's");
            Assert.That(b.Parts[3].Id, Is.Empty, "no slash in an id");
            Assert.That(problems.Count, Is.EqualTo(5), string.Join("; ", problems));

            string json = b.ToJson();
            StringAssert.Contains("{\"id\": \"south\", \"a\"", json);
            Assert.That(Read(json).ToJson(), Is.EqualTo(json), "ids are kept, links written as indices");
        }

        // ---- the pose and the track ----

        [Test]
        public void APoseTurnsAndMirrorsAsACopyDoes()
        {
            var pose = new PresetPose(100f, 50f, 90f, false);
            float2 p = pose.Apply(0f, 10f); // ten metres north of the middle, turned a quarter clockwise: ten east
            Assert.That(p.x, Is.EqualTo(110f).Within(1e-3f));
            Assert.That(p.y, Is.EqualTo(50f).Within(1e-3f));
            Assert.That(pose.Yaw(0f), Is.EqualTo(90f).Within(1e-3f));
            Assert.That(pose.Side(1), Is.EqualTo(1));

            var mirrored = new PresetPose(0f, 0f, 0f, true);
            Assert.That(mirrored.Apply(5f, 2f).x, Is.EqualTo(-5f).Within(1e-4f));
            Assert.That(mirrored.Side(1), Is.EqualTo(-1), "mirrored, the right of a line is its left");
            Assert.That(mirrored.Yaw(30f), Is.EqualTo(330f).Within(1e-3f));
        }

        [Test]
        public void APresetOnTrackLiesAlongItTheWayNearerThePlayersTurn()
        {
            Bezier3 east = Bezier3.Line(new float3(0f, 0f, 0f), new float3(300f, 0f, 0f));
            PresetPose along = PresetPose.OnTrack(east, new float3(120f, 0f, 7f), 80f, false);
            Assert.That(along.X, Is.EqualTo(120f).Within(0.5f));
            Assert.That(along.Z, Is.EqualTo(0f).Within(0.01f));
            Assert.That(along.Heading, Is.EqualTo(90f).Within(0.01f), "the file's north along the track");
            PresetPose back = PresetPose.OnTrack(east, new float3(120f, 0f, 7f), 250f, false);
            Assert.That(back.Heading, Is.EqualTo(270f).Within(0.01f), "a half turn puts it the other way along the track");
        }

        [Test]
        public void APlatformRunningAgainstItsSegmentChangesSide()
        {
            PresetFit.Span(20f, 180f, 1, out float from, out float to, out int side, out bool reversed);
            Assert.That((from, to, side, reversed), Is.EqualTo((20f, 180f, 1, false)));
            PresetFit.Span(180f, 20f, 1, out from, out to, out side, out reversed);
            Assert.That((from, to, side, reversed), Is.EqualTo((20f, 180f, -1, true)));
            Assert.That(PresetFit.OnSegment(10f, 20f, 180f, false), Is.EqualTo(30f));
            Assert.That(PresetFit.OnSegment(10f, 20f, 180f, true), Is.EqualTo(170f));
            Assert.That(PresetFit.OnSegment(500f, 20f, 180f, false), Is.EqualTo(180f), "kept on the platform");
        }

        [Test]
        public void APartBesideAPlatformStandsOutFromItsBackEdge()
        {
            var back = new List<float3> { new float3(0f, 1f, 0f), new float3(0f, 1f, 100f) };
            Assert.That(PresetFit.OnLine(back, 40f, out float3 point, out float2 dir), Is.True);
            Assert.That(point.z, Is.EqualTo(40f).Within(1e-4f));
            Assert.That(dir.y, Is.EqualTo(1f).Within(1e-4f));
            float2 away = PresetFit.Right(dir); // a platform on the right of a line running north: away is east
            Assert.That(away.x, Is.EqualTo(1f).Within(1e-4f));
            (float3 position, float yaw) = PresetFit.Beside(point, away, 7f, 180f);
            Assert.That(position.x, Is.EqualTo(7f).Within(1e-4f));
            Assert.That(position.y, Is.EqualTo(1f));
            Assert.That(math.degrees(yaw), Is.EqualTo(270f).Within(1e-3f), "turned to face the track, west");
            Assert.That(PresetFit.OnLine(back, 1000f, out point, out _), Is.True);
            Assert.That(point.z, Is.EqualTo(100f).Within(1e-4f), "past the end: the end");
        }

        // ---- copying a drawn station (#1523) ----

        [Test]
        public void APoseTakesAPlaceOfTheMapBackToTheFile()
        {
            foreach (bool mirrored in new[] { false, true })
            {
                var pose = new PresetPose(120f, -40f, 70f, mirrored);
                float2 back = pose.Local(pose.Apply(12f, -7f));
                Assert.That(back.x, Is.EqualTo(12f).Within(1e-3f));
                Assert.That(back.y, Is.EqualTo(-7f).Within(1e-3f));
                Assert.That(pose.LocalYaw(pose.Yaw(33f)), Is.EqualTo(33f).Within(1e-3f));
            }
        }

        /// <summary>Two platforms of 100 m either side of a track running east at z = 30, 1 m above ground at 5 m, 4 m wide, seen as the city holds them.</summary>
        static List<StationCopy.PlatformAt> Drawn()
        {
            var list = new List<StationCopy.PlatformAt>();
            foreach (int side in new[] { 1, -1 })
            {
                var p = new StationCopy.PlatformAt { A = new float3(200f, 5f, 30f), B = new float3(300f, 5f, 30f), Side = side, Width = 4f, HeightMm = 1000, From = 200f };
                for (int i = 0; i <= 10; i++) p.Back.Add(new float3(200f + 10f * i, 6f, 30f - side * 5.7f));
                list.Add(p);
            }

            return list;
        }

        [Test]
        public void DrawnPiecesBecomeAPresetAlongItsTrack()
        {
            var stairs = new StationCopy.PartAt { Kind = StationPartKind.Stairs, Platform = 0, Position = new float3(230f, 6f, 25.3f), Ground = 5f, Yaw = math.radians(90f), Length = 9f, Width = 2f, Rise = 7f };
            stairs.LinkPlatforms.Add(0);
            stairs.LinkParts.Add(1);
            var bridge = new StationCopy.PartAt { Kind = StationPartKind.Footbridge, Position = new float3(230f, 13f, 30f), Ground = 5f, Yaw = 0f, Level = 1, Length = 12f, Width = 3f, Rise = 7f };
            bridge.LinkPlatforms.Add(0);
            bridge.LinkPlatforms.Add(1);
            var canopy = new StationCopy.PartAt { Kind = StationPartKind.Canopy, Platform = 1, Position = new float3(250f, 6f, 34f), Ground = 5f, From = 220f, To = 280f, Length = 60f, Width = 4f };
            Blueprint made = StationCopy.Of(Drawn(), new[] { stairs, bridge, canopy }, 1, new PresetPose(250f, 30f, 90f, false));
            made.Name = "Halt";
            var problems = new List<string>();
            Blueprint b = Read(made.ToJson(), problems);
            Assert.That(problems, Is.Empty);
            Assert.That(b.Format, Is.EqualTo(3));
            Assert.That(b.Preset.Tracks, Is.EqualTo(PresetTracks.Fit));
            Assert.That(b.Roads, Is.Empty, "no track, so no throat");

            // The file's north runs along the track: the platforms from 50 m south to 50 m north of its middle.
            Assert.That(b.Platforms[0].Ax, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(b.Platforms[0].Az, Is.EqualTo(-50f).Within(1e-3f));
            Assert.That(b.Platforms[0].Bz, Is.EqualTo(50f).Within(1e-3f));
            Assert.That((b.Platforms[0].Side, b.Platforms[1].Side), Is.EqualTo(((sbyte)1, (sbyte)-1)));
            Assert.That(b.Platforms[0].Width, Is.EqualTo(4f));
            Assert.That(b.Platforms[0].HeightMm, Is.EqualTo(1000));

            Assert.That(b.Parts[0].Relative, Is.True, "stairs on their platform follow it");
            Assert.That(b.Parts[0].Along, Is.EqualTo(30f).Within(1e-2f));
            Assert.That(b.Parts[0].Out, Is.EqualTo(-1f).Within(1e-2f), "a metre in from the back");
            Assert.That(b.Parts[0].Yaw, Is.EqualTo(270f).Within(1e-2f), "along the track, a quarter round from the outward direction");
            Assert.That(b.Parts[0].LinkParts, Is.EqualTo(new[] { 1 }));
            Assert.That(b.Parts[1].Relative, Is.False);
            Assert.That(b.Parts[1].X, Is.EqualTo(0f).Within(1e-2f));
            Assert.That(b.Parts[1].Y, Is.EqualTo(8f).Within(1e-2f), "its height above the ground");
            Assert.That(b.Parts[1].Z, Is.EqualTo(-20f).Within(1e-2f));
            Assert.That(b.Parts[1].LinkPlatforms, Is.EqualTo(new[] { 0, 1 }));
            Assert.That((b.Parts[2].From, b.Parts[2].To), Is.EqualTo((20f, 80f)), "along its platform from the platform's own end");
        }

        [Test]
        public void APlaceBesideACurvedPlatformComesBackFromItsMeasures()
        {
            var back = new List<float3>();
            for (int i = 0; i <= 20; i++) back.Add(new float3(300f * math.cos(i * 0.02f), 1f, 300f * math.sin(i * 0.02f)));
            foreach (int side in new[] { 1, -1 })
            foreach (float outward in new[] { -2f, 0f, 6f })
            {
                Assert.That(PresetFit.OnLine(back, 41f, out float3 point, out float2 dir), Is.True);
                (float3 at, _) = PresetFit.Beside(point, PresetFit.Right(dir) * side, outward, 0f);
                Assert.That(PresetFit.Project(back, side, at, out float along, out float beside), Is.True);
                Assert.That(along, Is.EqualTo(41f).Within(0.05f));
                Assert.That(beside, Is.EqualTo(outward).Within(0.05f));
            }

            Assert.That(PresetFit.Project(new List<float3>(), 1, float3.zero, out _, out _), Is.False);
        }

        [Test]
        public void OtherPiecesJoinAStationsCopyInItsFrameAndASavedOneClaimsNothing()
        {
            Blueprint station = StationCopy.Of(Drawn(), new StationCopy.PartAt[0], 1, new PresetPose(250f, 30f, 90f, false));
            var pieces = new Blueprint();
            pieces.Props.Add(new Blueprint.Prop { AssetId = "core.trees/oak", X = 1f, Z = 2f, Size = 1f });
            pieces.Roads.Add(new Blueprint.Road { Points = new[] { 0f, 1f, 0f, 1f, 1f, 1f, 2f, 1f, 2f, 3f, 1f, 3f }, Preset = "street" });
            pieces.Packages["core.trees"] = string.Empty;
            StationCopy.Add(station, pieces, 60f, -5f);
            Assert.That((station.Props[0].X, station.Props[0].Z), Is.EqualTo((61f, -3f)));
            Assert.That(station.Roads[0].Points, Is.EqualTo(new[] { 60f, 1f, -5f, 61f, 1f, -4f, 62f, 1f, -3f, 63f, 1f, -2f }), "moved over the ground, not up");
            Assert.That(pieces.Roads[0].Points[0], Is.EqualTo(0f), "the pieces given are left alone");
            Assert.That(station.Width, Is.EqualTo(68.7f).Within(0.01f), "from the back of the left platform to the road's end");
            Assert.That(station.Depth, Is.EqualTo(100f).Within(0.01f));
            Assert.That(station.Packages.ContainsKey("core.trees"), Is.True);

            Blueprint shipped = Read(Small);
            shipped.FormerIds.Add("core.stations/presets/halt");
            shipped.Landmark = new LandmarkInfo { RealName = "Halt" };
            Blueprint own = StationCopy.Renamed(shipped, "Mine");
            Assert.That(own.Name, Is.EqualTo("Mine"));
            Assert.That((own.Platforms.Count, own.Parts.Count, own.Transport.Count), Is.EqualTo((shipped.Platforms.Count, shipped.Parts.Count, shipped.Transport.Count)));
            Assert.That(own.Preset.Replaces, Is.Empty, "old stations still convert to the shipped one");
            Assert.That(own.Landmark, Is.Null);
            Assert.That(own.FormerIds, Is.Empty);
        }

        [Test]
        public void APlatformOfWidthNoughtTakesTheRegionsPreferredWidth()
        {
            Limit limit = PlatformRules.Current.WidthLimit(PlatformKind.Heavy, island: false, 120f);
            float w = PresetFit.Width(0f, PlatformKind.Heavy, 120f);
            Assert.That(w, Is.GreaterThanOrEqualTo(limit.Preferred));
            Assert.That(w, Is.GreaterThanOrEqualTo(limit.Hard));
            Assert.That(PresetFit.Width(5.5f, PlatformKind.Heavy, 120f), Is.EqualTo(5.5f));
            Assert.That(PresetFit.Width(0f, PlatformKind.HighSpeed, 300f), Is.GreaterThanOrEqualTo(PresetFit.Width(0f, PlatformKind.HighSpeed, 100f)), "wider beside faster track");
        }

        // ---- the price ----

        [Test]
        public void APartIsPricedAsTheStationToolPricesIt()
        {
            var costs = StationPartCosts.Default();
            var factors = new PriceFactors();
            long stairs = PresetPricing.PartCents(StationPartKind.Stairs, 0f, 0f, 4.5f, factors, costs);
            Assert.That(stairs, Is.EqualTo(StationPricing.PartCents(StationPartKeys.Stairs, new PartMeasure(rise: 4.5f), 0, factors, costs)).Within(1));
            long canopy = PresetPricing.PartCents(StationPartKind.Canopy, 40f, 3f, 0f, factors, costs);
            Assert.That(canopy, Is.EqualTo(StationPricing.PartCents(StationPartKeys.Canopy, new PartMeasure(area: 120f), 0, factors, costs)));
            long bench = PresetPricing.PartCents(StationPartKind.Bench, 0f, 0f, 0f, factors, costs);
            Assert.That(bench, Is.EqualTo(costs.Part(StationPartKeys.Bench).PriceCents(PartMeasure.One, factors)), "a fixed price, whatever its size");
            long hall = PresetPricing.PartCents(StationPartKind.UnitConcourseHall, 22f, 60f, 0f, factors, costs);
            Assert.That(hall, Is.EqualTo(StationPricing.PartCents(StationPartKeys.Concourse, new PartMeasure(length: 22f, area: 1320f), 0, factors, costs)), "a unit by its footprint");
            Assert.That(PresetPricing.PartCents(StationPartKind.UnitFacade, 13f, 18.8f, 0f, factors, costs), Is.GreaterThan(0));
        }

        [Test]
        public void TwoUndergroundPlatformsShareOneBoxAndOneSetOfSystems()
        {
            var costs = StationPartCosts.Default();
            var factors = new PriceFactors();
            const PlatformKind metro = PlatformKind.Metro;
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Metro, 2, Electrification.None, RailRules.Current, 1435));
            section.SpeedLimit = 60f / 3.6f;
            PlatformTrack track = PlatformTrack.Of(Bezier3.Line(float3.zero, new float3(400f, 0f, 0f)), section);
            PlatformPlan right = PlatformPlan.Check(track, 100f, 220f, 1, 4f, default, PlatformRules.Default()), left = PlatformPlan.Check(track, 100f, 220f, -1, 4f, default, PlatformRules.Default());
            float length = right.Length;
            long Price(StationLevel level, float depth, long secondGroup, out PlatformOffer a, out PlatformOffer b)
            {
                var site = new PlatformSite { Level = level, ShallowestRailDepth = depth, DeepestRailDepth = depth };
                a = PlatformOffers.For(right, site, factors, costs, PlatformRules.Default());
                b = PlatformOffers.For(left, site, factors, costs, PlatformRules.Default());
                PresetPricing.ShareStructures(new[] { (1L, right, a), (secondGroup, left, b) }, factors, costs, PlatformRules.Default());
                return a.StructureCents + b.StructureCents;
            }

            long both = Price(StationLevel.Underground, 18f, 1L, out PlatformOffer first, out PlatformOffer second);
            Assert.That(both, Is.EqualTo(StationPricing.StructureCents(metro, StationLevel.Underground, length, 8f, factors, costs, PlatformRules.Default())), "one box of the kind's box_depth and box_extra_width (#1390)");
            Assert.That(both, Is.EqualTo(StationBox.For(metro, length, 8f, PlatformRules.Default()).DigCents(factors, costs) + StationPricing.StationSystemsCents(length, factors, costs)));
            Assert.That(first.StructureCents, Is.EqualTo(second.StructureCents).Within(1L), "each platform bears its half");
            Assert.That(first.VolumeM3 + second.VolumeM3, Is.EqualTo(StationBox.For(metro, length, 8f, PlatformRules.Default()).VolumeM3).Within(1f));
            long apart = Price(StationLevel.Underground, 18f, 2L, out _, out _);
            Assert.That(apart, Is.GreaterThan(both), "beside two stretches of track: two boxes");
            Assert.That(Price(StationLevel.Surface, 0f, 1L, out _, out _), Is.EqualTo(0));

            long mined = Price(StationLevel.Underground, 40f, 1L, out PlatformOffer cavern, out _);
            Assert.That(cavern.Carrier, Is.EqualTo(PlatformCarrier.Cavern), "#1537: too deep for a box");
            Assert.That(mined, Is.GreaterThan(both), "a mined cavern costs more a m³");
            long widened = Price(StationLevel.Elevated, 0f, 1L, out PlatformOffer deck, out _);
            Assert.That(widened, Is.EqualTo(2 * deck.StructureCents), "a viaduct is widened for each platform on its own side");
        }

        // ---- the shipped presets ----

        static string Presets()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", StationPresetIds.Package, "presets");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("core.stations was not found");
            return null;
        }

        [Test]
        public void TheFiveRebuiltTypesShipAsPresetsOfPartsWithNoThroat()
        {
            string folder = Presets();
            var old = new[] { "rail.station", "rail.station.main", "rail.station.highspeed", "rail.station.underground", "tube.station" };
            foreach (string type in old)
            {
                string key = StationPresetIds.ForFacilityType(type);
                Assert.That(key, Is.Not.Null, type);
                string file = Path.Combine(folder, key.Substring(key.LastIndexOf('/') + 1) + Blueprint.Extension);
                var problems = new List<string>();
                Blueprint b = Blueprint.Parse(File.ReadAllText(file), problems);
                Assert.That(problems, Is.Empty, file);
                Assert.That(b, Is.Not.Null, file);
                Assert.That(b.Preset, Is.Not.Null, $"{type}: a preset");
                Assert.That(b.Preset.Replaces, Has.Member(type));
                Assert.That(b.Preset.Tracks, Is.EqualTo(PresetTracks.Fit), $"{type}: fitted onto track already laid");
                Assert.That(b.Exempt, Is.False, $"{type}: takes the region's rules (X1)");
                Assert.That(b.Roads, Is.Empty, $"{type}: brings no track");
                Assert.That(b.Platforms, Is.Not.Empty, type);
                foreach (Blueprint.Platform p in b.Platforms)
                {
                    Assert.That(p.Width, Is.EqualTo(0f), $"{type}: the region's width");
                    Assert.That(p.HeightMm, Is.EqualTo(0), $"{type}: the kind's height");
                }

                bool building = type != "rail.station.underground";
                int units = 0;
                foreach (Blueprint.Part part in b.Parts)
                {
                    Assert.That(StationPricing.IsThroatItem(StationPartKinds.Key(part.Kind)), Is.False, $"{type}: no throat (X4)");
                    if (!StationPartKinds.IsUnit(part.Kind)) continue;
                    units++;
                    Assert.That(part.Asset, Does.StartWith("core.europe-transit/"), type);
                }

                Assert.That(units, Is.EqualTo(building ? 1 : 0), $"{type}: a unit only where the old station had a building");
            }

            Blueprint tube = Blueprint.Parse(File.ReadAllText(Path.Combine(folder, "tube.json")), new List<string>());
            Assert.That(tube.Parts.FindAll(p => p.Kind == StationPartKind.Airlock).Count, Is.EqualTo(4), "four airlocks, as today's");
            Assert.That(tube.Parts.FindAll(p => p.Kind == StationPartKind.VacuumPlant).Count, Is.EqualTo(1), "the vacuum plant, as today's (Tiago 22 Dec 2026)");
            Blueprint underground = Blueprint.Parse(File.ReadAllText(Path.Combine(folder, "underground.json")), new List<string>());
            Assert.That(underground.Parts.FindAll(p => p.Kind == StationPartKind.StreetEntranceStairs).Count, Is.GreaterThanOrEqualTo(2), "two ways out (B3)");
        }

        /// <summary>A preset's routes to the street as <c>StationPartPlacer.Routes</c> builds them once placed: a part standing on a platform opens onto it only when it is a way off it; links join the rest.</summary>
        static StationRoutes RoutesOf(Blueprint b, StationLevel level)
        {
            var routes = new StationRoutes();
            var platforms = new List<int>();
            foreach (Blueprint.Platform _ in b.Platforms) platforms.Add(routes.AddPlatform(level));
            var parts = new List<int>();
            foreach (Blueprint.Part part in b.Parts) parts.Add(routes.AddPart(part.Kind, part.Level));
            for (int i = 0; i < b.Parts.Count; i++)
            {
                Blueprint.Part part = b.Parts[i];
                bool walksFrom = StationPartChecks.IsVertical(part.Kind) || StationPartChecks.IsCrossing(part.Kind) || part.Kind == StationPartKind.EndRamp;
                if (part.Platform >= 0 && walksFrom) routes.Link(parts[i], platforms[part.Platform]);
                foreach (int p in part.LinkPlatforms) routes.Link(parts[i], platforms[p]);
                foreach (int q in part.LinkParts) routes.Link(parts[i], parts[q]);
            }

            return routes;
        }

        [Test]
        public void ConvertedStationsOpen()
        {
            // #1396 after #1390: a converted old station must open (B3: a way to the street and two separate ways out underground).
            string folder = Presets();
            Blueprint underground = Blueprint.Parse(File.ReadAllText(Path.Combine(folder, "underground.json")), new List<string>());
            StationRoutes routes = RoutesOf(underground, StationLevel.Underground);
            Assert.That(routes.Opening().IsOk, Is.True, routes.Opening().Reason);
            foreach (int p in routes.Platforms()) Assert.That(routes.WaysOut(p, escape: true), Is.EqualTo(2), "two ways out, lifts not counted");
            Blueprint tube = Blueprint.Parse(File.ReadAllText(Path.Combine(folder, "tube.json")), new List<string>());
            Assert.That(RoutesOf(tube, StationLevel.Surface).Opening().IsOk, Is.True, "the tube station stands on the surface, as the old one");
        }

        [Test]
        public void TheTubeStationOpensUndergroundTooWithWaysDownFromItsHall()
        {
            // #1513: the same preset on tunnelled tube track: two escalators and a lift between its hall and its platform.
            Blueprint tube = Blueprint.Parse(File.ReadAllText(Path.Combine(Presets(), "tube.json")), new List<string>());
            var parts = new List<PresetHallWays.Part>();
            foreach (Blueprint.Part p in tube.Parts)
            {
                parts.Add(new PresetHallWays.Part { Kind = p.Kind, Level = p.Level, Platform = p.Platform, LinkPlatforms = new List<int>(p.LinkPlatforms), LinkParts = new List<int>(p.LinkParts) });
            }

            Assert.That(PresetHallWays.For(parts, _ => StationLevel.Surface, 1), Is.Empty, "nothing changes on the surface");
            Assert.That(parts[0].LinkPlatforms, Has.Member(0), "where the hall opens onto the platform");

            List<PresetHallWays.Way> ways = PresetHallWays.For(parts, _ => StationLevel.Underground, 1);
            Assert.That(ways.FindAll(w => w.Kind == StationPartKind.Escalator).Count, Is.EqualTo(2));
            Assert.That(ways.FindAll(w => w.Kind == StationPartKind.Lift).Count, Is.EqualTo(1));

            var routes = new StationRoutes();
            int platform = routes.AddPlatform(StationLevel.Underground);
            var nodes = new List<int>();
            foreach (PresetHallWays.Part p in parts) nodes.Add(routes.AddPart(p.Kind, p.Level));
            for (int i = 0; i < parts.Count; i++)
            {
                foreach (int _ in parts[i].LinkPlatforms) routes.Link(nodes[i], platform);
                foreach (int q in parts[i].LinkParts) routes.Link(nodes[i], nodes[q]);
            }

            Assert.That(routes.HasWayOut(platform), Is.False, "the hall no longer opens straight onto a platform deep under it");
            foreach (PresetHallWays.Way w in ways)
            {
                int node = routes.AddPart(w.Kind);
                routes.Link(node, platform);
                routes.Link(node, nodes[w.Hall]);
            }

            Assert.That(routes.Opening().IsOk, Is.True, routes.Opening().Reason);
            Assert.That(routes.WaysOut(platform, escape: true), Is.EqualTo(2), "two separate ways out, the lift not counted (B3)");
            Assert.That(routes.HasWayOut(platform, stepFree: true), Is.True, "and a step-free one (B2)");
        }

        /// <summary>
        /// #1708: off the ground the three presets with a station building bring their own ways: every platform is reached from
        /// the street, step-free too, by the station's routes and by its walk graph, and in a tunnel by two separate ways out.
        /// </summary>
        [TestCase("ordinary", StationLevel.Underground)]
        [TestCase("ordinary", StationLevel.Elevated)]
        [TestCase("main", StationLevel.Underground)]
        [TestCase("main", StationLevel.Elevated)]
        [TestCase("high-speed", StationLevel.Underground)]
        [TestCase("high-speed", StationLevel.Elevated)]
        public void OffTheGroundEveryPlatformOfAPresetIsReached(string preset, StationLevel level)
        {
            Blueprint b = Blueprint.Parse(File.ReadAllText(Path.Combine(Presets(), preset + ".json")), new List<string>());
            var parts = new List<PresetHallWays.Part>();
            foreach (Blueprint.Part p in b.Parts)
            {
                parts.Add(new PresetHallWays.Part
                {
                    Kind = p.Kind, Level = p.Level, Platform = p.Platform, Relative = p.Relative,
                    LinkPlatforms = new List<int>(p.LinkPlatforms), LinkParts = new List<int>(p.LinkParts),
                });
            }

            Assert.That(PresetHallWays.For(parts, _ => StationLevel.Surface, b.Platforms.Count), Is.Empty, "nothing is added on the ground");
            for (int i = 0; i < parts.Count; i++)
            {
                Assert.That(parts[i].Kind, Is.EqualTo(b.Parts[i].Kind));
                Assert.That(parts[i].Level, Is.EqualTo(b.Parts[i].Level));
                Assert.That(parts[i].LinkPlatforms, Is.EqualTo(b.Parts[i].LinkPlatforms), "nor changed");
                Assert.That(parts[i].LinkParts, Is.EqualTo(b.Parts[i].LinkParts));
            }

            foreach (PresetHallWays.Way w in PresetHallWays.For(parts, _ => level, b.Platforms.Count))
            {
                parts.Add(new PresetHallWays.Part { Kind = w.Kind, Platform = w.Platform, Relative = true, LinkPlatforms = new List<int> { w.Platform }, LinkParts = new List<int> { w.Hall } });
            }

            // As StationPartPlacer.Routes and StationWalks build them once placed.
            var routes = new StationRoutes();
            var platforms = new List<int>();
            var walkPlatforms = new List<WalkPlatform>();
            foreach (Blueprint.Platform _ in b.Platforms)
            {
                platforms.Add(routes.AddPlatform(level));
                walkPlatforms.Add(new WalkPlatform { Kind = PlatformKind.Heavy, HeightMm = 760 });
            }

            var nodes = new List<int>();
            var walkParts = new List<WalkPart>();
            foreach (PresetHallWays.Part p in parts) nodes.Add(routes.AddPart(p.Kind, p.Level));
            for (int i = 0; i < parts.Count; i++)
            {
                PresetHallWays.Part part = parts[i];
                var onto = part.LinkPlatforms.FindAll(_ => StationPartChecks.OpensOnto(part.Kind, level));
                if (part.Platform >= 0 && (StationPartChecks.IsVertical(part.Kind) || StationPartChecks.IsCrossing(part.Kind)) && !onto.Contains(part.Platform)) onto.Insert(0, part.Platform);
                foreach (int p in onto) routes.Link(nodes[i], platforms[p]);
                foreach (int q in part.LinkParts) routes.Link(nodes[i], nodes[q]);
                walkParts.Add(new WalkPart { Kind = part.Kind, Level = part.Level, Rise = 15f, Platforms = onto.ToArray(), Parts = part.LinkParts.ToArray() });
                Assert.That(part.Kind == StationPartKind.Underpass || part.Kind == StationPartKind.Footbridge, Is.False, "those join platforms on the ground only");
            }

            Assert.That(routes.Opening().IsOk, Is.True, routes.Opening().Reason);
            StationWalk walk = StationWalk.Build(walkPlatforms, walkParts, PlatformRules.Default());
            Assert.That(walk.Entrances.Count, Is.EqualTo(1), "the building alone");
            for (int p = 0; p < platforms.Count; p++)
            {
                Assert.That(routes.HasWayOut(platforms[p], stepFree: true), Is.True, "routes, platform " + p);
                Assert.That(walk.StepFreeRoute(p), Is.True, "walk, platform " + p);
                if (level == StationLevel.Underground) Assert.That(routes.WaysOut(platforms[p], escape: true), Is.EqualTo(2), "two ways out (B3), platform " + p);
            }
        }

        /// <summary>#1708: the ways stand with one end at the platform and the other in the building, and are out of reach only where they are too long for both.</summary>
        [Test]
        public void TheWaysToAPresetsBuildingReachItOrSayTheyCannot()
        {
            const float at = 80f, wide = 18.8f, platform = 160f; // the ordinary station
            foreach (bool tunnel in new[] { true, false })
            foreach (int toward in new[] { 1, -1 })
            foreach (float length in new[] { 20f, 50f, 70f })
            {
                Assert.That(PresetHallWays.AtBuilding(toward, tunnel, length, at, wide, platform, out float along, out float behind), Is.True);
                float foot = along - toward * length * 0.5f, end = along + toward * length * 0.5f;
                Assert.That(foot, Is.InRange(-0.01f, platform + 0.01f), "its foot is at the platform");
                Assert.That(end, Is.InRange(at - wide * 0.5f - 0.01f, at + wide * 0.5f + 0.01f), "and its other end in the building");
                Assert.That(behind, Is.GreaterThan(0.8f), "behind the platform, not on it");
            }

            Assert.That(PresetHallWays.AtBuilding(1, true, 100f, at, wide, platform, out _, out _), Is.False, "far too deep");
            Assert.That(PresetHallWays.AtBuilding(-1, false, 85f, at, wide, platform, out _, out _), Is.False, "far too high");
            Assert.That(PresetHallWays.AtBuilding(0, true, 7.8f, at, wide, platform, out float lift, out _), Is.True, "a lift goes straight up");
            Assert.That(lift, Is.EqualTo(at));

            // To a crossing 12 m wide at 104 m: a 20 m stair from each side ends at its edges, the lift at its middle.
            Assert.That(PresetHallWays.AtCrossing(1, 20f, 104f, 12f, 240f), Is.EqualTo(88f));
            Assert.That(PresetHallWays.AtCrossing(-1, 20f, 104f, 12f, 240f), Is.EqualTo(120f));
            Assert.That(PresetHallWays.AtCrossing(0, 7.8f, 104f, 12f, 240f), Is.EqualTo(104f));

            // Along the platform: a line to the north with its platform on the right (outward is east), leading north.
            Assert.That(PresetHallWays.YawAlong(1, 1), Is.EqualTo(-90f));
            Assert.That(PresetHallWays.YawAlong(1, -1), Is.EqualTo(90f));
            Assert.That(PresetHallWays.YawAlong(-1, 1), Is.EqualTo(90f));
        }

        [Test]
        public void AHallDeepDownIsNoWayToTheStreet()
        {
            Assert.That(StationPartChecks.ReachesStreet(StationPartKind.UnitConcourseHall, 0), Is.True);
            Assert.That(StationPartChecks.ReachesStreet(StationPartKind.UnitConcourseHall, -1), Is.False);
            Assert.That(StationPartChecks.ReachesStreet(StationPartKind.Concourse, 0), Is.False);
        }

        /// <summary>#1605: the station building of the ordinary, main and high-speed presets (a facade unit) is their way in from the street.</summary>
        [TestCase("ordinary")]
        [TestCase("main")]
        [TestCase("high-speed")]
        public void AStationBuildingLetsPeopleInFromTheStreet(string preset)
        {
            Blueprint b = Blueprint.Parse(File.ReadAllText(Path.Combine(Presets(), preset + ".json")), new List<string>());
            StationRoutes routes = RoutesOf(b, StationLevel.Surface);
            foreach (int p in routes.Platforms()) Assert.That(routes.HasWayOut(p, stepFree: true), Is.True, "routes, platform " + p);

            var platforms = new List<WalkPlatform>();
            foreach (Blueprint.Platform _ in b.Platforms) platforms.Add(new WalkPlatform { Kind = PlatformKind.Heavy, HeightMm = 760 });
            var parts = new List<WalkPart>();
            foreach (Blueprint.Part part in b.Parts)
            {
                parts.Add(new WalkPart { Kind = part.Kind, Level = part.Level, Rise = part.Rise, Platforms = new List<int>(part.LinkPlatforms).ToArray(), Parts = new List<int>(part.LinkParts).ToArray() });
            }

            StationWalk walk = StationWalk.Build(platforms, parts, PlatformRules.Default());
            Assert.That(walk.Entrances.Count, Is.EqualTo(1), "the building alone");
            for (int p = 0; p < walk.PlatformCount; p++) Assert.That(walk.StepFreeRoute(p), Is.True, "walk, platform " + p);
        }

        /// <summary>#1605: a building below or above the street is no way in, and none opens straight onto a platform in a tunnel or on a viaduct.</summary>
        [Test]
        public void AStationBuildingOffTheStreetIsNoWayIn()
        {
            Assert.That(StationPartChecks.ReachesStreet(StationPartKind.UnitFacade, 0), Is.True);
            Assert.That(StationPartChecks.ReachesStreet(StationPartKind.UnitFacade, 1), Is.False);
            var raised = new[] { new WalkPart { Kind = StationPartKind.UnitFacade, Level = 1, Platforms = new[] { 0 } } };
            Assert.That(StationWalk.Build(new[] { new WalkPlatform { Kind = PlatformKind.Heavy, HeightMm = 760 } }, raised, PlatformRules.Default()).Reachable(0), Is.False);

            Assert.That(StationPartChecks.OpensOnto(StationPartKind.UnitFacade, StationLevel.Surface), Is.True);
            Assert.That(StationPartChecks.OpensOnto(StationPartKind.UnitFacade, StationLevel.Underground), Is.False);
            Assert.That(StationPartChecks.OpensOnto(StationPartKind.UnitFacade, StationLevel.Elevated), Is.False);
            Assert.That(StationPartChecks.OpensOnto(StationPartKind.Lift, StationLevel.Underground), Is.True);
        }

        [Test]
        public void AnythingButTheFiveConvertsToNoPreset()
        {
            Assert.That(StationPresetIds.ForFacilityType("rail.depot"), Is.Null);
            Assert.That(StationPresetIds.ForFacilityType("bus.stop"), Is.Null);
            Assert.That(StationPresetIds.Rebuilt.Length, Is.EqualTo(5));
        }
    }
}
