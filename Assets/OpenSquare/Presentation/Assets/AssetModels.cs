using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Logging;
using GLTFast.Materials;
using GLTFast.Schema;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using Unity.Mathematics;
using UnityEngine;
using Camera = UnityEngine.Camera;
using Material = UnityEngine.Material;
using Mesh = UnityEngine.Mesh;

namespace OpenSquare.Presentation.Assets
{
    /// <summary>A package model ready to draw: its meshes with their materials and placement inside the model, in metres.</summary>
    public sealed class AssetModel
    {
        public readonly struct Part
        {
            public readonly Mesh Mesh;
            public readonly int SubMesh;
            public readonly Material Material;

            /// <summary>Model space to the part, units already converted to metres.</summary>
            public readonly Matrix4x4 Local;

            /// <summary>How the part moves (from its glTF node's name), and by how much: a wheel's radius in metres, a door leaf's slide in its own units, a load part's share of a full load (#939).</summary>
            public readonly PartMotion Motion;
            public readonly float Amount;

            /// <summary>A part declared in the asset's [animation] parts: its name there and what drives it (<see cref="AnimatedParts"/>); Unknown for any other part.</summary>
            public readonly string Node;
            public readonly AnimationDriver Driver;

            /// <summary>
            /// The declared part this one is nested in (a crane's jib inside its
            /// slew), null for none, and that part's node frame in the model
            /// (model space to the outer node, in metres), for a part that moves
            /// with it (<see cref="CraneParts"/>).
            /// </summary>
            public readonly string OuterNode;
            public readonly Matrix4x4 OuterPivot;

            /// <summary>A pantograph's arm or head (#919): its pantograph's hinges in the model, as modelled (<see cref="ModelMotion.FoldPantograph"/>).</summary>
            public readonly PantographRig Rig;

            /// <summary>The body section an articulated vehicle's part is in, 0 at the front (#1330); for bellows the joint they bridge (-1 for no bellows) and how far from the section in front to the one behind the ring turns, 0 to 1.</summary>
            public readonly int Section, Bellows;
            public readonly float RingShare;

            /// <summary>The hinge nodes a hinged part is nested in, outermost first (a knuckle crane's outer boom in its inner boom, #943); null for none.</summary>
            public readonly HingeLink[] HingeParents;

            public Part(Mesh mesh, int subMesh, Material material, Matrix4x4 local, PartMotion motion = PartMotion.None, float amount = 0f,
                string node = null, AnimationDriver driver = AnimationDriver.Unknown, string outerNode = null, Matrix4x4 outerPivot = default,
                PantographRig rig = default, int section = 0, int bellows = -1, float ringShare = 0f, HingeLink[] hingeParents = null)
            {
                HingeParents = hingeParents;
                Section = section;
                Bellows = bellows;
                RingShare = ringShare;
                Rig = rig;
                Mesh = mesh;
                SubMesh = subMesh;
                Material = material;
                Local = local;
                Motion = motion;
                Amount = amount;
                Node = node;
                Driver = driver;
                OuterNode = outerNode;
                OuterPivot = outerPivot;
            }

            /// <summary>The same part in this body section, or in the bellows behind it.</summary>
            internal Part InSection(int section, int bellows, float ringShare) =>
                new Part(Mesh, SubMesh, Material, Local, Motion, Amount, Node, Driver, OuterNode, OuterPivot, Rig, section, bellows, ringShare, HingeParents);
        }

        public CatalogAsset Asset { get; }

        /// <summary>Whether any part moves (wheels, doors), so a pose changes how it is drawn.</summary>
        public bool HasMovingParts { get; internal set; }

        /// <summary>Whether any part is a load (<c>load-*</c>, #939): a wagon, or a passenger train's vehicle carrier (#1196, <see cref="Core.Transit.CarrierLoads"/>).</summary>
        public bool HasLoadParts { get; internal set; }

        /// <summary>Whether any part shows a lorry being loaded or unloaded (<see cref="Core.Transport.LorryLoads.ShowsWork"/>, #1365).</summary>
        public bool ShowsWork { get; internal set; }

        /// <summary>The places of the first and the last wheel parts along the model, metres (#1331); both 0 for a model without wheels.</summary>
        public float FrontWheelZ { get; internal set; }
        public float BackWheelZ { get; internal set; }
        public IReadOnlyList<Part> Parts => m_Parts;
        internal readonly List<Part> m_Parts = new List<Part>();
        internal GltfImport Import;

        public AssetModel(CatalogAsset asset) => Asset = asset;
    }

    /// <summary>A hinge node a hinged part is nested in (#943): its frame in the model (model space to the node, in metres) and the degrees it turns about X when the doors are fully open.</summary>
    public readonly struct HingeLink
    {
        public readonly Matrix4x4 Pivot;
        public readonly float Degrees;

        public HingeLink(Matrix4x4 pivot, float degrees)
        {
            Pivot = pivot;
            Degrees = degrees;
        }
    }

    /// <summary>
    /// The state of a model's moving parts for one instance: how far it has
    /// travelled (its wheels turn and a person's legs swing by it), how open
    /// its doors are, 0 to 1, and how fully a person's limbs swing, 0
    /// (standing) to 1 (<see cref="ModelMotion.Gait"/>). The default is wheels
    /// at rest, doors shut and people standing still.
    /// </summary>
    public readonly struct ModelPose
    {
        public readonly double Travelled;
        public readonly float DoorsOpen;
        public readonly float Gait;

        /// <summary>Seconds of the movement clock (swings, roundabouts and sails turn with it) and how open the place is, 0 to 1 (gates; swings rest while it is shut).</summary>
        public readonly double Seconds;
        public readonly float PlaceOpen;

        /// <summary>
        /// Which side's doors open: +1 the vehicle's right, -1 its left, 0 both
        /// (<see cref="ModelMotion.SideOf"/>): the platform or kerb side, for
        /// trains and trams with doors on both sides.
        /// </summary>
        public readonly sbyte DoorSide;

        /// <summary>The values that drive the parts an asset declares in [animation] (wind, use, time of day, opening hours, season; <see cref="AnimatedParts"/>).</summary>
        public readonly AnimationInputs Drivers;

        /// <summary>
        /// How far up the vehicle's pantographs are, 0 folded to 1 raised (#919):
        /// a single one (<c>pantograph</c>), and of two the one at its +Z end and
        /// at its -Z end. Under wires the trailing one of two rises
        /// (<see cref="ModelMotion.PantographRaised"/>), each eased over
        /// <see cref="ModelMotion.PantographSeconds"/> by the view
        /// (<see cref="TrainPantographs"/>). By default all folded.
        /// </summary>
        public readonly float PantographUp, PantographUpPlusZ, PantographUpMinusZ;

        /// <summary>
        /// How far a tilting train's body leans, degrees, positive to its own left
        /// (#932, <see cref="BodyTilt"/>), about an axis along the vehicle
        /// <see cref="LeanPivotMetres"/> above its base; its running gear and
        /// pantographs stay upright (<see cref="ModelMotion.LeansWithBody"/>). 0 upright.
        /// </summary>
        public readonly float LeanDegrees, LeanPivotMetres;

        /// <summary>
        /// What the lamps at the vehicle's +Z and -Z ends show (#932): headlights at the
        /// end that leads the train, tail lights at its back (<see cref="ModelMotion.CarLamps"/>);
        /// a lamp part not lit is not drawn. By default all off.
        /// </summary>
        public readonly LampEnd LampsPlusZ, LampsMinusZ;

        /// <summary>
        /// How far out the cab mirrors at the vehicle's +Z and -Z ends are, 0 folded
        /// to 1 out (#941): out on the cab that leads the train, eased over
        /// <see cref="ModelMotion.MirrorSeconds"/> by the view (<see cref="TrainMirrors"/>).
        /// By default folded.
        /// </summary>
        public readonly float MirrorOutPlusZ, MirrorOutMinusZ;

        /// <summary>
        /// How full the vehicle is, 0 empty to 1 full (#939), when <see cref="LoadKnown"/>:
        /// its <c>load-*</c> parts show only from their share up (<see cref="ModelMotion.LoadShown"/>).
        /// By default not known, and every load part is drawn, as modelled (full).
        /// </summary>
        public readonly float Load;
        public readonly bool LoadKnown;

        public ModelPose(double travelled, float doorsOpen, float gait = 0f, double seconds = 0, float placeOpen = 0f, sbyte doorSide = 0)
            : this(travelled, doorsOpen, gait, seconds, placeOpen, doorSide, default)
        {
        }

        ModelPose(double travelled, float doorsOpen, float gait, double seconds, float placeOpen, sbyte doorSide, in AnimationInputs drivers,
            float pantographUp = 0f, float pantographUpPlusZ = 0f, float pantographUpMinusZ = 0f, float leanDegrees = 0f, float leanPivotMetres = 0f,
            LampEnd lampsPlusZ = LampEnd.Off, LampEnd lampsMinusZ = LampEnd.Off, float mirrorOutPlusZ = 0f, float mirrorOutMinusZ = 0f, float load = 1f, bool loadKnown = false)
        {
            MirrorOutPlusZ = mirrorOutPlusZ;
            MirrorOutMinusZ = mirrorOutMinusZ;
            Load = load;
            LoadKnown = loadKnown;
            LampsPlusZ = lampsPlusZ;
            LampsMinusZ = lampsMinusZ;
            LeanDegrees = leanDegrees;
            LeanPivotMetres = leanPivotMetres;
            Travelled = travelled;
            DoorsOpen = doorsOpen;
            Gait = gait;
            Seconds = seconds;
            PlaceOpen = placeOpen;
            DoorSide = doorSide;
            Drivers = drivers;
            PantographUp = pantographUp;
            PantographUpPlusZ = pantographUpPlusZ;
            PantographUpMinusZ = pantographUpMinusZ;
        }

        /// <summary>The same pose seen from a vehicle turned round (a train's far end car): its doors' left and right swap, and so do its pantographs' ends.</summary>
        public ModelPose TurnedRound() => new ModelPose(Travelled, DoorsOpen, Gait, Seconds, PlaceOpen, (sbyte)-DoorSide, Drivers, PantographUp, PantographUpMinusZ, PantographUpPlusZ, -LeanDegrees, LeanPivotMetres,
            LampsMinusZ, LampsPlusZ, MirrorOutMinusZ, MirrorOutPlusZ, Load, LoadKnown);

        /// <summary>The same pose with the values that drive declared parts: a building's own use, the wind.</summary>
        public ModelPose WithDrivers(in AnimationInputs drivers) => new ModelPose(Travelled, DoorsOpen, Gait, Seconds, PlaceOpen, DoorSide, drivers, PantographUp, PantographUpPlusZ, PantographUpMinusZ, LeanDegrees, LeanPivotMetres,
            LampsPlusZ, LampsMinusZ, MirrorOutPlusZ, MirrorOutMinusZ, Load, LoadKnown);

        /// <summary>The same pose going forwards under overhead wires or not (#919): a single pantograph and the -Z one of two fully up, or all folded.</summary>
        public ModelPose WithWire(bool underWire) => underWire ? WithPantographs(1f, 0f, 1f) : WithPantographs(0f, 0f, 0f);

        /// <summary>The same pose with the pantographs this far up, 0 folded to 1 raised (#919; <see cref="TrainPantographs.Car"/>).</summary>
        public ModelPose WithPantographs(float single, float plusZ, float minusZ) =>
            new ModelPose(Travelled, DoorsOpen, Gait, Seconds, PlaceOpen, DoorSide, Drivers, single, plusZ, minusZ, LeanDegrees, LeanPivotMetres, LampsPlusZ, LampsMinusZ, MirrorOutPlusZ, MirrorOutMinusZ, Load, LoadKnown);

        /// <summary>The same pose with the body leaning <paramref name="degrees"/> to its own left about an axis <paramref name="pivotMetres"/> up (#932).</summary>
        public ModelPose WithLean(float degrees, float pivotMetres) =>
            new ModelPose(Travelled, DoorsOpen, Gait, Seconds, PlaceOpen, DoorSide, Drivers, PantographUp, PantographUpPlusZ, PantographUpMinusZ, degrees, pivotMetres, LampsPlusZ, LampsMinusZ, MirrorOutPlusZ, MirrorOutMinusZ, Load, LoadKnown);

        /// <summary>The same pose with these lamps at its +Z and -Z ends (#932: <see cref="ModelMotion.CarLamps"/>).</summary>
        public ModelPose WithLamps(LampEnd plusZ, LampEnd minusZ) =>
            new ModelPose(Travelled, DoorsOpen, Gait, Seconds, PlaceOpen, DoorSide, Drivers, PantographUp, PantographUpPlusZ, PantographUpMinusZ, LeanDegrees, LeanPivotMetres, plusZ, minusZ, MirrorOutPlusZ, MirrorOutMinusZ, Load, LoadKnown);

        /// <summary>The same pose with the cab mirrors at its +Z and -Z ends this far out, 0 folded to 1 out (#941: <see cref="TrainMirrors.Car"/>).</summary>
        public ModelPose WithMirrors(float plusZ, float minusZ) =>
            new ModelPose(Travelled, DoorsOpen, Gait, Seconds, PlaceOpen, DoorSide, Drivers, PantographUp, PantographUpPlusZ, PantographUpMinusZ, LeanDegrees, LeanPivotMetres, LampsPlusZ, LampsMinusZ, plusZ, minusZ, Load, LoadKnown);

        /// <summary>The same pose with its doors, hatches and crane <paramref name="open"/>, 0 shut to 1 open (#943, #944: a wagon worked at a yard, a lorry loading).</summary>
        public ModelPose WithDoors(float open) =>
            new ModelPose(Travelled, open < 0f ? 0f : open > 1f ? 1f : open, Gait, Seconds, PlaceOpen, DoorSide, Drivers, PantographUp, PantographUpPlusZ, PantographUpMinusZ, LeanDegrees, LeanPivotMetres, LampsPlusZ, LampsMinusZ, MirrorOutPlusZ, MirrorOutMinusZ, Load, LoadKnown);

        /// <summary>The same pose with the vehicle <paramref name="load"/> full, 0 to 1 (#939: <see cref="Core.Transit.WagonLoads"/>).</summary>
        public ModelPose WithLoad(float load) =>
            new ModelPose(Travelled, DoorsOpen, Gait, Seconds, PlaceOpen, DoorSide, Drivers, PantographUp, PantographUpPlusZ, PantographUpMinusZ, LeanDegrees, LeanPivotMetres, LampsPlusZ, LampsMinusZ, MirrorOutPlusZ, MirrorOutMinusZ,
                load < 0f ? 0f : load > 1f ? 1f : load, true);

        /// <summary>
        /// The pose of things standing in the city at this moment: parks open by day (<see cref="ModelMotion.PlaceOpen"/>),
        /// sails turning with the movement clock, declared parts driven by the calendar (<see cref="AnimationInputs.At"/>) and the wind (<see cref="OpenSquare.Core.Sky.WindField.Now"/>).
        /// </summary>
        public static ModelPose Standing(in SimClock clock)
        {
            double seconds = clock.Tick / (double)SimConstants.TicksPerSecond;
            return new ModelPose(0, 0f, 0f, seconds, ModelMotion.PlaceOpen(clock.CalendarMs), 0,
                AnimationInputs.At(clock.CalendarMs, seconds, OpenSquare.Core.Sky.WindField.Now(seconds).Strength));
        }
    }

    /// <summary>
    /// Draws package models (<see cref="AssetCatalog"/>) at true scale, for
    /// anything that shows an asset: grown buildings, placed props and trees,
    /// vehicles, car parks and depots. Ask for a model by its full id
    /// (<c>core.europe-starter/tree-plane</c>) or its key; the first request
    /// loads it from its package in the background (glTFast), and until then
    /// <see cref="Draw(string, Vector3, float)"/> returns false so the caller
    /// can draw a stand-in. Instances queued during a frame are drawn
    /// together, GPU-instanced, by <see cref="AssetModelRenderer"/>, in
    /// batches of one map chunk each (<see cref="ChunkSize"/>) so batches
    /// out of every camera's view are skipped and the rest are culled by
    /// tight bounds (#555). Views that draw many instances standing still
    /// keep them in a <see cref="ModelSet"/>, which works their matrices out
    /// once and poses only the moving parts each frame.
    /// Presentation only: nothing here touches the simulation.
    /// </summary>
    public static partial class AssetModels
    {
        enum State
        {
            Loading,
            Ready,
            Failed,
        }

        sealed class Slot
        {
            public State State;
            public AssetModel Model;
            public string Error;
        }

        const int Batch = 1023;

        static readonly Dictionary<uint, Slot> s_Slots = new Dictionary<uint, Slot>();
        /// <summary>This frame's instances, by what they draw and by the chunk of the map they stand in (<see cref="ChunkOf"/>, #555).</summary>
        static readonly Dictionary<(Mesh, int, Material, long), List<Matrix4x4>> s_Queue = new Dictionary<(Mesh, int, Material, long), List<Matrix4x4>>();
        static readonly Matrix4x4[] s_Buffer = new Matrix4x4[Batch];
        static int s_Generation = -1;
        static Transform s_Root;

        /// <summary>Changes whenever a model finishes loading (or fails) or the region looks change, so views can rebuild what they drew.</summary>
        public static int Version
        {
            get => s_Version + RegionLooks.Version;
            private set => s_Version = value - RegionLooks.Version;
        }

        static int s_Version;

        public static int LoadedCount { get; private set; }
        public static int LoadingCount { get; private set; }

        /// <summary>Models that could not be loaded, with the reason.</summary>
        public static IEnumerable<(string fullId, string error)> Failures()
        {
            foreach (Slot s in s_Slots.Values)
            {
                if (s.State == State.Failed) yield return (s.Model.Asset.FullId, s.Error);
            }
        }

        /// <summary>
        /// The model of an asset when it is loaded; starts loading it otherwise. Where the game's
        /// region has a look for the asset (#962, <see cref="RegionLooks"/>), the look's model; the
        /// asset's own when that cannot be loaded.
        /// </summary>
        public static bool TryGet(uint key, out AssetModel model)
        {
            model = null;
            CheckGeneration();
            key = Shown(key);
            if (!s_Slots.TryGetValue(key, out Slot slot))
            {
                CatalogAsset asset = AssetCatalog.Current.Find(key);
                if (asset == null) return false;
                slot = new Slot { State = State.Loading, Model = new AssetModel(asset) };
                s_Slots[key] = slot;
                LoadingCount++;
                _ = Load(slot, s_Generation);
            }

            if (slot.State != State.Ready) return false;
            model = slot.Model;
            return true;
        }

        /// <summary>The key of the model drawn for an asset (#962): its region's look, unless that could not be loaded; else its own.</summary>
        internal static uint Shown(uint key)
        {
            uint look = RegionLooks.Of(key);
            return look != key && s_Slots.TryGetValue(look, out Slot tried) && tried.State == State.Failed ? key : look;
        }

        /// <summary>Whether an asset's model is loaded and has load parts (<see cref="AssetModel.HasLoadParts"/>): a passenger train's vehicle carrier (#1196). Starts loading it otherwise.</summary>
        public static bool HasLoadParts(uint key) => TryGet(key, out AssetModel model) && model.HasLoadParts;

        /// <summary>Whether a lorry drawn as this model shows that it is worked (<see cref="AssetModel.ShowsWork"/>, #1365); true too while the model is not loaded, which starts loading it.</summary>
        public static bool ShowsWork(string fullId) => !TryGet(fullId, out AssetModel model) || model.ShowsWork;

        public static bool TryGet(string fullId, out AssetModel model)
        {
            model = null;
            CatalogAsset asset = AssetCatalog.Current.Find(fullId);
            return asset != null && TryGet(asset.Key, out model);
        }

        /// <summary>Starts loading a model now, so it is ready when first drawn.</summary>
        public static void Preload(uint key) => TryGet(key, out _);

        /// <summary>
        /// Queues one instance for this frame: the model's origin (the middle of
        /// its footprint, on the ground) at <paramref name="world"/>. False when
        /// the model is unknown or not loaded yet.
        /// </summary>
        public static bool Draw(uint key, in Matrix4x4 world) => Draw(key, world, default);

        /// <summary>
        /// Queues one instance with its moving parts posed: wheels turned by the
        /// distance travelled, door leaves slid open (<see cref="ModelMotion"/>).
        /// </summary>
        public static bool Draw(uint key, in Matrix4x4 world, in ModelPose pose) => Draw(key, world, pose, default);

        /// <summary>
        /// Queues a posed instance worn to <paramref name="wear"/> (issue #389,
        /// <see cref="Weathering"/>): grimy, boarded up, its windows dark when
        /// nobody is inside (<see cref="WeatheredMaterials"/>).
        /// </summary>
        public static bool Draw(uint key, in Matrix4x4 world, in ModelPose pose, WearLook wear) => Draw(key, world, pose, wear, FireMark.None);

        /// <summary>
        /// Queues a posed instance worn to <paramref name="wear"/> and marked by
        /// <paramref name="fire"/> (issue #391, <see cref="DamageMarks"/>):
        /// scorched, or a charred shell (<see cref="WeatheredMaterials"/>).
        /// </summary>
        public static bool Draw(uint key, in Matrix4x4 world, in ModelPose pose, WearLook wear, FireMark fire)
        {
            // A tree with seasonal looks shows the one for the time of year (#387).
            key = SeasonalModels.Pick(key, world);
            if (!TryGet(key, out AssetModel model)) return false;
            QueueParts(model, world, pose, wear, fire, posedOnly: false);
            QueueLights(model, world, wear, s_Lamps, s_Beacons);
            QueueLiving(model, world, pose);
            AssetModelRenderer.EnsureExists();
            return true;
        }

        /// <summary>
        /// Whether a part moves with the pose (wheels, doors, limbs, declared
        /// parts, swaying trees), so it is posed each frame; every other part
        /// stands still in its model and a <see cref="ModelSet"/> keeps its
        /// matrix (#555).
        /// </summary>
        internal static bool IsPosed(in AssetModel.Part part) => part.Driver != AnimationDriver.Unknown || part.Motion != PartMotion.None;

        /// <summary>Whether a model has living effects (smoke, steam, fountains) that are queued each frame.</summary>
        internal static bool IsLiving(AssetModel model) => model.Asset.Definition.Animation != null && model.Asset.Definition.Animation.Living.Count > 0;

        /// <summary>
        /// The material a part is drawn with for this wear and fire, or null
        /// when it is not drawn at all: window glow in an empty building or a
        /// burnt-out shell. Snow (#387) is never weathered; whether it lies
        /// is decided where it is drawn.
        /// </summary>
        internal static Material MaterialFor(Material material, WearLook wear, FireMark fire)
        {
            if (SeasonalModels.IsSnow(material) || (wear.IsNone && fire == FireMark.None)) return material;
            // Window glow: none in an empty building or a burnt-out shell; any other material weathered and scorched.
            if (s_NightOnly.Contains(material)) return wear.Dark || fire == FireMark.Shell ? null : material;
            return WeatheredMaterials.ForModel(material, wear, fire) ?? material;
        }

        /// <summary>Queues a model's parts for this frame, posed; only the posed ones when <paramref name="posedOnly"/> (a <see cref="ModelSet"/> keeps the others).</summary>
        static void QueueParts(AssetModel model, in Matrix4x4 world, in ModelPose pose, WearLook wear, FireMark fire, bool posedOnly)
        {
            bool snowShows = SeasonalModels.SnowShows;
            foreach (AssetModel.Part part in model.Parts)
            {
                if (posedOnly && !IsPosed(part)) continue;
                QueuePart(part, world, pose, wear, fire, snowShows);
            }
        }

        /// <summary>Queues one part of a model whose origin (or whose section's, #1330) is at <paramref name="world"/>.</summary>
        static void QueuePart(in AssetModel.Part part, in Matrix4x4 world, in ModelPose pose, WearLook wear, FireMark fire, bool snowShows)
        {
            // Headlights and tail lights only at the train's front and back ends (#932).
            if (ModelMotion.IsLamp(part.Motion) && !ModelMotion.LampLit(part.Motion, pose.LampsPlusZ, pose.LampsMinusZ)) return;
            // A load's layers only as full as the vehicle is (#939); its share is the part's amount.
            if (part.Motion == PartMotion.Load && pose.LoadKnown && !ModelMotion.LoadShown(part.Amount, pose.Load)) return;
            // Snow on roofs (#387): only while it lies.
            if (!snowShows && SeasonalModels.IsSnow(part.Material)) return;
            Material material = MaterialFor(part.Material, wear, fire);
            if (material == null) return;
            Enqueue(part.Mesh, part.SubMesh, material, Pose(part, world, pose));
        }

        /// <summary>A part's matrix in the world for this pose.</summary>
        static Matrix4x4 Pose(in AssetModel.Part part, in Matrix4x4 world, in ModelPose pose)
        {
            // A tilting train's body leans into the curve on its bogies; running gear and pantographs stay upright (#932).
            Matrix4x4 body = pose.LeanDegrees != 0f && ModelMotion.LeansWithBody(part.Motion) ? world * Lean(pose) : world;
            Matrix4x4 m = body * part.Local;
            // A pantograph's frame stays put; its arms and head fold by the vehicle's own wires and way (#919), declared with the wire driver or not.
            if (ModelMotion.IsPantograph(part.Motion)) return m;
            if (ModelMotion.IsPantographArm(part.Motion)) return world * PantographMove(part, pose) * part.Local;
            // Trees (and other wind parts WindParts does not move) bend from the model's base (WindSway, #386).
            // Port cranes' boom, trolley, slew and jib while ships are worked (CraneParts, #390).
            if (part.Driver != AnimationDriver.Unknown && CraneParts.TryPose(part, pose, world, out Matrix4x4 crane)) m = world * crane;
            else if (WindSway.Sways(part)) m = WindSway.Bend(world, pose) * m;
            // A movable bridge's leaves, swing or lift span follow that bridge, found by where the model stands (MovableBridgeParts, #39).
            else if (part.Driver == AnimationDriver.Bridge) m *= MovableBridgeParts.Move(part, world);
            // Wind parts (flags, vanes, turbines) need the wind's direction in the model, so they get the world matrix (WindParts).
            else if (part.Driver != AnimationDriver.Unknown) m *= WindParts.TryMove(part, pose, world, out Matrix4x4 windMove) ? windMove : AnimatedParts.Move(part, pose);
            // A hinged part nested in other hinges (a crane's outer boom) goes with each of them, outermost first (#943).
            else if (part.HingeParents != null && part.Motion == PartMotion.HingeX && pose.DoorsOpen > 0f) m = body * HingeParentsMove(part, pose) * part.Local * Moved(part, pose);
            else if (part.Motion != PartMotion.None) m *= Moved(part, pose);
            return m;
        }

        /// <summary>
        /// A leaning body in the model's own space (#932): turned about the model's Z axis
        /// at the pose's pivot height. Unity's +X is the model's right (the importer
        /// negates glTF's X), so a lean to the left turns +Y towards -X: positive about Z.
        /// </summary>
        static Matrix4x4 Lean(in ModelPose pose) =>
            Matrix4x4.Translate(new Vector3(0f, pose.LeanPivotMetres, 0f)) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, pose.LeanDegrees)) *
            Matrix4x4.Translate(new Vector3(0f, -pose.LeanPivotMetres, 0f));

        /// <summary>The halos of a model's lamps and beacons at <paramref name="world"/>.</summary>
        internal static void QueueLights(AssetModel model, in Matrix4x4 world, WearLook wear, List<Matrix4x4> lamps, List<Matrix4x4> beacons)
        {
            List<AssetLight> lights = model.Asset.Definition.Lights;
            for (int i = 0; i < lights.Count; i++) QueueLight(lights[i], world, wear, lamps, beacons);
        }

        static void QueueLight(AssetLight l, in Matrix4x4 world, WearLook wear, List<Matrix4x4> lamps, List<Matrix4x4> beacons)
        {
            // An abandoned building's lamps are out; aviation beacons stay on.
            if (wear.Dark && l.Kind != AssetLightKind.Beacon) return;
            // glTF is right-handed and the importer turns it into Unity's left-handed space by negating X; so do the light points.
            Vector3 at = world.MultiplyPoint3x4(new Vector3(-l.X, l.Y, l.Z));
            (l.Kind == AssetLightKind.Beacon ? beacons : lamps).Add(Matrix4x4.TRS(at, Quaternion.identity,
                Vector3.one * (l.Kind == AssetLightKind.Beacon ? BeaconHalo : LampHalo)));
        }

        /// <summary>Chimney smoke and steam (#382) and fountains' water (#386) from the asset's living effects.</summary>
        static void QueueLiving(AssetModel model, in Matrix4x4 world, in ModelPose pose)
        {
            if (!IsLiving(model)) return;
            PlumeView.Queue(model.Asset.Definition, world, pose);
            FountainView.Queue(model.Asset.Definition, world, pose);
        }

        /// <summary>
        /// Queues only what changes from frame to frame for an instance a
        /// <see cref="ModelSet"/> holds: its posed parts and living effects.
        /// Its still parts and lamps are in the set's cache.
        /// </summary>
        internal static void DrawPosed(uint key, in Matrix4x4 world, in ModelPose pose, WearLook wear, FireMark fire)
        {
            if (!TryGet(key, out AssetModel model)) return;
            QueueParts(model, world, pose, wear, fire, posedOnly: true);
            QueueLiving(model, world, pose);
        }

        // ------------------------------------------------------------ chunks and culling (#555)

        /// <summary>
        /// Side of the square chunks of the map instances are batched by,
        /// metres: each instanced batch holds instances of one chunk only, so
        /// its bounds are small and Unity's culling (shadows included) can
        /// drop the batches out of view.
        /// </summary>
        public const float ChunkSize = 256f;

        /// <summary>How far past its own height a chunk may cast a shadow into view, as a multiple of that height, and at most, metres (a sun above about 18 degrees).</summary>
        const float ShadowReach = 3f, ShadowReachMax = 600f;

        /// <summary>The chunk a point of the map is in.</summary>
        public static long ChunkOf(float x, float z)
        {
            long cx = (long)Mathf.Floor(x / ChunkSize), cz = (long)Mathf.Floor(z / ChunkSize);
            return (cx << 32) ^ (uint)cz;
        }

        static void Enqueue(Mesh mesh, int subMesh, Material material, in Matrix4x4 m)
        {
            var k = (mesh, subMesh, material, ChunkOf(m.m03, m.m23));
            if (!s_Queue.TryGetValue(k, out List<Matrix4x4> list))
            {
                int n = s_Pool.Count;
                if (n > 0)
                {
                    list = s_Pool[n - 1];
                    s_Pool.RemoveAt(n - 1);
                }
                else list = new List<Matrix4x4>();

                s_Queue[k] = list;
            }

            list.Add(m);
        }

        static readonly List<List<Matrix4x4>> s_Pool = new List<List<Matrix4x4>>();
        static readonly List<(Mesh, int, Material, long)> s_Idle = new List<(Mesh, int, Material, long)>();
        static readonly List<Plane[]> s_Frustums = new List<Plane[]>();
        static int s_FrustumCount;
        static Camera[] s_Cameras = new Camera[4];

        /// <summary>The view frustums of every camera drawing this frame (the city's, photo mode's, the asset editor's preview), once a frame.</summary>
        static void GatherFrustums()
        {
            s_FrustumCount = 0;
            int n = Camera.allCamerasCount;
            if (s_Cameras.Length < n) s_Cameras = new Camera[n];
            n = Camera.GetAllCameras(s_Cameras);
            for (int i = 0; i < n; i++)
            {
                Camera camera = s_Cameras[i];
                s_Cameras[i] = null;
                if (camera == null || !camera.isActiveAndEnabled) continue;
                if (s_Frustums.Count <= s_FrustumCount) s_Frustums.Add(new Plane[6]);
                GeometryUtility.CalculateFrustumPlanes(camera, s_Frustums[s_FrustumCount++]);
            }
        }

        /// <summary>
        /// Whether a batch with these bounds may show this frame: inside a
        /// camera's view, or near enough to it to cast a shadow into it. A
        /// cheap test that skips whole batches; Unity still culls what is
        /// drawn by its bounds. True when no camera is known.
        /// </summary>
        internal static bool Visible(Bounds bounds)
        {
            if (s_FrustumCount == 0) return true;
            float reach = Mathf.Min(bounds.size.y * ShadowReach, ShadowReachMax);
            bounds.Expand(new Vector3(reach * 2f, 0f, reach * 2f));
            for (int i = 0; i < s_FrustumCount; i++)
            {
                if (GeometryUtility.TestPlanesAABB(s_Frustums[i], bounds)) return true;
            }

            return false;
        }

        /// <summary>How a material is drawn: window glow and snow cast no shadow; false when it is not drawn now (glow by day, snow that does not lie).</summary>
        internal static bool ParamsFor(Mesh mesh, Material material, out RenderParams parameters)
        {
            parameters = default;
            if (mesh == null || material == null) return false;
            bool glow = s_NightOnly.Contains(material);
            bool snow = SeasonalModels.IsSnow(material);
            // Window glow costs nothing by day: not drawn at all.
            if (glow && s_WindowGlowNow <= 0.001f) return false;
            if (snow && !SeasonalModels.SnowShows) return false;
            // Snow on roofs (SeasonalModels) is an overlay too: it casts no shadow but lies in the shade.
            parameters = glow || snow
                ? new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = !glow }
                : new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
            return true;
        }

        static readonly List<ModelSet> s_Sets = new List<ModelSet>();

        /// <summary>A set's cached instances are drawn with this frame's queue.</summary>
        internal static void Submit(ModelSet set)
        {
            if (!s_Sets.Contains(set)) s_Sets.Add(set);
            AssetModelRenderer.EnsureExists();
        }

        internal static void AddLights(List<Matrix4x4> lamps, List<Matrix4x4> beacons)
        {
            s_Lamps.AddRange(lamps);
            s_Beacons.AddRange(beacons);
        }

        // ------------------------------------------------------------ night lights

        /// <summary>Halo radius of a lamp and of an aviation beacon, metres: a beacon shows from far off.</summary>
        const float LampHalo = 2.2f, BeaconHalo = 9f;

        /// <summary>Medium-intensity red obstruction lights flash 20 to 60 times a minute (ICAO Annex 14): 40, each flash a third of the beat.</summary>
        const float BeaconPeriod = 1.5f, BeaconOn = 0.5f;

        static readonly List<Matrix4x4> s_Lamps = new List<Matrix4x4>();
        static readonly List<Matrix4x4> s_Beacons = new List<Matrix4x4>();
        static readonly List<(Material material, Color colour, bool beacon, bool dayAndNight)> s_Glowing = new List<(Material, Color, bool, bool)>();
        static Material s_LampHalo, s_BeaconHalo;
        static Mesh s_HaloQuad;
        static readonly int StreetLightsId = Shader.PropertyToID("_OsStreetLights");
        static readonly int DarknessId = Shader.PropertyToID("_OsDarkness");
        static readonly int WindowSharesId = Shader.PropertyToID("_OsWindowShares");

        // Lit windows: one additive glow material per use, drawn over the window glass of buildings (LitWindows).
        static readonly Material[] s_WindowGlow = new Material[5];
        static readonly HashSet<Material> s_NightOnly = new HashSet<Material>();
        static readonly List<(Material material, Color colour)> s_Signs = new List<(Material, Color)>();
        static float s_WindowGlowNow;
        static readonly List<int> s_WindowSubMeshes = new List<int>();

        /// <summary>Whether a material is drawn only at night (window glow), for pictures that show the model by day (Thumbnails, #466).</summary>
        internal static bool IsNightOnly(Material material) => material != null && s_NightOnly.Contains(material);

        /// <summary>The window glow material for a use (<see cref="LitWindows"/>), made on first use; null when the shader is missing.</summary>
        public static Material WindowGlow(WindowUse use)
        {
            if (use == WindowUse.None) return null;
            Material m = s_WindowGlow[(int)use];
            if (m != null) return m;
            Shader shader = Resources.Load<Shader>("Shaders/WindowGlow");
            if (shader == null) return null;
            m = new Material(shader) { name = "Window glow " + use, enableInstancing = true };
            m.SetFloat("_WindowUse", (float)use);
            s_WindowGlow[(int)use] = m;
            s_NightOnly.Add(m);
            return m;
        }

        /// <summary>Gives every window box in these submeshes its own seed (uv2.y), so the glow shader lights whole windows; once per mesh, at load.</summary>
        static void SeedWindows(Mesh mesh, List<int> subMeshes)
        {
            if (mesh == null || !mesh.isReadable || subMeshes.Count == 0) return;
            Vector3[] vertices = mesh.vertices;
            var uv2 = new List<Vector2>(vertices.Length);
            mesh.GetUVs(2, uv2);
            if (uv2.Count != vertices.Length)
            {
                uv2.Clear();
                for (int i = 0; i < vertices.Length; i++) uv2.Add(Vector2.zero);
            }

            // A window is a box of flat-shaded faces: faces join where they share a corner.
            int[] parent = new int[vertices.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }

            void Join(int a, int b)
            {
                a = Find(a);
                b = Find(b);
                if (a != b) parent[b] = a;
            }

            var corners = new Dictionary<Vector3Int, int>();
            var used = new List<int>();
            foreach (int sub in subMeshes)
            {
                int[] triangles = mesh.GetTriangles(sub);
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    Join(triangles[t], triangles[t + 1]);
                    Join(triangles[t], triangles[t + 2]);
                }

                foreach (int v in triangles)
                {
                    Vector3 p = vertices[v];
                    var key = new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                    if (corners.TryGetValue(key, out int other)) Join(other, v);
                    else corners[key] = v;
                    used.Add(v);
                }
            }

            var sums = new Dictionary<int, (Vector3 sum, int count)>();
            foreach (int v in used)
            {
                int root = Find(v);
                sums.TryGetValue(root, out var s);
                sums[root] = (s.sum + vertices[v], s.count + 1);
            }

            foreach (int v in used)
            {
                (Vector3 sum, int count) = sums[Find(v)];
                Vector3 c = sum / count;
                uv2[v] = new Vector2(uv2[v].x, LitWindows.WindowSeed(c.x, c.y, c.z));
            }

            mesh.SetUVs(2, uv2);
        }

        /// <summary>Whether a model material glows at night: named light_* (a lamp) or beacon_* (an aviation light) by its generator.</summary>
        static bool GlowsAtNight(string name, out bool beacon)
        {
            beacon = name != null && name.StartsWith("beacon_", StringComparison.Ordinal);
            return beacon || (name != null && name.StartsWith("light_", StringComparison.Ordinal));
        }

        /// <summary>0 or 1 for a beacon's flash now, with a short fade so it reads as a lamp rather than a switch.</summary>
        static float BeaconFlash()
        {
            float t = Mathf.Repeat(Time.time, BeaconPeriod);
            return Mathf.Clamp01(Mathf.Min(t, BeaconOn - t) * 20f);
        }

        /// <summary>Lamp heads and beacons glow as the street lamps do, by the sky's street-light level; beacons flash.</summary>
        static void UpdateGlow()
        {
            float night = Shader.GetGlobalFloat(StreetLightsId);
            float flash = BeaconFlash();
            for (int i = s_Glowing.Count - 1; i >= 0; i--)
            {
                (Material material, Color colour, bool beacon, bool dayAndNight) = s_Glowing[i];
                if (material == null)
                {
                    s_Glowing.RemoveAt(i);
                    continue;
                }

                // A train's headlights and tail lights shine by day too (#932); street lamps only after dusk.
                material.SetColor("_EmissionColor", colour * (beacon ? night * 6f * flash : ModelMotion.LampGlow(night, dayAndNight)));
            }

            // Lit windows follow the hour's share by use (set by the sky view) and how dark it is; shop signs shine while shops are open.
            float darkness = Shader.GetGlobalFloat(DarknessId);
            s_WindowGlowNow = LitWindows.GlowFor(darkness);
            float signs = 2f * LitWindows.SignGlow(Shader.GetGlobalVector(WindowSharesId).z, darkness);
            for (int i = s_Signs.Count - 1; i >= 0; i--)
            {
                (Material material, Color colour) = s_Signs[i];
                if (material == null)
                {
                    s_Signs.RemoveAt(i);
                    continue;
                }

                material.SetColor("_EmissionColor", colour * signs);
            }

            if (s_HaloQuad == null)
            {
                s_HaloQuad = new Mesh { name = "Light halo" };
                s_HaloQuad.SetVertices(new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) });
                s_HaloQuad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                s_HaloQuad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                s_HaloQuad.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
                Shader glow = Resources.Load<Shader>("Shaders/LampGlow");
                s_LampHalo = Halo(glow, "Lamp halo", new Color(1f, 0.86f, 0.66f), 1.6f);
                s_BeaconHalo = Halo(glow, "Beacon halo", new Color(1f, 0.12f, 0.06f), 2.5f);
            }

            s_BeaconHalo.SetFloat("_Intensity", 2.5f * flash);
        }

        static Material Halo(Shader shader, string name, Color colour, float intensity)
        {
            var m = new Material(shader) { name = name, enableInstancing = true };
            m.SetColor("_Color", colour);
            m.SetFloat("_Intensity", intensity);
            m.SetFloat("_Billboard", 1f);
            m.SetFloat("_Falloff", 2.5f);
            return m;
        }

        static void FlushHalos(List<Matrix4x4> halos, Material material)
        {
            if (halos.Count == 0 || material == null)
            {
                halos.Clear();
                return;
            }

            var parameters = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
            for (int start = 0; start < halos.Count; start += Batch)
            {
                int count = Mathf.Min(Batch, halos.Count - start);
                halos.CopyTo(start, s_Buffer, 0, count);
                parameters.worldBounds = Rendering.InstanceBounds.Of(s_HaloQuad, s_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, s_HaloQuad, 0, s_Buffer, count);
            }

            halos.Clear();
        }

        /// <summary>Whether a door leaf is on the side the pose opens (both when it names none): by where the leaf sits across the model, +X its right.</summary>
        static bool OnDoorSide(in AssetModel.Part part, in ModelPose pose) =>
            pose.DoorSide == 0 || Math.Sign(part.Local.m03) == pose.DoorSide;

        /// <summary>
        /// How a pantograph's arm or head moves in the model (#919): the lower arm turns
        /// about its hinge, the upper arm turns about the knee and goes with it, the head
        /// rises and falls straight (<see cref="ModelMotion.FoldPantograph"/>). Only the
        /// trailing pantograph of two rises, the other folds (<see cref="ModelPose.PantographUpPlusZ"/>).
        /// </summary>
        static Matrix4x4 PantographMove(in AssetModel.Part part, in ModelPose pose)
        {
            PantographRig rig = part.Rig;
            if (!rig.IsValid) return Matrix4x4.identity;
            float up = rig.End == PartMotion.PantographPlusZ ? pose.PantographUpPlusZ
                : rig.End == PartMotion.PantographMinusZ ? pose.PantographUpMinusZ
                : pose.PantographUp;
            if (up >= 1f) return Matrix4x4.identity;
            PantographFold fold = ModelMotion.FoldPantograph(rig, up);
            switch (part.Motion)
            {
                case PartMotion.PantographLower:
                    return Matrix4x4.Translate(new Vector3(0f, rig.By, rig.Bz)) * Matrix4x4.Rotate(Quaternion.Euler(fold.LowerDegrees, 0f, 0f))
                        * Matrix4x4.Translate(new Vector3(0f, -rig.By, -rig.Bz));
                case PartMotion.PantographUpper:
                    return Matrix4x4.Translate(new Vector3(0f, fold.KneeY, fold.KneeZ)) * Matrix4x4.Rotate(Quaternion.Euler(fold.UpperDegrees, 0f, 0f))
                        * Matrix4x4.Translate(new Vector3(0f, -rig.Ky, -rig.Kz));
                case PartMotion.PantographHead:
                    return Matrix4x4.Translate(new Vector3(0f, -fold.HeadDrop, 0f));
                default:
                    return Matrix4x4.identity;
            }
        }

        /// <summary>
        /// The hinges of the pantograph a mesh's node belongs to (#919): the nearest
        /// pantograph node above it, and the origins of its <c>pan-lower</c>, <c>pan-upper</c>
        /// and <c>pan-head</c> nodes in the model. Not valid when any is missing.
        /// </summary>
        static PantographRig RigOf(Transform node, Transform root, in Matrix4x4 toModelUnits)
        {
            Transform frame = null;
            PartMotion end = PartMotion.None;
            for (Transform t = node; t != null && t != root; t = t.parent)
            {
                end = ModelMotion.FromNodeName(t.name);
                if (ModelMotion.IsPantograph(end))
                {
                    frame = t;
                    break;
                }
            }

            if (frame == null) return default;
            Vector3? b = null, k = null, h = null;
            foreach (Transform t in frame.GetComponentsInChildren<Transform>(true))
            {
                Vector3 at = (toModelUnits * t.localToWorldMatrix).GetColumn(3);
                switch (ModelMotion.FromNodeName(t.name))
                {
                    case PartMotion.PantographLower: b ??= at; break;
                    case PartMotion.PantographUpper: k ??= at; break;
                    case PartMotion.PantographHead: h ??= at; break;
                }
            }

            if (b == null || k == null || h == null) return default;
            return new PantographRig(b.Value.y, b.Value.z, k.Value.y, k.Value.z, h.Value.y, h.Value.z, end);
        }

        /// <summary>What the hinge nodes a part is nested in do to it (#943): each turns everything inside it about its own origin and the X axis, by its degrees times how open the doors are.</summary>
        static Matrix4x4 HingeParentsMove(in AssetModel.Part part, in ModelPose pose)
        {
            Matrix4x4 moved = Matrix4x4.identity;
            foreach (HingeLink link in part.HingeParents)
            {
                float degrees = ModelMotion.HingeTurn(PartMotion.HingeX, link.Degrees, 0f, pose.DoorsOpen, pose.DoorSide);
                if (degrees != 0f) moved *= link.Pivot * Matrix4x4.Rotate(Quaternion.Euler(degrees, 0f, 0f)) * link.Pivot.inverse;
            }

            return moved;
        }

        /// <summary>A moving part's own motion, in its node's space (about its origin).</summary>
        static Matrix4x4 Moved(in AssetModel.Part part, in ModelPose pose)
        {
            switch (part.Motion)
            {
                case PartMotion.Wheel:
                    // Rolling forwards (+Z) turns the top of the wheel forwards: positive about X.
                    if (pose.Travelled == 0) return Matrix4x4.identity;
                    return Matrix4x4.Rotate(Quaternion.Euler(ModelMotion.WheelAngle(pose.Travelled, part.Amount) * Mathf.Rad2Deg, 0f, 0f));
                case PartMotion.DoorPlusZ:
                    return pose.DoorsOpen > 0f && OnDoorSide(part, pose) ? Matrix4x4.Translate(new Vector3(0f, 0f, part.Amount * pose.DoorsOpen)) : Matrix4x4.identity;
                case PartMotion.DoorMinusZ:
                    return pose.DoorsOpen > 0f && OnDoorSide(part, pose) ? Matrix4x4.Translate(new Vector3(0f, 0f, -part.Amount * pose.DoorsOpen)) : Matrix4x4.identity;
                case PartMotion.LegLeft:
                case PartMotion.LegRight:
                case PartMotion.ArmLeft:
                case PartMotion.ArmRight:
                case PartMotion.PedalLeft:
                case PartMotion.PedalRight:
                    // A limb swings about X through its node's origin (the hip or the shoulder).
                    float swing = ModelMotion.SwingDegrees(part.Motion, pose.Travelled, pose.Gait);
                    return swing != 0f ? Matrix4x4.Rotate(Quaternion.Euler(swing, 0f, 0f)) : Matrix4x4.identity;
                case PartMotion.DoorPlusY:
                case PartMotion.DoorMinusY:
                    // A bay door rises its own height; props under a loading wagon come down theirs while it loads, both sides (#1196).
                    return pose.DoorsOpen > 0f ? Matrix4x4.Translate(new Vector3(0f, ModelMotion.LiftBy(part.Motion, part.Amount, pose.DoorsOpen), 0f)) : Matrix4x4.identity;
                case PartMotion.HingeX:
                    // An end plate, canopy or ramp turns about its hinge across the vehicle while it loads (#1196); the amount is its degrees.
                    float acrossHinge = ModelMotion.HingeTurn(part.Motion, part.Amount, part.Local.m03, pose.DoorsOpen, pose.DoorSide);
                    return acrossHinge != 0f ? Matrix4x4.Rotate(Quaternion.Euler(acrossHinge, 0f, 0f)) : Matrix4x4.identity;
                case PartMotion.HingeZ:
                    // A side flap turns out about its hinge along the vehicle to bridge to the platform, on the platform side only (#1196).
                    float alongHinge = ModelMotion.HingeTurn(part.Motion, part.Amount, part.Local.m03, pose.DoorsOpen, pose.DoorSide);
                    return alongHinge != 0f ? Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, alongHinge)) : Matrix4x4.identity;
                case PartMotion.Swing:
                    return Matrix4x4.Rotate(Quaternion.Euler(ModelMotion.TurnDegrees(part.Motion, pose.Seconds, pose.PlaceOpen), 0f, 0f));
                case PartMotion.Spin:
                case PartMotion.GateLeft:
                case PartMotion.GateRight:
                    return Matrix4x4.Rotate(Quaternion.Euler(0f, ModelMotion.TurnDegrees(part.Motion, pose.Seconds, pose.PlaceOpen), 0f));
                case PartMotion.Rotor:
                    return Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, ModelMotion.TurnDegrees(part.Motion, pose.Seconds, pose.PlaceOpen)));
                case PartMotion.MirrorPlusZ:
                case PartMotion.MirrorMinusZ:
                    // A cab's rear-view mirror swings out about its hinge on the leading cab only, eased by the view (#941).
                    float mirror = ModelMotion.MirrorDegrees(part.Motion, part.Local.m03, pose.MirrorOutPlusZ, pose.MirrorOutMinusZ);
                    return mirror != 0f ? Matrix4x4.Rotate(Quaternion.Euler(0f, mirror, 0f)) : Matrix4x4.identity;
                default:
                    return Matrix4x4.identity;
            }
        }

        /// <summary>Queues an instance standing at <paramref name="position"/>, its front (+Z) turned <paramref name="yawDegrees"/> clockwise from north (+Z).</summary>
        public static bool Draw(uint key, Vector3 position, float yawDegrees) =>
            Draw(key, Matrix4x4.TRS(position, Quaternion.Euler(0f, yawDegrees, 0f), Vector3.one));

        /// <summary>Queues a posed instance standing at <paramref name="position"/>, turned <paramref name="yawDegrees"/>.</summary>
        public static bool Draw(uint key, Vector3 position, float yawDegrees, in ModelPose pose) =>
            Draw(key, Matrix4x4.TRS(position, Quaternion.Euler(0f, yawDegrees, 0f), Vector3.one), pose);

        public static bool Draw(string fullId, Vector3 position, float yawDegrees)
        {
            CatalogAsset asset = AssetCatalog.Current.Find(fullId);
            return asset != null && Draw(asset.Key, position, yawDegrees);
        }

        /// <summary>The yaw, in degrees, that turns a model's front (+Z) to face <paramref name="forward"/> on the ground (x, z).</summary>
        public static float YawOf(float2 forward) => math.degrees(math.atan2(forward.x, forward.y));

        /// <summary>Draws everything queued this frame. Called once a frame by <see cref="AssetModelRenderer"/>.</summary>
        internal static void Flush()
        {
            UpdateGlow();
            GatherFrustums();
            // The sets' still parts: their batches were made when they changed, one chunk each (#555).
            foreach (ModelSet set in s_Sets) set.FlushStatic();
            s_Sets.Clear();
            FlushHalos(s_Lamps, s_LampHalo);
            FlushHalos(s_Beacons, s_BeaconHalo);
            foreach (var pair in s_Queue)
            {
                List<Matrix4x4> matrices = pair.Value;
                if (matrices.Count == 0)
                {
                    // Nothing of this kind stood in this chunk for a whole frame: give its list back.
                    s_Idle.Add(pair.Key);
                    continue;
                }

                (Mesh mesh, int subMesh, Material material, long _) = pair.Key;
                if (!ParamsFor(mesh, material, out RenderParams parameters))
                {
                    matrices.Clear();
                    continue;
                }

                for (int start = 0; start < matrices.Count; start += Batch)
                {
                    int count = Mathf.Min(Batch, matrices.Count - start);
                    Bounds bounds = Rendering.InstanceBounds.Of(mesh, matrices, start, count);
                    if (!Visible(bounds)) continue;
                    matrices.CopyTo(start, s_Buffer, 0, count);
                    parameters.worldBounds = bounds;
                    GraphicsGuard.RenderMeshInstanced(parameters, mesh, subMesh, s_Buffer, count);
                }

                matrices.Clear();
            }

            foreach (var key in s_Idle)
            {
                s_Pool.Add(s_Queue[key]);
                s_Queue.Remove(key);
            }

            s_Idle.Clear();
        }

        /// <summary>A new game brings a new catalog: forget the old models.</summary>
        static void CheckGeneration()
        {
            if (s_Generation == AssetCatalog.Generation) return;
            Clear();
            s_Generation = AssetCatalog.Generation;
        }

        static void Clear()
        {
            foreach (Slot s in s_Slots.Values)
            {
                s.Model.Import?.Dispose();
            }

            s_Slots.Clear();
            s_Queue.Clear();
            LoadedCount = 0;
            LoadingCount = 0;
            Version++;
        }

        static async Task Load(Slot slot, int generation)
        {
            CatalogAsset asset = slot.Model.Asset;
            GltfImport import = null;
            try
            {
                byte[] bytes = asset.Package.ReadBytes(asset.ModelPath);
                if (bytes.LongLength > GltfInfo.MaxFileBytes) throw new Exception("glTF is too large");
                // A model's own buffers and images are read from its package and nowhere else (#1074).
                var root = new Uri("osmod://" + asset.FullId + "/");
                var provider = new ConfinedDownloadProvider(root, path => asset.Package.ReadBytes(path));
                // Image pixel sizes and accessor totals within limits, read before anything is decoded (#1091).
                string tooLarge = ConfinedDownloadProvider.CheckModel(bytes, new Uri(root, asset.ModelPath), root, path => asset.Package.ReadBytes(path));
                if (tooLarge != null) throw new Exception(tooLarge);
                import = new GltfImport(provider, materialGenerator: new CityMaterialGenerator(), logger: new ConsoleLogger());
                bool ok = await import.Load(bytes, new Uri(root, asset.ModelPath));
                if (!ok) throw new Exception("glTF could not be read");
                if (generation != s_Generation) { import.Dispose(); return; }

                var holder = new GameObject("Loading " + asset.FullId);
                holder.transform.SetParent(Root(), false);
                ok = await import.InstantiateMainSceneAsync(holder.transform);
                if (!ok) throw new Exception("glTF has no scene to show");
                if (generation != s_Generation) { UnityEngine.Object.Destroy(holder); import.Dispose(); return; }

                float scale = (float)asset.Scale;
                Matrix4x4 units = Matrix4x4.Scale(new Vector3(scale, scale, scale));
                Matrix4x4 toModel = holder.transform.worldToLocalMatrix;
                WindowUse windowUse = LitWindows.UseOf(asset.Definition.Type);
                // Which body section of an articulated vehicle each part is in (#1330).
                var sectionNodes = new List<(int part, int section, int bellows, bool bogie)>();
                foreach (MeshFilter filter in holder.GetComponentsInChildren<MeshFilter>(true))
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    Mesh mesh = filter.sharedMesh;
                    if (mesh == null || renderer == null) continue;
                    Material[] materials = renderer.sharedMaterials;
                    Matrix4x4 local = units * toModel * filter.transform.localToWorldMatrix;
                    PartMotion motion = MotionOf(filter.transform, holder.transform);
                    // A part the asset declares in [animation] parts moves by its driver (AnimatedParts).
                    bool driven = DeclaredPart(asset.Definition.Animation, filter.transform, holder.transform, out AnimatedPart declared, out Transform declaredNode);
                    // The declared part it is nested in, if any (a jib inside its slew), and that node's frame, for it to move with (CraneParts).
                    string outerNode = null;
                    Matrix4x4 outerPivot = default;
                    if (driven && declaredNode != null && DeclaredPart(asset.Definition.Animation, declaredNode.parent, holder.transform, out AnimatedPart outer, out Transform outerTransform))
                    {
                        outerNode = outer.Node;
                        outerPivot = units * toModel * outerTransform.localToWorldMatrix;
                    }
                    // A tree that declares no parts sways whole in the wind (WindSway, #386).
                    if (!driven && motion == PartMotion.None && LivingMotion.SwaysAsTree(asset.Definition))
                    {
                        declared = new AnimatedPart(LivingMotion.TreePart, "wind");
                        driven = true;
                    }

                    // A wheel turns by its radius in metres; a door leaf slides its own depth, in its node's units, and one that rises or
                    // lowers its own height; a hinged part turns by the degrees its node names (#1196); any other driven part gets its height.
                    float amount = motion == PartMotion.Wheel ? mesh.bounds.extents.y * local.lossyScale.y
                        : motion == PartMotion.Load ? LoadShareOf(filter.transform, holder.transform)
                        : motion == PartMotion.HingeX || motion == PartMotion.HingeZ ? HingeDegreesOf(filter.transform, holder.transform)
                        : motion == PartMotion.DoorPlusY || motion == PartMotion.DoorMinusY ? mesh.bounds.size.y
                        : motion != PartMotion.None ? mesh.bounds.size.z
                        : driven ? mesh.bounds.size.y : 0f;
                    if (motion != PartMotion.None || driven) slot.Model.HasMovingParts = true;
                    if (motion == PartMotion.Load) slot.Model.HasLoadParts = true;
                    if (Core.Transport.LorryLoads.ShowsWork(motion)) slot.Model.ShowsWork = true;
                    // A pantograph's arm or head knows its pantograph's hinges (#919).
                    PantographRig rig = ModelMotion.IsPantographArm(motion) ? RigOf(filter.transform, holder.transform, units * toModel) : default;
                    (int section, int bellows, bool bogie) = SectionOf(filter.transform, holder.transform);
                    HingeLink[] hingeParents = motion == PartMotion.HingeX ? HingeParentsOf(filter.transform, holder.transform, units * toModel) : null;
                    int firstPart = slot.Model.m_Parts.Count;
                    s_WindowSubMeshes.Clear();
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        Material m = materials.Length == 0 ? null : materials[Mathf.Min(s, materials.Length - 1)];
                        if (m == null) continue;
                        m.enableInstancing = true;
                        slot.Model.m_Parts.Add(driven
                            ? new AssetModel.Part(mesh, s, m, local, motion, amount, declared.Node, declared.Driver, outerNode, outerPivot, rig, hingeParents: hingeParents)
                            : new AssetModel.Part(mesh, s, m, local, motion, amount, rig: rig, hingeParents: hingeParents));
                        // A building's window glass glows at night: the same submesh again, drawn with the glow of its use.
                        Material glow = windowUse != WindowUse.None && motion == PartMotion.None && !driven && LitWindows.IsWindowMaterial(m.name) ? WindowGlow(windowUse) : null;
                        if (glow != null)
                        {
                            slot.Model.m_Parts.Add(new AssetModel.Part(mesh, s, glow, local));
                            s_WindowSubMeshes.Add(s);
                        }
                    }

                    for (int p = firstPart; p < slot.Model.m_Parts.Count; p++) sectionNodes.Add((p, section, bellows, bogie));
                    SeedWindows(mesh, s_WindowSubMeshes);
                }

                SetSections(slot.Model, sectionNodes); // AssetModels.Sections.cs

                SeasonalModels.AddSnowParts(slot.Model);
                UnityEngine.Object.Destroy(holder);
                slot.Model.Import = import;
                slot.State = slot.Model.m_Parts.Count > 0 ? State.Ready : State.Failed;
                if (slot.State == State.Failed) slot.Error = "the model has no meshes";
                else LoadedCount++;
            }
            catch (Exception e)
            {
                import?.Dispose();
                slot.State = State.Failed;
                slot.Error = e.Message;
                Debug.LogWarning($"OpenSquare: model of {asset.FullId} could not be loaded: {e.Message}");
            }
            finally
            {
                if (generation == s_Generation)
                {
                    LoadingCount--;
                    Version++;
                }
            }
        }

        /// <summary>The motion of the nearest node, from the mesh's own up to the model's root, whose name asks for one.</summary>
        static PartMotion MotionOf(Transform node, Transform root)
        {
            for (Transform t = node; t != null && t != root; t = t.parent)
            {
                PartMotion motion = ModelMotion.FromNodeName(t.name);
                if (motion != PartMotion.None) return motion;
            }

            return PartMotion.None;
        }

        /// <summary>How full a vehicle must be for a load part to show (#939): the share its nearest <c>load-*</c> node names (<see cref="ModelMotion.LoadShare"/>).</summary>
        static float LoadShareOf(Transform node, Transform root)
        {
            for (Transform t = node; t != null && t != root; t = t.parent)
            {
                if (ModelMotion.FromNodeName(t.name) == PartMotion.Load) return ModelMotion.LoadShare(t.name);
            }

            return 1f;
        }

        /// <summary>The hinge nodes above a hinged part's own, outermost first (#943): a knuckle crane's outer boom inside its inner boom; null when it is nested in none.</summary>
        static HingeLink[] HingeParentsOf(Transform node, Transform root, in Matrix4x4 toModelUnits)
        {
            Transform own = node;
            while (own != null && own != root && ModelMotion.FromNodeName(own.name) != PartMotion.HingeX) own = own.parent;
            if (own == null || own == root) return null;
            List<HingeLink> found = null;
            for (Transform t = own.parent; t != null && t != root; t = t.parent)
            {
                if (ModelMotion.FromNodeName(t.name) != PartMotion.HingeX) continue;
                found ??= new List<HingeLink>();
                found.Insert(0, new HingeLink(toModelUnits * t.localToWorldMatrix, ModelMotion.HingeDegrees(t.name)));
            }

            return found?.ToArray();
        }

        /// <summary>How far a hinged part turns, degrees (#1196): the angle its nearest <c>hinge-*</c> node names (<see cref="ModelMotion.HingeDegrees"/>).</summary>
        static float HingeDegreesOf(Transform node, Transform root)
        {
            for (Transform t = node; t != null && t != root; t = t.parent)
            {
                PartMotion motion = ModelMotion.FromNodeName(t.name);
                if (motion == PartMotion.HingeX || motion == PartMotion.HingeZ) return ModelMotion.HingeDegrees(t.name);
            }

            return 0f;
        }

        /// <summary>The part of [animation] parts the nearest named node belongs to, from the mesh's own up to the model's root.</summary>
        static bool DeclaredPart(AssetAnimation animation, Transform node, Transform root, out AnimatedPart part, out Transform found)
        {
            part = default;
            found = null;
            if (animation == null || animation.Parts.Count == 0) return false;
            for (Transform t = node; t != null && t != root; t = t.parent)
            {
                if (animation.TryGetPart(t.name, out part))
                {
                    found = t;
                    return true;
                }
            }

            return false;
        }

        static Transform Root()
        {
            if (s_Root == null)
            {
                var go = new GameObject("Asset models (loading)") { hideFlags = HideFlags.HideAndDontSave };
                go.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(go);
                s_Root = go.transform;
            }

            return s_Root;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Slots.Clear();
            s_Queue.Clear();
            s_Pool.Clear();
            s_Idle.Clear();
            s_Sets.Clear();
            s_Generation = -1;
            s_Root = null;
            LoadedCount = 0;
            LoadingCount = 0;
        }

        /// <summary>
        /// Makes the game's own URP/Lit materials from a model's glTF materials
        /// (base colour, its texture, alpha cut-out), so the game needs none of
        /// glTFast's shader graphs in its build.
        /// </summary>
        sealed class CityMaterialGenerator : IMaterialGenerator
        {
            static Shader s_Lit;

            public Material GetDefaultMaterial(bool pointsSupport = false) => Make(Color.white, null, false, 0.5f, 0f, "Default");

            public Material GenerateMaterial(MaterialBase gltfMaterial, IGltfReadable gltf, bool pointsSupport = false)
            {
                PbrMetallicRoughnessBase pbr = gltfMaterial.PbrMetallicRoughness;
                Color colour = pbr != null ? pbr.BaseColor.gamma : Color.white;
                Texture2D texture = null;
                int index = pbr?.BaseColorTexture?.index ?? -1;
                if (index >= 0)
                {
                    TextureBase t = gltf.GetSourceTexture(index);
                    int image = t != null ? t.GetImageIndex() : -1;
                    if (image >= 0) texture = gltf.GetTexture(image);
                }

                bool cutout = gltfMaterial.GetAlphaMode() == MaterialBase.AlphaMode.Mask;
                float smoothness = pbr != null ? 1f - Mathf.Clamp01(pbr.roughnessFactor) : 0.2f;
                float metallic = pbr != null ? Mathf.Clamp01(pbr.metallicFactor) : 0f;
                return Make(colour, texture, cutout, smoothness, metallic, gltfMaterial.name);
            }

            public void SetLogger(ICodeLogger logger) { }

            static Material Make(Color colour, Texture2D texture, bool cutout, float smoothness, float metallic, string name)
            {
                if (s_Lit == null) s_Lit = Shader.Find("Universal Render Pipeline/Lit");
                var m = new Material(s_Lit) { name = name ?? "Asset", enableInstancing = true };
                m.SetColor("_BaseColor", colour);
                if (texture != null) m.SetTexture("_BaseMap", texture);
                m.SetFloat("_Smoothness", smoothness * 0.6f);
                m.SetFloat("_Metallic", metallic);
                if (GlowsAtNight(name, out bool beacon))
                {
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    m.SetColor("_EmissionColor", Color.black);
                    s_Glowing.Add((m, colour, beacon, ModelMotion.LitDayAndNight(name)));
                }
                else if (LitWindows.IsSignMaterial(name))
                {
                    // A shop sign (fascia_*): lit after dark while shops are open.
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    m.SetColor("_EmissionColor", Color.black);
                    s_Signs.Add((m, colour));
                }
                if (cutout)
                {
                    m.SetFloat("_AlphaClip", 1f);
                    m.EnableKeyword("_ALPHATEST_ON");
                }

                return m;
            }
        }
    }

    /// <summary>
    /// Model instances that stand still for many frames (grown buildings,
    /// masts, signals, buffer stops), drawn with less work than queuing each
    /// one every frame (#555): their still parts' matrices are worked out
    /// once, when the set changes or a model loads, and kept in instanced
    /// batches of one map chunk each (<see cref="AssetModels.ChunkSize"/>),
    /// so each batch's bounds are small and batches out of view (with room
    /// for their shadows) are skipped. Each frame only the moving parts
    /// (doors, shutters, cranes, swaying crowns, see <see cref="AssetModels.IsPosed"/>)
    /// and living effects are posed, and instances of assets with seasonal
    /// looks (#387) are drawn whole. An instance whose model has not loaded
    /// yet is left out until it has. Presentation only.
    /// </summary>
    public sealed class ModelSet
    {
        struct Instance
        {
            public uint Key;
            public Matrix4x4 World;
            public WearLook Wear;
            public FireMark Fire;
            public int Tag;
        }

        sealed class StaticBatch
        {
            public Mesh Mesh;
            public int SubMesh;
            public Material Material;
            public Matrix4x4[] Matrices;
            public int Count;
            public Bounds Bounds;
        }

        const int Batch = 1023;

        readonly List<Instance> m_Instances = new List<Instance>();
        readonly List<(int index, bool whole)> m_Live = new List<(int, bool)>();
        readonly List<StaticBatch> m_Batches = new List<StaticBatch>();
        readonly List<Matrix4x4> m_Lamps = new List<Matrix4x4>(), m_Beacons = new List<Matrix4x4>();
        bool m_Dirty = true;
        int m_BuiltVersion = int.MinValue;
        int m_BuiltLook = int.MinValue;

        /// <summary>
        /// Drawn still (issue #698, far props and trees): trees that sway stand still in the
        /// batches, seasonal models in the look they had when the batches were made (made again
        /// when <see cref="SeasonalModels.LookToken"/> changes), snow only while it shows. Other
        /// moving parts (swings, gates) still move.
        /// </summary>
        public bool Still { get; set; }

        /// <summary>The material its models' livery slot is drawn with (<see cref="AssetModels.HandlerLivery"/>, issue #1432); null: as modelled. Set it before instances are added.</summary>
        public Material Livery { get; set; }

        static readonly Dictionary<(Mesh, int, Material, long), List<Matrix4x4>> s_Groups = new Dictionary<(Mesh, int, Material, long), List<Matrix4x4>>();

        /// <summary>How many instances the set holds.</summary>
        public int Count => m_Instances.Count;

        /// <summary>How many instanced batches its still parts make, after the last frame drawn (for the debug overlay and tests).</summary>
        public int BatchCount => m_Batches.Count;

        /// <summary>Empties the set.</summary>
        public void Clear()
        {
            m_Instances.Clear();
            m_Dirty = true;
        }

        /// <summary>
        /// Adds an instance: <paramref name="key"/>'s model at <paramref name="world"/>,
        /// worn and marked as given (<see cref="AssetModels.Draw(uint, in Matrix4x4, in ModelPose, WearLook, FireMark)"/>).
        /// <paramref name="tag"/> is handed back to <see cref="Draw"/>'s pose callback
        /// for its moving parts (a building's premises, for its shutters); -1 for the shared pose.
        /// </summary>
        public void Add(uint key, in Matrix4x4 world, WearLook wear = default, FireMark fire = FireMark.None, int tag = -1)
        {
            if (key == 0) return;
            m_Instances.Add(new Instance { Key = key, World = world, Wear = wear, Fire = fire, Tag = tag });
            m_Dirty = true;
        }

        /// <summary>Adds an instance standing at <paramref name="position"/>, its front turned <paramref name="yawDegrees"/> clockwise from north.</summary>
        public void Add(uint key, Vector3 position, float yawDegrees) =>
            Add(key, Matrix4x4.TRS(position, Quaternion.Euler(0f, yawDegrees, 0f), Vector3.one));

        /// <summary>
        /// Draws the set this frame: the cached still parts, and the moving
        /// parts posed by <paramref name="pose"/>, or by <paramref name="poseOf"/>
        /// for an instance added with a tag.
        /// </summary>
        public void Draw(in ModelPose pose, Func<int, ModelPose> poseOf = null)
        {
            if (m_Dirty || m_BuiltVersion != AssetModels.Version || Still && m_BuiltLook != SeasonalModels.LookToken) Build();
            if (m_Instances.Count == 0) return;
            foreach ((int index, bool whole) in m_Live)
            {
                Instance i = m_Instances[index];
                ModelPose p = i.Tag >= 0 && poseOf != null ? poseOf(i.Tag) : pose;
                if (whole) AssetModels.Draw(i.Key, i.World, p, i.Wear, i.Fire);
                else if (Livery != null) AssetModels.DrawPosedLivery(i.Key, i.World, p, Livery);
                else AssetModels.DrawPosed(i.Key, i.World, p, i.Wear, i.Fire);
            }

            AssetModels.Submit(this);
        }

        /// <summary>Draws the set standing still (<see cref="ModelPose"/>'s default: doors shut, nothing turned).</summary>
        public void Draw() => Draw(default);

        /// <summary>Works out the still parts' batches again, chunk by chunk.</summary>
        void Build()
        {
            m_Dirty = false;
            m_BuiltVersion = AssetModels.Version;
            bool snowShows = true;
            if (Still)
            {
                m_BuiltLook = SeasonalModels.LookToken;
                snowShows = SeasonalModels.SnowShows;
            }

            m_Live.Clear();
            m_Batches.Clear();
            m_Lamps.Clear();
            m_Beacons.Clear();
            foreach (List<Matrix4x4> list in s_Groups.Values) list.Clear();
            SeasonalVariants seasons = AssetCatalog.Current?.Seasons;
            for (int index = 0; index < m_Instances.Count; index++)
            {
                Instance i = m_Instances[index];
                uint key = AssetModels.Shown(i.Key); // drawn, seasons and all, as its region's look (#962)
                // Seasonal looks change with the day of the year and the place: drawn whole each frame, or still in today's look.
                if (seasons != null && seasons.HasLooks(key))
                {
                    if (!Still)
                    {
                        m_Live.Add((index, true));
                        continue;
                    }

                    key = SeasonalModels.Pick(key, i.World);
                }

                if (!AssetModels.TryGet(key, out AssetModel model)) continue;
                bool posed = false;
                // Drawn still, a tree's swaying crown is baked in; a model with other moving parts too is posed as a whole, so no part is drawn twice.
                bool bakeSway = Still && OnlySways(model);
                foreach (AssetModel.Part part in model.Parts)
                {
                    if (AssetModels.IsPosed(part) && !(bakeSway && WindSway.Sways(part)))
                    {
                        posed = true;
                        continue;
                    }

                    if (Still && !snowShows && SeasonalModels.IsSnow(part.Material)) continue;

                    Material material = Livery != null && AssetModels.IsLivery(part.Material) ? Livery : AssetModels.MaterialFor(part.Material, i.Wear, i.Fire);
                    if (material == null || part.Mesh == null) continue;
                    Matrix4x4 m = i.World * part.Local;
                    var k = (part.Mesh, part.SubMesh, material, AssetModels.ChunkOf(m.m03, m.m23));
                    if (!s_Groups.TryGetValue(k, out List<Matrix4x4> list)) s_Groups[k] = list = new List<Matrix4x4>();
                    list.Add(m);
                }

                AssetModels.QueueLights(model, i.World, i.Wear, m_Lamps, m_Beacons);
                if (posed || AssetModels.IsLiving(model)) m_Live.Add((index, false));
            }

            foreach (var pair in s_Groups)
            {
                List<Matrix4x4> list = pair.Value;
                (Mesh mesh, int subMesh, Material material, long _) = pair.Key;
                for (int start = 0; start < list.Count; start += Batch)
                {
                    int count = Math.Min(Batch, list.Count - start);
                    var batch = new StaticBatch { Mesh = mesh, SubMesh = subMesh, Material = material, Matrices = new Matrix4x4[count], Count = count };
                    list.CopyTo(start, batch.Matrices, 0, count);
                    batch.Bounds = Rendering.InstanceBounds.Of(mesh, batch.Matrices, 0, count);
                    m_Batches.Add(batch);
                }
            }

            // The groups are shared scratch: drop the ones left empty so they do not pile up across sets.
            if (s_Groups.Count > 4096) s_Groups.Clear();
        }

        /// <summary>Whether every moving part of a model only sways in the wind (a tree), and it has no living effects.</summary>
        static bool OnlySways(AssetModel model)
        {
            if (AssetModels.IsLiving(model)) return false;
            foreach (AssetModel.Part part in model.Parts)
            {
                if (AssetModels.IsPosed(part) && !WindSway.Sways(part)) return false;
            }

            return true;
        }

        /// <summary>Draws the cached batches in view. Called by <see cref="AssetModels.Flush"/> in a frame the set was drawn.</summary>
        internal void FlushStatic()
        {
            AssetModels.AddLights(m_Lamps, m_Beacons);
            foreach (StaticBatch b in m_Batches)
            {
                // A model unloaded with the old catalog leaves its batches behind until the set is built again.
                if (b.Mesh == null || !AssetModels.Visible(b.Bounds) || !AssetModels.ParamsFor(b.Mesh, b.Material, out RenderParams parameters)) continue;
                parameters.worldBounds = b.Bounds;
                GraphicsGuard.RenderMeshInstanced(parameters, b.Mesh, b.SubMesh, b.Matrices, b.Count);
            }
        }
    }

    /// <summary>Draws the model instances queued during the frame, after every view has queued its own.</summary>
    [DefaultExecutionOrder(10000)]
    public sealed class AssetModelRenderer : MonoBehaviour
    {
        static AssetModelRenderer s_Instance;

        internal static void EnsureExists()
        {
            if (s_Instance != null) return;
            var go = new GameObject("Asset model renderer");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<AssetModelRenderer>();
        }

        void LateUpdate()
        {
            using var timing = Rendering.DrawTimings.Measure(Rendering.DrawTimings.Models);
            AssetModels.Flush();
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }
    }
}
