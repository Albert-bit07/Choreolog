"""Exercise a fresh, dedicated Compose stack. Mutates and restarts the stack."""
import json
import os
import subprocess
import time
import uuid

compose = ["docker", "compose", "-f", "temporal/docker-compose.yml", "-f", "deploy/stack.yml"]
nodes = ["node1", "node2", "node3"]
gateways = ["gateway1", "gateway2", "gateway3"]
groups = [["postgres"], ["temporal"], ["loopback"], nodes, gateways, ["worker", "temporal-ui"]]


def run(*args):
    return subprocess.check_output(args, text=True, timeout=135).strip()


def require(ok, detail):
    if not ok:
        raise AssertionError(detail)


def workflow(action, key, *args):
    return json.loads(run(*compose, "run", "--rm", "--no-deps", "-T", "--entrypoint",
                          "temporal", "temporal-namespace", "workflow", action,
                          "--address", "temporal:7233", "--namespace",
                          os.environ.get("TEMPORAL_NAMESPACE", "choreoos"),
                          "--workflow-id", key, "--output", "json", *args))


def result(key):
    reply = workflow("result", key)
    require(reply["status"] == "COMPLETED" and reply["result"]["Phase"] == "Completed", reply)
    rows = reply["result"]["Completed"]
    require(len(rows) == 1, rows)
    return rows[0]


def execute(key, kind, data):
    workflow("start", key, "--type", kind, "--task-queue", "choreolog-v1",
             "--execution-timeout", "90s", "--input", json.dumps(data))
    return result(key)


def agreement(floor):
    for _ in range(30):
        rows = [json.loads(run(*compose, "exec", "-T", node, "choreoos-cli", "--output",
                               "json", "status", "--leader", f"127.0.0.1:730{i}"))
                for i, node in enumerate(nodes, 1)]
        if (sum(r["role"] == "leader" for r in rows) == 1 and rows[0]["commit"] >= floor
                and len({(r["term"], r["commit"], r["hash"]) for r in rows}) == 1):
            print("All three replicas agree", rows[0], flush=True)
            return rows[0]
        time.sleep(1)
    raise AssertionError(rows)


def restart():
    # Restart the same containers without rerunning one-shot schema setup.
    ids = {}
    for group in groups:
        for name in group:
            cid = run(*compose, "ps", "-q", name)
            require(cid and len(cid.splitlines()) == 1, name)
            ids[name] = cid
    for group in reversed(groups):
        run("docker", "stop", "--time", "15", *(ids[name] for name in group))
    for group in groups:
        run("docker", "start", *(ids[name] for name in group))
        for name in group:
            if name in nodes or name in ("postgres", "temporal"):
                for _ in range(160):
                    if run("docker", "inspect", "-f", "{{.State.Health.Status}}", ids[name]) == "healthy":
                        break
                    time.sleep(1)
                else:
                    raise TimeoutError(name)


def main():
    require(os.environ.get("CHOREO_DISPOSABLE_STACK") == "1", "requires an isolated fresh stack")
    key = "save-" + uuid.uuid4().hex
    cue = {"OperationId": key, "CanonicalCommand": "schema=1;type=CREATE_CHOREOGRAPHY;"
           f"cmd={key};choreo=opening;tick=0;width=20000;depth=12000;overlap=forbidden;travel=5000"}
    payload = {"Commands": [cue]}
    first = execute(key, "ChoreographyDeploymentWorkflow", payload)
    require(first["OperationId"] == key and not first["Duplicate"], first)
    before = agreement(first["Index"])
    require(before["hash"] == first["Hash"], first)
    restart()
    require(result(key) == first, "PostgreSQL-backed workflow result changed")
    after = agreement(before["commit"])
    retry = execute(key + "-retry", "ChoreographyDeploymentWorkflow", payload)
    require(retry["Duplicate"] and retry["OperationId"] == key and retry["Index"] == first["Index"], retry)
    read = execute(key + "-verify", "RecoveryWorkflow", after["commit"])
    final = agreement(after["commit"])
    require(read["Index"] == final["commit"] == after["commit"]
            and read["Hash"] == final["hash"] == after["hash"], read)
    print("PASS persisted workflow and replica receipt", first, retry, read, flush=True)
    if os.environ.get("CHOREO_RESTORE_DRILL") == "1":
        from offline_restore import restore
        restore(compose, groups, run)
        require(result(key) == first and result(key + "-retry") == retry,
                "Restored workflow receipts changed")
        restored = agreement(final["commit"])
        duplicate = execute(key + "-restored", "ChoreographyDeploymentWorkflow", payload)
        require(duplicate["Duplicate"] and duplicate["OperationId"] == key and
                duplicate["Index"] == first["Index"], duplicate)
        probe = execute(key + "-probe", "RecoveryWorkflow", restored["commit"])
        settled = agreement(restored["commit"])
        require(probe["Index"] == settled["commit"] == restored["commit"] and
                probe["Hash"] == settled["hash"] == restored["hash"], probe)
        print("PASS cold restore, original receipt and quorum read", duplicate, probe)


if __name__ == "__main__":
    main()
