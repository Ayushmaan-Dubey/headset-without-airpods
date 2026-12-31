#!/bin/bash
# Makes the iPhone app and opens it in Xcode.   Run:  bash ~/code/headset/build.sh
cd "$(dirname "$0")" || exit 1
VERSION=6000.0.85f2
EDITOR="/Applications/Unity/Hub/Editor/$VERSION"
UNITY="$EDITOR/Unity.app/Contents/MacOS/Unity"
stop() { echo; echo "STOPPED: $1"; exit 1; }

[ -x "$UNITY" ] || stop "Unity $VERSION isn't in the usual place ($EDITOR)."
[ -d "$EDITOR/PlaybackEngines/iOSSupport" ] || [ -d "$EDITOR/Unity.app/Contents/PlaybackEngines/iOSSupport" ] || \
  stop "iOS Build Support isn't installed yet. Unity Hub > Installs > gear next to $VERSION > Add modules > iOS Build Support."
[ -d /Applications/Xcode.app ] || stop "Xcode isn't in Applications."
[ -f Assets/Room/MyRoom.obj ] || stop "The room scan is missing from Assets/Room."
# The agents' bodies come from the ai-agents project, so they're only stored once on GitHub.
AGENTS="$HOME/code/ai-agents/Unity/Resources"
for WHO in Advisor Scout Skeptic; do
  if [ ! -f "Assets/Characters/$WHO/$WHO.fbx" ]; then
    [ -f "$AGENTS/$WHO/$WHO.fbx" ] || stop "The agents' bodies are missing. Get the ai-agents project into ~/code first."
    mkdir -p "Assets/Characters/$WHO"
    cp "$AGENTS/$WHO/"*.fbx "$AGENTS/$WHO/"*.jpg "Assets/Characters/$WHO/"
    cp "$AGENTS/$WHO/"*.png "Assets/Characters/$WHO/" 2>/dev/null
  fi
done

# A secret code that the phone app and the Mac share, so nobody else on the Wi-Fi can join the room.
CODE="$HOME/.config/clutter-scout/phone_code"
if [ ! -s "$CODE" ]; then mkdir -p "$(dirname "$CODE")"; (umask 077; openssl rand -hex 16 > "$CODE"); fi
# Tells the phone where this Mac is: its name first, then its addresses right now.
mkdir -p Assets/Private
{ cat "$CODE"; echo "$(scutil --get LocalHostName).local"; ifconfig | grep -oE 'inet (10|192\.168|172\.(1[6-9]|2[0-9]|3[01]))\.[0-9.]+' | cut -d' ' -f2; } > Assets/Private/mac.txt

if ps ax | grep "[p]rojectPath" | grep -q "code/headset"; then stop "This project is already open in Unity. Close it, then run this again."; fi

# If Xcode knows exactly one Apple ID team, use it, so there's less to click later.
TEAMS=$( { defaults read com.apple.dt.Xcode IDEProvisioningTeams; defaults read com.apple.dt.Xcode IDEProvisioningTeamByIdentifier; } 2>/dev/null \
  | grep -o 'teamID = "\{0,1\}[A-Z0-9]\{10\}' | grep -o '[A-Z0-9]\{10\}$' | sort -u)
# Or keep the team you picked in Xcode last time.
[ "$(echo "$TEAMS" | grep -c .)" = 1 ] || TEAMS=$(grep -o 'DEVELOPMENT_TEAM = [A-Z0-9]\{10\}' Build/iPhone/Unity-iPhone.xcodeproj/project.pbxproj 2>/dev/null | grep -o '[A-Z0-9]\{10\}$' | sort -u)
[ "$(echo "$TEAMS" | grep -c .)" = 1 ] && export HEADSET_TEAM="$TEAMS"

echo "Building. This takes a minute or two."
rm -f build.log
"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget iOS -executeMethod BuildForPhone.Go -logFile "$PWD/build.log" &
PID=$!
trap 'kill $PID 2>/dev/null; echo; echo "Cancelled."; exit 1' INT
SECONDS=0
while kill -0 $PID 2>/dev/null; do printf "\r  %d min %02d s" $((SECONDS/60)) $((SECONDS%60)); sleep 1; done
wait $PID; CODE=$?
echo
if [ $CODE -ne 0 ] || ! grep -q "HEADSET BUILD OK" build.log; then
  grep -E "HEADSET BUILD FAILED|error CS[0-9]+|No valid Unity Editor license" build.log | sort -u | head -8
  stop "The build didn't finish. Tell Claude. The full details are in build.log."
fi
echo "DONE. Opening Xcode: plug in your iPhone, pick it at the top, and press the play button."
[ -n "$HEADSET_TEAM" ] && echo "(Your Apple ID team is already set.)" || echo "(First pick your Apple ID under Signing & Capabilities > Team.)"
open Build/iPhone/Unity-iPhone.xcodeproj
