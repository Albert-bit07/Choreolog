# Development operations

## Desktop on a trusted workstation

Build the C++ management targets and .NET solution as described in [the integration guide](../dotnet-dashboard/tests/). Install Python 3.10+ and Temporal CLI 1.11.0 on PATH. From the repository root run

```sh
python3 scripts/demo/desktop.py build/management/cpp-runtime
```

This launches three transition nodes and three plaintext gateways on ephemeral loopback ports, a private SQLite development server, a worker and Avalonia. Add --check to verify service readiness and exit without a desktop. This disposable fixture clears inherited client and gateway TLS directory settings for its own children. Close the window to dispose of the session and its temporary data. Use a single-user host. The destructive lab is disabled unless explicitly enabled. See [recording steps](../dotnet-dashboard/tests/).

## Container stack on a dedicated Linux Docker host

Use Compose v2 from the repository root. Set POSTGRES_PASSWORD before first startup and retain it with the volume. The existing temporal project uses fixed container names. Stop any conflicting stack first. Use the same environment for each command.

```sh
sh deploy/check.sh
```

The command builds two multi-stage images, starts the services, runs a RecoveryWorkflow through the worker and reads local status at each node. Wait for a unique leader and agreement on index and hash. The worker and gateways share loopback with the three replicas. No raw TCP or gRPC host ports are published. Use the native launcher for the desktop. This single-host topology exercises process isolation only. The development Temporal service, web UI and PostgreSQL publish on host loopback. They assume a trusted host and private Docker network. TEMPORAL_NAMESPACE defaults to choreoos. POSTGRES_PORT and TEMPORAL_UI_PORT default to 5432 and 8080.

```sh
export COMPOSE_FILE=temporal/docker-compose.yml:deploy/stack.yml
docker compose ps -a
docker compose logs --tail 60 worker node1 gateway1
docker compose stop
docker compose start
```

Preserve all four named data volumes. After a single replica failure, restart that replica against its own volume. Compare all three status responses and repeat the quorum probe. If a majority is unavailable, restore connectivity and the original nodes before retrying with the original operation ID. Never bootstrap a fresh cluster over existing data. A failed workflow can have committed effects. Reconcile its command receipt before resubmission. Temporal history and replica WALs require independent backup. Do not delete volumes to repair a failed schema job.

## Restart acceptance on a disposable stack

On a **fresh dedicated** Compose project, after check.sh succeeds, run the following from the repository root.

```sh
CHOREO_DISPOSABLE_STACK=1 python3 deploy/preservation.py
```

The test writes a choreography and restarts the named running containers in dependency order, including PostgreSQL and all three replicas. It keeps volumes and skips the one-shot schema and namespace jobs. It requires the original workflow result after restart, the original command index on retry in a second workflow, and agreement between a quorum read and all three replicas. A new election can append a no-op. The check allows that index change across restart and rejects a second mutation during retry. This exercise covers process restarts with retained volumes. Backup restoration, host loss and rolling upgrades remain separate tests.

## Cold restore drill

Use **only a new disposable Docker host**. The drill stops services, removes the original containers and recreates the stack on different volumes. Preserve all four original volumes. Run from the repository root immediately after the initial check on a fresh stack.

```sh
export COMPOSE_FILE=temporal/docker-compose.yml:deploy/stack.yml
sh deploy/check.sh
CHOREO_DISPOSABLE_STACK=1 CHOREO_RESTORE_DRILL=1 python3 deploy/preservation.py
docker compose down
```

After the retained-volume test, the drill stops writers, replicas, Temporal and PostgreSQL in reverse dependency order. It requires a clean PostgreSQL exit, streams four offline archives into a temporary directory, and compares each archive with a separate newly populated volume before starting any service. It uses the original PostgreSQL image for GNU tar. A temporary Compose override binds the new volumes. The test inspects every mounted volume, retrieves both completed workflow results, retries the original operation under a fresh workflow ID and compares a quorum read with all three replicas.

The override and the archives are temporary. Run the shutdown command even on failure. Do not run a normal Compose up against this drill or send new work to the restored stack. Normal startup selects the original volumes. The restored volumes carry the label `choreolog.restore=disposable` and remain on the disposable host. Archives contain the full database and replica files. They are never uploaded by this workflow.

This tests one quiesced, same-host restore with unchanged images. It does not cover online backup, host loss, cross-version recovery, corruption during transfer, or reconciling later acknowledged writes against an older backup.

## Evidence for a release candidate

Keep the commit SHA and the output of both checks. Compare the workflow ID, the original operation index, the retry index and all three hashes. The workflow result must remain retrievable after the PostgreSQL restart. A changed leader term or a higher commit index alone cannot establish that a command ran twice. The [acceptance matrix](../docs/product-status.md) describes the separate desktop and deployment checks.

On a disposable host, `docker compose down` with the same COMPOSE_FILE stops the project and preserves named volumes. Avoid the volume removal flag when retaining evidence. Confirm service shutdown with `docker compose ps -a`.
