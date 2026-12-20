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


def run(binary, count, gap):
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
            config.write_text(f"id: n{i}\nleader: n0\ndata: {data}\nlisten: {endpoints[i]}\n"
                              f"peers: {peers}\nheartbeat_ms: 50\nsnapshot_every: 0\n"
                              "consensus_engine: legacy\nelections: false\n")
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
                return call(0, "create", "--command-id", "init", "--id", "opening",
                            "--width-mm", "20000", "--depth-mm", "12000")
            return call(0, "add-dancer", "--command-id", f"op{k}", "--id", f"d{k}",
                        "--x-mm", str(k), "--y-mm", "1000", "--count", "1")

        def commit(k):
            receipt = write(k)
            match = re.fullmatch(rf"committed index={k+1} hash=([0-9a-f]+)", receipt)
            if not match:
                raise RuntimeError(receipt)
            return match[1]

        try:
            for i in (1, 2, 0):
                launch(i)
            for k in range(11):
                digest = commit(k)
            converge(11, digest)
            if gap:
                kill(2)
            samples = []
            start = time.perf_counter_ns()
            for k in range(11, 11 + count):
                t = time.perf_counter_ns()
                digest = commit(k)
                samples.append((time.perf_counter_ns() - t) / 1e6)
            elapsed = time.perf_counter_ns() - start
            index = count + 11
            converge(index, digest)
            restart = None
            if gap:
                t = time.perf_counter_ns()
                launch(2)
                converge(index, digest)
                restart = (time.perf_counter_ns() - t) / 1e6
            ordered = sorted(samples)
            return dict(gap=count if gap else 0, index=index, hash=digest,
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
    args = parser.parse_args()
    if not 2 <= args.count <= 10000 or args.runs < 1:
        parser.error("use 2..10000 writes and at least one run")
    for _ in range(args.runs):
        print(json.dumps(run(args.binary_dir.resolve(), args.count, args.gap)), flush=True)
