# Headset (without AirPods)
The **phone's own motion sensor** tracks your head. For the version where AirPods track your head, see [head-tracking-with-airpods](https://github.com/Ayushmaan-Dubey/head-tracking-with-airpods).

Stand inside a scanned room with the AI agents, using an iPhone in a headset box and an Xbox controller.

**Status:** works on an iPhone 14, agents included (full run on Dec 30). 60 pictures a second with all three agents standing in the room, none late.

## How the work is split
| | Does |
|---|---|
| **iPhone** | Tracks your head, reads the controller, draws the room and the agents |
| **Mac** | Runs the agents ([ai-agents](https://github.com/Ayushmaan-Dubey/ai-agents)), keeps the Claude key, plays the voices, hears you |

They only send small updates to each other, never video. The phone shows the agents about 0.12 seconds late on purpose, so short Wi-Fi pauses are hidden. Your own head never waits for Wi-Fi.

## You need first
- [room-scan](https://github.com/Ayushmaan-Dubey/room-scan) and [ai-agents](https://github.com/Ayushmaan-Dubey/ai-agents) working on the Mac. Keep ai-agents in `~/code/ai-agents`, because the build copies the agents' bodies from there.
- The same scan in both projects. Here it goes in `Assets/Room` as `MyRoom.obj` and `MyRoomTexture.jpg`. It's private, so git ignores that folder.
- **iOS Build Support** for Unity 6000.0.85f2 (in Unity Hub), and Xcode with its iOS part.

## Build it
1. Run `bash build.sh`. It sets everything up, makes the Xcode project and opens it.
2. In Xcode, pick your Apple ID team, pick your iPhone, and press play.

Build again if you change the scan. If the Mac moves to another Wi-Fi, it's usually still found by its name. If not, build again.

## Use it
1. Pair the Xbox controller to the **iPhone**. Connect the AirPods to the **Mac**. Both devices on the same Wi-Fi.
2. On the Mac, press Play in the ai-agents project.
3. Open **Headset Room** on the phone. The first time, allow it to find devices on your network.
4. Hold the phone sideways with the front camera on the **left**.

| Do this | What happens |
|---|---|
| X | Sends the agents |
| Nod or A | Yes, it's clutter |
| Shake your head or B | No, remove it |
| Hold RB | Talk to the Advisor (the Mac's mic hears you, so stay near it) |
| Left stick | Walk where you're looking |
| Y | Face forward again |
| Tap | One picture with test numbers, or two eyes for a headset box |
| Two fingers | Back to the start |

## How it works
| File | What it does |
|---|---|
| `Assets/Plugins/iOS/PhoneSensors.mm` | Reads the motion sensor 100 times a second |
| `Assets/Scripts/HeadMath.cs` | Turns Apple's directions into Unity's |
| `Assets/Scripts/HeadPose.cs` | Aims your view 40 ms ahead, because that's about how long a picture takes to show |
| `Assets/Scripts/HeadsetRoom.cs` | Moves you and the cameras, and shows the test numbers |
| `Assets/Scripts/RoomGuests.cs` | Draws the agents, markers and words |
| `Assets/Scripts/RoomWire.cs` | How the phone and the Mac talk. The same file is in ai-agents, so change both |
| `Assets/Editor/BuildForPhone.cs` | Does all the Unity setup by itself |

## Privacy
- `build.sh` makes a secret code that both sides must know, so nobody else on the Wi-Fi can join. It's in `~/.config/clutter-scout/phone_code` and in the app, never on GitHub.
- What they send isn't scrambled, so use your own Wi-Fi or a phone hotspot, not a public one.
- The Claude key is never in the app.

## If it doesn't work
| Problem | Fix |
|---|---|
| "Looking for your Mac..." | Is Play pressed? Same Wi-Fi? iPhone Settings > Privacy & Security > Local Network > Headset Room must be on. School Wi-Fi often blocks this, so use the iPhone's hotspot. |
| The agents stop when you leave the Unity window | Click the Game view once. |
| The voice comes from the wrong side | AirPods must be on the Mac, with Apple's Spatial Audio off. |

**Stuck at 30 pictures a second?** Check `maxQueuedFrames` in `HeadsetRoom.cs`. At 2, iOS gives the app only 2 pictures to draw on, so it has to wait for the screen. Changing it to 3 took us from 30 to 60. The app also restarts its drawing timer by itself if it starts slow (`new timer` in the test numbers).

**Real steps are off.** ARKit can move you with real steps, but it needs the back camera, and we chose the controller. Set `walkWithSteps` to true in `HeadsetRoom.cs` to bring it back.

## What came before
The Mac used to draw the room and stream it to Safari. Pictures usually took about 30 ms, but the slow ones took over 100 ms, and that felt laggy. The phone itself was fast enough, so the drawing moved here.
