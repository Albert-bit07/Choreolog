"""Three shipped processes, one synchronous CLI client. JSON lines on stdout."""
import argparse
import json
import math
from pathlib import Path
import re
import socket
import statistics
import subprocess
import tempfile
import time


def run(binary, count, gap, recovery=False, engine=None):
    if engine and recovery:
        raise ValueError("fixed-leader recovery requires elections off")
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        processes = {}
        sockets = [socket.socket() for _ in range(3)]
        for sock in sockets:
            sock.bind(("127.0.0.1", 0))
        endpoints = [f"127.0.0.1:{s.getsockname()[1]}" for s in sockets]
        for sock in sockets:
            sock.close()

        def launch(i):
            peers = ",".join(f"n{j}@{ep}" for j, ep in enumerate(endpoints) if j != i)
            config = root / f"{i}.conf"
            data = root / str(i)
            mode = ("consensus_engine: legacy\nelections: false\n" if not engine else
                    f"consensus_engine: {engine}\nelections: true\nelection_timeout_min: 7\n"
                    f"election_timeout_max: 14\nrng_seed: {25 + 7*i}\n")
            config.write_text(f"id: n{i}\nleader: n0\ndata: {data}\nlisten: {endpoints[i]}\n"
                              f"peers: {peers}\nheartbeat_ms: 50\nsnapshot_every: 0\n"
                              + mode)
            ready = data / "ready"
            ready.unlink(missing_ok=True)
            with (root / f"{i}.log").open("a") as log:
                processes[i] = subprocess.Popen([binary / "choreoos-node", config],
                                                stdout=log, stderr=subprocess.STDOUT)
            deadline = time.monotonic() + 10
            while not ready.exists():
                if processes[i].poll() is not None or time.monotonic() > deadline:
                    raise RuntimeError((root / f"{i}.log").read_text())
                time.sleep(.005)

        def kill(i):
            process = processes.pop(i)
            process.kill()
            process.wait(timeout=5)

        def call(i, command, *flags):
            result = subprocess.run([binary / "choreoos-cli", "--output", "json", command,
                                     "--leader", endpoints[i], *flags],
                                    text=True, capture_output=True, timeout=10)
            if result.returncode:
                raise RuntimeError(result.stdout + result.stderr)
            return result.stdout.strip()

        def converge(index, digest):
            deadline = time.monotonic() + 15
            while True:
                states = [json.loads(call(i, "status")) for i in processes]
                if all(s["ok"] and (s["commit"], s["hash"]) == (index, digest)
                       for s in states):
                    return
                if time.monotonic() > deadline:
                    raise RuntimeError((index, digest, states))
                time.sleep(.005)

        def write(k):
            if k == 0:
                return call(leader, "create", "--command-id", "init", "--id", "opening",
                            "--width-mm", "20000", "--depth-mm", "12000")
            return call(leader, "add-dancer", "--command-id", f"op{k}", "--id", f"d{k}",
                        "--x-mm", str(k), "--y-mm", "1000", "--count", "1")

        def commit(k):
            receipt = write(k)
            match = re.fullmatch(rf"committed index={base+k+1} hash=([0-9a-f]+)", receipt)
            if not match:
                raise RuntimeError(receipt)
            return match[1]

        try:
            for i in (1, 2, 0):
                launch(i)
            leader, base = 0, 0
            if engine:
                deadline = time.monotonic() + 15
                while True:
                    states = [json.loads(call(i, "status")) for i in range(3)]
                    leaders = [i for i, row in enumerate(states) if row["role"] == "leader"]
                    if (len(leaders) == 1 and states[0]["commit"] > 0 and
                            len({(r["term"], r["commit"], r["hash"]) for r in states}) == 1):
                        leader, base = leaders[0], states[0]["commit"]
                        break
                    if time.monotonic() > deadline:
                        raise RuntimeError(states)
                    time.sleep(.02)
            follower = 2 if leader != 2 else 1
            for k in range(11):
                digest = commit(k)
            converge(base + 11, digest)
            if gap:
                kill(follower)
                if recovery:
                    print(f"Killed n2 at 11. Committing {count} writes on n0 and n1.", flush=True)
            samples = []
            start = time.perf_counter_ns()
            for k in range(11, 11 + count):
                t = time.perf_counter_ns()
                digest = commit(k)
                samples.append((time.perf_counter_ns() - t) / 1e6)
            elapsed = time.perf_counter_ns() - start
            index = base + count + 11
            converge(index, digest)
            restart = None
            if gap:
                t = time.perf_counter_ns()
                launch(follower)
                converge(index, digest)
                restart = (time.perf_counter_ns() - t) / 1e6
            if recovery:
                print(f"All nodes committed {index} hash={digest}", flush=True)
                kill(0)
                print("Killed fixed leader. Restarting from its original data directory.", flush=True)
                launch(0)
                converge(index, digest)
                for k in range(index):
                    receipt = write(k)
                    if receipt != f"duplicate index={base+k+1} hash={digest}":
                        raise RuntimeError(receipt)
                converge(index, digest)
                print(f"Recovered all {index} original receipts, unchanged hash={digest}", flush=True)
                digest = commit(index)
                index += 1
                converge(index, digest)
                print(f"Fresh majority write converged at {index} hash={digest}", flush=True)
            ordered = sorted(samples)
            return dict(engine=engine or "legacy", elections=bool(engine), leader=leader,
                        initial_commit=base, gap=count if gap else 0, index=index, hash=digest,
                        latency_ms=samples, writes_s=count * 1e9 / elapsed,
                        variance_ms2=statistics.variance(samples), recovery_ms=restart,
                        **{f"p{p}_ms": ordered[math.ceil(p * count / 100) - 1]
                           for p in (50, 95, 99)})
        finally:
            for i in list(processes):
                kill(i)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("binary_dir", type=Path)
    parser.add_argument("--count", type=int, default=200)
    parser.add_argument("--runs", type=int, default=3)
    parser.add_argument("--gap", action="store_true")
    parser.add_argument("--engine", choices=["legacy", "transition"],
                        help="enable elections on this backend (default is fixed legacy leader)")
    args = parser.parse_args()
    if not 2 <= args.count <= 10000 or args.runs < 1:
        parser.error("use 2..10000 writes and at least one run")
    for _ in range(args.runs):
        print(json.dumps(run(args.binary_dir.resolve(), args.count, args.gap, engine=args.engine)), flush=True)
