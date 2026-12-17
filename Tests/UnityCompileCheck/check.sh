#!/usr/bin/env bash
# Compiles the Unity-side C# (every assembly under Assets/, mirroring the asmdef split) outside Unity.
# Prints compile errors as path(line,col): error ID: message and exits non-zero on any error.
#   bash Tests/UnityCompileCheck/check.sh              full check
#   bash Tests/UnityCompileCheck/check.sh --warnings   also list every compiler warning
#   bash Tests/UnityCompileCheck/check.sh --sample-only  only the harness self-test
# Exit codes: 0 pass, 1 compile/API errors, 2 or 3 harness could not run (network, missing sources, bug).
# First run needs network (GitHub clones + NuGet restore, about 200 MB into Tests/.cache); later runs are offline.
set -uo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
export UCC_CACHE="${UCC_CACHE:-$HERE/../.cache}"
mkdir -p "$UCC_CACHE"
exec 9>"$UCC_CACHE/.lock"
flock 9   # other agents may run the check at the same time; the cache is shared

bash "$HERE/fetch.sh" || { echo "UnityCompileCheck: could not fetch the Unity package sources (see above)"; exit 2; }
if ! out="$(dotnet build "$HERE/Tool/Ucc.csproj" -c Release -v q --nologo 2>&1)"; then
  echo "$out"; echo "UnityCompileCheck: the harness tool itself failed to build"; exit 3
fi
dotnet "$HERE/Tool/bin/Release/net8.0/Ucc.dll" "$HERE" "$@"
