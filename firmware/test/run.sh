#!/bin/sh
# Builds the core's Unity tests with the PC's gcc and runs them. Needs only IDF_PATH, for Unity's sources.
set -eu
cd "$(dirname "$0")/.."
unity="${IDF_PATH:?export ESP-IDF or set IDF_PATH; firmware/README.md says how}/components/unity/unity/src"
mkdir -p build/host
gcc -std=c11 -Wall -Wextra -Werror -Icomponents/core/include -I"$unity" \
  components/core/core.c test/core_test.c "$unity/unity.c" -o build/host/core_test
# The tests read test/expected relative to the firmware folder.
build/host/core_test
