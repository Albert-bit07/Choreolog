"""Check the public read boundary on the live minority and majority before healing."""
import asyncio
from contextlib import ExitStack
from pathlib import Path
import socket
import subprocess
import sys

import grpc
import choreoos_management_pb2 as api
import choreoos_management_pb2_grpc as services

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from demo.elections import exercise


def probe(minority, majority, index, digest):
    with ExitStack() as stack:
        def gateway(node):
            with socket.socket() as reservation:
                reservation.bind(("127.0.0.1", 0))
                port = reservation.getsockname()[1]
            proc = stack.enter_context(subprocess.Popen(
                [binary / "choreoos-management", str(node), str(port)]))
            stack.callback(proc.kill)
            return port

        def connect(port):
            channel = stack.enter_context(grpc.insecure_channel(f"127.0.0.1:{port}"))
            grpc.channel_ready_future(channel).result(timeout=8)
            return services.ChoreoManagementStub(channel)

        ports = gateway(minority), gateway(majority)
        old, new = map(connect, ports)

        def stale():
            local = old.GetState(api.GetStateRequest(), timeout=5)
            if local.applied_index >= index or local.state_hash == digest:
                raise AssertionError("former leader is not behind")

        stale()
        state = api.GetStateRequest(consistency=api.LINEARIZABLE)
        page = api.ListEventsRequest(consistency=api.LINEARIZABLE, after_index=index-1, page_size=1)
        for method, request in ((old.GetState, state), (old.ListEvents, page)):
            try:
                method(request, timeout=6)
            except grpc.RpcError as exc:
                if exc.code() not in (grpc.StatusCode.UNAVAILABLE, grpc.StatusCode.FAILED_PRECONDITION):
                    raise
                code = dict(exc.trailing_metadata() or ()).get("choreoos-error-code")
                if code not in ("NotLeader", "Unavailable"):
                    raise AssertionError("transport failure without a barrier refusal") from exc
                print("Minority refused", exc.code(), exc.trailing_metadata(), flush=True)
            else:
                raise AssertionError("isolated leader served a strong read")
        stale()
        current = new.GetState(state, timeout=6)
        events = new.ListEvents(page, timeout=6)
        for result in (current, events):
            if result.served_consistency != api.LINEARIZABLE or result.applied_index < index:
                raise AssertionError(result)
        if current.state_hash != digest or [e.index for e in events.events] != [index]:
            raise AssertionError((current, events))


if __name__ == "__main__":
    binary = Path(sys.argv[1]).resolve()
    asyncio.run(exercise(binary, "transition", probe=probe))
