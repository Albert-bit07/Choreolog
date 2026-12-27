------------------ MODULE ChoreoRaftRestartCampaign ------------------
\* Keep the selected old-disk failures and alternative quorum. Only after
\* the witness endpoint do we allow the former leader to campaign again.
EXTENDS ChoreoRaftDualPersistenceFaults

RestartFormer ==
  /\ SomeDualFailureAlternativeQuorum
  /\ Restart(CombinedPrimary)
  /\ faultPhase' = 6

Campaign ==
  /\ faultPhase = 6
  /\ Timeout(CombinedPrimary)
  /\ UNCHANGED alive
  /\ faultPhase' = 7

SyncCampaign ==
  /\ faultPhase = 7
  /\ PersistCompleted(CombinedPrimary)
  /\ faultPhase' = 8

NextCampaign ==
  \/ /\ faultPhase <= 5
     /\ DualFaultNext
  \/ RestartFormer
  \/ Campaign
  \/ SyncCampaign

CampaignSpec == DualFaultInit /\ [][NextCampaign]_dualVars
CampaignBound ==
  /\ StateConstraint
  /\ faultPhase <= 6 => (\A i \in Servers : mem[i].term <= 2)

CampaignDurability ==
  /\ (faultPhase \in {6, 7} =>
        /\ disk[CombinedPrimary].term = 2
        /\ disk[CombinedPrimary].votedFor = Nil
        /\ ~(\E m \in DOMAIN net : m.msrc = CombinedPrimary /\ m.mterm = 3))
  /\ (faultPhase = 8 =>
        /\ disk[CombinedPrimary].term = 3
        /\ disk[CombinedPrimary].votedFor = CombinedPrimary)

\* Expected violation only after both real post-fsync requests are visible.
NoRestartCampaign ==
  ~( /\ faultPhase = 8
     /\ \A j \in Servers \ {CombinedPrimary} :
          \E m \in DOMAIN net :
            /\ m.msrc = CombinedPrimary /\ m.mdst = j
            /\ m.mtype = "RVReq" /\ m.mterm = 3
            /\ m.mlastIdx = 1 /\ m.mlastTerm = 1)
=====================================================================
