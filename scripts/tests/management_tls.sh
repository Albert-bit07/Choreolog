#!/usr/bin/env bash
# Use ephemeral PKI only. Never pass deployment private keys to this test.
set -euo pipefail
umask 077
pki=$(mktemp -d)
trap 'rm -rf "$pki"' EXIT
for side in server clients; do
  openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj "/CN=test-$side" \
    -keyout "$pki/$side-ca.key" -out "$pki/$side-ca.pem" 2>/dev/null
done
issue() {
  local identity=$1 ca=$2 name=$3 usage=$4
  openssl req -new -newkey rsa:2048 -nodes -subj "/CN=$identity" \
    -keyout "$pki/$identity.key" -out "$pki/$identity.csr" 2>/dev/null
  printf 'basicConstraints=critical,CA:FALSE\nsubjectAltName=%s\nextendedKeyUsage=%s\n' "$name" "$usage" >"$pki/ext"
  openssl x509 -req -in "$pki/$identity.csr" -CA "$pki/$ca-ca.pem" -CAkey "$pki/$ca-ca.key" \
    -CAcreateserial -days 1 -extfile "$pki/ext" -out "$pki/$identity.pem" 2>/dev/null
}
issue server server IP:127.0.0.1 serverAuth
issue client clients DNS:writer.choreolog.test clientAuth
export CHOREO_MANAGEMENT_TLS_DIR="$pki" CHOREO_CLIENT_TLS_DIR="$pki"
if [[ ${3:-} == roles ]]; then
  for role in reader operator unknown; do
    issue "$role" clients "DNS:$role.choreolog.test" clientAuth
  done
  issue ambiguous clients DNS:reader.choreolog.test,DNS:operator.choreolog.test clientAuth
  python3 -m grpc_tools.protoc -Iproto/management --python_out="$pki" --grpc_python_out="$pki" \
    proto/management/choreoos_management.proto
  PYTHONPATH="$pki:${PYTHONPATH:-}" python3 scripts/tests/check_management_roles.py "$1" "$2"
else
  dotnet run --no-build -c Release --project dotnet-dashboard/tests/ChoreoOS.ClusterSmoke -- "$1" "$2" transition
fi
