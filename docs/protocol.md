# Replication protocol: fixed-leader and optional Raft-like elections

By default (`elections: false`), the configured leader copies its log to the other nodes. There is no leader election in this mode; it is fixed-leader replication, **not** consensus. With `elections: true`, nodes instead maintain follower/candidate/leader roles, persisted terms and votes, and a Raft-like election protocol. Neither mode is claimed to be fully Raft verified.

A client may send a command to any node. A follower answers `NotLeader` and names the leader. The leader appends the command to its log and sends `AppendEntries` to the followers. The entry commits only after a majority has stored it. Only then does every node apply it to the choreography state. The client receives success after that commit.

An empty `AppendEntries` is a heartbeat. A follower advances commit only through
the prefix this request proves matches (`prev_log_index` for an empty request,
otherwise the last entry in the batch), bounded by the leader's commit index.
An unmatched local suffix is never committed by an earlier heartbeat.

The leader keeps one append or snapshot request outstanding per peer and uses
the existing frame correlation ID to match its response. Heartbeats retry the
same frame and ID until answered, including when RTT exceeds one heartbeat.
An append success must acknowledge exactly the request's last index; a snapshot
success must acknowledge exactly the transmitted chunk's end offset. Duplicate,
stale, wrong-term and out-of-range responses do not advance progress. A known
peer's higher term still causes step-down and durable term persistence.

If a follower is missing earlier entries, or has a different uncommitted suffix, the leader retries from an earlier index. The follower deletes only the uncommitted suffix, then stores the leader's entries. A committed prefix is never deleted.

Stopping one follower of three still leaves a majority. Those commands remain committed. When the follower starts again, it copies the missing entries and reaches the same state hash.

A catch-up `AppendEntries` is bounded by entry count and bytes (`max_append_entries`, `max_append_bytes`), so it always fits in one frame. After each acknowledgement the leader sends the next batch immediately instead of waiting a heartbeat. A replica never emits a message over the frame limit; it counts it in `messages_dropped_oversize` instead of failing silently.

## Peer transport

Peer transport can use [optional mutual TLS](peer-tls.md) with certificate-bound
node identities and a separate listener. In that mode the loopback client plane
rejects peer frames, and the peer listener rejects client/management frames.
The default plaintext mode does not cryptographically authenticate peer IDs.

## Snapshots


When a follower is behind the leader's compacted log, the leader sends its snapshot with `InstallSnapshot`. The payload is split into chunks of at most `max_snapshot_chunk_bytes`. Each chunk carries its `offset` and a `more` flag; the follower acknowledges with `next_offset`, the offset it expects next, and the leader continues from there. A chunk the follower already holds is acknowledged again without effect, an out-of-order or mismatched chunk answers `next_offset = 0` so the leader restarts, and a newer snapshot on the leader restarts the transfer. Nothing is applied until the final chunk arrives and the whole payload verifies against the snapshot's state hash. A message with offset 0 and `more` false carries the entire payload.

## Optional Raft-like election mode

Votes are granted only when `elections` is enabled in the node config.
Election attempts durably record the new term and self-vote before RequestVote messages are sent. A follower checks the candidate's last log term and index and persists a granted vote before replying. On leadership, the current production `Replica` appends a no-op entry in its new term. Commit advancement counts a majority only for entries from the current term; prior-term entries may become committed indirectly through a later current-term entry.

### Two paths through a node

The TCP server serializes callbacks on an Asio strand. The default legacy path uses [Replica](../cpp-runtime/src/replication/replica.cpp) for storage, replication and optional elections. The [transition configuration](../configs/transition/node1.yaml) enables elections and selects [RuntimeHost](../cpp-runtime/src/raft/runtime_host.cpp). It passes inputs to the pure step function, executes persistence through the [FileEngine adapter](../cpp-runtime/src/raft/file_engine_adapter.cpp), then returns a matching completion or failure to the core. A staged vote grant cannot be sent merely because an in-memory decision exists.

Both paths assume a configured group. There is no joint-consensus membership change here. Fixed leadership does not replace a failed leader. The transition core sends one entry per append for unambiguous acknowledgments. Legacy can send bounded batches. The existence of a core quorum-read primitive does not make a status query linearizable.

The [bounded witness comparison](raft-split-fsync-simulation-obligations.md) tracks a particular candidate, log freshness and correlated grant. TLC exposes a durable new term before a second vote fsync. The compiled schedule writes combined metadata. Equal eventual replies cannot explain a crash in the intermediate model state. Two term-only boundaries remain unmatched. See [test evidence](recovery-evidence.md) for which properties were exercised at each layer.

The TCP peer-config gate is not cryptographic peer authentication. Do not assume the protocol resists spoofing or Byzantine participants.

## Storage failures

Metadata read errors fail recovery rather than resetting the term and vote.
Commit batches are validated in staged application state; metadata is persisted
before publishing state or retry receipts. A single-node submission uses its
already-validated proposal, persists metadata, then applies it. Existing higher
terms and votes survive submission and recovery. Sync-mode metadata updates
also sync the directory entry after atomic replacement.

Production replicas halt after ambiguous WAL, metadata or validated snapshot
installation failures. They stop peer replies, campaigns and new client work;
reopen from disk to recover. Malformed snapshots are rejected before installation
and do not halt a healthy node. Snapshot installation now uses a durable redo
transaction spanning the replacement snapshot, metadata and WAL; recovery
completes it before opening the store. Other operations retain their separate
persistence boundaries. See [the transaction contract](persistence.md#recovery-atomic-snapshot-installation).

See [the PR #14 audit ledger](consensus-hardening-audit.md) for regression
coverage and remaining architectural limitations.


## Frame

Every TCP message is one frame: magic `CHOS`, protocol version 1.0, message type, correlation id, payload length, protobuf payload, and a CRC-32. A payload larger than 1 MiB is rejected. A bad checksum closes the connection.

Message layouts are declared in `proto/internal/choreoos.proto`. The runtime writes that protobuf wire format itself, so the node does not link a separate protobuf library. Zero-valued proto3 fields are omitted.

## Status, state pages and capacity

Status responses contain node/leader identity, role, term, indexes and the hash
cached at the last commit. The legacy `canonical_state` field is empty. Full
state is available through the loopback-only management query `operation=state`:
`after_index` is a byte offset and `page_size` is KiB (default/max64). The reply
contains `state_chunk`, `state_size`, `next_after_index`, `has_more`, the applied
index in `snapshot_index`, and the current hash in `snapshot_state_hash`.
Continuation requests must supply `expected_state_hash`; a changed state returns
`StateChanged` and the reader restarts. Local reads have no quorum barrier. The transition gateway also offers
[explicit linearizable reads](raft-read-barriers.md). CLI `show` and unary gRPC `GetState` assemble these pages
with an overall timeout and a 3 MiB limit; larger readers use pages directly.
An oversized outgoing response returns a bounded `ProtocolError` instead of
silently withholding a reply.

Both plaintext and TLS transports admit at most 128 sessions, including outbound
connect attempts. At most 96 sessions can be admitted as clients. Peer dial
attempts use the remaining capacity. Each session has at most 64 queued frames
and 2 MiB of queued payload, including its active write. An active write keeps
its global byte reservation after session retirement until its final buffer
reference is released by the completion/cancellation handler. The process queue budget
is 32 MiB, with at most 24 MiB used by clients. Delayed test sends use that same
budget and are coalesced by peer/type/correlation. Append/snapshot retransmits
already in an outgoing queue are coalesced by type/correlation. Exceeding an
outgoing budget retires the slow session. An ambiguous command outcome still
requires retrying the same operation ID. Frame reads/writes expire after 10 s,
connections/TLS handshakes after 5 s. Incoming frame buffers and application state
are separate from these outgoing-byte limits.

At most 1024 command waiters exist globally and 64 per client session. Admission
failure returns `Unavailable` before enqueueing new work. Each waiter owns its
request ID, timer and 2 s deadline. Duplicate operation IDs retain independent
deadlines. Commit processing selects waiters through the new commit index.
Retiring a session cancels its remaining waiters.
