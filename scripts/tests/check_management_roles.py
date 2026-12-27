"""Run with generated Python gRPC stubs and temporary fixtures from management_tls.sh."""
from contextlib import ExitStack, closing
from pathlib import Path
import os
import socket
import subprocess
import sys
import grpc
import choreoos_management_pb2 as api
import choreoos_management_pb2_grpc as services


def require_denied(fn, expected=grpc.StatusCode.PERMISSION_DENIED):
    try:
        fn()
    except grpc.RpcError as error:
        if error.code() != expected:
            raise
    else:
        raise AssertionError("unexpected access")


def check_expiry(client, create):
    first = None
    for i in range(256):
        action = "ADD_DANCER" if i == 0 else "MOVE_DANCER"
        request = api.SubmitCommandRequest(operation_id=f"step-{i}", canonical_command=(
            f"schema=1;type={action};cmd=step-{i};choreo=opening;tick={i+1};"
            f"dancer=solo;x={1000+i};y=1000"))
        if i == 0:
            first = request
        result = client.SubmitCommand(request, timeout=5)
        if not result.committed or result.duplicate or result.committed_index != i+2:
            raise AssertionError(result)
    try:
        client.SubmitCommand(create, timeout=5)
    except grpc.RpcError as exc:
        code = dict(exc.trailing_metadata() or ()).get("choreoos-error-code")
        if exc.code() != grpc.StatusCode.FAILED_PRECONDITION or code != "ReceiptExpired":
            raise
    else:
        raise AssertionError("expired create accepted")
    trace = "1234567890abcdef" * 2
    header = ("traceparent", f"00-{trace}-1234567890abcdef-01")
    retry, call = client.SubmitCommand.with_call(first, timeout=5, metadata=(header,))
    trailers = dict(call.trailing_metadata())
    if trailers.get("choreo-trace-id") != trace or int(trailers.get("choreo-correlation", 0)) <= 0:
        raise AssertionError(trailers)
    # Some gRPC versions collapse traceparent to a single value before dispatch.
    # A conflicting pair may be discarded or yield one of the two valid IDs.
    other = "f" * 32
    repeated = (header, ("traceparent", header[1].replace(trace, other)))
    duplicate, call = client.SubmitCommand.with_call(first, timeout=5, metadata=repeated)
    if not duplicate.duplicate or dict(call.trailing_metadata()).get("choreo-trace-id") not in (None, trace, other):
        raise AssertionError(call.trailing_metadata())
    invalid = [(("traceparent", header[1]+","+header[1]),), (("traceparent", "bad"),),
               (("traceparent", header[1].replace(trace, "0" * 32)),)]
    for metadata in invalid:
        duplicate, call = client.SubmitCommand.with_call(first, timeout=5, metadata=metadata)
        if not duplicate.duplicate or "choreo-trace-id" in dict(call.trailing_metadata()):
            raise AssertionError(call.trailing_metadata())
    metrics = client.GetMetrics(api.GetMetricsRequest(), timeout=5)
    bounds = list(metrics.submit_upper_us)
    counts = list(metrics.submit_cumulative)
    # Writer create, operator duplicate, 256 steps, expired create and five retries.
    if (not bounds or sorted(set(bounds)) != bounds or len(counts) != len(bounds)+1
            or sorted(counts) != counts or counts[-1] != 264 or metrics.submit_errors != 1
            or metrics.submit_duration_us == 0):
        raise AssertionError(metrics)
    print("PASS trace validation and gateway histogram", counts)
    if not retry.duplicate or retry.committed_index != 2 or retry.state_hash != result.state_hash:
        raise AssertionError(retry)
    print("PASS expired index 1 and original receipt at index 2")


def test(node, gateway, root, enabled):
    with ExitStack() as stack:
        sockets = [stack.enter_context(closing(socket.socket())) for _ in range(2)]
        for sock in sockets:
            sock.bind(("127.0.0.1", 0))
        ports = [str(s.getsockname()[1]) for s in sockets]
        data = root / str(enabled)
        config = root / "node.conf"
        config.write_text(f"id: n\nleader: n\ndata: {data}\nlisten: 127.0.0.1:{ports[0]}\n"
                          f"test_mode: {str(enabled).lower()}\n")
        for sock, args in zip(sockets, [[node, config], [gateway, *ports]]):
            sock.close()
            child = stack.enter_context(subprocess.Popen(args))
            stack.callback(child.kill)
        for name in ("reader", "client", "operator", "unknown", "ambiguous", None):
            def pem(file):
                return (root / file).read_bytes()
            credentials = grpc.ssl_channel_credentials(
                pem("server-ca.pem"), pem(name+".key") if name else None,
                pem(name+".pem") if name else None)
            channel = stack.enter_context(grpc.secure_channel("127.0.0.1:"+ports[1], credentials))
            client = services.ChoreoManagementStub(channel)

            def status():
                return client.GetNodeStatus(api.GetNodeStatusRequest(), timeout=3)
            if name is None:
                require_denied(status, grpc.StatusCode.UNAVAILABLE)
                continue
            grpc.channel_ready_future(channel).result(timeout=10)
            if name in ("unknown", "ambiguous"):
                require_denied(status)
                continue
            if status().node_id != "n":
                raise AssertionError("wrong node")
            request = api.SubmitCommandRequest(operation_id="create",
                canonical_command="schema=1;type=CREATE_CHOREOGRAPHY;cmd=create;choreo=opening;"
                                  "tick=0;width=20000;depth=12000;overlap=forbidden;travel=5000")
            if name == "reader":
                require_denied(lambda: client.SubmitCommand(request, timeout=4))
            else:
                result = client.SubmitCommand(request, timeout=4)
                if not result.committed or result.duplicate != (name == "operator"):
                    raise AssertionError(result)

            if name == "operator" and not enabled:
                check_expiry(client, request)

            def heal():
                return client.InjectTestFault(api.InjectTestFaultRequest(
                    fault=api.InjectTestFaultRequest.HEAL_PEERS), timeout=3)
            if enabled and name == "operator":
                if not heal().applied:
                    raise AssertionError("operator denied in test mode")
            else:
                require_denied(heal)
        print("PASS management role matrix, test_mode =", enabled)


if __name__ == "__main__":
    for mode in (False, True):
        test(*sys.argv[1:], Path(os.environ["CHOREO_MANAGEMENT_TLS_DIR"]), mode)
