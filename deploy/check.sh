#!/bin/sh
# Use only on the dedicated development stack.
set -eu
cd "$(dirname "$0")/.."
stack() {
    docker compose -f temporal/docker-compose.yml -f deploy/stack.yml "$@"
}
stack up -d --build
# Execute a real quorum read through the worker, gateway and C++ leader.
stack run --rm --no-deps --entrypoint temporal temporal-namespace \
    workflow execute --address temporal:7233 --namespace "${TEMPORAL_NAMESPACE:-choreoos}" \
    --type RecoveryWorkflow --task-queue choreolog-v1 --workflow-id "probe-$(date +%s)-$$" \
    --execution-timeout 90s --input 0
for i in 1 2 3; do
    stack exec -T "node$i" choreoos-cli --output json status --leader "127.0.0.1:730$i"
done
