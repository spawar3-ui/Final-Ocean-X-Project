
# Final Ocean X Project: The Anglerfish's Journey

A first-person Unity game where **you play as an anglerfish** swimming from the deepest part of the ocean up to the surface. You play it with a **custom-built controller**: an ESP32 board in a case we designed in Blender and 3D printed. Its potentiometer dims and brightens a real LED on the controller and your anglerfish's light in the game together.

The game follows an anglerfish's life cycle (hunting, finding a mate, escaping predators and finally dying near the surface). Along the way it shows how **warming water affects bioluminescence in the deep sea**: each level is shallower and warmer than the one before.

<!-- 🎬 TRAILER / FULL GAMEPLAY VIDEO
     Easiest way: edit this README on github.com, drag your .mp4 (under 10 MB) onto the line below,
     and GitHub will turn it into an embedded video player. Delete this comment afterward. -->

https://github.com/user-attachments/assets/6cda1477-79fd-4069-bfe4-38c0e0411aae

---

## Table of Contents
- [The Idea](#the-idea)
- [The Levels](#the-levels)
- [The Custom Controller](#the-custom-controller)
- [Built With](#built-with)
- [Getting Started](#getting-started)
- [Project Structure](#project-structure)
- [Team](#team)

---

## The Idea

Anglerfish live in the deep sea, where sunlight never reaches. They make their own light with **bioluminescence**: a glowing lure on the head that they use to hunt and to communicate. The light depends on cold, stable deep water, and climate change is making that water warmer.

In this game you **are** the anglerfish. You rise through four ocean levels, from the deepest to the surface. The water gets warmer as you go, and you see what that does to the ocean's light and to the anglerfish.

| Level | Depth | What happens | Anglerfish behavior shown |
|---|---|---|---|
| 1 | Deepest, coldest | Use your light to lure fish and eat them | Hunting with a lure |
| 2 | Deep | Copy a male's flash pattern, then he attaches to you | Light as communication and reproduction |
| 3 | Shallower, warmer | Follow a spark guide slowly past circling sharks | Avoiding predators |
| 4 | Near the surface, warmest | The anglerfish can't survive this high up | Death |

---

## The Levels

### Level 1: The Hunt
<!-- 🎬 Drag a Level 1 clip here -->


https://github.com/user-attachments/assets/02c96974-db73-495d-8b57-ba03d9b2af88

An anglerfish hunts by dangling a glowing lure in the dark and waiting for prey to swim close. You do the same thing with the controller's **potentiometer**, which controls the anglerfish's point light in the game and the LED on the controller.

- **Bright light** (50% or more) attracts a big group of about 5 fish.
- **Low light** (about 15–50%) attracts a small group of 2–3 fish.
- **Very dim light** attracts no fish.
- **Click the joystick** to eat fish once they're close enough.
- You can't stay bright the whole time. After a big group, you have to dim the light and catch a small group before bright light works again.
- Eat **15 fish** to reveal the path to the next level.

### Level 2: Light as Communication
<!-- 🎬 Drag a Level 2 clip here -->


https://github.com/user-attachments/assets/b5c3f45d-5cf0-47f1-9358-e3cdf89e15b0


Deep-sea animals use light to communicate. In this level a **male anglerfish** swims up to you and **flashes his light twice**. You answer by copying the pattern with the potentiometer: turning it up and back down counts as one flash.

Once you get the pattern right, he swims a full circle around you and **fuses onto your body**. Real anglerfish reproduce this way: the much smaller male attaches to the female permanently.

> **Note:** Real male anglerfish don't have their own lure light. We gave him one so the communication could work as a game mechanic.

### Level 3: Escaping the Sharks
<!-- 🎬 Drag a Level 3 clip here -->
https://github.com/user-attachments/assets/b7c63413-f339-4127-935e-7fed5b307e33



Sharks can sense the weak electrical signals that other animals give off as they move. This sense is called **electroreception**. To get through this level you follow a **glowing spark guide** past a group of circling sharks, and you have to **move slowly**.

- Swim too fast inside the danger zone and a warning fills up, shown as a pulsing red vignette at the edges of the screen.
- As the warning builds, the sharks slow down, turn toward you and drift closer.
- If the warning fills, a shark rams you. The first two hits knock you back. **The third hit restarts the level.**
- Creep slowly, or swim in short bursts with pauses, and you can get past without being noticed.

### Level 4: The Surface
<!-- 🎬 Drag a Level 4 clip here -->


https://github.com/user-attachments/assets/e2e7ef81-fc25-456e-ad46-7dfbeb06ceb3


The anglerfish has reached water that is too shallow and too warm for it. It stumbles, tips backward and drifts helplessly up toward the surface while its vision fades to black. *"As an anglerfish, you can not be this up high."* The anglerfish dies.

### Temperature Throughout the Game
The water gets **warmer with every level**. This is the message of the game: as the ocean heats up, the deep-sea world built on bioluminescence breaks down, until the anglerfish can't survive.

---

## The Custom Controller

<!-- 📷 Add photos of the controller (Blender model, 3D print, wiring, finished build), e.g.:
     <img src="media/controller.jpg" width="400"> -->
<!-- 🎬 Optional: drag a clip showing the knob dimming the LED and the in-game light together -->
<img width="578" height="451" alt="Controller Design" src="https://github.com/user-attachments/assets/cc37c9c2-d7c6-4e38-9e6f-dfd2e7687449" />

We built the controller from scratch instead of using a keyboard or gamepad, so that playing feels like being an anglerfish.

| Part | What it does |
|---|---|
| **ESP32-S3** | Reads the inputs and talks to Unity over USB serial |
| **Potentiometer** | Controls the brightness of the LED and the in-game point light together |
| **LED** | The controller's own "lure" that dims and brightens with the in-game light |
| **Joystick 1** | Look and steer (turn, rise and dive) |
| **Joystick 2** | Swim (forward and strafe). **Click it to eat** |
| **Case** | Designed in **Blender** and **3D printed** |

### How it talks to Unity
The ESP32 sends one line of text per message at **115200 baud**, and `Assets/Scripts/ArduinoSerial.cs` reads them on a background thread so the game never freezes.

| Message | Meaning |
|---|---|
| `B:0-255` | Potentiometer, which sets the light's brightness |
| `J1:x,y` (−100 to 100) | Joystick 1, look and steer |
| `J2:x,y` (−100 to 100) | Joystick 2, swim |
| `EAT` | Joystick 2 was clicked |

Unity also sends messages back to the controller, so the LED blinks when you eat (`EATEN`) and reacts to what happens in the level (`L:0-255`).

---

## Built With

- **Unity 6** (`6000.3.22f1`) with the **High Definition Render Pipeline (HDRP)**
- **C#** for gameplay scripts
- **ESP32-S3** for the controller (Arduino IDE)
- **Blender** for the controller design
- **3D printing** for the controller case

---

## Getting Started

### Requirements
- Unity Hub with Unity **6000.3.22f1**
- (Optional) The ESP32 controller, connected over USB

### Run the game
1. Clone the repo:
   ```bash
   git clone https://github.com/spawar3-ui/Final-Ocean-X-Project.git
   ```
2. In Unity Hub, click **Add → Add project from disk** and choose the `Final Ocean X Project` folder.
3. Go to **Edit → Project Settings → Player** and set **Api Compatibility Level** to **.NET Framework** (needed for serial communication).
4. Open `Assets/Scenes/Level 1.unity` and press **Play**.

### Connect the controller
1. Flash the controller sketch to the ESP32 using the Arduino IDE.
2. Plug the ESP32 into your computer and find its port name in the Arduino IDE (**Tools → Port**).
3. In Unity, select the object with the **ArduinoSerial** component and set **Port Name** to that port (for example `/dev/cu.usbserial-0001` on macOS or `COM3` on Windows).

### Playing without the controller
You can still test the game without the controller:
- **Space** to eat
- **Hold L** to turn the light up and release it to turn the light down (for the flash pattern in Level 2)

---

## Project Structure

```
Final Ocean X Project/
├── Assets/
│   ├── Scenes/            # Level 1 – Level 4
│   ├── Scripts/           # Gameplay scripts (see below)
│   ├── Level 1 assests/   # Level-specific assets
│   ├── Level 2 assests/
│   ├── Level 3 assests/
│   ├── Level 4 Assests/
│   ├── Prefabs/
│   ├── Materials/
│   └── Sounds/
├── Packages/
└── ProjectSettings/
```

Key scripts in `Assets/Scripts/`:

| Script | Purpose |
|---|---|
| `ArduinoSerial.cs` | Reads the ESP32 controller over serial and sends LED updates back |
| `OceanLightController.cs` | The anglerfish's point light, controlled by the potentiometer |
| `FishFeedingRounds.cs`, `PlayerEat.cs`, `EdibleFish.cs` | Level 1 luring and eating |
| `MaleAnglerfishAttraction.cs` | Level 2 flash pattern and fusion |
| `SharkStealth.cs`, `SharkSpiral.cs`, `GuideTrailTrigger.cs` | Level 3 sharks and spark guide |
| `LevelFourAscent.cs` | Level 4 final ascent and death |
| `TriggerSceneChange.cs` | Moves the player to the next level |

---

## Team

<!-- Add team members and roles, e.g.:
- **Name**: Unity development, level design
- **Name**: Controller hardware (ESP32) and firmware
- **Name**: Blender modeling and 3D printing
-->

---

*Made for the Ocean X project.*
