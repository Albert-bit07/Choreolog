# Measuring submissions

GetMetrics reports a gateway-local cumulative histogram for SubmitCommand. The clock starts after access checks and stops when the gateway handler has a result, before writing trailers or logging. It includes parsing and the TCP round trip when attempted. It excludes client discovery, client retries between attempts and delivery of the gRPC response.

* Match each submit_upper_us value to the same position in submit_cumulative. Each count includes that bound. The final extra count covers all attempts including overflows. Empty fields mean an older gateway.
* submit_duration_us sums elapsed microseconds and submit_errors counts non-OK handler results. Successful duplicates count as attempts. Authorization failures are excluded.
* Difference two samples from the **same process** for an interval. Reset on restart or leader change. For the p95 upper bound take the first bucket covering at least 95% of the interval count. If only the last bucket qualifies there is no finite upper bound. The Performance screen keeps its independent successful UI round trips separate.

The .NET client starts a W3C activity around one logical submission, including retries. With CHOREO_TRACE=1 on a gateway, submit attempts with a valid version 00 traceparent emit a JSON line on stderr. Match trace_id across attempts and use node_port and the gateway-local correlation to identify the TCP request and checked reply. Trailers return choreo-trace-id and choreo-correlation. No command bodies or client identities are included. Correlation numbers reset at startup.

The gateway ignores malformed contexts. gRPC can normalize duplicate headers before application validation. Treat trace context as untrusted diagnostic data, never authorization, identity or deduplication. The trace ID stops at the gateway. The runtime carries only the existing numeric correlation. Peer replication spans, durable workflow context and collector export remain open.
