#!/bin/bash
# Like capture_frame.sh, but moves the pointer on the virtual 3840x1080 screen and saves one frame per position.
# Usage: pointer_capture.sh OUTPREFIX MOD REPLAY SECONDS "X,Y X,Y,click ..." [extra game arguments...]
# Example: pointer_capture.sh /tmp/p ts x.orarep 25 "3420,96,click 1600,300" Graphics.Stereo=True
# X,Y are window positions: in stereo the window is two eyes wide, so eye position (800,300) is window position (1600,300).
# ",click" presses the left button there, for example on the radar to move the camera. Frames go to OUTPREFIX-<n>.png.
# Needs what capture_frame.sh needs, and python3 with libX11 and libXtst (xpointer.py). Run from the repository root.
set -euo pipefail
# WSLg mounts /tmp/.X11-unix read-only: see capture_frame.sh
if [[ -d /tmp/.X11-unix && ! -w /tmp/.X11-unix && -z ${CAPTURE_FRAME_NS:-} ]]; then
	CAPTURE_FRAME_NS=1 exec unshare --map-root-user --mount "$0" "$@"
fi
[[ -z ${CAPTURE_FRAME_NS:-} ]] || mount -t tmpfs tmpfs /tmp/.X11-unix
here=$(cd "$(dirname "$0")" && pwd)
root=$(pwd); prefix=$(realpath -m "$1"); mod=$2; replay=$(realpath "$3"); wait_s=$4; positions=$5; shift 5
content=${XDG_CONFIG_HOME:-$HOME/.config}/openra/Content
[[ -f $root/bin/OpenRA.dll ]] || { echo "no build in $root/bin: run from the repository root after make" >&2; exit 1; }
[[ -d $content/$mod ]] || { echo "no content for $mod in $content" >&2; exit 1; }
tmp=$(mktemp -d); game=; xvfb=
cleanup() { [[ $game ]] && kill "$game" 2>/dev/null; [[ $xvfb ]] && kill "$xvfb" 2>/dev/null; wait 2>/dev/null; rm -rf "$tmp"; }
trap cleanup EXIT
ln -s "$content" "$tmp/Content"
exec 3> "$tmp/display"
Xvfb -displayfd 3 -screen 0 3840x1080x24 +extension GLX > "$tmp/xvfb.log" 2>&1 & xvfb=$!
for _ in {1..50}; do [[ -s $tmp/display ]] && break; sleep 0.1; done
[[ -s $tmp/display ]] || { echo "Xvfb did not start:" >&2; tail -n 5 "$tmp/xvfb.log" >&2; exit 1; }
export DISPLAY=:$(cat "$tmp/display") SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy ALSOFT_DRIVERS=null
dotnet bin/OpenRA.dll Engine.EngineDir=".." Engine.LaunchPath="$root/launch-game.sh" Engine.SupportDir="$tmp" \
	Game.Mod="$mod" Graphics.Mode=Windowed Graphics.WindowedSize=3840,1080 Game.ViewportEdgeScroll=False \
	Launch.Replay="$replay" "$@" > "$prefix.log" 2>&1 & game=$!
sleep "$wait_s"
kill -0 "$game" 2>/dev/null || { echo "game exited early, see $prefix.log" >&2; exit 1; }
n=0
for p in $positions; do
	n=$((n + 1))
	IFS=, read -r px py pclick <<< "$p"
	# Two steps, so that the game sees a movement that ends on the position
	python3 -I "$here/xpointer.py" "$(( px - 3 ))" "$(( py - 3 ))"
	sleep 0.3
	python3 -I "$here/xpointer.py" "$px" "$py" ${pclick:+"$pclick"}
	sleep 2
	import -window root "$prefix-$n.png"
	echo "saved $prefix-$n.png at $p"
done
if grep -iE 'exception' "$prefix.log"; then exit 1; fi
