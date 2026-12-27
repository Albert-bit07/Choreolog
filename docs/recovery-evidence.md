# Failure evidence by execution boundary

Run CTest with --output-on-failure from a test-enabled build. Filter with -R and the names below.

|Boundary|Checks|What would fail|
|---|---|---|
|Simulation|ElectionTest.EveryTwoVersusOnePartitionPreservesQuorumAndConverges, ElectionTest.OldLeaderStepsDownAndCommittedPrefixSurvives, PropertyTest.SeededDropHealsToOneCommittedLog|Diverging committed history after partition, loss or healing|
|Compiled transition core|RaftTransitionTest.CannotTruncateCommittedPrefix, RaftTransitionTest.DelayedAndLostRepliesEventuallyCommit|Overwriting an acknowledged prefix or failing the scheduled retry|
|Storage and injected interruption|DurabilityTest.TornTailOfEveryPartialLengthIsDiscarded, SnapshotTransactionTest.EveryDurableBoundaryRollsForwardAndBlocksOldWriter, SnapshotTransactionTest.InterruptedRecoveryCanBeRetriedWithoutLosingTheDecision|Accepting a torn tail or losing the snapshot decision across recovery|
|TCP inside one test executable|ClusterTest.AllTwoVersusOneTcpPartitionsRecover, TransitionClusterTest.ReopenedLaggingNodeInstallsSnapshotAndPreservesRetryReceipts|Minority advancement, failed convergence or lost command identity|
|Separate node processes|fixed-leader-cluster-process-recovery|Follower cannot rejoin after 16 missed adds, a leader restart loses an original receipt, retry changes the hash, or the next write fails to converge|

For a terminal demonstration run `python3 scripts/check_cluster_recovery.py build/cpp-runtime`. Use the binary directory for your build. The processes use isolated temporary data directories. After the initial 11 writes n2 is killed. The surviving pair commits through 27. The harness restarts n2 from disk, checks all commit indexes and state hashes, kills and restarts n0, retries the entire workload, and checks a new commit at 28. The fixed leader must return before writes resume. Election failover is a separate test. Equal final hashes alone cannot establish prefix safety. Injected persistence boundaries do not emulate a physical drive losing power.

## Simulated loss of unsynced writes

SnapshotTransactionTest.LostAppendAndMetadataRenamePreserveThePriorCommit enumerates every byte cut in a second WAL record while the old metadata name remains durable. A partial metadata temporary file cannot publish the second commit. The complete new-name image must recover both entries. Each image is opened twice and checked for commit index, receipt identity, log extent, term and vote.

SnapshotTransactionTest.DurableDecisionRepairsLostReplacementNamesAndPartialTemps constructs pre-publication images from independent snapshot, metadata and compacted WAL replacements. With the redo journal preserved, an interrupted replacement must roll forward, retain the uncommitted suffix and survive a second commit and restart. The tests reconstruct possible directory entries. They do not observe physical device caches, exhaust every storage reordering or prove that each OS honors its flush contract.
