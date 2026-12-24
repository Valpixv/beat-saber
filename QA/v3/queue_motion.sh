#!/bin/bash
# PC build, then Motion mode measured with tracking on the graphics card and on the processor, then the essential tests.
cd /c/Users/valpi/bs
E=Builds/Default/BoothSaber_Default_20261223_PC/DemoCoSaber.exe; PIC="$(cygpath -w "$(realpath QA/v3/pose_test.png)")"
bash QA/v3/unity.sh m6_pc BoothSaber.EditorTools.BrandBuilder.BuildFromCommandLine -brand _Default -target pc -dev | tail -3
for t in gpu cpu; do
  bash QA/v3/playtest.sh $E QA/v3/play_motion_$t -poseimage "$PIC" -song BoothDemo -tracking $t >/dev/null 2>&1
  echo "== $t"; grep '"frames"' QA/v3/play_motion_$t/playtest_report.json; grep "^\[Motion\]\|Exception" QA/v3/play_motion_$t/player.log | cut -c1-110 | uniq | head -12
done
bash QA/v3/run_tests.sh final | tail -8
grep -o '<test-run [^>]*' QA/v3/final_results.xml | cut -c1-160; grep -A3 "<failure>" QA/v3/final_results.xml | cut -c1-300
