#!/usr/bin/env bash
# Must run inside the private Xvfb display created by CI.
set -euo pipefail
: "${DISPLAY:?private display required}"
if [[ ${CHOREO_XVFB_TEST:-} != 1 ]]; then exit 2; fi
mkdir -p "$2"
openbox >"$2/window-manager.log" 2>&1 &
wm=$!
CHOREO_TEST_MODE=1 setsid python3 scripts/demo/desktop.py "$1" >"$2/session.log" 2>&1 &
launcher=$!
cleanup() {
    kill -TERM -- "-$launcher" 2>/dev/null || true
    kill "$wm" 2>/dev/null || true
    cat "$2/session.log"
}
trap 'cleanup "$@"' EXIT
wait_title() {
    for attempt in {1..150}; do
        kill -0 "$launcher" || return 1
        window=$(xdotool search --onlyvisible --name "ChoreoLog.*$1" 2>/dev/null | head -1 || true)
        if [[ -n "$window" ]]; then
            xdotool windowactivate --sync "$window"
            xdotool getwindowname "$window"
            return
        fi
        sleep .2
    done
    echo "Timed out waiting for $1"
    xdotool search --onlyvisible --name ChoreoLog getwindowname || true
    exit 1
}
capture() {
    sleep .5
    import -window "$window" "$2/$1.png"
}
wait_title Overview
xdotool key ctrl+2
wait_title "Studio.*Ready to create"
xdotool key ctrl+Return
wait_title "Studio.*opening.*0 active"
xdotool key ctrl+d
xdotool type --delay 80 Maya
xdotool mousemove --window "$window" 540 350 click 1
xdotool key ctrl+Return
wait_title "Studio.*opening.*1 active"
ports=$(awk '/^Local management ports / {print $4}' "$2/session.log")
python3 - "$ports" "$2/index" <<'CHECK'
import re, sys, grpc
import choreoos_management_pb2 as api
import choreoos_management_pb2_grpc as services
for port in sys.argv[1].split(","):
    with grpc.insecure_channel("127.0.0.1:" + port) as channel:
        client = services.ChoreoManagementStub(channel)
        if client.GetNodeStatus(api.GetNodeStatusRequest(), timeout=4).role != "leader":
            continue
        stage = client.GetState(api.GetStateRequest(consistency=api.LINEARIZABLE), timeout=5)
        match = re.search(r"dancer=Maya:(\d+),(\d+):active", stage.canonical_state)
        if stage.served_consistency != api.LINEARIZABLE or not match or match.groups() == ("1000","1000"):
            raise RuntimeError(stage)
        with open(sys.argv[2], "w") as saved:
            saved.write(str(stage.applied_index))
        print("Pointer position committed", match.groups(), "at index", stage.applied_index)
        break
else:
    raise RuntimeError("no leader")
CHECK
stage_index=$(cat "$2/index")
capture stage "$2"
xdotool windowsize --sync "$window" 920 660
capture compact "$2"
for view in 1 3 4 5 6; do
    names=("" Overview Studio Timeline Performance Recovery Workflows)
    xdotool key "ctrl+$view"
    wait_title "${names[$view]}"
    if [[ $view == 5 ]]; then
        xdotool key ctrl+r
        wait_title "Recovery lab.*Passed"
    elif [[ $view == 6 ]]; then
        # Wait for initial workflow discovery before invoking verification.
        wait_title "Workflows.*Ready"
        xdotool key ctrl+r
        wait_title "Workflows.*Verified #$stage_index$"
    fi
    capture "view-$view" "$2"
done
python3 scripts/tests/stage_target.py "$2"
xdotool key alt+F4
wait "$launcher"
echo "PASS native X11 keyboard submission, stage click, compact layout and navigation"
