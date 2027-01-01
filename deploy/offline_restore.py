"""Cold restore drill for the disposable Compose project only."""
import json
from pathlib import Path
import subprocess
import tempfile


def volume(run, container, destination):
    mounts = json.loads(run("docker", "inspect", "-f", "{{json .Mounts}}", container))
    names = [m["Name"] for m in mounts
             if m["Type"] == "volume" and m["Destination"] == destination]
    if len(names) != 1 or not names[0]:
        raise RuntimeError(f"Expected one named volume at {destination}")
    return names[0]


def archive(image, name, action, path):
    # Use the stack's own PostgreSQL image for GNU tar. Stream binary data
    # through the CLI, without exposing a host directory to the container.
    mount = f"type=volume,source={name},target=/store,volume-nocopy"
    if action != "extract":
        mount += ",readonly"
    command = ["docker", "run", "--rm", "-i", "--network", "none",
               "--mount", mount, "--entrypoint", "tar", image,
               "--numeric-owner", "-C", "/store", "--" + action, "-f", "-"]
    if action == "create":
        with path.open("xb") as stream:
            subprocess.run([*command, "."], stdout=stream, check=True, timeout=180)
    else:
        with path.open("rb") as stream:
            subprocess.run(command, stdin=stream, check=True, timeout=180)


def restore(compose, groups, run):
    stores = {"postgres": ("postgres-data", "/var/lib/postgresql/data"),
              **{f"node{i}": (f"data{i}", "/data") for i in range(1, 4)}}
    ids = {s: run(*compose, "ps", "-q", s) for s in stores}
    source = {s: volume(run, ids[s], dest) for s, (_, dest) in stores.items()}
    if len(set(source.values())) != 4:
        raise RuntimeError("Expected four distinct source volumes")
    image = run("docker", "inspect", "-f", "{{.Image}}", ids["postgres"])
    # Quiesce writers before the database. Never archive a running PGDATA.
    for group in reversed(groups):
        run(*compose, "stop", "--timeout", "30", *group)
    for service, cid in ids.items():
        state = json.loads(run("docker", "inspect", "-f", "{{json .State}}", cid))
        if state["Status"] != "exited" or state["ExitCode"] not in (0, 143):
            raise RuntimeError(f"Unclean stop for {service}: {state['ExitCode']}")
        if service == "postgres" and state["ExitCode"] != 0:
            raise RuntimeError("PostgreSQL did not shut down cleanly")

    with tempfile.TemporaryDirectory() as temp:
        for service, name in source.items():
            archive(image, name, "create", Path(temp, service + ".tar"))
        copies = {}
        for service, (key, _) in stores.items():
            name = run("docker", "volume", "create", "--label", "choreolog.restore=disposable")
            if not name or name in source.values() or name in copies.values():
                raise RuntimeError("Expected a fresh restore destination")
            copies[key] = name
            path = Path(temp, service + ".tar")
            archive(image, name, "extract", path)
            archive(image, name, "compare", path)
            print("Verified archive against fresh volume", key, name, flush=True)

        # Recreate with the original project and images, skipping all schema jobs.
        # Keep the source volumes intact. Never run two clusters on these ports.
        run(*compose, "down")
        override = Path(temp, "restore.json")
        override.write_text(json.dumps({"volumes": {
            k: {"external": True, "name": v} for k, v in copies.items()}}))
        restored = [*compose, "-f", str(override)]
        for group in groups:
            run(*restored, "up", "--no-deps", "--no-build", "--wait", "--wait-timeout", "110", *group)
        for service, (key, dest) in stores.items():
            cid = run(*restored, "ps", "-q", service)
            if volume(run, cid, dest) != copies[key]:
                raise RuntimeError(f"{service} did not mount the restored volume")
