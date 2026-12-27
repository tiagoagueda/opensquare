using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>Which side of a road, looking from its Start to its End.</summary>
    public enum RoadSide : byte
    {
        Left,
        Right,
        Both,
    }

    /// <summary>
    /// Composable changes to a cross-section, after A/B Street's lane editing:
    /// the road tool applies them to a preset before building, and the
    /// cross-section editor applies them to a built road in place. Every edit
    /// returns a new cross-section and leaves the input alone.
    /// </summary>
    public static class CrossSectionEdits
    {
        // ------------------------------------------------------------ single lanes

        public static CrossSection AddLane(this CrossSection section, int index, LaneSpec lane)
        {
            CrossSection copy = section.Clone();
            copy.Lanes.Insert(Math.Clamp(index, 0, copy.Lanes.Count), lane);
            return copy;
        }

        public static CrossSection RemoveLane(this CrossSection section, int index)
        {
            CrossSection copy = section.Clone();
            if (index >= 0 && index < copy.Lanes.Count && copy.Lanes.Count > 1)
            {
                copy.Lanes.RemoveAt(index);
            }

            return copy;
        }

        public static CrossSection SetLaneType(this CrossSection section, int index, LaneType type)
        {
            return Change(section, index, lane =>
            {
                if (lane.Type == type)
                {
                    return lane;
                }

                // A strip of another kind takes that kind's usual width, and a surface that suits it:
                // its own when the two kinds are paved alike (setts stay setts from car to bus lane), else the usual one.
                bool pavedAlike = lane.Type.DefaultSurface() == type.DefaultSurface();
                lane.TramForm = Rail.TramStripForm.AsPreset;
                lane.Mapped = false; // #1319
                lane.Type = type;
                lane.Width = type == LaneType.Parking ? KerbParking.StripWidth(section.KerbOf(index).Layout) : type.DefaultWidth();
                IReadOnlyList<Surface> surfaces = LaneStripChoices.Surfaces(type);
                bool offered = false;
                for (int s = 0; s < surfaces.Count; s++)
                {
                    offered |= surfaces[s] == lane.Surface;
                }

                if (!pavedAlike || !offered)
                {
                    lane.Surface = type.DefaultSurface();
                }

                if (!LaneStripChoices.HasTurns(type))
                {
                    lane.Turns = TurnMask.None;
                }

                // Its own road users and limit carry over only as far as the new kind takes them (issues #923, #926).
                lane.Vehicles = LaneRules.Normalised(type, lane.Vehicles);
                if (!LaneRules.TakesSpeedLimit(type))
                {
                    lane.SpeedLimit = 0f;
                }

                if (!LaneStripChoices.Directed(type))
                {
                    lane.Direction = LaneDirection.Both;
                }
                else if (lane.Direction == LaneDirection.Both && !type.MayRunBothWays())
                {
                    lane.Direction = DirectionFor(type, section.Lanes, index, section.LaneOffset(index) >= 0f);
                }

                return lane;
            });
        }

        public static CrossSection SetDirection(this CrossSection section, int index, LaneDirection direction) =>
            Change(section, index, lane =>
            {
                lane.Direction = direction;
                if (direction != LaneDirection.Both) lane.TramForm = Rail.TramStripForm.AsPreset;
                return lane;
            });

        /// <summary>Lays a tram strip that runs both ways as gauntlet (interlaced) track, or as plain single track (#1280); no change to any other strip.</summary>
        public static CrossSection SetGauntlet(this CrossSection section, int index, bool gauntlet) =>
            Change(section, index, lane =>
            {
                if (LaneStripChoices.HasGauntlet(lane)) lane.TramForm = Rail.TramForms.Own(gauntlet, section.Id);
                return lane;
            });

        public static CrossSection SetWidth(this CrossSection section, int index, float width) =>
            Change(section, index, lane =>
            {
                lane.Width = Math.Max(width, lane.Type.MinWidth());
                return lane;
            });

        public static CrossSection SetSurface(this CrossSection section, int index, Surface surface) =>
            Change(section, index, lane =>
            {
                lane.Surface = surface;
                return lane;
            });

        public static CrossSection SetTurns(this CrossSection section, int index, TurnMask turns) =>
            Change(section, index, lane =>
            {
                lane.Turns = turns;
                return lane;
            });

        /// <summary>
        /// Adds a strip of a type at <paramref name="index"/> (0 the left edge, Count
        /// the right edge), at the type's usual width and surface; a lane that runs
        /// one way runs with the traffic beside it (the lane editor's add, issue #159).
        /// </summary>
        public static CrossSection InsertLane(this CrossSection section, int index, LaneType type)
        {
            index = Math.Clamp(index, 0, section.Lanes.Count);
            int neighbour = Math.Clamp(index == section.Lanes.Count ? index - 1 : index, 0, Math.Max(0, section.Lanes.Count - 1));
            bool right = section.Lanes.Count == 0 ? true
                : index == section.Lanes.Count ? true
                : index == 0 ? false
                : section.LaneOffset(neighbour) > 0f;
            LaneDirection direction = DirectionFor(type, section.Lanes, neighbour, right);
            float width = type == LaneType.Parking ? KerbParking.StripWidth(section.KerbOn(right).Layout) : 0f;
            return section.AddLane(index, new LaneSpec(type, direction, width));
        }

        /// <summary>
        /// What single-lane edits leave behind, put right: wires with nothing under
        /// them come down (tram wires without tram track, trolleybus wires without a
        /// lane for buses) and utility lines outside a narrowed road move back
        /// inside its edge. Used by the lane editor after each change.
        /// </summary>
        public static CrossSection Tidy(this CrossSection section)
        {
            CrossSection copy = section.Clone();
            if (!copy.Has(LaneType.LightRail))
            {
                copy.Overhead &= ~OverheadWires.TramCatenary;
            }

            if (!copy.Has(LaneType.Driving) && !copy.Has(LaneType.Bus))
            {
                copy.Overhead &= ~OverheadWires.Trolleybus;
            }

            float limit = Math.Max(0f, copy.HalfWidth - 0.2f);
            for (int i = 0; i < copy.Modules.Count; i++)
            {
                UndergroundModule module = copy.Modules[i];
                if (Math.Abs(module.Offset) > limit)
                {
                    module.Offset = Math.Clamp(module.Offset, -limit, limit);
                    copy.Modules[i] = module;
                }
            }

            return copy;
        }

        /// <summary>Moves a strip <paramref name="by"/> places to the right (negative: left); unchanged at the edges.</summary>
        public static CrossSection MoveLane(this CrossSection section, int index, int by)
        {
            CrossSection copy = section.Clone();
            int to = index + by;
            if (index < 0 || index >= copy.Lanes.Count || to < 0 || to >= copy.Lanes.Count || by == 0)
            {
                return copy;
            }

            LaneSpec lane = copy.Lanes[index];
            copy.Lanes.RemoveAt(index);
            copy.Lanes.Insert(to, lane);
            return copy;
        }

        /// <summary>Switches one turn marking of a lane on or off (all off: no markings).</summary>
        public static CrossSection ToggleTurn(this CrossSection section, int index, TurnMask turn) =>
            Change(section, index, lane =>
            {
                lane.Turns ^= turn;
                return lane;
            });

        static CrossSection Change(CrossSection section, int index, Func<LaneSpec, LaneSpec> change)
        {
            CrossSection copy = section.Clone();
            if (index >= 0 && index < copy.Lanes.Count)
            {
                copy.Lanes[index] = change(copy.Lanes[index]);
            }

            return copy;
        }

        // ------------------------------------------------------------ whole road

        /// <summary>Every lane of a type gets the surface.</summary>
        public static CrossSection SetSurface(this CrossSection section, LaneType type, Surface surface)
        {
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                if (copy.Lanes[i].Type == type)
                {
                    LaneSpec lane = copy.Lanes[i];
                    lane.Surface = surface;
                    copy.Lanes[i] = lane;
                }
            }

            return copy;
        }

        /// <summary>
        /// Signs the whole road at a limit (issue #923): it is a ceiling, so lanes signed
        /// lower keep their own limits and the others go (they keep to the road's, or to
        /// their kind's on it). Policy and tunnel caps lower a road through this too.
        /// </summary>
        public static CrossSection WithSpeedLimit(this CrossSection section, float metresPerSecond)
        {
            CrossSection copy = section.Clone();
            copy.SpeedLimit = metresPerSecond;
            copy.ClearLaneSpeedLimits(metresPerSecond);
            return copy;
        }

        /// <summary>
        /// Signs one lane at its own limit, m/s (issue #923); 0, or its kind's limit on the
        /// road, takes its own away.
        /// </summary>
        public static CrossSection WithLaneSpeedLimit(this CrossSection section, int index, float metresPerSecond)
        {
            CrossSection copy = section.Clone();
            if (index >= 0 && index < copy.Lanes.Count)
            {
                copy.SetLaneSpeedLimit(index, metresPerSecond);
            }

            return copy;
        }

        /// <summary>
        /// Signs every lane vehicles move on one way (<paramref name="direction"/>) at a limit
        /// of its own (issue #923: different limits each way); 0 takes theirs away.
        /// </summary>
        public static CrossSection WithDirectionSpeedLimit(this CrossSection section, LaneDirection direction, float metresPerSecond)
        {
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                if (copy.Lanes[i].Direction == direction && LaneRules.TakesSpeedLimit(copy.Lanes[i].Type))
                {
                    copy.SetLaneSpeedLimit(i, metresPerSecond);
                }
            }

            return copy;
        }

        /// <summary>
        /// Signs one lane for some road users (issue #926: motorcycles only, buses only, no
        /// lorries), within those its kind carries; None, or all of them, signs it for all.
        /// </summary>
        public static CrossSection WithLaneVehicles(this CrossSection section, int index, LaneVehicles vehicles)
        {
            CrossSection copy = section.Clone();
            if (index >= 0 && index < copy.Lanes.Count)
            {
                copy.SetLaneVehicles(index, vehicles);
            }

            return copy;
        }

        /// <summary>
        /// Lets one kind of road user on a lane or keeps it off (the lane editor's toggles,
        /// issue #926). The last one cannot be kept off: a lane carries someone.
        /// </summary>
        public static CrossSection ToggleLaneVehicle(this CrossSection section, int index, LaneVehicles vehicle)
        {
            if (index < 0 || index >= section.Lanes.Count)
            {
                return section.Clone();
            }

            LaneVehicles now = section.LaneVehiclesOf(index);
            LaneVehicles next = now ^ vehicle;
            if (!LaneRules.CanSign(section.Lanes[index].Type, next))
            {
                return section.Clone();
            }

            return section.WithLaneVehicles(index, next);
        }

        /// <summary>Adds or removes the outermost sidewalks.</summary>
        public static CrossSection WithSidewalks(this CrossSection section, RoadSide side, bool on, float width = 0f)
        {
            CrossSection copy = section.Clone();
            foreach (bool right in Sides(side))
            {
                int edge = right ? copy.Lanes.Count - 1 : 0;
                bool has = copy.Lanes.Count > 0 && copy.Lanes[edge].Type == LaneType.Sidewalk;
                if (on && !has)
                {
                    copy.Lanes.Insert(right ? copy.Lanes.Count : 0, new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, width));
                }
                else if (!on && has && copy.Lanes.Count > 1)
                {
                    copy.Lanes.RemoveAt(edge);
                }
            }

            return copy;
        }

        /// <summary>Adds or removes kerbside parking, just inside the sidewalk (and any planting or bike lane).</summary>
        public static CrossSection WithParking(this CrossSection section, RoadSide side, bool on) =>
            WithKerbLane(section, side, on, LaneType.Parking);

        /// <summary>Adds or removes a cycle lane on the kerb side of the carriageway.</summary>
        public static CrossSection WithBikeLanes(this CrossSection section, RoadSide side, bool on) =>
            WithKerbLane(section, side, on, LaneType.Biking);

        static CrossSection WithKerbLane(CrossSection section, RoadSide side, bool on, LaneType type)
        {
            CrossSection copy = section.Clone();
            foreach (bool right in Sides(side))
            {
                int existing = FindOnSide(copy, type, right);
                if (!on)
                {
                    if (existing >= 0)
                    {
                        copy.Lanes.RemoveAt(existing);
                    }

                    continue;
                }

                if (existing >= 0)
                {
                    continue;
                }

                // Insert between the outer strips (sidewalk, planting, buffer, median edge) and the carriageway.
                int at = OuterEdgeIndex(copy, right);
                LaneDirection direction = NearestTravelDirection(copy, at, right);
                float width = type == LaneType.Parking ? KerbParking.StripWidth(copy.KerbOn(right).Layout) : 0f;
                copy.Lanes.Insert(at, new LaneSpec(type, direction, width));
            }

            return copy;
        }

        /// <summary>Adds a raised median in the middle of a two-way road, planted with trees or not, or removes it.</summary>
        public static CrossSection WithMedian(this CrossSection section, bool on, float width = 2f, bool trees = true)
        {
            CrossSection copy = section.Clone();
            int median = copy.Lanes.FindIndex(l => l.Type == LaneType.Median);
            if (!on)
            {
                if (median >= 0)
                {
                    copy.Lanes.RemoveAt(median);
                }

                return copy;
            }

            LaneSpec spec = new LaneSpec(LaneType.Median, LaneDirection.Both, width, trees ? Surface.Grass : Surface.Concrete);
            if (median >= 0)
            {
                copy.Lanes[median] = spec;
                return copy;
            }

            // Between the last backward and the first forward vehicle lane.
            int split = -1;
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                if (copy.Lanes[i].Type.IsForMovingVehicles() && copy.Lanes[i].Direction == LaneDirection.Forward)
                {
                    split = i;
                    break;
                }
            }

            if (split <= 0)
            {
                return copy;
            }

            // A shared turn lane makes way for the median.
            if (copy.Lanes[split - 1].Type == LaneType.SharedLeftTurn)
            {
                copy.Lanes.RemoveAt(--split);
            }

            copy.Lanes.Insert(split, spec);
            return copy;
        }

        /// <summary>Every strip at its type's minimum width (narrow) or its default width (full).</summary>
        public static CrossSection Narrow(this CrossSection section, bool narrow)
        {
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                lane.Width = narrow ? NarrowWidth(lane.Type) : lane.Type.DefaultWidth();
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>Narrow but comfortable: what old town streets get.</summary>
        static float NarrowWidth(LaneType type) => type switch
        {
            LaneType.Driving => 3.0f,
            LaneType.Sidewalk => 1.5f,
            LaneType.Parking => 2.0f,
            LaneType.Biking => 1.2f,
            _ => type.MinWidth(),
        };

        /// <summary>
        /// Lays a utility line under the road, or takes it out. It goes at its kind's
        /// usual depth, under the sidewalk on its usual side (the middle of the road
        /// for sewers), whatever the road's width. One line per kind.
        /// </summary>
        public static CrossSection WithModule(this CrossSection section, UtilityKind kind, bool on, ushort rating = 0)
        {
            CrossSection copy = section.Clone();
            copy.Modules.RemoveAll(m => m.Kind == kind);
            if (!on || kind == UtilityKind.None)
            {
                return copy;
            }

            float usual = UndergroundModuleDefaults.Offset(kind);
            float offset = 0f;
            if (math.abs(usual) > 0.01f)
            {
                bool right = usual > 0f;
                int sidewalk = -1;
                for (int i = 0; i < copy.Lanes.Count; i++)
                {
                    int k = right ? copy.Lanes.Count - 1 - i : i;
                    if (copy.Lanes[k].Type.IsWalkable() || copy.Lanes[k].Type == LaneType.Planting)
                    {
                        sidewalk = k;
                        break;
                    }
                }

                // Under the outermost sidewalk; on roads without one, just inside the edge.
                float magnitude = sidewalk >= 0
                    ? math.abs(copy.LaneOffset(sidewalk))
                    : math.max(0f, copy.HalfWidth - 0.75f);
                // Keep lines of different kinds on the same side apart, as the usual offsets do.
                float spread = math.abs(usual) - 4.5f;
                magnitude = math.clamp(magnitude + spread, 0f, copy.HalfWidth - 0.2f);
                offset = right ? magnitude : -magnitude;
            }

            copy.Modules.Add(new UndergroundModule(kind, rating, offset, UndergroundModuleDefaults.Depth(kind)));
            return copy;
        }

        /// <summary>
        /// Gives buses their own lane on the kerb side. Where the road has two or more
        /// general lanes that way, the kerbmost becomes a bus lane; where it has one, a
        /// bus lane is added beside it. Off turns bus lanes back into general lanes, or
        /// removes the ones that were added.
        /// </summary>
        public static CrossSection WithBusLanes(this CrossSection section, RoadSide side, bool on)
        {
            CrossSection copy = section.Clone();
            if (!on)
            {
                // Each bus lane goes back to general traffic if it was the only lane its way, else it goes.
                for (int i = copy.Lanes.Count - 1; i >= 0; i--)
                {
                    LaneSpec lane = copy.Lanes[i];
                    if (lane.Type != LaneType.Bus || !OnSide(copy, i, side))
                    {
                        continue;
                    }

                    if (copy.Count(LaneType.Driving, lane.Direction) > 0)
                    {
                        copy.Lanes.RemoveAt(i);
                    }
                    else
                    {
                        copy.Lanes[i] = new LaneSpec(LaneType.Driving, lane.Direction, lane.Width, lane.Surface);
                    }
                }

                return copy;
            }

            foreach (bool right in Sides(side))
            {
                int kerbDriving = KerbmostDriving(copy, right, out LaneDirection direction);
                if (kerbDriving < 0 || copy.Count(LaneType.Bus, direction) > 0)
                {
                    continue;
                }

                if (copy.Count(LaneType.Driving, direction) >= 2)
                {
                    LaneSpec lane = copy.Lanes[kerbDriving];
                    lane.Type = LaneType.Bus;
                    lane.Width = Math.Max(lane.Width, LaneType.Bus.MinWidth());
                    lane.Turns = TurnMask.None;
                    copy.Lanes[kerbDriving] = lane;
                }
                else
                {
                    copy.Lanes.Insert(right ? kerbDriving + 1 : kerbDriving, new LaneSpec(LaneType.Bus, direction));
                }
            }

            return copy;
        }

        static bool OnSide(CrossSection section, int index, RoadSide side) =>
            side == RoadSide.Both || (section.LaneOffset(index) > 0f) == (side == RoadSide.Right);

        /// <summary>
        /// The general lane nearest the kerb on that side and its direction; -1 if none.
        /// Looks inward from the edge, so the result does not depend on where the centre line falls.
        /// </summary>
        static int KerbmostDriving(CrossSection section, bool right, out LaneDirection direction)
        {
            direction = right ? LaneDirection.Forward : LaneDirection.Backward;
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                int i = right ? section.Lanes.Count - 1 - k : k;
                LaneSpec lane = section.Lanes[i];
                if (lane.Type == LaneType.Median || lane.Type == LaneType.SharedLeftTurn)
                {
                    break; // Past the middle.
                }

                if (lane.Type == LaneType.Driving)
                {
                    // On a two-way road the kerb lane on this side runs this side's way.
                    direction = lane.Direction;
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Every sidewalk made the given width, in metres (at least the sidewalk minimum).</summary>
        public static CrossSection WithSidewalkWidth(this CrossSection section, float width)
        {
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                if (copy.Lanes[i].Type == LaneType.Sidewalk)
                {
                    LaneSpec lane = copy.Lanes[i];
                    lane.Width = Math.Max(width, LaneType.Sidewalk.MinWidth());
                    copy.Lanes[i] = lane;
                }
            }

            return copy;
        }

        /// <summary>
        /// Lays tram track in the middle of the road, one track each way (one only on
        /// a one-way road), with the overhead wire; or takes it out. A shared turn
        /// lane makes way for the track; a median stays between the two tracks.
        /// </summary>
        public static CrossSection WithTramTracks(this CrossSection section, bool on) => section.WithTramTracks(on, Surface.Setts);

        /// <summary>
        /// As <see cref="WithTramTracks(CrossSection, bool)"/>, the tracks laid in
        /// <paramref name="surface"/> (#1134: the corridor's surface the player
        /// chose, setts when none was), the strip between them too.
        /// </summary>
        public static CrossSection WithTramTracks(this CrossSection section, bool on, Surface surface)
        {
            CrossSection laid = section.LayTramTracks(on);
            if (on && section.Lanes.Exists(l => l.Mapped)) laid = laid.WithMappedTracks(true); // imported track laid again in another surface (#1319)
            return on && laid.Has(LaneType.LightRail) ? laid.WithTramSurface(surface) : laid;
        }

        /// <summary>Its tram track, marked as come with a city import (#1319, <see cref="LaneSpec.Mapped"/>), or as laid by a player.</summary>
        public static CrossSection WithMappedTracks(this CrossSection section, bool mapped)
        {
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                lane.Mapped = mapped && lane.Type == LaneType.LightRail;
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>
        /// The cross-section as a player rebuilds the road <paramref name="old"/> (#1319): the imported tracks it had
        /// stay imported, and no more than those. Track added to the road, or copied from an imported street, is the
        /// player's.
        /// </summary>
        public static CrossSection WithMappedTracksOf(this CrossSection section, CrossSection old)
        {
            int had = 0;
            if (old != null)
            {
                foreach (LaneSpec lane in old.Lanes)
                {
                    if (lane.Mapped) had++;
                }
            }

            int has = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Mapped) has++;
            }

            if (has <= had) return section;
            CrossSection copy = section.Clone();
            for (int i = copy.Lanes.Count - 1; i >= 0 && has > had; i--)
            {
                LaneSpec lane = copy.Lanes[i];
                if (!lane.Mapped) continue;
                lane.Mapped = false;
                copy.Lanes[i] = lane;
                has--;
            }

            return copy;
        }

        static CrossSection LayTramTracks(this CrossSection section, bool on)
        {
            CrossSection copy = section.Clone();
            copy.Lanes.RemoveAll(l => l.Type == LaneType.LightRail);
            copy.Overhead &= ~OverheadWires.TramCatenary;
            if (!on)
            {
                return copy;
            }

            int firstForward = -1, lastBackward = -1;
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneType type = copy.Lanes[i].Type;
                bool vehicles = type == LaneType.Driving || type == LaneType.Bus;
                if (vehicles && copy.Lanes[i].Direction == LaneDirection.Forward && firstForward < 0)
                {
                    firstForward = i;
                }

                if (vehicles && copy.Lanes[i].Direction == LaneDirection.Backward)
                {
                    lastBackward = i;
                }
            }

            if (firstForward < 0 && lastBackward < 0)
            {
                return copy; // No carriageway to put track in.
            }

            var backward = new LaneSpec(LaneType.LightRail, LaneDirection.Backward, 0f, Surface.Setts);
            var forward = new LaneSpec(LaneType.LightRail, LaneDirection.Forward, 0f, Surface.Setts);
            if (lastBackward < 0)
            {
                copy.Lanes.Insert(firstForward, forward);
            }
            else if (firstForward < 0)
            {
                copy.Lanes.Insert(lastBackward + 1, backward);
            }
            else
            {
                // Between the two directions: after the last backward lane and anything in the middle.
                int middle = lastBackward + 1;
                if (middle < copy.Lanes.Count && copy.Lanes[middle].Type == LaneType.SharedLeftTurn)
                {
                    copy.Lanes.RemoveAt(middle);
                    firstForward--;
                }

                copy.Lanes.Insert(firstForward, forward);
                copy.Lanes.Insert(middle, backward);
            }

            copy.Overhead |= OverheadWires.TramCatenary;
            return copy;
        }

        /// <summary>
        /// The tram corridor (#1134): the run of strips from the first tram track
        /// to the last, both tracks and every strip between them where nothing
        /// drives (a median, planting or a buffer). Strips outside the outer
        /// tracks are not part of it. False when the road has no tram track, or
        /// when something other than track and such strips lies between them
        /// (traffic lanes between two tracks: each track then is its own).
        /// </summary>
        public static bool TramCorridor(this CrossSection section, out int first, out int last)
        {
            first = -1;
            last = -1;
            if (section == null)
            {
                return false;
            }

            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type != LaneType.LightRail) continue;
                if (first < 0) first = i;
                last = i;
            }

            if (first < 0)
            {
                return false;
            }

            for (int i = first; i <= last; i++)
            {
                if (!InCorridor(section.Lanes[i].Type))
                {
                    first = last = -1;
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether the strip at <paramref name="index"/> is part of the road's tram corridor (<see cref="TramCorridor"/>).</summary>
        public static bool InTramCorridor(this CrossSection section, int index) =>
            section.TramCorridor(out int first, out int last) && index >= first && index <= last;

        /// <summary>Whether a strip of this type can be part of a tram corridor: track, or a strip nothing drives on.</summary>
        static bool InCorridor(LaneType type) =>
            type == LaneType.LightRail || type == LaneType.Median || type == LaneType.Planting || type == LaneType.Buffer;

        /// <summary>
        /// What the tram corridor is paved with: the surface of its first track
        /// (null when the road has no tram track). The corridor's choice of the
        /// road tool and the lane editor shows it lit.
        /// </summary>
        public static Surface? TramSurface(this CrossSection section)
        {
            if (section == null) return null;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.LightRail) return section.Lanes[i].Surface;
            }

            return null;
        }

        /// <summary>
        /// Paves the whole tram corridor with <paramref name="surface"/> (#1134):
        /// every tram track of the road, and the strips between two of them.
        /// Where the tracks are apart (traffic lanes between them), each track
        /// is paved and nothing else. Unchanged without tram track.
        /// </summary>
        public static CrossSection WithTramSurface(this CrossSection section, Surface surface)
        {
            CrossSection copy = section.Clone();
            bool corridor = copy.TramCorridor(out int first, out int last);
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                if (lane.Type != LaneType.LightRail && !(corridor && i > first && i < last))
                {
                    continue;
                }

                lane.Surface = surface;
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>
        /// The section as it is drawn in a tunnel (#1679): nothing grows without daylight, so tram track
        /// in grass and planted strips lie on a concrete slab there. The same section when it has no grass.
        /// </summary>
        public static CrossSection InTunnel(this CrossSection section)
        {
            if (!section.Lanes.Exists(l => l.Surface == Surface.Grass)) return section;
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                if (lane.Surface != Surface.Grass) continue;
                lane.Surface = Surface.Concrete;
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>
        /// Sets the gauge of the road's tram track, millimetres: 1435 for standard gauge, 0 for a central guide rail (#1307).
        /// Guided trams are narrower, so a track strip of the usual width becomes <see cref="Rail.CentralRail.LaneMetres"/>
        /// wide with a central guide rail, and gets its width back with rails (#1284). A strip the player made another
        /// width keeps it.
        /// </summary>
        public static CrossSection WithTrackGauge(this CrossSection section, int gaugeMm)
        {
            CrossSection copy = section.Clone();
            bool was = Rail.CentralRail.Is(copy.TrackGaugeMm), becomes = Rail.CentralRail.Is(gaugeMm);
            copy.TrackGaugeMm = gaugeMm;
            if (was == becomes)
            {
                return copy;
            }

            CrossSection preset = RoadPresets.Get(copy.Id);
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                if (lane.Type != LaneType.LightRail) continue;
                float rails = RailsWidth(preset, copy, i);
                if (Math.Abs(lane.Width - (becomes ? rails : Rail.CentralRail.LaneMetres)) > 0.011f) continue;
                lane.Width = becomes ? Math.Min(rails, Rail.CentralRail.LaneMetres) : rails;
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>How wide a tram track's strip with rails is: as in the preset the road was built from (3.3 m on ballast), else the usual.</summary>
        static float RailsWidth(CrossSection preset, CrossSection section, int lane)
        {
            if (preset != null && preset.Lanes.Count == section.Lanes.Count && preset.Lanes[lane].Type == LaneType.LightRail && !Rail.CentralRail.Is(preset.TrackGaugeMm))
            {
                return preset.Lanes[lane].Width;
            }

            return LaneType.LightRail.DefaultWidth();
        }

        /// <summary>Strings wires over the road or takes them down.</summary>
        public static CrossSection WithOverhead(this CrossSection section, OverheadWires wires, bool on)
        {
            CrossSection copy = section.Clone();
            copy.Overhead = on ? copy.Overhead | wires : copy.Overhead & ~wires;
            return copy;
        }

        /// <summary>The road with its street lamps on the whole way or off (issue #435).</summary>
        public static CrossSection WithStreetLights(this CrossSection section, bool on)
        {
            CrossSection copy = section.Clone();
            copy.Unlit = !on;
            return copy;
        }

        /// <summary>The road with its street lamps the whole way, none, or automatic (issue #1146).</summary>
        public static CrossSection WithLamps(this CrossSection section, LampChoice lamps)
        {
            CrossSection copy = section.Clone();
            copy.Lamps = lamps;
            return copy;
        }

        /// <summary>
        /// Puts up noise walls along one or both edges, or takes them down
        /// (issue #111). <paramref name="height"/> in metres; 0 keeps the
        /// height the road had (or the default).
        /// </summary>
        public static CrossSection WithNoiseWalls(this CrossSection section, RoadSide side, bool on, float height = 0f)
        {
            CrossSection copy = section.Clone();
            NoiseWallSides sides = side switch
            {
                RoadSide.Left => NoiseWallSides.Left,
                RoadSide.Right => NoiseWallSides.Right,
                _ => NoiseWallSides.Both,
            };
            copy.NoiseWalls = on ? copy.NoiseWalls | sides : copy.NoiseWalls & ~sides;
            if (height > 0f)
            {
                copy.NoiseWallHeight = height;
            }

            if (copy.NoiseWalls == NoiseWallSides.None)
            {
                copy.NoiseWallHeight = 0f;
            }

            return copy;
        }

        /// <summary>Lays the bays of every parking strip out parallel, angled or perpendicular to the kerb; the strips widen or narrow to fit.</summary>
        public static CrossSection WithParkingLayout(this CrossSection section, ParkingLayout layout) =>
            section.WithParkingLayout(RoadSide.Both, layout);

        /// <summary>
        /// Lays the bays of one side's parking strips (or both sides') out
        /// parallel, angled or perpendicular to the kerb (#585); those strips
        /// widen or narrow to fit, the other side's stay as they are.
        /// </summary>
        public static CrossSection WithParkingLayout(this CrossSection section, RoadSide side, ParkingLayout layout)
        {
            CrossSection copy = section.Clone();
            copy.SetKerb(side, k =>
            {
                k.Layout = layout;
                return k;
            });

            // Which side each strip is on, before any of them changes width.
            var right = new bool[copy.Lanes.Count];
            for (int i = 0; i < right.Length; i++)
            {
                right[i] = copy.IsRightOfMiddle(i);
            }

            float width = KerbParking.StripWidth(layout);
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                if (copy.Lanes[i].Type == LaneType.Parking && OnSide(side, right[i]))
                {
                    LaneSpec lane = copy.Lanes[i];
                    lane.Width = width;
                    copy.Lanes[i] = lane;
                }
            }

            return copy;
        }

        /// <summary>Reserves <paramref name="perHundred"/> kerb bays per 100 m for a special use (disabled drivers, charging, loading, taxis, police, ambulances); 0 takes the reservation away.</summary>
        public static CrossSection WithReservedBays(this CrossSection section, BayUse use, int perHundred) =>
            section.WithReservedBays(RoadSide.Both, use, perHundred);

        /// <summary>Reserves bays for a use along one side's kerb, or both (#585); 0 takes the reservation away.</summary>
        public static CrossSection WithReservedBays(this CrossSection section, RoadSide side, BayUse use, int perHundred)
        {
            CrossSection copy = section.Clone();
            copy.SetKerb(side, k => k.With(use, perHundred));
            return copy;
        }

        /// <summary>Chooses the charger at one side's charging bays, or both sides' (#585).</summary>
        public static CrossSection WithCharger(this CrossSection section, RoadSide side, ChargerKind charger)
        {
            CrossSection copy = section.Clone();
            copy.SetKerb(side, k =>
            {
                k.Charger = charger;
                return k;
            });
            return copy;
        }

        /// <summary>Whether a strip right of the middle (or left of it) is on <paramref name="side"/>.</summary>
        static bool OnSide(RoadSide side, bool right) => side == RoadSide.Both || (side == RoadSide.Right) == right;

        // ------------------------------------------------------------ helpers

        /// <summary>
        /// The direction a new strip of the type gets next to the strip at
        /// <paramref name="neighbourIndex"/>: directed strips run with the nearest
        /// one-way strip (scanning out from the neighbour), else with the traffic on
        /// their side of the middle (<paramref name="rightOfMiddle"/>); others run both ways.
        /// </summary>
        static LaneDirection DirectionFor(LaneType type, IReadOnlyList<LaneSpec> lanes, int neighbourIndex, bool rightOfMiddle)
        {
            if (!LaneStripChoices.Directed(type))
            {
                return LaneDirection.Both;
            }

            for (int d = 0; d < lanes.Count; d++)
            {
                foreach (int i in new[] { neighbourIndex - d, neighbourIndex + d })
                {
                    if (i >= 0 && i < lanes.Count && LaneStripChoices.Directed(lanes[i].Type) && lanes[i].Direction != LaneDirection.Both)
                    {
                        return lanes[i].Direction;
                    }
                }
            }

            return rightOfMiddle ? LaneDirection.Forward : LaneDirection.Backward;
        }

        static bool[] Sides(RoadSide side) => side switch
        {
            RoadSide.Left => new[] { false },
            RoadSide.Right => new[] { true },
            _ => new[] { false, true },
        };

        static bool IsOuterStrip(LaneType type) =>
            type == LaneType.Sidewalk || type == LaneType.Planting || type == LaneType.Shoulder || type == LaneType.Buffer;

        /// <summary>Index where a kerb lane goes on that side: just inside the outer strips.</summary>
        static int OuterEdgeIndex(CrossSection section, bool right)
        {
            if (right)
            {
                int i = section.Lanes.Count;
                while (i > 0 && IsOuterStrip(section.Lanes[i - 1].Type))
                {
                    i--;
                }

                return i;
            }

            int k = 0;
            while (k < section.Lanes.Count && IsOuterStrip(section.Lanes[k].Type))
            {
                k++;
            }

            return k;
        }

        /// <summary>Lane of a type in the half of the road on that side, the outermost one; -1 if none.</summary>
        static int FindOnSide(CrossSection section, LaneType type, bool right)
        {
            if (right)
            {
                for (int i = section.Lanes.Count - 1; i >= 0; i--)
                {
                    if (section.Lanes[i].Type == type && section.LaneOffset(i) > 0f)
                    {
                        return i;
                    }
                }

                return -1;
            }

            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == type && section.LaneOffset(i) < 0f)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Direction of the nearest vehicle lane, so parking and cycle lanes run with the traffic beside them.</summary>
        static LaneDirection NearestTravelDirection(CrossSection section, int at, bool right)
        {
            if (right)
            {
                for (int i = at - 1; i >= 0; i--)
                {
                    if (section.Lanes[i].Type.IsForMovingVehicles())
                    {
                        return section.Lanes[i].Direction;
                    }
                }
            }
            else
            {
                for (int i = at; i < section.Lanes.Count; i++)
                {
                    if (section.Lanes[i].Type.IsForMovingVehicles())
                    {
                        return section.Lanes[i].Direction;
                    }
                }
            }

            return right ? LaneDirection.Forward : LaneDirection.Backward;
        }
    }
}
