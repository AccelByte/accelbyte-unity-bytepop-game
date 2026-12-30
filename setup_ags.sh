#!/usr/bin/env bash
# Sets up your AGS namespace for Byte Pop. See "Set Up AGS" in README.md.
setup="$(cd "$(dirname "$0")" && pwd)/Tools/ags_setup/setup_ags.py"
for python in python3 python; do
  if "$python" -c 'import sys; sys.exit(sys.version_info < (3, 9))' >/dev/null 2>&1; then
    exec "$python" "$setup" "$@"
  fi
done
echo "Python 3.9 or newer is not installed. Get it from https://www.python.org/downloads/ and run this again." >&2
exit 1
