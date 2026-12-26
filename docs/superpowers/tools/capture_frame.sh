#!/bin/bash
# Run OpenRA on a virtual 3840x1080 screen and save one frame. No glasses or monitor needed.
# Usage: capture_frame.sh OUT.png MOD REPLAY [SECONDS] [extra game arguments...]
# Example: capture_frame.sh /tmp/f.png ts "$HOME/.config/openra/Replays/ts/{DEV_VERSION}/x.orarep" 25 Graphics.Stereo=True
# Needs Xvfb, ImageMagick's import, a finished build, and installed game content. On WSL2 also unshare (util-linux).
# Uses a temporary support directory, so your own settings are not touched.
set -euo pipefail
# WSLg mounts /tmp/.X11-unix read-only, so Xvfb cannot create its socket and never reports a display.
# Start again in a private mount namespace with a writable one. Nothing outside this script sees it.
if [[ -d /tmp/.X11-unix && ! -w /tmp/.X11-unix && -z ${CAPTURE_FRAME_NS:-} ]]; then
	CAPTURE_FRAME_NS=1 exec unshare --map-root-user --mount "$0" "$@"
fi
[[ -z ${CAPTURE_FRAME_NS:-} ]] || mount -t tmpfs tmpfs /tmp/.X11-unix
out=$(realpath -m "$1"); mod=$2; replay=$(realpath "$3"); wait_s=${4:-25}; shift $(( $# < 4 ? $# : 4 ))
root=$(cd "$(dirname "$0")/../../.." && pwd)
content=${XDG_CONFIG_HOME:-$HOME/.config}/openra/Content
[[ -d $content/$mod ]] || { echo "no content for $mod in $content" >&2; exit 1; }
tmp=$(mktemp -d); game=; xvfb=
cleanup() { [[ $game ]] && kill "$game" 2>/dev/null; [[ $xvfb ]] && kill "$xvfb" 2>/dev/null; wait 2>/dev/null; rm -rf "$tmp"; }
trap cleanup EXIT
ln -s "$content" "$tmp/Content"
exec 3> "$tmp/display"
Xvfb -displayfd 3 -screen 0 3840x1080x24 +extension GLX > "$tmp/xvfb.log" 2>&1 & xvfb=$!
for _ in {1..50}; do [[ -s $tmp/display ]] && break; sleep 0.1; done
[[ -s $tmp/display ]] || { echo "Xvfb did not start:" >&2; tail -n 5 "$tmp/xvfb.log" >&2; exit 1; }
# Force X11 so that SDL can never fall back to a real Wayland desktop.
export DISPLAY=:$(cat "$tmp/display") SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy ALSOFT_DRIVERS=null
cd "$root"
dotnet bin/OpenRA.dll Engine.EngineDir=".." Engine.LaunchPath="$root/launch-game.sh" Engine.SupportDir="$tmp" \
	Game.Mod="$mod" Graphics.Mode=Windowed Graphics.WindowedSize=3840,1080 Game.ViewportEdgeScroll=False \
	Launch.Replay="$replay" "$@" > "$out.log" 2>&1 & game=$!
sleep "$wait_s"
kill -0 "$game" 2>/dev/null || { echo "game exited early, see $out.log" >&2; exit 1; }
import -window root "$out"
grep -iE 'exception' "$out.log" && exit 1
echo "saved $out (log: $out.log)"
