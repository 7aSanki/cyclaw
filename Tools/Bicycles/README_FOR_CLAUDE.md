# Cyclaw — 10 shop bicycles

> **Update (4 Dec 2026): reviewed, corrected and in the game.**
> `generate_bicycles.py` now also writes animation-free FBX files to `Assets/Art/Bicycles/`; the menu *Cyclaw > Import Shop Bicycles*
> turns them into prefabs in `Assets/Resources/Cyclaw/Bikes/`. What was wrong and is fixed in the generator:
> - every bevelled box was scrambled (stale vertex indices and a concave bevel profile): pedals, brake hoods, battery, motor, bags, bench seat
> - down tubes ran through or touched the front tyre or mudguard (01, 02, 05, 06, 07, 08, 09); left cranks cut through the chain stays
> - the chain stuck out of the chain case (01, 06, 07) and ran through the fat tyre (10)
> - BMX handlebar had no stem; number plate sat inside the head tube; lights and mudguards floated; telescopic forks were not on the steering axis
> - no brake levers on 04, 07, 10 and no bells on 02, 03, 04, 07, 10: Japanese law requires brakes and a bell, so every bike has them now
> - the kickstand is its own node (`Kickstand`) and folds up while riding
>
> Sections below are the original handoff notes.

---

# Cyclaw — 10 Additional 3D Bicycles Handoff Guide (For Claude)

This folder (`Tools/Bicycles/`) contains **10 fully modeled, rigged, and animated 3D bicycles** built in **Blender 5.2.3 LTS** for the **Cyclaw** Unity 6 URP project.

> **Status:** Intentionally staged outside Unity's `Assets/` directory so nothing in the Unity project was modified yet. All models, animations, textures/materials, preview thumbnails, and metadata are ready to be imported into `Assets/Art/Bicycles/` and wired into `ProceduralRiderVisual`, `CyclawWardrobe`, `CyclawData`, and `CyclawPolish`.

---

## 1. Directory Structure

```text
Tools/Bicycles/
├── README_FOR_CLAUDE.md          <-- This handoff specification
├── bicycles_manifest.json        <-- Machine-readable metadata for all 10 bikes
├── generate_bicycles.py          <-- Reproducible Blender 5.2 generator script
├── Models/                       <-- 10 animated 3D bikes in BOTH .fbx and .glb
│   ├── 01_Mamachari_Deluxe.fbx / .glb
│   ├── 02_Road_Racer.fbx / .glb
│   ├── 03_Mountain_Trail.fbx / .glb
│   ├── 04_BMX_Street.fbx / .glb
│   ├── 05_Student_Crossbike.fbx / .glb
│   ├── 06_Electric_Mamachari.fbx / .glb
│   ├── 07_Beach_Cruiser.fbx / .glb
│   ├── 08_Tokyo_Urban.fbx / .glb
│   ├── 09_Vintage_Tourer.fbx / .glb
│   └── 10_Fat_Scrambler.fbx / .glb
└── Renders/                      <-- Studio preview PNGs (usable as Wardrobe UI icons)
    ├── 01_Mamachari_Deluxe.png ... 10_Fat_Scrambler.png
    ├── Cyclaw_10_Bicycles_Showcase.png
    └── Animation_Demo.png
```

---

## 2. The 10 Bicycles Catalog & Suggested Gameplay Stats

Exact geometric values are also stored in `bicycles_manifest.json`.

| ID | Display Name | Arabic Name | Category | Default Paint | Wheel Radius (m) | Wheelbase (m) | Suggested Stats (`speed / accel / brake / handling`) |
|---|---|---|---|---|---:|---:|---|
| `01_Mamachari_Deluxe` | Mamachari Deluxe | ماماتشاري كلاسيكية | City | `#3FB08B` | 0.335 | 1.12 | `0.96 / 0.98 / 1.05 / 1.05` |
| `02_Road_Racer` | Aero Road Racer | دراجة سباق هوائية | Sport | `#C81E1E` | 0.345 | 1.04 | `1.18 / 1.14 / 1.08 / 0.96` |
| `03_Mountain_Trail` | Mountain Trail MTB | دراجة جبلية بمساعدات | Offroad | `#365314` | 0.355 | 1.20 | `1.02 / 1.05 / 1.16 / 1.10` |
| `04_BMX_Street` | Freestyle Street BMX | بي إم إكس ستريت | Trick | `#1D4ED8` | 0.255 | 0.90 | `0.95 / 1.18 / 1.05 / 1.22` |
| `05_Student_Crossbike` | Student Crossbike | كروس بايك طلابي | Commuter | `#1E3A5F` | 0.345 | 1.09 | `1.08 / 1.06 / 1.12 / 1.06` |
| `06_Electric_Mamachari` | Electric-Assist Mamachari | ماماتشاري كهربائية ببطارية | E-Assist | `#C7A57E` | 0.325 | 1.18 | `1.04 / 1.22 / 1.08 / 1.02` |
| `07_Beach_Cruiser` | Retro Beach Cruiser | بيتش كروزر كلاسيكية | Cruiser | `#0EA5E9` | 0.345 | 1.22 | `0.94 / 0.94 / 1.00 / 1.04` |
| `08_Tokyo_Urban` | Tokyo Urban Commuter | دراجة شبابية عصرية | Urban | `#7C1D36` | 0.335 | 1.07 | `1.06 / 1.08 / 1.06 / 1.10` |
| `09_Vintage_Tourer` | Vintage Tourer | دراجة سياحية ريترو | Touring | `#114B29` | 0.345 | 1.12 | `1.04 / 1.00 / 1.04 / 1.02` |
| `10_Fat_Scrambler` | Fat-Tire Scrambler | سكرامبلر بإطارات عريضة | Scrambler | `#23252A` | 0.305 | 1.19 | `1.06 / 1.12 / 1.14 / 0.98` |

---

## 3. Coordinate System, Scale & Rig Hierarchy

* **Scale:** Real-world metric (`1.0 unit = 1 meter`), tires rest on ground plane `Y = 0` in Unity (`Z = 0` in Blender).
* **Orientation:** Exported FBX uses `axis_forward='Y', axis_up='Z'` (Blender `+Y` forward, `+Z` up) so after Unity FBX import the bike faces **`+Z` forward, `+Y` up, `+X` right** at `localScale = Vector3.one`.
  * *Note vs legacy `Bicycle_Clean.fbx`:* Do **NOT** apply the legacy `Quaternion.Euler(0, 90, 0)` or `1.65f * 1.35f` offset/scale hacks from `CyclawPolish.BikeRig()`. These 10 models are already cleanly centered, forward-facing, and sized to Cyclaw's `Wheelbase ≈ 1.12m`. If you want visual parity with `ChunkyCharacter.cs` (`HIP_Y = 0.91m`), test at `scale = 1.0` first (or `1.10–1.18` uniform scale if you want slightly chunkier toy proportions).

### Exact Node Tree (Identical Across All 10 Bikes)

```text
Bike_XX_<Name>                    (Root at 0,0,0; ground contact Y=0)
└── TiltPivot                     (Animated for lean roll, braking pitch, pedal sway)
    ├── Frame                     (Static structural parent)
    │   ├── FramePaint            (MESH — single material `Paint_#HEX` for Wardrobe recoloring!)
    │   ├── FrameDetails          (MESH — chrome, saddle, rack, fenders, battery, reflectors, etc.)
    │   └── Chain_Mesh            (MESH — chain, optional painted chain guard, optional mid-drive motor)
    ├── BackWheel                 (EMPTY at rear axle center; spins around local X)
    │   └── BackWheel_Mesh
    ├── CrankPivot                (EMPTY at bottom bracket; spins around local X)
    │   ├── Crankset_Mesh
    │   ├── PedalL                (EMPTY at left crank tip; counter-rotates to stay level)
    │   │   └── PedalL_Mesh
    │   └── PedalR                (EMPTY at right crank tip; counter-rotates to stay level)
    │       └── PedalR_Mesh
    ├── SteerPivot                (EMPTY at headtube top, PRE-TILTED to exact head-tube angle!)
    │   ├── Steer_Mesh            (MESH — fork, handlebars, grips, basket/rack, front fender, lamp housing)
    │   ├── HeadlightLens         (MESH — single emissive material for `L` key night headlight toggle!)
    │   ├── HeadlightSpot         (EMPTY marker placed in front of lamp lens for Unity SpotLight)
    │   ├── GripL                 (EMPTY — left hand IK target)
    │   ├── GripR                 (EMPTY — right hand IK target)
    │   └── FrontWheel            (EMPTY at front axle center; spins around local X)
    │       └── FrontWheel_Mesh
    └── SeatPoint                 (EMPTY — rider pelvis IK target)
```

---

## 4. Wiring Into `ProceduralRiderVisual.cs` (Cyclaw Integration)

Because every single one of the 10 FBX files follows the exact rig contract above, you can replace the fragile mesh-island-splitting code in `CyclawPolish.BikeRig()` with a clean generic binder:

```csharp
// Example binding helper when instantiating any of the 10 bike prefabs under Player/TiltPivot:
Transform tiltNode = bikeInstance.transform.Find("TiltPivot");
rv.bikeVisualRoot        = bikeInstance.transform;
rv.steerPivot            = tiltNode.Find("SteerPivot");
rv.frontWheel            = rv.steerPivot.Find("FrontWheel");
rv.backWheel             = tiltNode.Find("BackWheel");
rv.crankPivot            = tiltNode.Find("CrankPivot");
rv.pedalL                = rv.crankPivot.Find("PedalL");
rv.pedalR                = rv.crankPivot.Find("PedalR");
rv.seatPoint             = tiltNode.Find("SeatPoint");
rv.gripL                 = rv.steerPivot.Find("GripL");
rv.gripR                 = rv.steerPivot.Find("GripR");
rv.frameRenderer         = tiltNode.Find("Frame/FramePaint").GetComponent<Renderer>();
rv.headlightLensRenderer = rv.steerPivot.Find("HeadlightLens").GetComponent<Renderer>();
rv.wheelRadius           = bikeDef.wheelRadius; // From bicycles_manifest.json

// Attach runtime Unity SpotLight to HeadlightSpot marker:
Transform spotT = rv.steerPivot.Find("HeadlightSpot");
var spot = spotT.gameObject.AddComponent<Light>();
spot.type = LightType.Spot;
spot.color = CyclawPalette.HeadlightWarm;
spot.intensity = 330f;
spot.range = 42f;
spot.spotAngle = 50f;
spot.innerSpotAngle = 16f;
spot.shadows = LightShadows.None;
spot.enabled = false;
rv.headlightSpot = spot;
```

### Important Notes for `ProceduralRiderVisual.cs`
1. **Paint Recoloring (`WardrobeSlot.Bike`):**
   * `Frame/FramePaint` is a single-material mesh (`Paint_#HEX`) so `rv.frameRenderer.sharedMaterial = ...` works out of the box.
   * *Bonus polish:* On bikes that also have a painted fork (`Steer_Mesh`) or painted chain guard (`Chain_Mesh`), those sub-meshes share the exact same material name `Paint_#HEX` — if you want Wardrobe paint to recolor the fork + chaincase too, simply swap every material slot whose `mat.name.StartsWith("Paint_")` across `bikeInstance.GetComponentsInChildren<Renderer>()`!
2. **Avoid Double-Tilting:**
   * During live player riding, `BicycleController.cs` already rotates the player's own `TiltPivot` (`Player/TiltPivot`). Keep the FBX's `Animator` **disabled** during manual player riding so `ProceduralRiderVisual.Animate()` has sole control over `steerPivot`, `frontWheel`, `backWheel`, `crankPivot`, and `pedalL/R`.
3. **URP Materials on Import:**
   * All materials are standard PBR Principled BSDF (BaseColor, Metallic, Roughness, Clearcoat, Emission). When importing into Unity 6 URP, extract or remap materials to `Universal Render Pipeline/Lit` (or use Unity's FBX Material Remap / `Upgrade Selected Materials to URP`) so `Headlight_Warm`, `Headlight_Yellow`, `LED_Green`, and `Reflector_Red` keep their emission glow.
4. **Steer Axis Verification:**
   * `SteerPivot` is pre-rotated in rest pose to match each bike's head-tube angle (`66.5°–74.5°`). Rotating `SteerPivot` around its local Up axis (`_steerRest * Quaternion.Euler(0, steerAngleDeg, 0)` in `ProceduralRiderVisual.cs` line 126) turns the fork, handlebars, basket, headlight, and front wheel cleanly along the true steering axis.

---

## 5. Embedded 3D Animation Clips (7 Clips per Bike)

Every `.fbx` and `.glb` file includes **7 baked NLA animation clips** at **30 FPS**:

| Clip Name | Frames | Duration | Loop | What It Animates |
|---|---:|---:|:---:|---|
| `Idle` | 60 | 2.00s | Yes | Gentle stationary handlebar & body micro-settle |
| `Ride_Pedal` | 30 | 1.00s | Yes | Full 360° crank stroke, counter-rotated level pedals, 3× wheel spin, subtle ±2.2° pedaling sway |
| `Coast_Freewheel` | 30 | 1.00s | Yes | Smooth 2× wheel spin while crank & pedals remain stationary |
| `Steer_Left` | 40 | 1.33s | No | True head-tube steer `-28°` left + `-14°` left bank + rolling wheels |
| `Steer_Right` | 40 | 1.33s | No | True head-tube steer `+28°` right + `+14°` right bank + rolling wheels |
| `Brake_Stop` | 45 | 1.50s | No | Decelerating wheels to full stop + forward braking nose-dive pitch (`-4.5°`) & rebound |
| `Walk_Push` | 40 | 1.33s | Yes | Slow 1× wheel roll, stationary pedals, gentle upright push sway (matches `Shift` dismount mode) |

### Unity `ModelImporter` Tips for Animations
* Set **Rig → Animation Type = `Generic`** (no Avatar needed, transform hierarchy animation).
* In **Animation** tab, enable **Loop Time** on: `Idle`, `Ride_Pedal`, `Coast_Freewheel`, `Walk_Push`.
* **Best uses for the baked clips:**
  * Wardrobe / Bike Garage turntable preview (`Ride_Pedal` or `Idle`),
  * Title screen / menu background bikes,
  * AI / NPC cyclists riding around Koganei streets,
  * Victory / showcase / tutorial demonstration animations!

---

## 6. Re-generating or Tweaking Any Bike in Blender

If you ever need to adjust geometry, colors, proportions, or animation timing:

```powershell
# Re-generate a single bike (FBX + GLB + PNG):
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python "Tools\Bicycles\generate_bicycles.py" -- 06_Electric_Mamachari

# Re-generate all 10 bikes + manifest (skip slow Cycles PNG renders):
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python "Tools\Bicycles\generate_bicycles.py" -- --no-render
```
