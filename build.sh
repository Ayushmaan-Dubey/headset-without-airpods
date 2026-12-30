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
