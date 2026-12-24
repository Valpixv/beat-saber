#!/bin/bash
# Runs the EditMode tests headless. Usage: QA/v3/run_tests.sh [tag]
TAG=${1:-tests}
U="/c/Program Files/Unity/Hub/Editor/6000.6.12f1/Editor/Unity.exe"
OUT="C:/Users/valpi/bs/QA/v3"
"$U" -batchmode -nographics -projectPath "C:/Users/valpi/bs" -runTests -testPlatform EditMode \
  -testResults "$OUT/${TAG}_results.xml" -logFile "$OUT/${TAG}.log"
echo "exit=$?"
python - "$OUT/${TAG}_results.xml" <<'PY'
import sys, xml.etree.ElementTree as ET
try:
    r = ET.parse(sys.argv[1]).getroot()
    print("total", r.get("total"), "passed", r.get("passed"), "failed", r.get("failed"))
    for tc in r.iter("test-case"):
        if tc.get("result") != "Passed":
            m = tc.find(".//message")
            print("FAIL", tc.get("fullname"), (m.text or "")[:400] if m is not None else "")
except Exception as e:
    print("no results:", e)
PY
