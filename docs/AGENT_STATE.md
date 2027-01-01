# Agent progress ledger

## Verified integration through #119 · tests/offline-volume-restore

VERIFIED main 25224f73d921f038dbb5af1b6b6aa1a7f368e915 and predicted tree 0ab63cc4d619a722e244279b2f3ac0cddb5a80b1. Both merges matched the approved parents and trees. The remaining #119 patch was unchanged after #118. No release or consensus default change.

|PR|Approved head|Main|Push evidence|
|---|---|---|---|
|#118|e98ad3be9d262b42ce74f63f61d0148d70d84e35|dece6ae|[CI](https://github.com/Albert-bit07/Choreolog/actions/runs/53172392878) recorded init activity 1 before the interruption and observed add activity 2 retry without quorum. The duplicate returned index 4.|
|#119|c727fdb8cea03dbd8c39aceaf3bfc84489c69afb|25224f7|[CI](https://github.com/Albert-bit07/Choreolog/actions/runs/53174855637) passed Linux and Windows 317 each and sanitizer 315. [TLC](https://github.com/Albert-bit07/Choreolog/actions/runs/53174855536) explored 15 states and separately reached the delayed denial.|

The #117 retry failure remains recorded below. A local worker with an injected two-second delay returning the first receipt reproduced the attempt mismatch on the old fixture. The revised fixture passed with the same delay. The original CI timing is unknown. Matching denials still do not imply equal durable votes. Neither push triggered Compose.

IN REVIEW the [cold restore drill](../deploy/README.md#cold-restore-drill) adds a separate four-volume restoration after the retained-volume check. Docker is unavailable on the local development host. Use the Deployment workflow for live evidence.

**Next three actions**
1. Verify archive comparisons, four new mounts, workflow history and quorum agreement on Linux.
2. Check the exact integration tree and push workflows after separate merge approval.
3. Keep same-host recovery distinct from physical power loss and from a cross-host disaster recovery exercise.

## Temporal retry boundary · tests/temporal-retry-boundary

VERIFIED #117 at main 26d62e450e85bca9e05ed94dbdc348f41b7fb291. Parents 342c2c7 and ce45f91, tree 828b87ed9e8fe1b408c934c9fca947c8bb5e36e0. [Model](https://github.com/Albert-bit07/Choreolog/actions/runs/53066563823) and [deployment](https://github.com/Albert-bit07/Choreolog/actions/runs/53066563852) passed. [CI](https://github.com/Albert-bit07/Choreolog/actions/runs/53066563885) passed on an unchanged rerun. No release.

INCIDENT [First management run](https://github.com/Albert-bit07/Choreolog/actions/runs/53066563885/job/164323890194) saw init attempt 2 at index 2 and add attempt 1 at index 4. Leader election reached commit 3. The fixture restored quorum on any retry but required add to retry. Replica agreement alone cannot establish Temporal recorded the first completion. The [unchanged rerun](https://github.com/Albert-bit07/Choreolog/actions/runs/53066563885/job/164326559454) saw init attempt 1 and add attempt 2.

TESTED three local live runs with the revised fixture. Stop the worker during the recorded delay after init, require a different pending CommitCue ID at attempt 2 or later before restoring quorum, then check both activity IDs and CheckRecovery against history. All three returned duplicate add at index 4 on attempt 2 and passed expiry at 260. The original receipt and minority assertions remain mandatory.

**Next three actions**
1. Inspect the revised recovery run on Linux and confirm activity IDs in the log.
2. Recheck the integration tree and all workflows after separate approval.
3. Keep the first failure attached to #117 even if subsequent runs pass.

## V2 integration through #115

VERIFIED main 342c2c77256d015ba5947324a412141a6e0aa00d and tree 43249dc5f6d9283d50c47500a09390962514af43. Each merge matched the approved head and parent pair, the expected tree and all remaining patches. All five CI jobs passed per push. Legacy remains the default. No release was published.

|PR|Head|Main|Push|Scope|
|---|---|---|---|---|
|[#113](https://github.com/Albert-bit07/Choreolog/pull/113)|068f321|8c6fd85|[53020567822](https://github.com/Albert-bit07/Choreolog/actions/runs/53020567822)|Acceptance checklist and demonstration|
|[#116](https://github.com/Albert-bit07/Choreolog/pull/116)|92b04cf|12dfdfc|[53028724827](https://github.com/Albert-bit07/Choreolog/actions/runs/53028724827)|Partition fixture readiness and loopback ports|
|[#114](https://github.com/Albert-bit07/Choreolog/pull/114)|e819674|01d7380|[53029842897](https://github.com/Albert-bit07/Choreolog/actions/runs/53029842897)|Studio marker projection on resize|
|[#115](https://github.com/Albert-bit07/Choreolog/pull/115)|0c310ca|342c2c7|[53031218424](https://github.com/Albert-bit07/Choreolog/actions/runs/53031218424)|Timeline summaries and original record|

On #113, [bounded model checks](https://github.com/Albert-bit07/Choreolog/actions/runs/53020567841) and [Compose restart](https://github.com/Albert-bit07/Choreolog/actions/runs/53020567737) passed. The retry recovered index 2 and all three replicas agreed at commit 3. These workflows did not run on the last three pushes.

On #115 main, Linux and Windows each passed 316 tests and the sanitizer job passed 314. Native Linux input committed Maya at (8108, 5197) mm at index 3. The resized marker passed its pixel checks and Temporal verified index 3. In the separate headless test, failover converged at index 10, Timeline preserved the original event across refresh, and a restarted worker returned duplicate receipt 11. Local normal and sanitizer suites passed 316 each on #116 with identical C++ sources through #115. All 1,200 paired seeds reproduced their pattern and state hash.

INCIDENT The [initial #115 sanitizer job](https://github.com/Albert-bit07/Choreolog/actions/runs/52761602348/job/163303479202) failed during setup before partitioning. The [unchanged rerun](https://github.com/Albert-bit07/Choreolog/actions/runs/52761602348/job/163307259594) passed. #116 checks readiness before issuing one command. It cannot prevent a later election or establish the cause of the earlier #104 failure.

**Next three actions**
1. Run strict Release, the bounded model and volume preservation together on the updated checklist.
2. Compare the native captures and process samples with the [candidate criteria](product-status.md).
3. Verify all triggered push workflows after separate merge approval. Keep the split-fsync limitations visible.

## Delayed vote across restart · tests/delayed-vote-restart on #117

TESTED the [delayed vote schedule](raft-split-fsync-simulation-obligations.md#delayed-vote-after-restart) on 26d62e4. TLC explored 15 states and reached the required denial in a separate run. Compiled replay granted in term 1 and rejected five corrupt traces. An injected checkpoint error before replacement recovered term zero. After replacement it recovered term 2 with a vote for B. A second reopen verified the final vote in each case. Local normal and sanitizer suites each passed 317/317. No production change or general refinement claim.

**Next three actions**
1. Require the model safety and reachability runs plus the compiled replay in CI.
2. Verify both replacement cases on Windows and Linux before merge approval.
3. Keep combined-write modeling separate from the original split specification.

## V2 acceptance review · docs/v2-acceptance on #112

VERIFIED main 05c946caac1faaba432d3ad8fbf5332db7f5996c through #112. Its tree ccfc24e582727e1d62ce953cfd30428341b8aa4a matched the local rehearsal. Each merge had the approved head, expected parents, matching tree and unchanged remaining patches. The table records main push results in integration order.

|PR|Head|Main|Push|Scope|
|---|---|---|---|---|
|[#111](https://github.com/Albert-bit07/Choreolog/pull/111)|18693ab|32b6239|[52749785951](https://github.com/Albert-bit07/Choreolog/actions/runs/52749785951)|Follower gateway restart and direct-channel readiness|
|[#106](https://github.com/Albert-bit07/Choreolog/pull/106)|33bf010|61d8d7a|[52750924735](https://github.com/Albert-bit07/Choreolog/actions/runs/52750924735)|Strict optimized build and component profiling infrastructure|
|[#107](https://github.com/Albert-bit07/Choreolog/pull/107)|7e91586|a82ad31|[52752245986](https://github.com/Albert-bit07/Choreolog/actions/runs/52752245986)|Native recovery lab and connected workflow|
|[#108](https://github.com/Albert-bit07/Choreolog/pull/108)|5555064|8eb0e81|[52753421398](https://github.com/Albert-bit07/Choreolog/actions/runs/52753421398)|Shared TCP leader replacement and all three partitions|
|[#109](https://github.com/Albert-bit07/Choreolog/pull/109)|67570c1|fb2f7e2|[52754794375](https://github.com/Albert-bit07/Choreolog/actions/runs/52754794375)|Peer identity, misrouting and overlapping trust|
|[#110](https://github.com/Albert-bit07/Choreolog/pull/110)|4ba38f2|c6feaa7|[52756353045](https://github.com/Albert-bit07/Choreolog/actions/runs/52756353045)|Workflow controls pinned to the inspected execution|
|[#112](https://github.com/Albert-bit07/Choreolog/pull/112)|a204d61|05c946c|[52757610817](https://github.com/Albert-bit07/Choreolog/actions/runs/52757610817)|Partition diagnostics and repeated sanitizer coverage|

Main push 52757610817 passed 315 tests each on Linux and Windows, plus 313 sanitizer tests. Two large catch-up cases run in the normal jobs. The management job verified native Linux navigation and recovery at index 3, a same-ID execution selection in the separate headless fixture, and a nonretryable expired activity at commit 260. Both local suites passed 315/315. The 1,200 paired schedule hashes matched the earlier run. The [acceptance matrix](product-status.md) separates these observations from open limits.

INCIDENTS #104 passed unchanged rerun 161394177168 after an unresolved create transport failure. #105 passed unchanged rerun 163258143143 after a direct channel connection refusal. #111 reproduced the failure signature after a controlled gateway restart and preserved the original status assertions. #112 Linux sanitizer job 163258863559 ran five extra partition trials per engine. A passing repetition cannot identify the original cause. The earlier Windows timeout and the election benchmark tail regression also remain open.

**Next three actions**
1. Check the candidate PR CI, model and deployment jobs, including strict Release and volume preservation.
2. Verify the post-merge SHA and all triggered workflows before requesting a release decision.
3. Keep legacy as default and retain the split-fsync distinction. No release has been published.

## Execution selection · desktop/workflow-selection on #107

VERIFIED #106 run 52182090413 with GCC 15.2 Release, component samples and both syscall reports. #107 native X11 passed 52180905575. TESTED the new selection path in .NET Release with headless Avalonia, local Temporal, a restarted worker and three transition nodes. Two runs sharing a workflow ID also shared a short prefix. Selectors now use full execution IDs. Refresh stayed on the closed rehearsal. Selecting and releasing the waiting performance returned duplicate #11. Editing the ID cleared the inspected receipt. No native pointer claim for the new rows.

**Next three actions**
1. Verify the native Linux regression suite.
2. Check the downstream patch after #107 lands.
3. Exercise the selection path with keyboard and assistive technology.

## Timeline inspection · desktop/timeline on #112

TESTED a real post-failover dancer movement in the headless Avalonia fixture. The row shows the action and coordinates, exposes the exact retained event, stays open on an unchanged refresh and closes on request. Unknown schemas and duplicate fields fall back to the original record. Summaries are presentation only. Playback remains sampled.

**Next three actions**
1. Inspect native compact layout on Linux.
2. Verify integration with Studio resizing.
3. Preserve the distinction between retained records and sampled playback in the walkthrough.

## Interactive recovery and verification · desktop/recovery-run on #105

VERIFIED #99 main 0936404 push 52142952311. Linux and Windows passed 309 each and API audit passed 307. #103 Windows rerun 161237275898 passed 310 unchanged after the earlier legacy status timeout. The cause is unresolved. #106 strict optimized build found an Event copy diagnostic in codec.cpp. Moving the decoded value passed a local strict Clang compilation. GCC verification remains open.

TESTED .NET Release, local headless Studio, worker restart, duplicate #11 and the isolated recovery exercise during view changes. The revised native Linux workflow interaction is pending CI. The recovery lab uses its own temporary replicas.

**Next three actions**
1. Verify native lab and Temporal completion against the Studio index.
2. Check the full GCC Release build and collect the profile.
3. Verify the outstanding approved merges and update release evidence.

## Expiry across Temporal and Studio · temporal/expired-retry on #102

VERIFIED #100 native input in 52141013479 and #102 gateway histogram in 52141483052. Independent #101 passed both 52141421091 and deployment 52141420449. The original workflow result survived container restart, retry returned index 2 and all three replicas agreed at index 3.

TESTED the live SQLite workflow fixture after 256 additional CLI commands. History recorded one failed activity attempt with nonretryable ReceiptExpired and the cluster stayed at 260, hash ffa17c08f724e5fa. Local dashboard build had zero warnings and the headless smoke passed failover and worker retry #11. The Studio expiry guard uses a simulated RPC exception in this smoke. It is session-local.

**Next three actions**
1. Verify the new workflow history assertions and native test on Linux.
2. Check restart-projection and performance PRs independently.
3. Update release evidence after approved integrations.

## Resize-safe Studio selection · desktop/stage-target on #112

Observed in the native capture from job 163294961097 that resizing moved the committed dancer to (403, 362) but left the white ring at (540, 350). The regression check passed before resize and failed after resize on that artifact. Project the coordinate fields from stage millimetres using the current bounds. Keep Overview read-only. Use the native fixture for the ring check and the headless fixture for the read-only callback.

**Next three actions**
1. Verify the regression on new native frames and inspect the compact capture.
2. Check that the quorum read still matches the submitted coordinates.
3. Keep native Windows, macOS and assistive technology as separate evidence gaps.

## Direct gateway readiness · tests/management-readiness on #105

VERIFIED #102 main 98e5515 push 52183176736, #101 main 41f3f71 push 52188777380 and #103 main 1fceef3 push 52190426094. #104 main 6d5149b passed model 52191283596. In push 52191283606 the legacy TCP partition case failed before isolation, then passed in unchanged sanitizer rerun 161394177168 (308/308). Locally 25 consecutive sanitizer trials on that revision passed. The original transport error was not logged. Root cause unresolved.

MERGE HOLD #105 main ce4e600 push 52572611853. In job 162668360087 a follower read received Unavailable instead of FailedPrecondition. Convergence uses separate channels. A local gateway-only restart followed by an immediate read reproduced connection refusal. The original CI timing is unknown. The revised fixture waits for readiness on the actual channel and checks identity, role and commit. It still requires the exact read rejection before and after restart and a refused status request while offline. Local plaintext legacy and transition smokes passed. The macOS .NET client could not create its temporary keychain. Linux CI must cover mTLS.

**Next three actions**
1. Check authenticated restart and the original failure on Linux.
2. Verify all downstream diffs before resuming the paused queue.
3. Capture error details for any future partition failure without retrying the writes.

## Gateway observations · observability/submit on #100

TESTED locally across ephemeral mTLS connections. The gateway counted 264 authorized attempts with one expired retry error. gRPC may collapse repeated headers before validation. .NET dashboard and worker smoke emitted ten gateway trace lines and passed failover and duplicate recovery. Both isolated CTest suites passed 309/309. Read [scope and interval semantics](gateway-observability.md). Context reaches the gateway, then only numeric correlation travels to the node. No peer span or collector claim.

#98 bd83391 passed run 52140229156. #99 ca275a1 and #100 4806c9a await CI. Main ededb52 awaits push verification.

**Next three actions**
1. Check native X11 and management results.
2. Exercise PostgreSQL history and command retries across Compose restart.
3. Compare real TCP workloads with elections enabled.

## Desktop input · desktop/native-input on #99

MERGED #97 at ededb52 from approved 501ca92. Parents, resulting tree and downstream #98 and #99 patches matched. Push 52140948646 pending. TESTED headless Avalonia with real local services, leader failover at index 10, worker restart and retry at index 11. Shell, workflow YAML and Python syntax checked. Native macOS exited with RenderTimer -6661 after readiness. Linux native interaction and capture require the new CI step. Automation names and keyboard routes alone do not establish accessibility.

**Next three actions**
1. Verify native window input and committed coordinates in Linux CI.
2. Verify push and downstream CI before requesting further merges.
3. Instrument gateway submit latency and request correlation.

## Agree on leadership before partition writes · tests/partition-leadership on #112

OBSERVED in [job 163303479202](https://github.com/Albert-bit07/Choreolog/actions/runs/52761602348/job/163303479202) on #115. The initial transition create targeted node-2 and returned EOF. Before the cut, all three status samples then identified node-1 in term 3, commit 2 and hash e6c65af492549966. The add returned “choreography has not been created”. There was no successful create receipt. This is consistent with a leadership change while setting up the test. It does not establish a specific wire order or explain the older legacy failure.

The fixture previously accepted the first self-reported leader. Now require the connected replicas to agree on leader, term, committed tail and state hash before each single submission. A deterministic case rejects conflicting leaders and uncommitted tails. All write, isolation, receipt and convergence assertions remain. These observations only gate test setup. Elections can still occur afterwards.

Local overlapping sanitizer and Release runs originally collided at node open on the shared fixed-port fixture. Running separately passed 316/316 on both builds. The revised TCP fixtures use the same ephemeral loopback port selection as the TLS tests. There is still a small race between releasing reservations and opening the listeners. Use separate temporary roots when running different builds concurrently.

**Next three actions**
1. Check the new predicate and both repeated TCP cases under Linux sanitizers.
2. Verify all live downstream diffs before resuming merges.
3. Retain EOF diagnostics and the original failure even if the unchanged rerun succeeds.

## Partition failure investigation · tests/partition-observations on #108

INVESTIGATING #104 push 52191283606. Sanitizer job 161391353345 failed the initial create transaction before isolation in case 2, then the add failed. No cause established. Unchanged rerun 161394177168 passed 308 tests. The exact main case passed 25 consecutive local sanitizer runs. On the shared #108 fixture, each engine passed 25 consecutive local runs with these diagnostics. Failure messages include target, transport or response error and subsequent local observations. A later status sample cannot establish the order of earlier events.

**Next three actions**
1. Verify repeated sanitizer runs on Linux.
2. Retain the first failure and investigate any recurrence.
3. Recheck integrated results after #108 and the gateway readiness fix.

## Paired replica schedules · runtime/paired-schedules on #98

VERIFIED #96 main cb47b39 in push 52005684162. #97 draft 501ca92 passed 52005572120. #98 storage/power-images bd83391 pending run 52140229156. TESTED both compiled replica implementations over 1,200 seeds each with six failure patterns, file-backed recovery and controlled frame delivery. [Per-seed results](../results/paired/README.md) matched final hashes across two runs. Both isolated local Release and ASan+UBSan passed 309/309. An earlier concurrent run collided in the shared catch-up fixture directory. Separate TMPDIR roots eliminated the collision with unchanged checks.

DEFERRED migration. Transition had a higher median duration in five of six groups during local concurrent testing. Full legacy parity, attribution of costs, TCP comparisons and migration guidance remain open.

**Next three actions**
1. Check Windows and Linux CI and reproduce failures by seed.
2. Profile transition overhead and compare both TCP backends using identical workloads.
3. Validate the six dashboard routes with OS-level input on a private display.

## Transition host latency · perf/tcp-pair based on #99

VERIFIED #97 main ededb52 push 52140948646, five jobs, Linux and Windows 306, API audit 304. MERGED #98 bd83391 at 5a00229 after 52140229156. Parents, tree and downstream diffs matched. Push pending. #99 ca275a1 passed 52140584018. #100 4806c9a passed 52141013479 with native X11 placement verified at index 3.

TESTED an empty-probe stall before and after the host scheduling change. Release and ASan+UBSan both passed 310/310. All 1,200 seed hashes unchanged. [TCP measurements](../results/tcp-elections/README.md) include the p99 regression. Legacy remains default.

**Next three actions**
1. Review the stalled-probe fix against CI and the raw observations.
2. Complete integration checks after each approved merge.
3. Investigate component costs and the split-fsync witness boundaries.

## Simulated storage images · storage/power-images on #97

#96 b8f8561 passed CI 52004774721 and merged as cb47b39. #97 storage/receipt-window 501ca92 CI 52005572120 pending. TESTED 308/308 Release and 308/308 ASan+UBSan on macOS. New [recovery cases](recovery-evidence.md) check every final-record cut, temporary metadata, old/new names, snapshot replacement and compacted WAL recovery with a durable journal. High-risk tests only. No production persistence changes. Device-level power failure and arbitrary write reordering remain unverified.

**Next three actions**
1. Inspect Linux and Windows crash-image runs.
2. Review paired backend results and any performance regressions before changing defaults.
3. Test native desktop keyboard navigation and pointer input using a display server.

## Split-write restart campaign · formal/restart-projection on #99

TESTED TLC 1.7.4, 297 distinct states, expected reachability violation at a durable term-three campaign. Compiled replay campaigns instead in term two, with two correlated rejections. Three additional mutations rejected. Release and sanitizer suites passed 309/309. [Restart observations](raft-split-fsync-simulation-obligations.md) preserve both unmatched term-only boundaries. No full refinement or physical crash claim.

**Next three actions**
1. Verify both model and regular CI on the exact head.
2. Check delayed stale requests at another crash cut.
3. Review combined-write model semantics separately.

## Outcome retention · storage/receipt-window on #96

VERIFIED main #95 at 22391e8, push 52004223640, 302 Linux, 302 Windows and 300 sanitizer tests. #96 fix/gcc15-wal b8f8561 Linux job 160793080724 reproduced the GCC 15.2 parent warning and compiled the revised WAL under identical strict flags.

High-risk snapshot-state v4, [retention contract](receipt-retention.md). Outcomes expire after 256 applied positions. Exact ID tombstones prevent replay. They still grow with opaque keys. Local regression tests first observed 262 outcomes and old retries succeeding, then passed with expiry, v3 upgrade, staged commits, snapshot transfer, compaction and restart. TESTED 306/306 Apple Clang Release and 306/306 ASan+UBSan. The authenticated gateway returned ReceiptExpired for index 1 and duplicate index 2 at commit 257. The .NET Release build, roles in both modes and worker interruption fixture passed. Existing macOS dependency shim remains in use. No production stores upgraded.

**Next three actions**
1. Check exact-head CI and review v4 upgrade boundaries.
2. Exercise loss of unsynced bytes and directory replacements.
3. Validate paired fault schedules with independent prefix and receipt checks.

## Release profiling · ci/release15 from #99 main

VERIFIED #98 at 5a00229 push 52141991776 and #99 at 0936404 push 52142952311. Both main runs passed five jobs. The latter passed Linux and Windows 309, sanitizer/API audit 307. #103 Windows attempt 161233140021 timed out on the initial legacy status read. No assertions changed. Repeated 20 local elections with seeds 18–27, both engines, all converged. Windows retry pending. #104 passed both the model and CI workflows. #105 passed 52142751548.

TESTED local Release and ASan+UBSan 309/309 and [component samples](../results/tcp/components.csv). Linux full optimized GCC 15 and traced syscall runs remain CI gates.

**Next three actions**
1. Review the Windows rerun and retain the original failure.
2. Check optimized Release diagnostics and syscall reports.
3. Review validation costs on large workloads.

## Optimized WAL copy · fix/gcc15-wal

High-risk ownership change. #95 ef30c4e merged as 22391e8, matching the reviewed tree. Push run 52004223640 pending at branch creation. GCC 15 diagnosed an inlined variant copy in wal.cpp during Release run 51991418222. Construct the active payload directly for append and lookup, and move a successfully decoded record on load. Disk bytes and sync-before-publication order are unchanged.

TESTED on Apple Clang 21. All 303 Release and 303 ASan+UBSan tests passed, including the new five-payload append, mutation, reopen and lookup test, seeded properties and both process backends. Local builds used the existing dependency shim and nonfatal project warnings for platform-specific diagnostics. A standalone optimized WAL compile passed with all warnings fatal. GCC 15 is unavailable locally. CI compares parent and current translation units with identical strict flags. GCC 14 measurement selection remains independent.

**Next three actions**
1. Verify the GCC 15 parent diagnostic and strict optimized current build on Linux.
2. Test retry expiry across staged batches, snapshot transfer and restart.
3. Exercise lost writes and unsynced directory replacement during recovery.

## Peer authentication parity · tests/tls-parity on #108

VERIFIED #102 main 98e5515 in push 52183176736. #108 passed 52182889099. TESTED startup validation, wrong-member routing and overlapping-trust rotation three times each per engine. Before stacking, two unrelated local sanitizer cases timed out (split-fsync and fixed-leader recovery) and passed on unchanged rerun. On #108 plus this patch both Release and ASan+UBSan passed all 314 tests. GCC rejected the unbraced conditional around EXPECT_EQ in run 52188988320. Added braces without changing the assertion or warnings. Overlapping trust covers a restarted follower, without live reload or removing the old root.

**Next three actions**
1. Check the PR on Windows and Linux.
2. Recheck authenticated failover on the integrated heartbeat change.
3. Keep the default unchanged while legacy-only scenarios remain.

## Shared TCP parity · tests/tcp-parity on #100

VERIFIED #100 main 8f3f0dd in push 52181992171. TESTED both engines with the same leader replacement and three partition cuts over loopback. Require successful command replies and convergence through the returned indexes. Local Release and ASan+UBSan passed 311/311 each. All four cases also passed three consecutive Release runs. This exercises three server threads in one process. Legacy remains the default.

**Next three actions**
1. Verify cross-platform CI and integration with the heartbeat change.
2. Extend authenticated peer parity.
3. Compare the remaining legacy-only cases in [the migration checklist](transition-runtime.md#default-migration-checklist).

## Verified main through #94

**VERIFIED** [fa66f1efc7a0f7635a23f30310a37c987c33074b](https://github.com/Albert-bit07/Choreolog/commit/fa66f1efc7a0f7635a23f30310a37c987c33074b). Each merge had the preceding main and the approved head as parents. Each resulting tree matched its reviewed tree. The remaining patches stayed byte-for-byte identical after retargeting. All five jobs passed on each PR head and on each main push. Every push reported 302 passing tests on Linux, 302 on Windows and 300 under sanitizers. The preceding #91 push also passed all five checks.

|PR and branch|Reviewed head and CI|Main and push CI|
|---|---|---|
|#92 product/nightly|[af2c454](https://github.com/Albert-bit07/Choreolog/actions/runs/51995494564)|[d613f05](https://github.com/Albert-bit07/Choreolog/actions/runs/52000464754)|
|#93 product/split-reads|[b397c0f](https://github.com/Albert-bit07/Choreolog/actions/runs/51995723026)|[01f0f3b](https://github.com/Albert-bit07/Choreolog/actions/runs/52001201561)|
|#94 product/evidence|[2ac18ae](https://github.com/Albert-bit07/Choreolog/actions/runs/51996464655)|[fa66f1e](https://github.com/Albert-bit07/Choreolog/actions/runs/52001936887)|

**VALIDATED** The #93 push exercised both certificate role matrices. During a live split, the former leader refused both quorum reads with protocol metadata and the majority reached index 7. The #94 desktop test converged at index 10 and returned the original receipt at index 11 after worker restart. A separate local Release run of scripts/tests/soak.sh covered 30 election seeds per engine. All 60 trials converged at index 7 with hash 28b77a987cb9301a. All 240 retry indexes matched.

**OPEN** The [Linux measurements](../results/tcp/README.md) used GCC 14 on the #92 test merge. The GCC 15 optimized WAL diagnostic remains unresolved. Varying election timing within one fault pattern does not clear the migration gate. Legacy remains the default. The two split-fsync boundaries remain unmatched by combined metadata persistence. See the [acceptance matrix](product-status.md) for scope and limitations.

**Next three actions**
1. Reproduce the GCC 15 Release event-copy warning with a minimal WAL example while keeping strict diagnostics.
2. Specify a versioned receipt expiry fence and test old clients, retry identity and snapshot recovery before eviction.
3. Exercise simulated loss of unsynced file and directory writes across append, metadata replacement and compaction.

## Integrated product checkpoint · product/evidence on product/split-reads

All six accepted merge trees matched their approved heads. VERIFIED main through #90 from the job logs, including 302 Linux tests, 302 Windows tests and 300 sanitizer tests on each commit. #91 merged with the exact reviewed tree. Check the linked push run for its final result. No later draft is included in this main checkpoint.

|PR / product branch|Reviewed head|Main|Push run|
|---|---|---|---|
|#86 elections|f55d388|8c836e7|[50868667926](https://github.com/Albert-bit07/Choreolog/actions/runs/50868667926)|
|#87 quorum-reads|8916fba|841b5c3|[51725680462](https://github.com/Albert-bit07/Choreolog/actions/runs/51725680462)|
|#88 management-tls|d77c03d|16104b1|[51991247849](https://github.com/Albert-bit07/Choreolog/actions/runs/51991247849)|
|#89 temporal|e57be16|f83367a|[51992163355](https://github.com/Albert-bit07/Choreolog/actions/runs/51992163355)|
|#90 control-plane|576f325|f3fca04|[51995560445](https://github.com/Albert-bit07/Choreolog/actions/runs/51995560445)|
|#91 deployment|5d60b0b|46a0588|[51996313245](https://github.com/Albert-bit07/Choreolog/actions/runs/51996313245)|

VALIDATED Linux desktop failover at index 10 and worker recovery with duplicate receipt 11. Docker deployment run 51991202752 exercised a PostgreSQL-backed RecoveryWorkflow and observed index 1, hash 2450f3aad41a632b on all replicas. This supersedes local-only limitations for that probe. The native disposable launcher passed a second readiness check.

#92 product/nightly af2c454 passed CI 51995494564 after selecting GCC 14 for Release. See [Linux measurements](../results/tcp/README.md). GCC 15 optimized WAL build diagnostic remains open. #93 product/split-reads b397c0f passed the Linux management job in 51995723026 with both role matrices and explicit minority refusals. #92 and #93 remain separate from the main checkpoint above.

[Acceptance matrix](product-status.md) reconciles the older planning documents. DEFERRED default migration, durable receipt expiry, exhaustive simulated lost writes, native cross-platform visual acceptance and server tracing. No dashboard or deployment result removes these gates.

**Next three actions**
1. Verify outstanding push and draft checks before any further integration.
2. Investigate the GCC 15 Release event-copy warning without disabling strict warnings.
3. Test a versioned retry fence and snapshot recovery before introducing any receipt eviction.

## Public reads across a live split · product/split-reads on #92

TESTED two local process runs with a real TCP partition. The stricter run required both minority RPCs to report a barrier refusal via trailing metadata. The isolated former leader retained index 5, majority state and events reached 7, and all nodes healed at hash 28b77a987cb9301a with four original retry indexes. The role matrix passed locally with test mode off and on. This extends the bounded history evidence without proving arbitrary histories. #92 product/nightly a3e0ffc CI 51991418222 pending.

**Next three actions**
1. Check Linux protocol refusals and the mTLS role matrix.
2. Verify all approved main pushes and pending draft checks.
3. Reconcile storage, retention and migration gates against current evidence.

## Timing variation and host evidence · product/nightly on #91

TESTED both backends with seeds 18, 49 and 80 on macOS. All six real-process kill, re-election, partition, heal and receipt runs converged at index 7, hash 28b77a987cb9301a. A 50-entry TCP gap smoke also passed. IMPLEMENTED nightly CI artifact collection for 30 paired seeds and Release x86 Linux samples. No inference about general safety or backend parity.

#87 main 841b5c3 passed 51725680462. #88 merged 16104b1, push 51991247849 pending. #90 approved after all five checks passed on 576f325, including Linux desktop artifact 17824698743. #91 product/deployment 5d60b0b awaits CI 51991202719 and deployment 51991202752.

**Next three actions**
1. Finish the approved integration through #90 with main and downstream checks.
2. Verify the containerized worker probe and preserve diagnostics on failure.
3. Inspect the raw Linux runs and record their exact host and commit.

## Development stack · product/deployment on #90

TESTED scripts/demo/desktop.py --check on macOS with the Release binaries. Verified matching replica state, unique leader, three gRPC listeners and a Temporal poller. Compose 2.39.4 config resolved 13 services, four volumes and only loopback publications. IMPLEMENTED deploy/check.sh and a Linux deployment workflow. Local image execution BLOCKED by absent Docker daemon. PostgreSQL-backed workflow execution awaits that job. The desktop launcher is disposable and separate from the container stack.

#86 merged 8c836e7 with five passing jobs in 50868667926. #87 merged 841b5c3, post-merge CI 51725680462 pending at this checkpoint. #88 and #89 still gated. Draft #90 product/control-plane 576f325, CI 51725643018. No merge approval for the desktop or deployment.

**Next three actions**
1. Verify the remaining approved merges, including main push runs.
2. Inspect the deployment probe and Linux desktop artifacts.
3. Record repeated process faults and x86 Linux benchmark samples with host metadata.

## Desktop integration · product/control-plane on product/temporal

VALIDATED on macOS with .NET 8 Release, real C++ transition processes, local gRPC, headless Avalonia and Temporal CLI SQLite. Studio creation, five dancers, formation, leader death, majority move and rejoin converged at index 10, hash 82e6866113f33fa3. Interrupted scheduled worker, confirmed the resumed receipt in the workflow view and retried at index 11, hash 4ec2b86fbf3aa837. See dotnet-dashboard/tests/README.md. Election and rejoin observations in this trial were 1143 and 261 ms. Native window interaction, Compose and cross-platform desktop rendering await verification. Latency samples are session-local.

VERIFIED five CI jobs per PR head. #86 product/elections f55d388 (50866866428) merged as 8c836e7. Post-merge run 50868667926 pending at this checkpoint. #87 product/quorum-reads 8916fba (50866883076), #88 product/management-tls d77c03d (50866898561), #89 product/temporal e57be16 (50866999161) approved for sequential gated integration. These are the remote commits. Earlier source references identify local equivalents.

**Next three actions**
1. Check every main push and compare remaining patches before the next approved merge.
2. Verify the Linux CI desktop exercise and screenshots.
3. Launch the three-node stack with independent Temporal persistence and test health checks.

**VALIDATED locally · product/temporal** (source 36adf53, base product/management-tls). Real worker and independent CLI SQLite dev server. The interruption fixture passed after worker and server restart, leader death and quorum loss. Rehearsal and performance replays kept both indexes. Cancellation and release signal passed. See results/demo/workflow-recovery.txt. PostgreSQL Compose and a distributed Temporal outage remain untested.

**Next three actions**
1. Verify the exact PR head including worker build.
2. Connect the Avalonia views to actual cluster and Temporal state.
3. Exercise a clean checkout and deployment in a Docker-capable environment.

**TESTED locally · product/management-tls** (source a8f301a, base product/quorum-reads). C++ mutual TLS gateway and Python authorization matrix passed with test mode off and on. .NET certificate run BLOCKED locally by macOS temporary keychain creation. Linux workflow includes the .NET check. Plain local commands and direct TCP still require a trusted workstation. Certificate rotation and revocation remain open.

**Next three actions**
1. Inspect Linux .NET certificate run and exact-head checks.
2. Exercise durable worker recovery against transition quorum reads.
3. Keep deployment listeners private and verify the raw node trust boundary.

**TESTED locally · product/quorum-reads** (source cdb1cb4, base product/elections). Transition-only strong state and event requests, C# routing, minority refusal, seed-721 projected history and negative stale mutation passed. 302 local CTests passed. Default reads stay local. A live partitioned former leader under the public RPC still needs a dedicated test. No full-history proof.

**Next three actions**
1. Verify public calls across a live two-versus-one split.
2. Review exact-head CI against the preceding process tests.
3. Validate authenticated management roles.

## Verified main · 2026-12-21

Main at 5dacc9b2f187b7d846433037730d59aa039ffde6 contains the approved polishing work. Each merge tree matched the reviewed head. All five jobs passed after every merge. Earlier draft and CI access notes below are historical.

|PR|Reviewed head|Main|Post-merge CI|Linux / Windows / sanitizer|
|---|---|---|---|---|
|#81|6b94de1|a72ba75|[50857600406](https://github.com/Albert-bit07/Choreolog/actions/runs/50857600406)|299 / 299 / 297|
|#82|2b9892f|6cb62b1|[50862806714](https://github.com/Albert-bit07/Choreolog/actions/runs/50862806714)|300 / 300 / 298|
|#84|db171f9|d8f5e7e|[50863972083](https://github.com/Albert-bit07/Choreolog/actions/runs/50863972083)|300 / 300 / 298|
|#85|180873b|5dacc9b|[50865380212](https://github.com/Albert-bit07/Choreolog/actions/runs/50865380212)|300 / 300 / 298|

The product roadmap is active. The default remains legacy. The split term/vote fsync witness and combined C++ metadata write still have two unmatched boundaries. No unrestricted refinement claim.

**TESTED locally · product/elections** (source commits a8c29c7, 2c5a027). Real process leader loss, TCP relay isolation, rejoin and four receipt replays passed four times per backend on macOS Release. See results/demo. The loopback .NET transport now disables cookies and proxying. Both gRPC cluster smokes passed. No 1,000-seed parity soak, full migration gate, independent failure-detection timestamp or physical power-loss evidence. Hosted verification and integration tracked separately.

**Next three actions**
1. Verify exact-head Ubuntu, Windows, sanitizer, management and formatting checks before considering integration.
2. Exercise public quorum reads through a partition and verify histories.
3. Validate management roles and explicitly isolate development fault controls.

**CL5 (December 2026).** Public evidence pointers are in the README, docs/recovery-evidence.md and results/tcp. Keep recruiting material separate. Drafts require CI and review before integration.

**CL4 (December 2026, draft).** Protocol and demo now distinguish legacy fixed restart from transition elections. Run scripts/check_cluster_recovery.py with the binary directory. Index sequence 11, 27, 28. Two model term-only boundaries remain unmatched.

**CL3 (December 2026, draft).** results/tcp/profile.md records three gaps, allocation counts, CPU controls and limits. Byte comparison and 300/300 local tests passed. Independent #83 addresses GCC scan flags rejected by clang-tidy. Historical job logs now verified (299 Linux, 299 Windows, 297 sanitizer), superseding the earlier access note.

**CL2 (December 2026, draft).** #80 merged as c230ef8 with identical reviewed tree. Fixed-leader recovery passed five repeated local runs. See docs/recovery-evidence.md for coverage and simulation limits. Next measure codec allocations.

**CL1 (December 2026, draft).** Main 6c52c23 and #80 605a4c9 have identical runtime sources. Local Release #80 passed 299/299 including 13 new negative mutations. Hosted run 40951501007 reports five successful jobs, historical counts inaccessible. Earlier handoffs below are historical. See results/tcp for three fresh clusters and limitations. Next verify process recovery.

> **T1-B.2 compiled restart checkpoint extension — 2026-10-27 (DRAFT, CI UNVERIFIED).** PR #43 exact head `f3415cf3768efcce8f581dd3a719884a720c9d8c` passed all five standard CI jobs in run 40516647944 (Ubuntu/Windows 291/291, sanitizer/API audit 289/289, format and management API), with no reviews or unresolved threads and unchanged main. It was marked ready and squash-merged using expected_head_sha as `e02aa1f593bc2190916c7ddf0ebe98b9fbaf9a99`. New isolated branch `agent/t1-b-combined-core-restart-20261027` appends a compiled `restart a` to both actual TLC witness checkpoint schedules, asserts that the former leader recovers its acknowledged term/vote/log/commit/application without spurious messages or persistence, and adds negative recovery mutations. The model's final offline step is NOT claimed to correspond to a compiled restart, and this remains a bounded core projection, not full refinement. **New branch CI pending; do not merge without all five exact-head checks.** Historical entries below remain dated records.

> **PR #43 cross-platform provenance repair — 2026-10-27 (DRAFT, NEW CI PENDING).** Exact-head run 40514373204 passed Ubuntu (291/291) and sanitizer/API audit (289/289), but Windows failed the new combined bridge test: Git checked out the TLA+ source with CRLF, while the pinned TLC artifact recorded LF bytes. The checker rejected this with `model hash mismatch` before executing compiled comparisons. The isolated branch now normalizes **only** CRLF to LF into temporary verification copies, requires the original artifact SHA-256 to match after this sole translation, and leaves model/config semantic checks and all negative mutations intact. A local helper check accepted CRLF-only translation and rejected changed content. This is not yet accepted until a fresh exact-head Windows/Ubuntu/format/management/API-audit CI run passes. The original failed head must not be merged.

> **T1-B.2 actual combined TLC witness-to-compiled-core bridge — 2026-10-27 (DRAFT, CI UNVERIFIED).** PR #42 exact head `c5ee097231549b0768d0394576147a96fa3e23d5` passed five standard CI jobs (run 40505667966) and formal TLC (run 40505667935), with no reviews/threads and unchanged main; it was merged using expected_head_sha as `dd2073f9f19bb8da5324c92e3907e3aec60e922c`. New isolated branch `agent/t1-b-combined-core-witness-20261027` pins the actual 25-state handoff and 31-state crash-after-apply typed witnesses from exact-head formal artifact 12734149211 (ZIP SHA-256 `7fa0b048572d61c54e19eb6e484eb3c2bd9dce7adf95105a2885b5cfa4551cba`) and adds CTest-registered comparisons against a compiled two-term election/replication/commit schedule. The checker requires model provenance, split term/vote phases, durable log/term/vote checkpoints, reply identity and heartbeat routing, plus negative model/core divergences. The two witnesses have different application requirements and are **not** equated to one identical C++ schedule; C++ combined persistence and model split fsync remain distinct. **New branch is not CI-verified or merged; do not claim full refinement.** Next: hosted exact-head CI, repair any test assumption without weakening strict checks, then accept/merge only if all required jobs pass. Historical entries below are retained.

> **T1-B.2 formal CI trigger coverage — 2026-10-27 (DRAFT, CI PENDING).** PR #41 head `ef855a3e4cad737fee73d7d5785be6e3c3f1bb44` passed five exact-head standard jobs (run 40498201024) and the formal TLC job (run 40498201022), with 25/30-state typed witnesses and 32 rejected mutations. With unchanged main and no review blockers, PR #41 merged via expected-head squash as `9caa8ccd938df5327bb5442bc3c61bd03b63a00f`. New isolated branch `agent/t1-b-formal-trigger-coverage-20261027` repairs formal workflow path filters: pull requests modifying the combined witness validator or its typed prefix dependency must run formal CI, and push/PR trigger sets are aligned. This is a CI gate repair, **not** a new compiled-core correspondence or proof. Branch CI is pending; no merge until exact-head required jobs pass. Next: pin the actual combined witness exports and compare selected model checkpoints to compiled C++ observations with negative divergences. Older checkpoints remain dated history.

> **T1-B.2 combined witness split-write semantics — 2026-10-27 (DRAFT, CI PENDING).** PR #40 exact head `61ebec6bc36e2d0ecf35e32e6cb4ba9f115548cf` passed all five standard CI jobs (run 40483606017: Ubuntu/Windows 290/290 each, format, management API, API audit) and the formal TLC job (run 40483606090: 25/30-state typed witnesses, 16 rejected mutations). PR #40 merged using expected_head_sha into `0061c797b0dac1aacac25341c7199fd6d8076936`. New isolated branch `agent/t1-b-combined-model-core-checkpoints-20261027` extends the full model-generated combined witness validator to require ordered higher-term term-stage, term-fsync, vote-stage, vote-fsync transitions and exactly one deferred vote reply released at the durable vote boundary. Eight additional negative mutations per witness (32 total) test phase/disk/pending/net divergence. This is a model-side semantic gate; compiled C++ still uses one combined term/vote write, and no full refinement is claimed. Branch CI is unverified; do not merge until all exact-head checks pass. Older entries remain dated history.

> **T1-B.2 typed combined-witness export — 2026-10-27 (DRAFT, NOT CI-VERIFIED).** PR #39 head `ce70ff29492b15d89b2aadb130a6e949f8a57266` passed five exact-head standard CI jobs in run 40480448448 and formal TLC job in run 40480448624. After checking unchanged main, no reviews/threads, and seven changed files, PR #39 merged as `b7e1a0a0ba74be761109fdfdc4c2cc4e28acff95`. The isolated branch `agent/t1-b-combined-witness-export-20261027` adds typed JSON export of the two combined TLC witnesses and a strict provenance/selected-state semantic checker with negative mutations. **This new branch is unmerged and has not passed CI.** The source model's 230-state bounded safety exploration and 25/30-state witnesses do not establish unrestricted safety, an actual restart witness, or compiled-core refinement. Next: validate exact-head CI and test the exported model behaviors against selected C++ observations without pretending to prove full refinement. Older checkpoints below remain dated history.

> **T1-B.2 combined TLC safety slice — 2026-10-27 (DRAFT; new CI pending).** PR #38 exact head `e146fc779418744ac3b752f0fa3f33e53a1d6868` passed all five exact-head jobs in run 40469313051; no review blockers; merged with `expected_head_sha` into `315f5354496b6db1040a8936a578009eeeeb2130`. PR #39 isolated branch `agent/t1-b-combined-tlc-profile-20261027` adds a restricted two-term, one-entry asynchronous `CombinedSpec` with durable replication, commit/apply, optional lost vote request, higher-term handoff, and former-leader crash/restart or failed persistence. Symmetry is disabled for designated actors. Initial hosted formal CI failed because the profile could not process the initial higher-term vote request: only four states were explored and the required witness was absent. The missing follower `UpdateTerm` transition was restored; the next exact-head TLC run exhausted **230 distinct states, depth 30, zero left**, with all safety properties passing and a 25-state committed-entry handoff witness. A follow-up config now additionally requires durable apply plus a post-handoff crash; **that added witness and current branch head have not yet passed hosted CI**. Do not merge pending/failing CI. This is an action-subset check, not unrestricted Spec, a restart witness, or full implementation refinement. Next: verify new crash witness and all exact-head jobs, then inspect changed files/reviews and merge only if green. Preserve historical entries below.

> **T1-B.2 bounded combined compiled-core schedule — 2026-10-27 (DRAFT, CI NOT YET VERIFIED).** PR #37 head `da29b1134efa91bdcb7cdfca56f79844028cd1dd` passed all five exact-head jobs in run 40463929575 (Ubuntu, Windows, format, management API, API audit), no submitted reviews or unresolved threads, and merged after checking unchanged main as `a9a51663f107194c5e1bc1eb01ece3f99db5ae49`. The isolated branch `agent/t1-b-replicated-handoff-20261027` adds a fixed compiled-core schedule combining a dropped election message, durable replication, durable commit/apply, higher-term leader handoff and restart, plus twelve negative observation mutations. This branch is unmerged and has not yet passed hosted CI; no local C++ compilation was possible because github.com DNS resolution failed. This is not a combined TLC model, exhaustive interleaving check, or refinement proof. Next: exact-head CI, then bounded TLC combined model/config and formal correspondence. Older checkpoints below remain dated history.

> **T1-B.2 two-term compiled replay precursor — 2026-10-27 (DRAFT, NOT CI-VERIFIED).** PR #36 head `2c6eba54f3ac246eb9f46d2ea923e1ea0a7c6e32` passed all five exact-head CI jobs in run 40459600894 (Ubuntu, Windows, formatting, management API, API audit), with no submitted reviews or unresolved threads; it merged as `e6fedc4fef47537e48a651665f826156e93e4ff1` after unchanged-main verification. The new isolated branch `agent/t1-b-two-term-replay-20261027` adds a compiled-core two-term leader-change schedule: node a becomes leader in term 1, node b campaigns in term 2, the old leader stages and durably grants the higher-term vote, node b becomes leader, and restart of a must retain term 2/vote b. Thirteen negative trace mutations and a failed-fsync negative schedule reject premature/unpersisted vote replies. **Unverified until exact-head hosted CI; not a TLA+ bounded combined model or full refinement.** Next: validate CI, then add actual TLC bounded multi-term election/replication scenarios and formal correspondence. Older checkpoints remain historical.

> **T1-B.1b explicit split-write envelope — 2026-10-27 (DRAFT, NOT CI-VERIFIED).** PR #35 head `750b828d39db36261b1dd57afc5479250795e72c` passed all five exact-head jobs in run 40455691843, with no review submissions or unresolved threads, and merged as `a796c57e2a964815b7b0f6cccd66136fcabca536` after verifying main unchanged. The new isolated branch `agent/t1-b-split-write-envelope-20261027` adds an explicit bounded relation between all five model term/vote split phases and the C++ combined staged/durable write, including pending-target consistency, callback token continuity, and reply-after-fsync; twelve negative mutations. It has **not** passed hosted CI, has **not** merged, and does not prove full TLC refinement. Next: verify CI, then develop bounded combined models and broader network correspondence. Older checkpoints retained.

> **T1-B.1b network-bag conservation follow-up — 2026-10-27 (DRAFT, NOT CI-VERIFIED).** PR #34 exact head `6d3e43b1fe267f315872ce3e9880ce453ca63605` passed all five jobs in run 40449335274 and merged as `37de6db190e8ed5fb25a5faced95de5752544fba`. This isolated branch `agent/t1-b-real-witness-network-bag-20261027` tightens the archived nine-state TLC witness check with model network-bag conservation: UpdateTerm and term fsync retain the request, HandleRVReq consumes it, vote fsync releases the reply, then reply delivery consumes it, plus C++ reply/request ID correlation and seven negative mutations (six model, one compiled). The initial hosted Ubuntu run exposed an incorrect test assumption that UpdateTerm consumes the vote request; this was repaired to require consumption at HandleRVReq without relaxing network conservation. It is a draft, not merged or locally C++-compiled. **No full refinement claimed**; explicit pending-write abstraction and bounded combined models remain TODO. Older dated entries retained.\n\n> **T1-B.1b real witness checkpoint bridge — 2026-10-27 (DRAFT; CI NOT YET VERIFIED).** PR #33 merged as `f5b35c7f016260eba32c4e0b9b42015c57733a37` after all five exact-head jobs succeeded (run 40445054148). This isolated branch adds a SHA-256-pinned copy of the actual nine-state 2026-10-20 `ReachLeader.cfg.json` TLC witness (uncompressed SHA-256 `e5273d42f856bd8dbdc265bfc5cef6b0fcce0f18f10c091894a6a78b7ce4015c`), a CTest-registered compiled C++ schedule with five core steps, explicit selected staged/durable checkpoint comparison, vote-reply destination/term and immediate heartbeat checks, four model and fifteen core negative mutations. It intentionally **does not** equate model states 4–6 to any C++ row or claim full refinement: split model term/vote persistence and combined C++ durable write remain different, as do leader-promotion/heartbeat timing and model net bags. No exact-head CI for this branch yet; local C++ compilation unavailable. Historical entries retained.\n\n> **PR #33 CI repair checkpoint — 2026-10-27 (DRAFT, UNMERGED).** The first exact-head runs caught formatting, a C++ `quoted` name-resolution error, and a `-Wshadow` error; all were repaired without changing test assertions. At head `c381d91b074096176fc23f1080c3cccc3867c92a`, Ubuntu built and the new compiled prefix test passed, but existing `raft-snapshot-trace-contract` failed because the additive v2 send destination/term fields changed strict snapshot acknowledgement objects. This was an actual contract regression. The branch now updates `scripts/raft_snapshot_contract.py` to check destination and term explicitly, adds two negative mutations (ten snapshot mutants total), and updates the expected mutation count; no validation was weakened. Windows on an earlier head independently failed vcpkg benchmark download due to github.com DNS resolution. Current head must pass all five exact-head CI jobs before merge; real TLC witness refinement remains TODO. Historical entries below are preserved.

> **T1-B.1b vote-message projection slice — 2026-10-26 (draft branch, pending CI).** PR #32 head `c6586c4d485b8b5814210c05f4490ac494477550` passed all five exact-head CI jobs in [run 40437681391](https://github.com/Albert-bit07/Choreolog/actions/runs/40437681391); Ubuntu 289/289 CTests and API-audit sanitizer 287/287 CTests passed. PR #32 merged as `ca63e589412f18dd3f2e17887ffc44c14fa9bf74` after confirming unchanged main and exact head. The new isolated branch `agent/t1-b-vote-message-projection-20261026` adds outbound v2 diagnostic destination/term/request ID and RequestVote candidate/log-freshness fields, plus explicit model-to-core vote request payload comparison and eight negative mutations. **This branch has not passed hosted CI and has not been merged**; no local C++ build is available (GitHub DNS failure). This is synthetic prefix correspondence only, not real TLC witness replay/refinement. Next: verify exact-head CI and then map real witness UpdateTerm and split term/vote persistence without dropping model states. Historical checkpoints below are retained as dated records.

> **T1-B.1b compiled-prefix follow-up — 2026-10-26 (feature branch, unmerged).** PR #31 head `2012e75422da89e7aef233a3b1d2c0d4ce5dec97` passed all five exact-head jobs in [CI run 40433007973](https://github.com/Albert-bit07/Choreolog/actions/runs/40433007973), including 288/288 Ubuntu CTests and 286/286 sanitizer CTests; it merged as `12d26172930d815eb445ede4d5a44939eb191a8b`. This isolated branch `agent/t1-b-compiled-prefix-check-20261026` adds a CTest-registered comparison of two **synthetic** typed model steps to real compiled C++ replay rows, with twelve negative projection mutations. The branch has not yet passed CI; do not claim real TLC witness refinement or full trace correspondence. Remaining: real witness execution, higher-term split/combined durability relation, message identity and heartbeat comparison. Local git clone still fails DNS; use exact-head hosted CI as the validation gate. Preserve older checkpoint history below.

> **T1-B.1b witness-prefix implementation checkpoint — 2026-10-26 (feature branch, not merged).** PR #30 was merged after five exact-head CI jobs passed (PR head `f4cf59cf959dba62948aede87966ecc7357922bd`, merge `a995fe75187cb6007f6f59fb6681e7df08942751`). This branch `agent/t1-b-witness-prefix-20261026` adds a conservative typed-TLC election prefix normalizer, unit mutations, CTest registration, and scoped documentation. Four Python unit methods passed locally, including eight deliberately invalid synthetic mutations; six of seven archived real TLC witnesses normalized their first two steps, while the offline witness was rejected as unsupported. Archived artifact ZIP SHA-256 `e7dc846907ecb8d2eaa0d5f9485aa2862c0c9fe721ee487312db712d2c5bf1aa`. This is **partial input normalization only**, not C++ replay/refinement. No C++ compilation was possible locally because git clone DNS failed; exact-head hosted CI is required before merge. Next: map UpdateTerm and the split durable term/vote behavior without weakening state comparisons, then compare compiled C++ projections with real witnesses and negative divergences. Historical checkpoints below remain for provenance.

> **CURRENT VERIFIED CHECKPOINT — 2026-10-26 (independent audit).** Live `main` is `72c7a0280dadd0f369f124801035f5a53745eebf`, unchanged from the preceding verified baseline; GitHub compare reports **0 commits and 0 changed files**. The authenticated open-PR listing reports **zero open PRs**. The most recent identified main push CI run [39999355294](https://github.com/Albert-bit07/Choreolog/actions/runs/39999355294) completed successfully on 2026-10-23. This is historical hosted evidence, **not** a new local build or test run. No source defects were established by this audit. T1-B.1b-replay remains TODO: semantic TLC witness-to-C++ mapping, term/vote durability, heartbeat/message identity, and negative divergence tests are not yet validated. The dated checkpoints below are retained for provenance. This audit does not claim to have established whether a separate engineering agent is currently editing an unpublished branch; avoid overlapping code changes until ownership is established.

> **CURRENT VERIFIED CHECKPOINT — 2026-10-23 17:21 UTC (repository audit).** Live `main` is `dcd96bf63b1dd480e95d92d8502e58ca23ae7371` and there are **zero open PRs**. PR #28 was merged on 2026-10-20 at this main SHA; its former head `3e80913ec0d1968107c3d83bdaa3b8f55705f034` is historical. All five exact-main-head CI checks passed in [push run 39509654255](https://github.com/Albert-bit07/Choreolog/actions/runs/39509654255) (Linux, Windows, management API, API audit, formatting). T1-B.1b schedule-driver implementation is integrated and checked; **TLC-to-C++ replay/refinement remains TODO**, as do bounded combined models, default migration and T1-C onward. This audit did not rerun tests locally. Old draft/CI-pending lines below are retained as dated historical checkpoints, not current state. Next engineering action: normalize actual TLC witnesses to schedule inputs with explicit term/vote and heartbeat correspondence, retaining negative divergence tests.


Latest checkpoint: `agent/t1-b-replay-20261020`, based on export PR #27, from main
`f24073b126d41d99761ecf13ffa8221894ea4d1c`. User now authorizes merges after all exact-head checks are green and task
acceptance is verified. PR #25 merged under that authorization as
`c19169ed3538aa3d513c2ef5691b12d90947227e`; no direct main push/deployment authorized.
Follow the complete user charter on PR #25 (`docs/agent-execution-charter.md`,
Sections 0–4) before resuming. Keep code idiomatic, focused and reviewable.

## Environment and repo state
Linux GCC 13.3, CMake 4.4.4/Ninja 1.13.2; format/tidy 18.1.8; pinned vcpkg
6e856794a. Java 17, SHA-verified TLC 1.7.4 available. .NET/Docker absent.
Terminal git fetch/clone works, push has no credentials; GitHub tree/commit/ref
connector saves branches without exposing credentials.
Main initially 2eb118e. PR #24 merged externally as 332b11b, prose only.
Main all-five CI passed in run 39497829946. Recheck live main/PRs before work.

## Task table
| ID | Title | Status | Implemented | Tested | Validated | Verified | Acceptance criteria | Evidence |
|---|---|---|---|---|---|---|---|---|
| T1-A | Baseline/inventory/docs | DONE | yes | yes | yes | yes | Full baseline/source audit/current docs | PR #25 merged c19169e; 279 normal/277 local ASan+UBSan; all exact-head CI green |
| T1-B.1a | Snapshot diagnostics | DONE | yes | yes | yes | yes | Golden/v1 compatibility/negative cases/full gates | PR #26 merged 3265f4a; 285 normal/283 local ASan+UBSan; all synced-head CI/TLC green |
| T1-B.1b-export | Actual TLC behavior export | DONE | yes | yes | yes | yes | Typed complete real witnesses, parser tests, CI artifacts | [Exporter](tlc-behavior-export.md); six tests/seven real logs pass; 286 normal/284 local ASan+UBSan; PR #27 all exact-head CI/TLC green; merged f24073b |
| T1-B.1b-driver | Compiled-core schedule input | DONE (MERGED) | yes | yes | yes (bounded driver) | yes (CI + acceptance) | Actual message delivery and persistence tokens; malformed-input regressions | PR #28 merged dcd96bf; 287 normal/285 selected ASan+UBSan (author report); exact-main-head CI run 39509654255 all five green |
| T1-B.1b-replay | TLC-to-C++ mapping/replay | TODO | no | no | no | no | Normalize inputs, durable completion, message IDs and justified stuttering; negative divergence tests | Export is a prerequisite only |
| T1-B.2 | Combined bounded models | TODO | no | no | no | no | Multi-term replication/loss/dup/restart, Figure 8/snapshots | Existing scoped profiles only |
| T1-B.3 | Default migration | TODO | no | no | no | no | Parity, real failover, >=1000 fault seeds, benchmark gate | Legacy remains default |
| T1-C | Public read consistency/history checker | TODO | partial | no | no | no | Quorum read API, partition/election tests, stale-read mutation | Primitive only from PR #23 |
| T1-D | Benchmarks/profile | TODO | no | no | no | no | Reproduced baseline/profile/optimization decision | Unfinished |
| T1-E | Retention/power-loss/management auth | TODO | no | no | no | no | Specs, formats/fixtures, seeded/crash/security tests | Unfinished |
| T1-F | Metrics/three-process terminal demo | TODO | no | no | no | no | One-command failover, recovery/hash assertions and captured output | Unfinished |
| T2-A/B/C | Dashboard/Temporal/packaging | TODO | no | no | no | no | Tier 1 gate first | Deferred |
| T3 | Research/stretch | TODO | no | no | no | no | Precise proof boundary first | Deferred |

## Decisions and scope
- High risk: correctness evidence parser and CI can misstate what was checked.
- Preserve full TLC states/types and provenance; reject ambiguous/truncated
  syntax rather than invent missing values. No eval, no inferred action mapping.
- This adds export/CI artifacts on integrated main after PRs #25/#26;
  no production runtime changes.
- No model/invariant/bounds, runtime, format or persistence ordering changed.
- Export does not satisfy C++ replay or refinement; snapshots remain unmodeled.

## Blockers and limitations
No roadmap blocker established. Local LSan cannot inspect /proc task threads:
default discovery, verbose retry and minimal ASan program reproduce fatal
ptrace/task errors. Local runs use ASan/UBSan without leaks; CI retains
`detect_leaks=1`. No checks/assertions/seeds/timeouts weakened. See PR #25.

## PR integration queue
- #25: `19478b723a1afc344df50ca439d8583d50ba1d49`, all five exact-head checks
  green in run 39499897103. Merged as c19169ed3538aa3d513c2ef5691b12d90947227e; integrated on main.
- #26 synced head 4c657543cd7a0f3571ab154ccdcb922a1263e098 passed five CI
  jobs (39502431789) and TLC (39502432094). Merged under user authorization
  as 3265f4af76f9f3eae7daf825a24c9c6a31bbd5c1; integrated, diagnostic scope only.
- Export slice: PR #27 head 19cad222cefdb04a9207faafb2824029436c68c1.
  Local gates pass. TLC run 39504905569 passed; artifact 12302079273
  downloaded and verified: all seven behaviors, 15 variables/state. Archive
  SHA256 e7dc846907ecb8d2eaa0d5f9485aa2862c0c9fe721ee487312db712d2c5bf1aa.
  CI run 39504905349 passed all five exact-head jobs; merged f24073b
  under existing authorization. Hosted leak checks passed.
- Conditional merge authorization received: green exact-head checks plus acceptance
  verification. Recheck live main before merge and validate any changed integration.

## Next 3 actions (current as of 2026-10-23)
1. Implement actual TLC witness-to-C++ schedule normalization, explicitly model pending term/vote writes and leader-heartbeat emission, and add negative divergence tests. Do not claim stuttering without a tested abstraction.
2. Extend bounded model profiles for multi-term replication, loss/duplication/restarts, Figure 8 and snapshot boundaries, retaining exact witnesses and CI artifacts.
3. Complete default-engine parity/migration gates and then T1-C public read consistency; maintain separate evidence for runtime TCP/disk recovery and model correspondence.

## Mapping investigation checkpoint
Actual nine-state leader witness versus compiled C++ shows different staged/
durable term+vote granularity; see [paired observations](raft-model-mapping-gaps.md).
No comparison was weakened and no stuttering claim was invented. The next
replay change must explicitly represent/justify this relation (or review a
compound model action), preserving negative durable-vote detection.

## Current integration and scheduling checkpoint
Merged live main 3265f4a into export branch. Resolved CTest append conflict by
keeping both the snapshot contract and exporter tests, including v2 unit cases.
Consolidated this ledger; full charter and prior evidence are now on main.
User's 2026-10-20 conditional merge authorization supersedes the charter's
original per-PR merge prohibition: merge only after exact-head green checks and
verified scope acceptance. No direct main push, deployments or releases.
A two-hour resume-check automation is configured. It skips active work and
resumes from the latest ledger when idle can be confirmed; if activity cannot
be reliably determined it provides a resume reminder instead of duplicating
writers. Do not promise uninterrupted execution beyond a run.

Local export-only baseline (before this integration): 280 normal (34.50s),
278 ASan/UBSan (52.96s), six parser regressions, seven real behaviors and a fresh
20-state application witness. Combined validation passed: 286 normal (34.33s), 284 ASan/UBSan (51.44s),
only the two existing ^CatchUpTest exclusions. Normal Debug used -g0 for disk
space; assertions/strict warnings retained. Benchmarks disabled locally.
See results/t1-b-tlc-export-20261020.md. Raw logs are ignored; summary committed.
Disk-full failures are preserved: sanitizer process recovery hit non-executable
built node/CLI artifacts. After freeing only reproducible build products,
rebuilding and restoring executable mode on those owned ELF binaries, the
single process check and full 278-test sanitizer run passed. No source check or
assertion was removed. Local LSan remains unsupported; CI leak checks retained.


## Replay branch resume details
Current checkout `agent/t1-b-replay-20261020` starts at PR #27's exact head.
The schedule-driven C++ input harness is implemented; model normalization and
projection correspondence are not. Local export merge commit e7d53c0 is
preserved under checkpoint/tlc-export-local-e7d53c0; its tree equals canonical
19cad22 (92583644725d6b2c01e3a752f77e2d1041787f14). No unique code discarded.
Normal build products were removed after validation to free disk. Rebuild with
-g0 and manifest install disabled, reusing build/linux-gcc/vcpkg_installed.
Sanitizer build remains available; ASAN_OPTIONS=detect_leaks=0 is required for
local discovery and tests. Disk currently nearly full; never delete source,
checkpoints or installed dependencies. Full accepted combined log summaries:
results/raw/t1-b-tlc-export-20261020/ctest-combined.log (286,34.33s) and
ctest-sanitizers-final.log (284,51.44s). An earlier overly broad CatchUp regex
selected 283; final rerun used exact ^CatchUpTest exclusion and includes TCP.
Hosted ZIP is in the same ignored raw directory, verified against artifact digest.

A fresh leader witness has generic source locations at line 410 for every
noninitial step: locations alone cannot select protocol actions. Derive and
validate semantic deltas, or introduce reviewed action annotation, before input
normalization. Term/vote write granularity and separate BecomeLeader remain
explicit mapping obligations. No field dropping or fabricated stuttering.


## Schedule driver checkpoint
`--replay-inputs` runs a user-provided schedule against actual C++ nodes. It
captures emitted WireMessage objects, supports delivery/drop/duplicate without
inventing replies, uses actual pending persistence tokens, and emits v2 rows.
Eight checks cover delayed effects, packet identity, halt/restart, quoting and
replication through durable commit/application/compaction; malformed input fails.
See docs/raft-replay-inputs.md. No production runtime changes. TLC action
normalization, full message projection, arbitrary same-bucket reordering,
physical torn storage and snapshot install inputs remain outside this driver.
A pre-rebuild regression caught missing advance/apply/compact commands; after
implementation all eight checks pass. Static analysis first caught a helper-
guarded optional dereference; explicit guard fixed it. Rechecked with exact CI
bugprone/performance options (existing enum-size/signature exclusions), strict
warnings-as-errors: zero reported user-code warnings. Black/clang-format pass.
Normal full suite 287/287 (34.66s); final sanitizer suite 285/285 (52.99s). Earlier driver
suite 285/285 (59.30s) passed before the equivalent optional-guard cleanup.
Normal standalone driver checks rerun after unittest discovery integration fix:
eight pass. Generic Python discovery runs six exporter tests and explicitly skips
runner-dependent class; CTest supplies a runner and executes all eight.


## Historical work-session handoff (superseded by current checkpoint above)
At this older handoff PR #28 was open as a draft: https://github.com/Albert-bit07/Choreolog/pull/28.
Initial published head 615b32506d957b861af42db01824ac83d777ec66 has tree
f5576da4704e413e17f485da3648b868c6e25ca1, identical to locally validated source.
This final checkpoint updates only this ledger; resolve current head from the
PR rather than relying on the initial SHA. Hosted CI must pass on that current
head before merge. No failures may be waived. Local broad gates and static
analysis are complete; their commands/limits/results are in the committed report.
No replay normalization code is partially staged. Next code work is semantic
TLC action identification (generic line-410 locations are insufficient), a
reviewed term/vote and heartbeat correspondence, then actual replay comparisons
with divergence mutations. Never report the schedule driver as refinement.

Workspace checkout retains local equivalent commits; remote API commits have
identical trees but different metadata SHAs. Verify trees before any reset;
preserve unique local commits on checkpoint branches. Terminal push lacks
credentials; use GitHub tree/commit/ref APIs with expected-head leases. No main
push, force push, deployment, release or settings changes authorized.

Automation remains enabled every two hours: skip active work; resume from main,
open PR and branch ledgers only when idle can be established. If active/idle
cannot be reliably determined, leave a reminder rather than run duplicate writers.
The roadmap is not complete: T1-B mapping/model/migration, T1-C–F and later tiers
remain unfinished. Stop/pause recurring checks once the whole roadmap is done.

## Deployment preservation · deploy/preservation on main

MERGED #97 from 501ca92 at ededb52 after five passing jobs in 52005572120. Parents, tree and #98–99 patches matched. Main push 52140948646 in progress. Independent deployment change on this main tree. Compose configuration, workflow YAML and Python syntax passed locally. This host lacks a Docker daemon. Only the dedicated Linux deployment job can verify the restart test here.

**Next three actions**
1. Inspect persisted workflow result and duplicate index in the deployment job.
2. Confirm all three replicas match the post-restart quorum read.
3. Review exact-head CI before seeking merge approval.
