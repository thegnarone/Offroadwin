# Soil sheet: the micro truck

Measured by `SoilSheetTest` on the stock micro truck (740 kg, stock tyres, 35 psi unless noted), flat out with no driver skill. Rerun the test after tuning to refresh this sheet.

## Test strips (35 m flat, then a 5 degree climb), 12 s flat out from a standstill

| Soil | Mode | Top speed | Distance | Height gained | Avg sinkage | Avg slip | Result |
|---|---|---|---|---|---|---|---|
| Pavement | 2H | 59 km/h | 146 m | 10.0 m | 0.0 cm | 6% | climbs well |
| Pavement | 4H | 59 km/h | 147 m | 10.1 m | 0.0 cm | 7% | climbs well |
| Gravel | 2H | 45 km/h | 105 m | 6.3 m | 0.1 cm | 19% | climbs well |
| Gravel | 4H | 55 km/h | 136 m | 9.1 m | 0.1 cm | 14% | climbs well |
| Hardpack | 2H | 55 km/h | 127 m | 8.3 m | 0.0 cm | 10% | climbs well |
| Hardpack | 4H | 58 km/h | 144 m | 9.8 m | 0.0 cm | 8% | climbs well |
| Grass | 2H | 23 km/h | 49 m | 1.5 m | 0.0 cm | 32% | climbs slowly |
| Grass | 4H | 40 km/h | 97 m | 5.7 m | 0.0 cm | 40% | climbs well |
| LooseDirt | 2H | 22 km/h | 42 m | 0.9 m | 0.7 cm | 34% | struggles |
| LooseDirt | 4H | 42 km/h | 101 m | 6.0 m | 0.3 cm | 37% | climbs well |
| Sand | 2H | 1 km/h | 1 m | 0.0 m | 7.8 cm | 48% | stuck |
| Sand | 4H | 31 km/h | 77 m | 4.0 m | 1.9 cm | 29% | climbs well |
| Sand | 4H, aired down to 15 psi | 32 km/h | 88 m | 4.9 m | 1.2 cm | 21% | climbs well |
| Mud | 2H | 1 km/h | 1 m | 0.0 m | 3.3 cm | 48% | stuck |
| Mud | 4H | 13 km/h | 33 m | 0.1 m | 1.5 cm | 69% | struggles |
| Clay | 2H | 1 km/h | 1 m | 0.0 m | 5.5 cm | 50% | stuck |
| Clay | 4H | 2 km/h | 5 m | 0.0 m | 5.3 cm | 95% | struggles |
| Snow | 2H | 1 km/h | 2 m | 0.0 m | 10.0 cm | 50% | stuck |
| Snow | 4H | 32 km/h | 68 m | 3.2 m | 3.0 cm | 58% | climbs well |
| Ice | 2H | 17 km/h | 33 m | 0.1 m | 0.0 cm | 31% | struggles |
| Ice | 4H | 30 km/h | 70 m | 3.3 m | 0.0 cm | 52% | climbs well |

## Hill ramps, 4H flat out

Dirt ramps (hardpack) on the south face, rock on the east face. Height of the hill top: 20 m. A slope needs grip of at least tan(angle) to hold: 15° 0.27, 25° 0.47, 35° 0.70, 45° 1.00.

| Ramp | From a standstill | With a 25 m run-up |
|---|---|---|
| Dirt 15° | makes it | makes it |
| Rock 15° | makes it | makes it |
| Dirt 25° | stops at 14.9 m | stops at 14.7 m |
| Rock 25° | stops at 15.5 m | stops at 13.6 m |
| Dirt 35° | stops at 1.9 m | stops at 1.0 m |
| Rock 35° | stops at 3.2 m | stops at 1.4 m |
| Dirt 45° | stops at 0.0 m | stops at 0.0 m |
| Rock 45° | stops at 0.0 m | stops at 0.0 m |

## Washboard (east side of the loop)

| Speed | Body bounce (vertical speed, RMS) | Wheels in the air | Grip lost |
|---|---|---|---|
| 15 km/h | 0.34 m/s | 4% | 24% |
| 35 km/h | 0.16 m/s | 11% | 16% |

## Cost of changing the ground

Over 536 s of driving: 25668 ground updates, 0.44 ms each on average (heights and collider 0.06 ms, paint 0.39 ms); 33 full terrain tidy-ups, 23.1 ms each. Measured in the editor in batch mode, so a built game is faster.
