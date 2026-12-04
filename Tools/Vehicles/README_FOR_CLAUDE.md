# Cyclaw — 10 Authentic Japanese 3D Street Vehicles Handoff Guide (For Claude)

This folder (`Tools/Vehicles/`) contains **10 real-world inspired Japanese 3D traffic vehicles** built in **Blender 5.2.3 LTS** to replace/upgrade the procedural rounded-box vehicles in `Assets/Scripts/World/TrafficCar.cs` (and optionally static parked cars in `KoganeiTown.cs`).

> **Status:** Staged cleanly OUTSIDE Unity's `Assets/` directory. Ready for import into `Assets/Art/Vehicles/`.

---

## 1. Vehicle Lineup & `TrafficCar.cs` Mapping

| ID | Display Name | `TrafficCar.cs` Slot | Length × Width (m) | Wheel Radius (m) | Recolor `BodyPaint`? | Has Siren (`SirenL`/`SirenR`) |
|---|---|---|---:|---:|:---:|:---:|
| `01_JP_Compact_Hatch` | Japanese Compact Hatchback (Yaris/Fit) | `Normal kind=0` | `3.92 × 1.68` | `0.305` | Yes (any of `Paints[]`) | No |
| `02_JP_Kei_TallWagon` | Japanese Kei Tall Wagon (N-BOX/Spacia) | `Normal kind=1` | `3.38 × 1.48` | `0.285` | Yes (keeps white roof!) | No |
| `03_JP_Kei_Truck` | Japanese Kei Mini Truck (軽トラ) | `Normal kind=2` | `3.36 × 1.48` | `0.275` | Optional (classic white) | No |
| `04_JP_Minivan_MPV` | Japanese Family Minivan (Alphard/Serena) | `Normal kind=3` | `4.56 × 1.80` | `0.335` | Yes (any of `Paints[]`) | No |
| `05_JP_Police_Crown` | Tokyo Police Patocar (Toyota Crown) | `CarKind.Police` | `4.46 × 1.76` | `0.320` | No (fixed Panda livery) | Yes (Red alternating) |
| `06_JP_Ambulance_HiMedic` | Tokyo Ambulance (Toyota HiMedic) | `CarKind.Ambulance` | `5.30 × 1.88` | `0.360` | No (fixed EMS livery) | Yes (Red alternating) |
| `07_JP_Fire_Pumper` | Japanese Municipal Fire Engine | `CarKind.FireEngine` | `5.90 × 1.92` | `0.400` | No (fixed Fire Red) | Yes (Red alternating) |
| `08_JP_Garbage_Packer` | Japanese Refuse Packer Truck | `CarKind.Garbage` | `5.75 × 1.88` | `0.380` | No (fixed Green/White) | Yes (Amber flashing) |
| `09_JP_Tokyo_Taxi` | Tokyo JPN TAXI (Bonus!) | `Normal` extra pool | `4.40 × 1.70` | `0.315` | No (fixed Koiai Indigo) | No |
| `10_JP_Delivery_Van` | Japanese Parcel Delivery Van (Bonus!) | `Normal` extra pool | `4.76 × 1.76` | `0.340` | No (fixed Courier livery) | No |

All specs are also stored in machine-readable JSON: `Tools/Vehicles/vehicles_manifest.json`.

---

## 2. Coordinate System, Scale & Node Hierarchy

* **Units & Orientation:** Real-world meters (`scale = 1.0`), tires touching ground at `Y = 0` in Unity, facing **`+Z` forward, `+Y` up, `+X` right** directly after Unity FBX import.
* **Exact Hierarchy (Identical Across All 10 Vehicles):**

```text
Vehicle_XX_<Name>           (Root at 0,0,0; ground contact Y=0)
├── Body                    (Suspend/pitch pivot -> bind to TrafficCar._body!)
│   ├── BodyPaint           (MESH — single material `CarPaint_#HEX` -> swap for random car colors!)
│   ├── BodyDetails         (MESH — glass, grille, chrome, bumpers, plates, mirrors, cargo/ladder)
│   ├── HeadLamp            (MESH — emissive headlight lenses -> boost emission in Night Mode)
│   ├── TailLamp            (MESH — rear brake/hazard lamp lenses -> bind to TrafficCar._tailL/_tailR!)
│   ├── SirenL              (MESH — emergency/garbage only -> bind to TrafficCar._sirenL!)
│   └── SirenR              (MESH — emergency/garbage only -> bind to TrafficCar._sirenR!)
├── Wheel_FL                (EMPTY at front-left axle -> add to TrafficCar._wheels, spins local X)
│   └── Wheel_FL_Mesh
├── Wheel_FR                (EMPTY at front-right axle)
│   └── Wheel_FR_Mesh
├── Wheel_RL                (EMPTY at rear-left axle)
│   └── Wheel_RL_Mesh
└── Wheel_RR                (EMPTY at rear-right axle)
    └── Wheel_RR_Mesh
```

---

## 3. Quick `TrafficCar.cs` Wiring Guide

```csharp
// Instantiate prefab under TrafficCar transform:
_body = model.transform.Find("Body");
_wheels.Clear();
foreach (string wn in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" })
    _wheels.Add(model.transform.Find(wn));

// Brake / hazard lights (TrafficCar.cs sets _tailL.sharedMaterial = _tailR.sharedMaterial = ...):
var tailR = _body.Find("TailLamp")?.GetComponent<Renderer>();
_tailL = _tailR = tailR;

// Alternating emergency / garbage sirens:
_sirenL = _body.Find("SirenL")?.GetComponent<Renderer>();
_sirenR = _body.Find("SirenR")?.GetComponent<Renderer>();

// Random car paint for normal passenger cars (01, 02, 04):
if (canRecolor)
{
    var paintR = _body.Find("BodyPaint")?.GetComponent<Renderer>();
    if (paintR != null) paintR.sharedMaterial = bodyMat;
}

// Keep FBX Animator disabled during live TrafficCar driving (TrafficCar already drives _wheels & _body pitch).
```

---

## 4. Embedded 3D Animations (3 Clips @ 30 FPS per Vehicle)

Every `.fbx` & `.glb` also carries 3 baked NLA clips for showrooms, cutscenes, or ambient previews:
* `Idle` (60f, loop) — subtle engine idle heave on `Body`
* `Drive_Cruise` (30f, loop) — smooth forward 2× wheel spin on all 4 wheels + subtle suspension bob
* `Brake_Stop` (40f) — decelerating wheel stop + forward braking nose-dive pitch on `Body`

## 5. Re-generating / Tweaking in Blender

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python "Tools\Vehicles\generate_vehicles.py"
```
