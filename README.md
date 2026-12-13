# LAST SIGNAL

**LAST SIGNAL** is a 3D third-person survival-adventure game built in **Unity 6 (URP)**. Stranded on the remote volcanic island of **Kora Atoll** after research flight *Aegis-4* breaks apart mid-air, you play as **Dr. Chris Mercer**, fighting to survive wildlife, radiation, and mutated threats while restoring **Outpost-09** to broadcast a final SOS distress signal.

---

## Playable Build (Windows 64-bit)

- **Download Playable Game (Google Drive):** [LAST SIGNAL — Windows 64-bit Release](https://drive.google.com/file/d/143DbSEGDpz00T7N2vd_IzwkAkXseIAKO/view?usp=sharing)
- **How to Play:**
  1. Download and extract the entire archive into a folder.
  2. Keep all files and subfolders together (`LAST SIGNAL.exe`, `LAST SIGNAL_Data/`, `UnityPlayer.dll`, etc.).
  3. Run **`LAST SIGNAL.exe`** (Fullscreen Window mode, Windows 10/11 64-bit).

---

## Game Overview & Features

- **1200m x 1200m Tropical Volcanic Island:** Explore coastal beaches, overgrown jungle trails, steep volcanic ridges (up to 180m), two deep subterranean caverns, a grounded cargo freighter (*SS Horizon*), and the abandoned *Outpost-09* industrial compound.
- **7-Mission Non-Linear Story Progression:**
  1. **High Ground:** Climb from the Parachute Landing Clearing to the Mountain Overlook Survey Beacon to spot *Aegis-4* and *Outpost-09*.
  2. **Scavenge the Wreck & Outpost:** Explore the walkable fuselage and cockpit of *Aegis-4* (recovering the 4-digit Captain's Locker PIN from crew manifest tags) and search *Outpost-09* Building 1.
  3. **Ops Command (Building 2):** Restore power with Circuit Components, crack the Ops keypad, and recover the Nuclear Lab dossier.
  4. **Signal Tower & Coastal Caves:** Chart the northern coast and brave **Cave 1 (The Nest)** and **Cave 2 (The Den)** to gather repair components and the Hunting Rifle.
  5. **SS Horizon:** Board the rusted freighter in Ship Cove, survive the Cargo Hold ambush, and recover the **Hazmat Suit & Gas Mask**.
  6. **Into the Nuclear Lab:** Enter the irradiated reactor hall to loot the final generator parts.
  7. **Last Signal:** Purge lab radiation via the Emergency Vent Override, repair the 38m Signal Tower (10 Circuits + 4 Batteries), and transmit the SOS Morse broadcast.
- **Survival & Hunting Systems:** Manage **Health**, **Hunger**, and **Radiation**. Gather coastal coconuts, scavenge canned rations, or hunt **Jungle Rabbits** and **Tropical Birds** with thrown stones or the Survival Knife.
- **Combat & Mutated Creatures:** Fight **Abnormal Wolves**, a **Mutated Bear**, an **Alpha Werewolf**, and **Subject Zero** using the Survival Knife (`[1]`), 9mm Service Pistol (`[2]`), and `.308` Hunting Rifle (`[3]`) with over-the-shoulder aiming.
- **Dynamic Audio & UI:** Biome-aware crossfading ambience (Ocean Surf, Jungle, Cave Drone, Nuclear Lab Geiger counter), 3D spatial creature/weapon/door SFX, discoverable island map (`[M]`), interactive PIN keypads, inventory & lore journal (`[I]`/`[Tab]`), and contextual field hints.

---

## Controls

| Key / Input | Action |
| :--- | :--- |
| `W / A / S / D` | Move Dr. Chris Mercer |
| `Left Shift` | Sprint (increases Hunger drain) |
| `Space` | Jump / Skip opening Prologue |
| `E` | Interact / Loot / Doors / Keypads / Inspect Clues |
| `F` | Toggle Tactical Flashlight (looted at *Aegis-4*) |
| `I` or `Tab` | Open Inventory, Rations & Lore Journal |
| `M` | Open Discoverable Kora Atoll Map |
| `Q` | Quick-Eat (Coconut, Wild Game Meat, or Canned Rations) |
| `G` or `LMB` (Unarmed) | Throw Stone (hunt Rabbits & Birds) |
| `1` / `2` / `3` | Equip Survival Knife / 9mm Pistol / Hunting Rifle |
| `Left Mouse (LMB)` | Slash Knife or Fire Equipped Firearm |
| `Right Mouse (RMB Hold)` | Over-the-Shoulder Aim |
| `Esc` | Pause Menu, Volume Sliders & Mouse Sensitivity |

---

## How This Game Was Created

**LAST SIGNAL** was built using a modular **Python + Blender + Unity 6 URP** pipeline orchestrated with **Unity MCP (`CoplayDev/unity-mcp`)** and **Blender MCP**:

1. **Procedural Terrain & Trail Generation (`Tools/generate_kora_atoll_heightmap.py`):**
   - Synthesized a `1025x1025` 16-bit RAW heightmap (`KoraAtoll_Heightmap.raw`) and matching trail mask (`KoraAtoll_TrailMask.png`) using multi-octave fBm noise, eroded valleys, flattened landmark plateaus, and walkable trail corridors.
   - Imported into Unity via `KoraAtollTerrainBuilder.cs` with 5 URP PBR terrain layers, custom tropical ocean shader, SSAO, golden-hour lighting, and 23 `DiscoveryZone` triggers.
2. **Headless Blender Modeling & Rigging (`Tools/build_*_blender.py`, `Tools/rig_and_animate_quadrupeds_blender.py`):**
   - Built multi-room *Outpost-09* buildings (Main Gate, Security Wing, Ops Command, Nuclear Lab Complex, 38m Signal Tower), *Aegis-4* walkable aircraft wreck, organic volcanic cave kits, *SS Horizon* 50m freighter wreck, firearms, tools, and low-poly wildlife via headless Blender Python scripts (`Scale 1.0`, `-Z Forward`, `Y Up`, bottom-center pivots, Box/Smart UVs, beveled edges).
   - Rigged and animated the quadruped Wolf with 7 baked 30 FPS NLA clips (`Idle`, `Walk`, `Run`, `Jump_Bite`, `Attack_Bite`, `Hit_React`, `Death`), while configuring Chris, Bear, Werewolf, and Subject Zero as Unity Humanoid rigs with Mixamo animations and upper-body IK layers.
3. **Procedural Audio Synthesis (`Tools/generate_game_audio.py`):**
   - Generated all 33 44.1 kHz 16-bit WAV files (4 seamless ambience loops + 29 gameplay/UI/creature SFX including `... --- ...` SOS Morse code) using `numpy`.
4. **C# Gameplay & Reproducible Editor Builders (`Assets/_Project/Scripts/`):**
   - Gameplay systems under `Audio/`, `Combat/`, `Interaction/`, `Inventory/`, `Missions/`, `Player/`, `UI/`, `Wildlife/`, and `World/`.
   - Automated Editor setup tools under `Assets/_Project/Scripts/Editor/` (`LAST SIGNAL/...` menu items) that wire prefabs, materials, NavMesh, encounters, HUD, Main Menu, and Windows 64-bit release builds.

---

## Developing Further (Repository Setup)

Anyone can clone this repository and continue developing **LAST SIGNAL** in Unity:

### Requirements
- **Unity `6000.6.10f1`** (Unity 6 with Universal Render Pipeline `17.6.0`, Input System `1.20.1`, AI Navigation `2.0.17`)
- **Optional (only if regenerating raw assets from `Tools/`):**
  - Python + [`uv`](https://docs.astral.sh/uv/) (`uv run --with numpy --with pillow ...`)
  - Blender (for running headless `Tools/*_blender.py` scripts)

### Opening the Project
1. Clone the repository:
   ```bash
   git clone https://github.com/kalana-gr/Last-signal.git
   ```
2. Open the cloned folder in **Unity Hub** using Unity **`6000.6.10f1`**.
3. Open `Assets/_Project/Scenes/MainMenu.unity` (Menu entry) or `Assets/_Project/Scenes/KoraAtoll.unity` (Main island scene) and press **Play**.
4. **Build Order:** `0: Assets/_Project/Scenes/MainMenu.unity`, `1: Assets/_Project/Scenes/KoraAtoll.unity`.

### Note on Excluded Asset Store Vegetation Packs
To keep the Git repository lightweight (~153 MiB), two heavy third-party Asset Store folders are excluded in `.gitignore`:
- `Assets/ZNS3D/` (*FREE 3D VEGETATION PACK* by ZNS3D)
- `Assets/Hipernt/` (*Realistic Pine Tree Pack* by Hipernt)

If you want to re-run `LAST SIGNAL/Populate Jungle & Atmosphere` or `LAST SIGNAL/Upgrade Imported Vegetation to URP`, import those two free packs from the Unity Asset Store first and run `LAST SIGNAL/Upgrade Imported Vegetation to URP` from the Unity top menu.

### Project Structure
- `Assets/_Project/Scenes/` — `MainMenu.unity` and `KoraAtoll.unity`
- `Assets/_Project/Scripts/` — Runtime C# gameplay systems & Editor automation builders
- `Assets/_Project/Audio/` — Synthesized ambience loops and SFX `.wav` files
- `Assets/_Project/Characters/` — Chris & creature models, rigs, animations, and controllers
- `Assets/_Project/Models/`, `Materials/`, `Textures/`, `Prefabs/`, `Terrain/` — Island assets
- `Tools/` — Python heightmap, audio synthesis, and headless Blender scripts
- `ProjectSettings/` & `Packages/` — Complete Unity 6 URP configuration
- `.agent/rules/world_rules.md` — World scale, export, pivot, and collider conventions
