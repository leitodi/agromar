#!/usr/bin/env bash
set -euo pipefail
version=$(curl --fail --silent --show-error --max-time 20 \
    -H 'Accept: application/vnd.github+json' \
    'https://api.github.com/repos/leitodi/agromar/actions/workflows/publicar.yml/runs?branch=testing&status=success&per_page=1' \
    | python3 -c '
import json, re, sys
runs = json.load(sys.stdin).get("workflow_runs", [])
for run in runs:
    if (run.get("conclusion") == "success" and run.get("head_branch") == "testing"
        and run.get("event") in ("push", "workflow_dispatch")
        and (run.get("head_repository") or {}).get("full_name") == "leitodi/agromar"
        and re.fullmatch(r"[a-f0-9]{40}", run.get("head_sha", ""))):
        print(run["head_sha"])
        break
')
if [[ -z "$version" ]]; then
    echo "Todavía no hay un commit de testing verificado."
    exit 0
fi
exec /opt/agromar/bin/desplegar.sh "$version"
