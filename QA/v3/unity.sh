#!/bin/bash
# Runs one editor method headless. Usage: QA/v3/unity.sh <log tag> <Class.Method> [extra args]
TAG=$1; M=$2; shift 2
"/c/Program Files/Unity/Hub/Editor/6000.6.12f1/Editor/Unity.exe" -batchmode -quit -projectPath "C:/Users/valpi/bs" -executeMethod "$M" -logFile "C:/Users/valpi/bs/QA/v3/$TAG.log" "$@"
echo "exit=$?"; grep -n "error CS\|Shader error\|^\[AutoMapper\]\|^\[BrandBuilder\]\|Exception:" "C:/Users/valpi/bs/QA/v3/$TAG.log" | head -20
