"""Run balanced three-node TCP trials on two Release builds (POSIX)."""
import argparse
import json
from pathlib import Path
import resource

from cluster_tcp import run


def compare(before, after, count):
    variants = [("legacy", "before", before), ("transition", "before", before),
                ("transition", "after", after)]
    reference = None
    for i in range(6):
        order = variants[i % 3:] + variants[:i % 3]
        if i >= 3:
            order.reverse()
        for engine, label, binary in order:
            start = resource.getrusage(resource.RUSAGE_CHILDREN)
            row = run(binary, count, False, engine=engine)
            end = resource.getrusage(resource.RUSAGE_CHILDREN)
            row.update(build=label, trial=i+1,
                       user_s=end.ru_utime-start.ru_utime, system_s=end.ru_stime-start.ru_stime,
                       voluntary_switches=end.ru_nvcsw-start.ru_nvcsw,
                       involuntary_switches=end.ru_nivcsw-start.ru_nivcsw)
            key = (row["initial_commit"], row["index"], row["hash"], row["leader"])
            if reference is None:
                reference = key
            if key != reference:
                raise RuntimeError((reference, key))
            print(json.dumps(row), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("before", type=Path)
    parser.add_argument("after", type=Path)
    parser.add_argument("--count", type=int, default=200)
    args = parser.parse_args()
    if not 2 <= args.count <= 10000:
        parser.error("use 2..10000 writes")
    compare(args.before.resolve(), args.after.resolve(), args.count)
