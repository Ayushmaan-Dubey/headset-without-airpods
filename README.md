# Headset (without AirPods)
The **phone's own motion sensor** tracks your head. For the version where AirPods track your head, see [AyushHeadTracker-](https://github.com/Ayushmaan-Dubey/AyushHeadTracker-).

Walk around a scanned room with an iPhone. The phone draws everything itself, so nothing is streamed and Wi-Fi can't cause lag.

**Status: runs on an iPhone 14. Looking around and walking work. The first version was locked to 30 pictures a second, being fixed.**

## Build it
1. In Unity Hub, add **iOS Build Support** to Unity 6000.0.85f2. Xcode needs its iOS part installed too.
2. Put the scan in `Assets/Room` as `MyRoom.obj` and `MyRoomTexture.jpg`. It's private, so git ignores that folder.
3. Run `bash build.sh`. It sets up the scene and the app, makes the Xcode project and opens it.
4. In Xcode, pick your Apple ID team, pick your iPhone, and press play.

## Use it
Pair the Xbox controller to the **iPhone** in Settings > Bluetooth. Hold the phone sideways with the front camera on the **left**.
- **Left stick:** walk where you're looking
- **Y:** face forward again
- **Tap:** one picture, or two eyes for a headset box
- **Two fingers:** back to the start

## How it works
| File | What it does |
|---|---|
| `Assets/Plugins/iOS/PhoneSensors.mm` | Reads the motion sensor (100 a second) and ARKit's position (60 a second) |
| `Assets/Scripts/HeadMath.cs` | Turns Apple's directions into Unity's |
| `Assets/Scripts/HeadPose.cs` | Mixes both: fast turning from the motion sensor, walking from the camera. It aims 40 ms ahead, because that's about how long a picture takes to show |
| `Assets/Scripts/HeadsetRoom.cs` | Moves the cameras and shows the test numbers |
| `Assets/Editor/BuildForPhone.cs` | Does all the Unity setup by itself |

**Real steps are off for now.** ARKit can move you with real steps. It works, but it needs the back camera, and we chose the controller. Set `walkWithSteps` to true in `HeadsetRoom.cs` to bring it back. Camera pictures are never saved or sent.

## What came before
The Mac used to draw the room and stream it to Safari. Pictures usually took about 30 ms, but the slow ones took over 100 ms, and that made it feel laggy. The phone itself was fast enough, so the drawing moved here.
