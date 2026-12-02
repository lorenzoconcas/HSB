#!/bin/bash
# Runs the test suite on Linux inside Docker (where QUIC/HTTP3 is available). A copy of the sources is used, so the
# bin/obj folders of the host are not touched.
#   ./Scripts/test-linux.sh [dotnet test arguments, e.g. --filter Http3]
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$(pwd)"
docker image inspect hsb-quic >/dev/null 2>&1 || docker build -t hsb-quic -f Scripts/Dockerfile.linux-quic Scripts
docker run --rm -v "$ROOT":/host:ro hsb-quic bash -c '
  rsync -a --exclude bin --exclude obj --exclude node_modules --exclude .git /host/ /src/ &&
  cd /src && dotnet test Tests/HSB.Tests "$@"' _ "$@"
