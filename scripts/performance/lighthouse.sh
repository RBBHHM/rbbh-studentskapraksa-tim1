#!/usr/bin/env bash
set -euo pipefail

device="${1:?Specify mobile or desktop}"
output="${2:-artifacts/lighthouse}"
origin="${LIGHTHOUSE_ORIGIN:-http://127.0.0.1:5273}"
preset=()
case "$device" in
    desktop) preset+=(--preset=desktop) ;;
    mobile) ;;
    *) exit 2 ;;
esac
mkdir -p "$output"
routes=(dashboard:/app guide:/app/guide legal:/app/legal-persons individuals:/app/physical-persons audit:/app/admin/audit users:/app/admin/users release-notes:/app/release-notes)
if [[ -n "${LIGHTHOUSE_ROUTE:-}" ]]; then
    [[ "$LIGHTHOUSE_ROUTE" =~ ^/app(/[a-z0-9-]+)*$ ]]
    routes+=("requested:$LIGHTHOUSE_ROUTE")
fi
if [[ -n "${LIGHTHOUSE_BIN:-}" ]]; then
    lighthouse=("$LIGHTHOUSE_BIN")
else
    lighthouse=(npx --yes lighthouse@13.6.0)
fi

for route in "${routes[@]}"; do
    name="${route%%:*}"
    path="${route#*:}"
    "${lighthouse[@]}" "${origin}${path}" "${preset[@]}" --quiet \
        --only-categories=performance,accessibility,best-practices \
        --chrome-flags="--headless --no-sandbox --disable-dev-shm-usage" \
        --output=json --output=html --output-path="$output/$name-$device"
done
python3 "$(dirname "$0")/summarize.py" "$device" "$output" "$origin" "${routes[@]}"
