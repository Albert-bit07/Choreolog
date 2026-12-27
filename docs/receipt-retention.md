# Receipt retention and upgrade boundary

Every non-no-op command has a stable ID. The most recent 256 applied log positions carry the original term, index and command fingerprint. Leadership markers advance this window without creating outcomes. The cutoff at applied index A is inclusive through A − 256, with no eviction before A exceeds 256. Staging a proposal or receiving an uncommitted append cannot advance the committed cutoff.

* An identical retry inside the window returns the original event and duplicate flag.
* Reuse with a different fingerprint inside the window returns CommandConflict.
* An older accepted ID returns ReceiptExpired for any payload. No new effect is appended. The gRPC status is FAILED_PRECONDITION with choreoos-error-code set to ReceiptExpired. The Temporal worker makes this error nonretryable. Reconcile the original effect before issuing any new ID.
* OutcomeUnavailable still distinguishes an old alias with no reconstructable result.

The outcome map and its derived eviction index have at most 256 entries per applied state. Arbitrary opaque IDs cannot be forgotten safely. Expired IDs remain as exact tombstones, so total ID storage and snapshot bytes still grow. This change does not claim bounded total memory. A future bounded client protocol needs a fenced client namespace and durable sequence watermarks.

## Compatibility

Snapshot-state 4 stores expired IDs on sorted expired lines. Its outer file checksums, event schema, WAL bytes and combined metadata writes stay unchanged. The reader accepts versions 1–3, reconstructs available receipts, and applies the cutoff. A full retained history cannot resurrect an expired result. The application hash excludes receipts. Compare snapshot payloads and retry outcomes when checking equivalence.

Use isolated development stores for evaluation. Before a coordinated upgrade, stop writers and preserve a consistent copy of the entire old cluster. Old readers cannot load v4, and mixed binaries disagree on retry policy beyond the cutoff. Rolling upgrade and downgrade are unsupported. Do not revert to a stale backup after acknowledging new commands.

Tests in cpp-runtime/tests/unit/snapshot_compaction_test.cpp cover a v3-to-v4 golden payload, malformed and conflicting rows, staged publication, snapshot transfer, compaction, disk restart and both sides of the retention boundary.
