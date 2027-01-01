---------------------- MODULE ChoreoRaftDelayedVote ----------------------
EXTENDS ChoreoRaft
VARIABLE phase
allVars == <<vars, phase>>

\* A's request to C stays queued while B learns term 1 and campaigns.
A == CombinedPrimary
B == CombinedSuccessor
C == CombinedThird

Request(i, j, t) ==
  [mtype |-> "RVReq", msrc |-> i, mdst |-> j, mterm |-> t,
   mlastTerm |-> 0, mlastIdx |-> 0]

DelayedNext ==
  /\ phase' = phase + 1
  /\ CASE phase = 0 -> Timeout(A) /\ UNCHANGED alive
       [] phase = 1 -> PersistCompleted(A)
       [] phase = 2 -> UpdateTerm(B, Request(A,B,1)) /\ UNCHANGED alive
       [] phase = 3 -> PersistCompleted(B)
       [] phase = 4 -> HandleRVReq(B, Request(A,B,1)) /\ UNCHANGED alive
       [] phase = 5 -> PersistCompleted(B)
       [] phase = 6 -> Timeout(B) /\ UNCHANGED alive
       [] phase = 7 -> PersistCompleted(B)
       [] phase = 8 -> UpdateTerm(C, Request(B,C,2)) /\ UNCHANGED alive
       [] phase = 9 -> PersistCompleted(C)
       [] phase = 10 -> HandleRVReq(C, Request(B,C,2)) /\ UNCHANGED alive
       [] phase = 11 -> Crash(C) /\ disk'[C] = disk[C]
       [] phase = 12 -> Restart(C)
       [] phase = 13 -> HandleRVReq(C, Request(A,C,1)) /\ UNCHANGED alive
       [] OTHER -> FALSE

DelayedSpec == (Init /\ phase = 0) /\ [][DelayedNext]_allVars
Denial == [mtype |-> "RVResp", msrc |-> C, mdst |-> A, mterm |-> 2, granted |-> FALSE]
DelayedSafety ==
  /\ phase \in 2..13 => Request(A,C,1) \in DOMAIN net
  /\ phase \in 10..14 => disk[C].term = 2 /\ disk[C].votedFor = Nil
  /\ phase = 11 => pending[C] # Nil /\ pending[C].target.votedFor = B
  /\ phase = 12 => ~alive[C]
  /\ phase \in 13..14 => alive[C] /\ pending[C] = Nil
  /\ {m \in DOMAIN net : m.msrc = C} = (IF phase = 14 THEN {Denial} ELSE {})
  /\ phase = 14 => net[Denial] = 1 /\ Request(A,C,1) \notin DOMAIN net

\* Expected violation in a separate reachability run to exclude vacuity.
NoDelayedDenial == ~(phase = 14 /\ Denial \in DOMAIN net)
=========================================================================
