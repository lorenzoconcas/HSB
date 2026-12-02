#!/bin/bash
# Reproducible HSB benchmark: builds Experiments/StressTest in Release, starts it, runs a fixed k6 load
# and stores the result together with the exact environment (commit, OS, CPU, .NET) in
# Documentation/benchmarks/. Requires: dotnet, k6, curl.
#
#   ./Scripts/benchmark.sh [endpoint] [vus] [duration]
#   ./Scripts/benchmark.sh /health 64 15s
set -euo pipefail

ENDPOINT="${1:-/health}"
VUS="${2:-64}"
DURATION="${3:-15s}"
PORT="${HSB_BENCH_PORT:-18080}"

cd "$(dirname "$0")/.."
ROOT="$(pwd)"
OUT="$ROOT/Documentation/benchmarks"
mkdir -p "$OUT"

for tool in dotnet k6 curl; do
  command -v "$tool" >/dev/null || { echo "missing required tool: $tool" >&2; exit 1; }
done

STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
NAME="${STAMP}_$(echo "$ENDPOINT" | tr '/' '_')"
echo "Building StressTest (Release)..."
dotnet build "$ROOT/Experiments/StressTest/StressTest.csproj" -c Release -v q >/dev/null

if curl -s -o /dev/null "http://127.0.0.1:$PORT/health"; then
  echo "port $PORT is already in use; stop the other server first" >&2
  exit 1
fi

# exec: the background PID is the server itself, so the trap below really stops it
( cd "$ROOT/Experiments/StressTest" && HSB_BENCH_PORT="$PORT" exec dotnet bin/Release/net10.0/StressTest.dll >/dev/null 2>&1 ) &
SERVER_PID=$!
trap 'kill $SERVER_PID 2>/dev/null || true' EXIT

for _ in $(seq 1 50); do
  curl -s -o /dev/null "http://127.0.0.1:$PORT/health" && break
  sleep 0.2
done

OS_NAME="$(uname -srm)"
if [ "$(uname)" = "Darwin" ]; then
  CPU="$(sysctl -n machdep.cpu.brand_string)"; CORES="$(sysctl -n hw.ncpu)"
else
  CPU="$(grep -m1 'model name' /proc/cpuinfo | cut -d: -f2 | xargs)"; CORES="$(nproc)"
fi

cat > "$OUT/$NAME.env.json" <<JSON
{
  "date_utc": "$STAMP",
  "git_commit": "$(git rev-parse --short HEAD)",
  "git_dirty": $(git diff --quiet && echo false || echo true),
  "os": "$OS_NAME",
  "cpu": "$CPU",
  "cores": $CORES,
  "dotnet": "$(dotnet --version)",
  "k6": "$(k6 version | head -1)",
  "endpoint": "$ENDPOINT",
  "vus": $VUS,
  "duration": "$DURATION"
}
JSON

cat > "$OUT/.target.js" <<JS
import http from 'k6/http'
import { check } from 'k6'
export default function () {
  const res = http.get('http://127.0.0.1:$PORT$ENDPOINT')
  check(res, { 'status is 200': (r) => r.status === 200 })
}
JS
echo "Warm-up..."
k6 run --quiet --vus 8 --duration 3s "$OUT/.target.js" >/dev/null 2>&1 || true

echo "Running k6: $ENDPOINT, $VUS VUs, $DURATION"
k6 run --quiet --vus "$VUS" --duration "$DURATION" --summary-export "$OUT/$NAME.summary.json" "$OUT/.target.js"
rm -f "$OUT/.target.js"

echo "Done: $OUT/$NAME.{env,summary}.json"
