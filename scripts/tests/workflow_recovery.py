"""Real local worker, Temporal dev server (SQLite), three C++ nodes and gateways."""
import json
import os
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import time


def check(value, message):
    if not value:
        raise RuntimeError(message)


def run(binary, worker, root):
    procs = {}
    sockets = [socket.socket() for _ in range(7)]
    for s in sockets:
        s.bind(("127.0.0.1", 0))
    ports = [str(s.getsockname()[1]) for s in sockets]
    endpoint = "127.0.0.1:" + ports[6]
    env = dict(os.environ, TEMPORAL_ADDRESS=endpoint, TEMPORAL_NAMESPACE="default",
               CHOREO_PORTS=",".join(ports[3:6]))
    for key in ("CHOREO_CLIENT_TLS_DIR", "CHOREO_MANAGEMENT_TLS_DIR"):
        env.pop(key, None)

    def start(name, *args):
        check(name not in procs, name)
        with (root / f"{name}.log").open("a") as out:
            procs[name] = subprocess.Popen(args, stdout=out, stderr=subprocess.STDOUT, env=env)

    def stop(name):
        p = procs.pop(name)
        if p.poll() is None:
            p.kill()
        p.wait(timeout=8)

    def server():
        start("temporal", "temporal", "server", "start-dev", "--headless", "--ip", "127.0.0.1",
              "--port", ports[6], "--db-filename", root / "temporal.sqlite")
        wait(lambda: subprocess.run(["temporal", "operator", "cluster", "health", "--address", endpoint],
                                    capture_output=True, timeout=8).returncode == 0)

    def wait(fn, seconds=50):
        deadline = time.monotonic()+seconds
        while time.monotonic() < deadline:
            for name, proc in procs.items():
                check(proc.poll() is None, f"{name} exited")
            value = fn()
            if value:
                return value
            time.sleep(.15)
        raise TimeoutError("condition timed out")

    def node(i):
        config = root / f"n{i}.conf"
        peers = ",".join(f"n{j}@127.0.0.1:{ports[j]}" for j in range(3) if j != i)
        config.write_text(f"id: n{i}\nleader: n0\ndata: {root}/n{i}\nlisten: 127.0.0.1:{ports[i]}\n"
                          f"peers: {peers}\nconsensus_engine: transition\nelections: true\n"
                          f"heartbeat_ms: 100\nelection_timeout_min: 6\nelection_timeout_max: 12\nrng_seed: {18+i*7}\n")
        start(i, binary / "choreoos-node", config)

    def cli(i, op, *args):
        return subprocess.run([binary / "choreoos-cli", "--output", "json", op,
                               "--leader", "127.0.0.1:"+ports[i], *args],
                              timeout=6, text=True, capture_output=True)

    def agree(minimum):
        seen = {}
        for i in range(3):
            if i in procs:
                out = cli(i, "status")
                if out.returncode:
                    return None
                seen[i] = json.loads(out.stdout)
        leaders = [i for i in seen if seen[i]["role"] == "leader"]
        if len(leaders) == 1 and len({(s["commit"], s["hash"]) for s in seen.values()}) == 1:
            s = seen[leaders[0]]
            if s["commit"] >= minimum:
                return leaders[0], s

    def workflow(action, key, *args):
        result = subprocess.run(["temporal", "workflow", action, "--address", endpoint,
                                 "--workflow-id", key, "--output", "json", *args],
                                capture_output=True, text=True, timeout=65)
        check(result.returncode == 0, result.stderr + result.stdout)
        return result.stdout

    def receipts(key):
        result = json.loads(workflow("result", key))
        check(result["status"] == "COMPLETED" and result["result"]["Phase"] == "Completed", result)
        rows = result["result"]["Completed"]
        print(key, rows, flush=True)
        return rows

    def launch(key, kind, payload):
        workflow("start", key, "--type", kind, "--task-queue", "choreolog-v1",
                 "--input", json.dumps(payload))

    create = dict(OperationId="init", CanonicalCommand="schema=1;type=CREATE_CHOREOGRAPHY;"
                  "cmd=init;choreo=opening;tick=0;width=20000;depth=12000;overlap=forbidden;travel=5000")
    add = dict(OperationId="add", DelayMs=5000, CanonicalCommand="schema=1;type=ADD_DANCER;"
               "cmd=add;choreo=opening;tick=1;dancer=alice;x=1000;y=1000")
    try:
        sockets[6].close()
        server()
        for i in range(3):
            sockets[i].close()
            node(i)
            sockets[i+3].close()
            start(f"gateway{i}", binary / "choreoos-management", ports[i], ports[i+3])
        first, initial = wait(lambda: agree(1))
        start("worker", "dotnet", worker)
        launch("deploy", "ChoreographyDeploymentWorkflow", {"Commands": [create, add]})
        first, committed = wait(lambda: agree(initial["commit"]+1))
        print("create committed", committed, flush=True)
        # Replica agreement can precede Temporal recording the activity result.
        # Interrupt during the workflow timer, after the first receipt is durable.
        def between_cues():
            events = json.loads(workflow("show", "deploy"))["events"]
            scheduled = [e["activityTaskScheduledEventAttributes"] for e in events
                         if "activityTaskScheduledEventAttributes" in e]
            timers = [e for e in events if "timerStartedEventAttributes" in e]
            if not timers:
                return None
            completed = [e for e in events if "activityTaskCompletedEventAttributes" in e]
            check(len(scheduled) == len(completed) == len(timers) == 1 and
                  scheduled[0]["activityType"]["name"] == "CommitCue" and
                  int(completed[0]["eventId"]) < int(timers[0]["eventId"]) and
                  not any("timerFiredEventAttributes" in e for e in events),
                  "missed the durable interval between init and add")
            return scheduled[0]["activityId"]

        init_id = wait(between_cues)
        print("Temporal recorded init before interruption", init_id, flush=True)
        stop("worker")
        stop(first)
        second, elected = wait(lambda: agree(committed["commit"]+1))
        print("new leader", elected, flush=True)
        stop("temporal")
        server()
        other = next(i for i in range(3) if i not in (first, second))
        stop(other)
        start("worker", "dotnet", worker)
        # Wait for the activity to time out and be retried while only one voter remains.
        def retried():
            state = json.loads(workflow("describe", "deploy"))
            for item in state.get("pendingActivities", []):
                if (item["activityId"] != init_id and item["activityType"]["name"] == "CommitCue"
                        and int(item.get("attempt", 0)) >= 2):
                    return item["activityId"]

        add_id = wait(retried, seconds=70)
        print("Observed add retry without quorum", add_id, flush=True)
        check(cli(second, "status").returncode == 0, "survivor unreachable")
        check(json.loads(cli(second, "status").stdout)["commit"] == elected["commit"],
              "minority commit advanced")
        node(other)
        node(first)
        first_result = receipts("deploy")
        history = json.loads(workflow("show", "deploy"))["events"]
        cues = [e["activityTaskScheduledEventAttributes"] for e in history
                if "activityTaskScheduledEventAttributes" in e]
        check([cue["activityType"]["name"] for cue in cues] ==
              ["CommitCue", "CommitCue", "CheckRecovery"] and
              [cue["activityId"] for cue in cues[:2]] == [init_id, add_id],
              "unexpected cue retry history")
        ids = [(r["OperationId"], r["Index"]) for r in first_result]
        check(len(ids) == 2 and ids[0] == ("init", committed["commit"]) and
              ids[1][0] == "add" and ids[1][1] > ids[0][1] and
              first_result[1]["Attempt"] >= 2, first_result)
        leader, final = wait(lambda: agree(elected["commit"]+1))
        for kind in ("RehearsalWorkflow", "PerformanceWorkflow"):
            launch(kind, kind, {"Commands": [create, dict(add, DelayMs=0)]})
            if kind == "PerformanceWorkflow":
                workflow("signal", kind, "--name", "release")
            duplicates = receipts(kind)
            check(all(r["Duplicate"] for r in duplicates) and
                  [(r["OperationId"], r["Index"]) for r in duplicates] == ids, duplicates)
        launch("verify", "RecoveryWorkflow", final["commit"])
        confirmed = receipts("verify")
        check(confirmed[0]["Index"] == final["commit"] and confirmed[0]["Hash"] == final["hash"],
              confirmed)
        launch("cancel", "PerformanceWorkflow", {"Commands": [create]})
        workflow("cancel", "cancel")
        def cancelled():
            state = json.loads(workflow("describe", "cancel"))
            return state["workflowExecutionInfo"]["status"].endswith("CANCELED")
        wait(cancelled)
        _, after = wait(lambda: agree(final["commit"]))
        check((after["commit"], after["hash"]) == (final["commit"], final["hash"]),
              "workflow retry changed committed state")
        print("PASS", after, flush=True)

        # Age the committed create out of the receipt window using the shipped
        # CLI, then ask a fresh workflow to retry the exact same operation.
        for i in range(256):
            receipt = cli(leader, "add-dancer", "--command-id", f"age-{i}",
                          "--id", f"d{i}", "--x-mm", str(i+1), "--y-mm", "2000",
                          "--count", "1")
            check(receipt.returncode == 0 and
                  receipt.stdout.startswith(f"committed index={after['commit']+i+1} hash="),
                  (receipt.stdout, receipt.stderr))
        _, aged = wait(lambda: agree(after["commit"]+256))
        launch("expired", "RehearsalWorkflow", {"Commands": [create]})

        def failed():
            state = json.loads(workflow("describe", "expired"))
            return state["workflowExecutionInfo"]["status"].endswith("FAILED")

        wait(failed, seconds=30)
        history = json.loads(workflow("show", "expired"))
        events = history["events"]
        failures = [e["activityTaskFailedEventAttributes"] for e in events
                    if "activityTaskFailedEventAttributes" in e]
        starts = [e["activityTaskStartedEventAttributes"] for e in events
                  if "activityTaskStartedEventAttributes" in e]
        check(len(starts) == 1 and starts[0]["attempt"] == 1, starts)
        check(len(failures) == 1, failures)
        info = failures[0]["failure"]["applicationFailureInfo"]
        check(info["type"] == "ReceiptExpired" and info["nonRetryable"] is True, failures)
        _, settled = wait(lambda: agree(aged["commit"]))
        check((aged["commit"], aged["hash"]) == (settled["commit"], settled["hash"]),
              "expired operation changed committed state")
        print("PASS expired activity nonretryable at attempt one", settled, flush=True)
    except Exception:
        for name in ("worker", "temporal", "gateway0", "0"):
            path = root / f"{name}.log"
            if path.exists():
                print(name, path.read_text(errors="replace")[-900:])
        raise
    finally:
        for name in list(procs):
            stop(name)
        for s in sockets:
            s.close()


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as temp:
        run(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve(), Path(temp))
