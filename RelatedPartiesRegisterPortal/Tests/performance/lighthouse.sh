#!/usr/bin/env bash
set -euo pipefail

device="${1:?Specify mobile or desktop}"
output="${2:-artifacts/lighthouse}"
origin="${LIGHTHOUSE_ORIGIN:-http://127.0.0.1:5273}"
dataset="${LIGHTHOUSE_DATASET:-default}"
[[ "$dataset" == default || "$dataset" == populated ]]
# Populated runs use the fixture control API on a local test host.
if [[ "$dataset" == populated ]]; then
    [[ "$origin" =~ ^http://127\.0\.0\.1:[0-9]+$ ]]
fi
preset=()
case "$device" in
    desktop) preset+=(--preset=desktop) ;;
    mobile) ;;
    *) exit 2 ;;
esac
mkdir -p "$output"
catalog="$(dirname "$0")/routes.json"
mapfile -t routes < <(python3 - "$catalog" <<'PYTHON'
import json
import sys
from pathlib import Path

for name, route in json.loads(Path(sys.argv[1]).read_text()).items():
    fixtures = route.get("fixtures", [])
    print(f"{name}:{route['path']}:{','.join(fixtures)}")
PYTHON
)
test "${#routes[@]}" -gt 0
if [[ -n "${LIGHTHOUSE_ROUTE:-}" ]]; then
    [[ "$LIGHTHOUSE_ROUTE" =~ ^/app(/[a-z0-9-]+)*$ ]]
    routes+=("requested:$LIGHTHOUSE_ROUTE:")
fi
if [[ -n "${LIGHTHOUSE_BIN:-}" ]]; then
    lighthouse=("$LIGHTHOUSE_BIN")
else
    lighthouse=(npx --yes lighthouse@13.6.0)
fi

measurements=()
for route in "${routes[@]}"; do
    IFS=: read -r name path fixture <<< "$route"
    measurements+=("$name:$path")
    rm -f "$output/$name-$device.report.json" "$output/$name-$device.report.html"
    if [[ "$dataset" == populated ]]; then
        curl --fail --silent --show-error -X POST -H "X-Fixture-Control: true" "$origin/__fixtures/reset" || continue
        IFS=, read -ra actions <<< "$fixture"
        for action in "${actions[@]}"; do
            curl --fail --silent --show-error -X POST -H "X-Fixture-Control: true" "$origin/__fixtures/$action" || continue 2
        done
    fi
    "${lighthouse[@]}" "${origin}${path}" "${preset[@]}" --quiet \
        --only-categories=performance,accessibility,best-practices \
        --chrome-flags="--headless --no-sandbox --disable-dev-shm-usage" \
        --output=json --output=html --output-path="$output/$name-$device" || true
done
python3 "$(dirname "$0")/summarize.py" "$device" "$output" "$origin" "${measurements[@]}"
