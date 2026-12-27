"""Start a disposable, loopback-only Systems in Motion session."""
import argparse
import json
import os
from pathlib import Path
import socket
import subprocess
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]


def run(binary, root, check):
    children = []
    env = dict(os.environ, TEMPORAL_NAMESPACE="default", CHOREO_BIN=str(binary))
    for name in ("CHOREO_MANAGEMENT_TLS_DIR", "CHOREO_CLIENT_TLS_DIR"):
        env.pop(name, None)
    reservations = [socket.socket() for _ in range(7)]
    for s in reservations:
        s.bind(("127.0.0.1", 0))
    ports = [str(s.getsockname()[1]) for s in reservations]
    address = "127.0.0.1:" + ports[6]
    env.update(TEMPORAL_ADDRESS=address, CHOREO_PORTS=",".join(ports[3:6]))

    def start(*args):
        proc = subprocess.Popen(args, env=env, cwd=ROOT)
        children.append(proc)
        return proc

    def wait(condition, seconds=45):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            for proc in children:
                if proc.poll() is not None:
                    raise RuntimeError(f"{proc.args[0]} exited with {proc.returncode}")
            if condition():
                return
            time.sleep(.25)
        raise TimeoutError("Service readiness deadline expired")

    def cluster():
        rows = []
        for port in ports[:3]:
            reply = subprocess.run([binary / "choreoos-cli", "--output", "json", "status",
                                    "--leader", "127.0.0.1:" + port], capture_output=True, timeout=5)
            if reply.returncode:
                return False
            rows.append(json.loads(reply.stdout))
        return (sum(r["role"] == "leader" for r in rows) == 1 and
                len({(r["term"], r["commit"], r["hash"]) for r in rows}) == 1)

    def dll(name):
        return ROOT / "dotnet-dashboard/src" / name / "bin/Release/net8.0" / (name + ".dll")

    try:
        reservations[6].close()
        start("temporal", "server", "start-dev", "--headless", "--ip", "127.0.0.1",
              "--port", ports[6], "--metrics-port", "0", "--db-filename", root / "history.db")
        wait(lambda: subprocess.run(["temporal", "operator", "cluster", "health", "--address", address],
                                    capture_output=True, timeout=6).returncode == 0)
        for i in range(3):
            text = (ROOT / f"deploy/{i+1}.conf").read_text().replace("/data/node", str(root / str(i)))
            for j in range(3):
                text = text.replace(f":730{j+1}", ":" + ports[j])
            config = root / f"{i}.conf"
            config.write_text(text)
            reservations[i].close()
            start(binary / "choreoos-node", config)
            reservations[i+3].close()
            start(binary / "choreoos-management", ports[i], ports[i+3])
        wait(cluster)
        start("dotnet", dll("ChoreoOS.TemporalWorker"))
        wait(lambda: subprocess.run(["temporal", "task-queue", "describe", "--address", address,
                                     "--task-queue", "choreolog-v1", "--output", "json"],
                                    capture_output=True, timeout=8).stdout.find(b"identity") >= 0)
        for port in ports[3:6]:
            with socket.create_connection(("127.0.0.1", int(port)), 3):
                pass
        print("Ready: one leader, matching replicas, three listeners and worker poller", flush=True)
        print("Local management ports", env["CHOREO_PORTS"], flush=True)
        if not check:
            dashboard = start("dotnet", dll("ChoreoOS.Dashboard"))
            if dashboard.wait():
                raise RuntimeError("Desktop exited with an error")
    finally:
        for s in reservations:
            s.close()
        for proc in reversed(children):
            if proc.poll() is None:
                proc.terminate()
            try:
                proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("binary", type=Path)
    parser.add_argument("--check", action="store_true", help="exit after service checks without opening a window")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="choreolog-") as directory:
        run(args.binary.resolve(), Path(directory), args.check)
