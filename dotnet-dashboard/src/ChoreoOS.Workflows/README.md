# Workflow contracts

Each run on choreolog-v1 uses stable, caller-supplied operation IDs. Never
generate a new ID for a retry. Command IDs and canonical payloads must match.
A RunPlan supplies 1–128 commands. DelayMs is relative to the previous receipt.

- RehearsalWorkflow runs a timed sequence.
- PerformanceWorkflow waits for the release signal before starting it.
- ChoreographyDeploymentWorkflow also checks a quorum read covers the final receipt.
- RecoveryWorkflow waits for an applied index through a quorum-confirmed read.
  It does not operate membership, start processes or repair storage.

Query progress for receipts, the current phase, pending ID and timer deadline.
Temporal cancellation stops pending workflow work. A submitted operation may
still commit and cannot be rolled back by cancellation. Use the same operation
ID when reconciling uncertain outcomes. Activity retries are bounded by a
ten-minute schedule-to-close budget. Temporal history can contain command
bodies and IDs. Treat it as sensitive operational data.
