# Desktop guide

Overview shows independent node observations. Lag is the observed leader commit index minus the peer commit index. A dash means the difference cannot be computed safely. The quorum-confirmed stage and event page are separate reads and can span different commits.

Studio follows the one choreography in this cluster. Create a stage, add dancers by ID, click to set millimetre coordinates and define a formation with comma-separated IDs. Connecting lines group members from left to right. Motion interpolates between confirmed positions for 240 ms. C++ validates commands. After an ambiguous result use Retry same operation. The pending request survives navigation but is held in memory only.

Timeline displays up to 32 recent retained entries and observed leadership transitions. Select Details to inspect or copy the original record. Each summary is a display aid. Unknown schemas retain the raw record. Reopen the view to refresh the playback buffer of up to 60 sampled stage changes. Polling can miss intermediate states.

Performance samples commit deltas including no-ops. Percentiles use nearest rank over up to 512 successful client submissions including retries. Small samples and the archived CLI baseline cannot establish a performance improvement.

Recovery lab needs CHOREO_TEST_MODE=1 and CHOREO_BIN pointing to a directory with choreoos-node and choreoos-cli. Start the desktop from a trusted repository root with Python 3 on PATH. The script kills and isolates only its own temporary processes. It runs to cleanup even when you leave the view.

Workflows lists recent runs on choreolog-v1. Select a row to inspect that execution. Entering an ID and refreshing resolves its current run. Refreshes stay on the inspected run even when another execution reuses the workflow ID. To switch, select another row or clear and re-enter the ID. The short suffix helps distinguish rows. The full run ID binds progress, release and cancellation. Release requires a performance waiting for its signal. Cancel requires a running execution. Verify recovery starts a quorum check at the observed commit floor. Only use this view with an isolated trusted Temporal service. The queue check prevents accidental cross-queue actions and does not authenticate users.

Use Ctrl+1 through Ctrl+6 to switch views. In Studio, Ctrl+D selects the dancer or formation ID and Ctrl+Enter submits the current command. On macOS use Command in place of Ctrl. Coordinates can be entered without pointing at the stage.

The management CI job runs scripts/tests/native_desktop.sh on a private Linux X11 display. It drives the packaged window with keyboard and pointer input, checks the dancer coordinates by quorum read and saves normal and compact captures in native-desktop. This is separate from the Avalonia headless suite. Manual screen reader and native macOS and Windows checks remain open.

A timeout preserves the operation for an identical retry. ReceiptExpired instead displays the expired ID and blocks new Studio submissions until you review the state and acknowledge the warning. Acknowledging sends nothing. The next submission creates a new ID. The warning is session-local and cannot determine whether a replacement action is appropriate.

In Recovery lab, Ctrl+R (Command+R on macOS) starts an isolated exercise when enabled. The progress strip reflects observed fixture events. Election and resumed-write times are elapsed since killing the fixture leader. A pass requires the subprocess checks, agreement and all four recovered IDs. The lab continues across navigation.

In Workflows, the same shortcut starts a RecoveryWorkflow on the connected service. Its verification title uses the index returned by a completed quorum check. The native X11 test compares this with the previously confirmed Studio submission after running the separate lab.
