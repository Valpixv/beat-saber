#!/bin/bash
# Records the game frame by frame with the Unity that lab_start.sh keeps open.
# Usage: QA/v3/lab.sh <name> [game options, e.g. -from 5 -to 7 -view motion]   -> QA/v3/lab/<name>/0000.jpg ...
cd /c/Users/valpi/bs; N=$1; shift
rm -rf "QA/v3/lab/$N"; mkdir -p "QA/v3/lab/$N"; rm -f QA/v3/lab/done.txt
echo "-record C:/Users/valpi/bs/QA/v3/lab/$N $*" > QA/v3/lab/go.tmp; mv QA/v3/lab/go.tmp QA/v3/lab/go.txt
for i in $(seq 1 400); do [ -f QA/v3/lab/done.txt ] && break; sleep 0.5; done
cat QA/v3/lab/done.txt 2>/dev/null || echo "not finished"; echo; ls "QA/v3/lab/$N" | wc -l; cat "QA/v3/lab/$N/hits.txt" 2>/dev/null | head -${HITS:-12}
grep -n "error CS\|Shader error\|Exception" QA/v3/lab.log | tail -5
