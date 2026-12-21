# Election and partition exercise

Run `scripts/demo/three_node_failover.sh build/linux-gcc/cpp-runtime transition` or `./scripts/demo/three_node_failover.ps1 -Engine legacy` from a test-enabled build. Both accept legacy or transition. The wrappers save JSON lines here. The two named captures are local macOS Release runs. Python 3.9+ and the shipped node and CLI are required.

Each run creates three temporary directories, starts only its own child processes and forwards six directed peer connections through local TCP relays. The client connects directly. The harness kills the current leader, observes a higher-term replacement, commits, rejoins the old node, severs both directions around the current leader, commits on the other pair, then heals and checks every command receipt and final state. Election no-ops affect indexes. The isolated node must remain behind the majority before healing. The harness never accepts external targets or enables management faults.

Timing uses a monotonic clock. The start of failure is known because the harness controls the kill. Observed election time includes process exit and status polling. The runtime does not expose an independent failure-detection timestamp. The demo measures recovery on one host, with no compaction, and makes no claim of backend parity on all schedules.
