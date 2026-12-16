# Fictional pickup (visual model)

A made-up full-size crew-cab pickup, built entirely by code (`Editor/FictionalPickupBuilder.cs`).
No downloaded model, no AI service, no licence or credit needed. No real brand names, logos or badges.

Looks only: no physics, no scripts. The driving truck (`Assets/_Project/Prefabs/Pickup.prefab`) is untouched.

## View it
- In the Project window open `Assets/_Project/Art/Vehicles/Pickup` and double-click `PickupVisual.prefab`.
- Or drag `PickupVisual.prefab` into a scene.

## Rebuild it
Menu **Offroad > Art > Build Fictional Pickup Model**. Meshes and prefabs are rewritten; materials that already
exist are kept, so a colour you changed in `Materials/` survives a rebuild. To change the paint, edit
`Materials/PickupPaint.mat` (Base Color).

## Size
Same numbers as the driving prefab: 3.68 m wheelbase, 1.72 m track, 815 mm tall 275 mm wide tyres on 18 inch rims,
about 6.0 m long and 2.0 m wide (2.55 m over the mirrors), about 2.0 m tall to the roof lamps. Origin on the ground under the middle of the
wheelbase, +Z forward, +X to the truck's right.

## Parts (each its own object, so they can be removed or opened)
| Object | Pivot |
|---|---|
| Body (cab, fenders, bed, flares, rocker) | centre |
| Hood | rear edge hinge: rotate X negative to open |
| DoorFL, DoorRL, DoorFR, DoorRR (with their side glass; front doors carry the mirrors) | front edge hinge: left doors open with Y positive, right doors with Y negative |
| Tailgate | bottom hinge: rotate X negative to drop |
| BumperFront, BumperRear, Grille | centre |
| HeadlampL/R, TaillampL/R, StepL/R | centre |
| Chassis (frame, axles, tank, exhaust), EngineBay | centre |
| Wheels/WheelFL..RR, each with **Tyre** and **Rim** | wheel centre |

## Wheels
`PickupWheel.prefab` is one wheel with `Tyre` and `Rim` as separate meshes, so a different tyre size or type can
replace just the tyre. The wheel is made for the right side (rim face toward +X); left wheels are the same wheel
turned 180 degrees around Y. Axle along X, radius 0.407 m, width 0.275 m.
