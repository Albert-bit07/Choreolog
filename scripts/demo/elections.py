"""Exercise the shipped node and CLI. Only harness-owned loopback links can be cut."""
import argparse
import asyncio
import json
from pathlib import Path
import re
import socket
import tempfile
import time


async def exercise(binary, engine, seed=18, probe=None):
    start = time.monotonic()
    procs, servers, links = {}, {}, {}
    isolated = None
    ids = range(3)

    def log(event, **fields):
        print(json.dumps(dict(engine=engine, seed=seed, elapsed_ms=round(1000*(time.monotonic()-start), 2),
                              event=event, **fields)), flush=True)

    async def relay(src, dst):
        while data := await src.read(65536):
            dst.write(data)
            await dst.drain()

    async def bridge(reader, writer, pair):
        other = None
        tasks = []
        links[writer] = pair
        try:
            if isolated in pair:
                return
            upstream, other = await asyncio.open_connection("127.0.0.1", ports[pair[1]])
            if isolated in pair:
                return
            tasks = [asyncio.create_task(relay(reader, other)),
                     asyncio.create_task(relay(upstream, writer))]
            await asyncio.wait(tasks, return_when=asyncio.FIRST_COMPLETED)
        except OSError:
            pass  # A stopped node is unreachable.
        finally:
            links.pop(writer, None)
            writer.close()
            if other:
                other.close()
            for task in tasks:
                task.cancel()
            await asyncio.gather(*tasks, return_exceptions=True)

    async def cli(i, command, *args):
        proc = await asyncio.create_subprocess_exec(
            str(binary / "choreoos-cli"), "--output", "json", command,
            "--leader", f"127.0.0.1:{ports[i]}", *args,
            stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.STDOUT)
        try:
            output, _ = await asyncio.wait_for(proc.communicate(), 8)
        finally:
            if proc.returncode is None:
                proc.kill()
                await proc.wait()
        if proc.returncode:
            raise RuntimeError(output.decode())
        return output.decode().strip()

    async def launch(i):
        peers = []
        for j in ids:
            if i != j:
                port = servers[i, j].sockets[0].getsockname()[1]
                peers.append(f"n{j}@127.0.0.1:{port}")
        data = root / f"n{i}"
        config = root / f"{i}.conf"
        config.write_text(f"id: n{i}\nleader: n0\ndata: {data}\nlisten: 127.0.0.1:{ports[i]}\n"
                          f"peers: {','.join(peers)}\nconsensus_engine: {engine}\nelections: true\n"
                          f"heartbeat_ms: 80\nelection_timeout_min: 7\nelection_timeout_max: 14\n"
                          f"snapshot_every: 0\nrng_seed: {seed+7*i}\n")
        ready = data / "ready"
        ready.unlink(missing_ok=True)
        with (root / f"{i}.log").open("a") as out:
            procs[i] = await asyncio.create_subprocess_exec(
                str(binary / "choreoos-node"), str(config), stdout=out, stderr=out)
        deadline = time.monotonic()+15
        while not ready.exists():
            if procs[i].returncode is not None or time.monotonic() > deadline:
                raise RuntimeError((root / f"{i}.log").read_text())
            await asyncio.sleep(.02)

    async def stop(i):
        p = procs.pop(i)
        if p.returncode is None:
            p.kill()
        await p.wait()

    async def observe(members, floor=0, agree=False, min_term=0):
        deadline = time.monotonic()+25
        while True:
            states = {i: json.loads(await cli(i, "status")) for i in members}
            leaders = [i for i, s in states.items() if s["role"] == "leader"]
            if len(leaders) == 1:
                i = leaders[0]
                s = states[i]
                if (s["term"] >= min_term and s["commit"] >= floor and
                        (not agree or all((v["commit"], v["hash"], v["term"]) ==
                                          (s["commit"], s["hash"], s["term"])
                                          for v in states.values()))):
                    return i, s
            if time.monotonic() > deadline:
                raise RuntimeError(states)
            await asyncio.sleep(.08)

    async def write(i, k, original=None):
        args = (["create", "--command-id", "init", "--id", "opening",
                 "--width-mm", "20000", "--depth-mm", "12000"] if not k else
                ["add-dancer", "--command-id", f"op{k}", "--id", f"d{k}",
                 "--x-mm", str(k), "--y-mm", "1000", "--count", "1"])
        receipt = await cli(i, *args)
        kind = "committed" if original is None else "duplicate"
        match = re.fullmatch(kind+r" index=(\d+) hash=([0-9a-f]+)", receipt)
        if not match or (original is not None and int(match[1]) != original):
            raise RuntimeError(receipt)
        log(kind, node=i, operation=k, index=int(match[1]), hash=match[2])
        return int(match[1]), match[2]

    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        reservations = [socket.socket() for _ in ids]
        try:
            for sock in reservations:
                sock.bind(("127.0.0.1", 0))
            ports = [s.getsockname()[1] for s in reservations]
            for i in ids:
                for j in ids:
                    if i != j:
                        servers[i, j] = await asyncio.start_server(
                            lambda r, w, pair=(i, j): bridge(r, w, pair), "127.0.0.1", 0)
            for i in ids:
                reservations[i].close()
                await launch(i)
            first, state = await observe(ids)
            log("leader", **state)
            a, _ = await write(first, 0)
            b, digest = await write(first, 1)
            first, state = await observe(ids, b, True)
            if b <= a or state["hash"] != digest:
                raise RuntimeError(state)
            lost = time.monotonic()
            await stop(first)
            log("killed", node=first)
            second, elected = await observe(list(procs), b, min_term=state["term"]+1)
            log("reelected", observed_ms=round((time.monotonic()-lost)*1000, 2), **elected)
            c, digest = await write(second, 2)
            log("resumed", since_kill_ms=round((time.monotonic()-lost)*1000, 2))
            await launch(first)
            second, state = await observe(ids, c, True)
            if c <= b or state["hash"] != digest:
                raise RuntimeError(state)
            log("rejoined", **state)
            isolated = second
            for writer, pair in list(links.items()):
                if isolated in pair:
                    writer.close()
            log("isolated", node=second)
            third, state = await observe([i for i in ids if i != second], c,
                                         min_term=state["term"]+1)
            d, majority_hash = await write(third, 3)
            minority = json.loads(await cli(second, "status"))
            if d <= c or minority["commit"] >= d:
                raise RuntimeError(minority)
            if probe:
                await asyncio.to_thread(probe, ports[second], ports[third], d, majority_hash)
                log("split_reads_checked", index=d, hash=majority_hash)
            isolated = None
            log("healed", minority_index=minority["commit"])
            leader, state = await observe(ids, d, True)
            for k, index in enumerate([a, b, c, d]):
                _, digest = await write(leader, k, index)
                if digest != state["hash"]:
                    raise RuntimeError("retry changed state")
            _, final = await observe(ids, d, True)
            if final != state:
                raise RuntimeError((state, final))
            log("converged", **final)
        finally:
            for sock in reservations:
                sock.close()
            for server in servers.values():
                server.close()
            for i in list(procs):
                await stop(i)
            for server in servers.values():
                await server.wait_closed()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("binary", type=Path)
    parser.add_argument("engine", choices=["legacy", "transition"])
    parser.add_argument("--seed", type=int, default=18)
    args = parser.parse_args()
    if not 0 < args.seed <= 2147483633:
        parser.error("seed outside supported range")
    asyncio.run(exercise(args.binary.resolve(), args.engine, args.seed))
