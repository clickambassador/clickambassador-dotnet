#!/usr/bin/env bash
# Fetches the live OpenAPI document into openapi/openapi.json (pretty-printed, so diffs are readable) and regenerates.
set -euo pipefail
cd "$(dirname "$0")/.."
base="${CLICKAMBASSADOR_BASE_URL:-https://clickambassador.com}"
curl --fail --silent --show-error --location --retry 3 "$base/api/v1/openapi.json" -o openapi/openapi.json.tmp
python3 -c "import json,sys; d=json.load(open(sys.argv[1])); assert d['paths'], 'no paths'; open(sys.argv[2],'w').write(json.dumps(d,indent=2,ensure_ascii=False)+'\n')" openapi/openapi.json.tmp openapi/openapi.json
rm openapi/openapi.json.tmp
python3 scripts/generate.py
