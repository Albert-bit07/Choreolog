"""Kill and rejoin a follower, then kill and restart the fixed leader."""
from pathlib import Path
import sys

from cluster_tcp import run

if __name__ == "__main__":
    result = run(Path(sys.argv[1]).resolve(), 16, gap=True, recovery=True)
    print(f"PASS. Follower restart through convergence took {result['recovery_ms']:.1f} ms")
