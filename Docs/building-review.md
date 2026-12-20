# Building system review (December 2026)

A read-only review of how building worked before the foundation work, and the plan that came out of it. Kept so later steps can check back against it. Step 1 (one rulebook for hands, the drawing screen and the host) is done: see the note at the end.


## 1. How building works today (facts)

**Data model**
- A build is a `Blueprint`: name, paint and a flat `List<PartPlacement>` (`Scripts/Vehicle/Parts/Blueprint.cs:47-65`).
- A `PartPlacement` is a part id string, one position, a condition, plus `end` and `size` used only by beams, and a `welded` bool (`Blueprint.cs:12-39`).
- There is no rotation, no stable part id and no joint list. Steel versus timber is inferred from diameter: `IsWood(d) => d > 0.07f` (`Blueprint.cs:241`).
- The live copy is a JSON string on `VehicleAssembly.blueprintJson`, re-parsed on every access (`VehicleAssembly.cs:37,42`). Each `VehiclePart` carries `index`, its position in that list (`VehicleAssembly.cs:12`).

**Three ways to change a build**
1. **Lift slots, for factory trucks.** `GarageBuilder.Drop` and `Work` use fixed `BuildSlots` and a local bolt-progress dictionary (`Scripts/Garage/GarageBuilder.cs:~328-412`, `Blueprint.cs:165-206`).
2. **Draw mode, for the stand on the lift.** `AddTube`, `AddPart` and `RemoveAt` in `Scripts/Garage/GarageBuilder.Draw.cs:~327-382` edit the blueprint directly and pay from `MaterialStock` and `PartsBin`.
3. **Live hand building.** `SalvageHands.Build.cs` aims with `BuildRules.Spot`, `BeamPoint` and `Pointed`, then sends a `BuildOp` (Add, TakeOff, Beam, Weld) through `LiveBuild.Ask`, which calls `LiveBuild.Apply` and `BuildRules.Do` (`Scripts/Building/LiveBuild.cs:82-133`, `BuildRules.cs:351-385`).

Which path applies is decided by the vehicle's name: `IsDrawn(v) => IsStand(v)`, and `IsStand` is `v.name.StartsWith("Stand ")` (`GarageBuilder.Draw.cs:31`, `GarageBuilder.cs:~229`).

**Physics**
- Every change calls `VehicleFactory.Rebuild`, which destroys all child objects and reassembles the vehicle (`VehicleFactory.cs:88-111`).
- It stays one Rigidbody. Mass, centre of mass and inertia are summed from parts treated as boxes (`VehicleAssembly.cs:45-75`).
- Exactly 2 axles and 4 wheels are required (`VehicleFactory.cs:135-149`), mapped to `frontLeft`, `frontRight`, `rearLeft`, `rearRight` (`VehicleFactory.cs:232-263`).
- Engine numbers are copied field by field into `PickupTruck` (`VehicleFactory.cs:271-289`).
- `TackStress` drops a random unwelded beam that nothing hangs on when the whole body is jolted (`TackStress.cs:54-78`).
- `WoodStress` gives each timber a heuristic share of the whole-body load (`WoodStress.cs:43-67,84`).

**Co-op and saving**
- Hand building: the guest sends the `BuildOp` as JSON with a ticket, the host applies it and answers (`Scripts/Net/CoopLiveBuild.cs:28-61`).
- Every rebuild then broadcasts the whole blueprint JSON, and the host keeps the latest for late joiners (`Scripts/Net/CoopBuild.cs:81-111,169-173`).
- Lift and draw changes are made on the builder's own PC and pushed whole. The host accepts them only from the driver or from itself (`CoopBuild.cs:91-99`).
- Guests are refused the drawing board (`GarageBuilder.cs:129`).
- `MaterialStock` and `PartsBin` are per-PC statics (`MaterialStock.cs:11-13`, `PartsBin.cs:8-10`).
- Saving stores each vehicle's blueprint JSON, seed, pose and fuel, plus stock and bin (`Scripts/Saving/SaveData.cs:53`, `SaveGame.cs:193-197,327-343`). `Blueprint` has no version field.

## 2. Problems

### Foundation

**F1. Draw mode duplicates the rulebook and has drifted.**
`BuildRules` says the hand, the drawing screen and the host all go by the same rules (`BuildRules.cs:24-27`), but draw mode never calls it.
- Draw.cs has its own `AxleFits` (~177), `FreeHubs` (~200), `Normalise` (~274, a copy of `BuildRules.Tidy` at 336), `TubeOk` (~307), `Mirror`, `SnapSpots` and constants (34-36, versus `BuildRules.cs:31`).
- `AddPart` does no `Fits` check, so the 110 kg two-person rule and the "sits on a beam" rule are skipped.
- `RemoveAt` does no `HeldBy` check, so you can erase the rail an axle clamps to. Hand building refuses that (`BuildRules.cs:304-321`).
- Snapping differs: pixels in draw, metres on foot.

**F2. Three size limits for the same stand.**
- `LiveBuild.HalfLong` is 2.5 or 3.25 (`LiveBuild.cs:48`).
- `WhyNotBeam` hard-codes 3.3 (`BuildRules.cs:292`).
- Draw uses `GridFront`/`GridBack` of Â±2.5 (`Draw.cs:36`).

"Bigger bays allow larger builds" needs one number that belongs to the bay.

**F3. Two authority models in co-op.**
Hand ops are host-applied. Lift and draw are builder-applied whole-blueprint pushes, which is why guests are locked out of drawing. Also:
- `op.help` is trusted from the client (`BuildRules.cs:20,104`).
- The truck index travels as a byte.

**F4. No stable identity for parts.**
- Ops find parts by "same id and same position" (`BuildRules.cs:39,372`).
- Stress code uses list indices that `Shed` renumbers (`VehicleAssembly.cs:78-96`).
- The lift keys bolts by a formatted position string (`GarageBuilder.cs:~367`).

All of this breaks once two identical parts can share a spot, parts can move, or joints need to refer to parts.

**F5. The source of truth is a JSON string.**
Three ad hoc caches sit around it: `SalvageHands.read` (`SalvageHands.Build.cs:184-194`), `LiveBuild.counted` (`LiveBuild.cs:209-217`), and a re-parse in each stress event. Wear lives on `VehiclePart` and is copied back by `LoadBlueprint` and `WoodStress.Remember`.

**F6. A new part kind touches many files.**
`PartKind` switches or comparisons appear in:

| File | Count |
|---|---|
| `BuildRules.cs` | 11 |
| `VehicleFactory.cs` | 9 |
| `MaterialStock.cs` | 8 |
| `GarageBuilder.cs` | 7 |
| `GarageBuilder.Draw.cs` | 7 |
| `PartLooks.cs` | 5 |
| `BuildCard.cs` | 4 |

Also the `DrawTool` enum (`Draw.cs:24`) and hand-written strings such as `Plain()` and "four tanks" (`BuildRules.cs:96,117`). Beams are special-cased by `IsTube` in 14 files.

**F7. Joint type is a bool on the part.**
- Weld is all-or-nothing for the whole machine and marks wheels and engines as welded too (`BuildRules.cs:378-381`).
- Bolt and tack are not distinguished in data.
- Only beams ever read the flag (`BuildRules.cs:324`, `SalvageHands.Build.cs:214`).

**F8. Physics does not follow the build in several places.**
- Beams need not touch anything. `WhyNotBeam` has no connection check (`BuildRules.cs:289-296`) and a grep found no connectivity code. A floating bar is still part of the rigid body.
- Axle height and track come from the catalogue, not from the rails it clamps to. Rails anywhere from 0.2 to 1.0 m high give the same ride (`BuildRules.cs:54-66`, `VehicleFactory.cs` `MakeWheel`).
- Tack failure picks a random spare beam (`TackStress.cs:62`). Steel never bends. Timber load is a share heuristic. A stress view built on this would show invented numbers.
- Exactly two axles and four wheels, a mirror plane fixed at x = 0, and no part rotation.

**F9. The full rebuild on every op has side effects.**
- It releases the winch rope (`VehicleFactory.cs:95`).
- It replaces every collider, so held parts must re-ignore collisions every 0.5 s (`SalvageHands.Build.cs:116`).
- Cost grows with part count.

**F10. Test coverage is thin at the core.**
`BuildRules` is nearly pure logic but has no fast tests. Building is covered only by long PlayMode scenarios (`LiveBuildTest`, `DrawBuildTest`, `GarageTest`, `GaragePadTest`, `ScrapBuildTest`, `WoodTest`). The EditMode folder holds only `SoilAndGroundTests.cs`.

### Feel and UX (my inferences from the code, not playtested)

- **U1.** Hand building has no undo, no stretch and no height control. Draw mode has all three (`GarageBuilder.Undo.cs`, `GarageBuilder.Stretch.cs`, Q/E levels). The more physical mode is the weaker tool.
- **U2.** On foot, a beam's end plane is chosen by which way you look (`BuildRules.cs:263-266`), and a first point in the air only lands on the rail-height grid (`BuildRules.cs:255-262`). This is likely hard to predict.
- **U3.** Welding is a 4 second hold at a machine up to 13 m away that welds everything (`LiveBuild.cs:166-172,195-207`). You do not weld the joint you are looking at.
- **U4.** A held beam is an abstract state with a 22 m leash, paid from stock on placement and refunded straight to stock (`SalvageHands.Build.cs:288-337,262-268`). This is at odds with "materials are physical and hauled".
- **U5.** Parts cannot be turned. A seat or engine always faces forward.
- **U6.** A guest's success callback can run before the new blueprint arrives, so its "stands on its own wheels" check reads stale data (`SalvageHands.Build.cs:247-249`).

## 3. Prioritised changes, staged

Each step keeps solo, scratch and co-op working.

**Step 1: one rulebook and one door** (size M, low risk)
- Draw mode sends `BuildOp`s through `LiveBuild.Ask` and deletes its copies of the rules (F1).
- Stock and bin payment stays on the asker's side, as the hand path already does.
- One `BuildLimits` struct per bay, passed into the rules (F2).
- Guests may then draw, so remove the refusal at `GarageBuilder.cs:129` (F3).
- Add a `Move` op for stretch.
- Leave the factory-truck lift slots alone for now.
- Proof: new EditMode tests for `BuildRules` (fits, held-by, tidy, beam limits), existing `DrawBuildTest` and `LiveBuildTest` unchanged and green, plus a co-op check that a guest draws a beam and both PCs end with identical JSON.

**Step 2: a real in-memory build with stable ids** (size M, medium risk because it touches save and net formats)
- Add `Blueprint.version`, `PartPlacement.id` (never reused), a `rotation` field (unused at first) and an explicit `material` field in place of the diameter test.
- `VehicleAssembly` holds the parsed object plus a change counter. JSON is only for save and network.
- Ops, `Shed`, stress and bolt keys go by id (F4, F5).
- Migrate old saves on load.
- Proof: `SaveTest` loading a pre-change save; an EditMode round-trip test; removing one of two identical parts.

**Step 3: one place to register a part kind** (size M, low risk)
- A `MountRule` per kind in or beside `PartCatalog`: where it mounts (on a beam, on an axle end, on an axle, across two rails), how many are allowed, what must come off first, aim point, plain name, scrap make-up.
- `BuildRules.Fits`, `Spot`, `HeldBy` and `Pointed`, the draw tools and `Scrap.MadeOf` read that table instead of switching (F6).
- Proof: a test that adds a dummy kind with one catalogue entry and bolts it on with no other file changed.

**Step 4: joints** (size L, medium to high risk; do after steps 1 to 3)
- Blueprint gains `joints`: part a, part b, point, type (Bolt, Tack, Weld). Migrate from touching beam ends and from the `welded` flag (F7).
- Rule: everything must trace back through joints to the frame, so no floating beams. Taking a piece off drops whatever it alone was holding as loose parts.
- Weld per joint, at the joint, with the torch (U3).
- Stress: the load on a joint is the weight hanging beyond it times the jolt felt. The weakest overloaded joint fails, replacing the random pick and feeding a stress view with true numbers.
- Axle height taken from its rails (F8).
- Proof: EditMode graph tests (connectivity, what falls off); a PlayMode drop test where the overloaded tacked joint, not a random one, lets go, with the same result on host and guest.

**Step 5: feel** (sizes S to M each; can interleave after step 1)
- Undo for hand building as inverse ops on the host (U1).
- Add or remove only the changed part object instead of a full rebuild; keep the rope (F9).
- A height or depth nudge and clearer plane choice for beams on foot (U2).
- Turn a held part in 90 degree steps (U5).
- Run the guest callback after the blueprint arrives (U6).
- Proof: `LiveBuildTest` extensions; a test that a winch rope survives a bolt-on.

**Later, not now**
- Any number of axles and wheels (`PickupTruck` has four fixed wheels).
- Generic power sources.
- Tanks from enclosed volume.
- Several bodies with hinges.
- Host-owned shared stock.
- A physical carried beam (U4).
- Sending ops rather than whole-blueprint JSON as builds get large.
- Folding the factory-truck lift slots into the same op path.

## 4. Summary for Kyle

Right now the game has three separate ways to build: the lift with fixed spots, the drawing screen, and building by hand. Each has its own copy of the rules, so they already disagree. For example, the drawing screen lets you erase a rail that an axle is hanging on, and building by hand does not. A build is stored as a plain list of parts with no record of what is joined to what, so a bar can float in mid air, welding is one switch for the whole machine, and when something shakes loose the game picks a bar at random instead of the one under the most strain. My advice is to fix the base in four steps. First, make all building go through one set of rules, which also lets friends use the drawing screen. Second, give every part its own permanent number so the game can always tell parts apart. Third, describe each kind of part in one place so adding a new kind is one entry instead of edits in a dozen files. Fourth, record the joints themselves, each one bolted, tacked or welded, so that parts must connect, you weld the joint you are looking at, and breakage comes from real load. After that the fun parts, such as undo while building by hand, turning parts and a strain view, sit on something solid.

## Progress

- **Step 1, done:** the drawing screen sends BuildOps through LiveBuild.Ask like hands do, its own copies of the rules are gone, one BuildLimits sets the room on the stand, there is a Move op for stretching and a Whole op for undo, and guests in co-op can draw on the stand. EditMode tests: Tests/EditMode/BuildRulesTests.cs.
- **Step 2, done:** every placement has an `id` that lives as long as the build, beams record `material` (steel or timber), parts keep a `turn`, and blueprints carry a `version`; old saves are brought up to date as they load (Blueprint.Stamp). Tests: Tests/EditMode/BlueprintTests.cs.
- **Step 3, done:** Building/MountRules.cs is the one table of how each kind of part goes on (rails, hub, on an axle, on a beam), how many a build may have, what it carries and what it is made of. BuildRules, the drawing screen's bin and hover, and the grinder all read it; a new kind is one line (test: ANewKindOfPartIsOneLine).
- **Step 4, in progress:** Building/Joinery.cs. Joints are worked out from the shape of the build after every change and kept in the blueprint (`joints`), each one Bolt, Tack, Weld or Broken. New steel is tacked, timber and parts are bolted. Each joint carries its share plus whatever hangs on it alone; in a knock the one working hardest for its strength gives (TackStress), and only beams that hung on it alone fall off. The welder welds tacks and broken steel; by hand, a wrench bolts tacked steel or puts a new bolt in a broken bolted joint, and an axe and a 2 kg board mend split timber; broken tacks and welds go back to the shop. Drawing screen: joints shown by kind, V for the stress view. Scratch start points you at old planks first (wood frame first, steel later). Tests: Tests/EditMode/JoineryTests.cs. Not yet: axle height from its rails.
- **Step 5, done (2026-12-20):** parts turn in quarter turns before bolting (R by hand, F on the drawing screen; the footprint turns with them), scroll while holding a length raises where a beam starts in open air, and a change that only touches beams (lay, take off, stretch, weld, bolt, mend) remakes just those beams on every PC (VehicleFactory.Patch), so a hooked winch rope and the rest stay put. Undo by hand was left out: taking a piece off already gives back what it cost. Also: looking up while carrying lifts the thing higher (Kyle, for the grinder). Not done: axle height from its rails.
