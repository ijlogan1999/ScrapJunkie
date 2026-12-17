#!/usr/bin/env bash
# Static checks for things the C# compiler accepts but Unity or the project rules do not:
#   L1 sim purity (no UnityEngine / float / double / System.Random / other non-determinism under Assets/Scripts/Sim)
#   L2 every Assets/Resources/Data/*.json loads with the sim's own parser and GameData.Load
#   L3 every Resources.Load / Shader.Find path in Game and Editor code resolves to a real asset
#   L4 ShaderLab structure: balanced braces, pass LightMode tags, pragmas, #include paths
#   L5 ProjectVersion, manifest, asmdef sanity
# Exits non-zero on any error. Needs only NuGet (no Unity sources), but verifies shader package includes
# and URP shader names when Tests/.cache/src exists (created by check.sh / fetch.sh).
set -uo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
export UCC_CACHE="${UCC_CACHE:-$HERE/../.cache}"
mkdir -p "$UCC_CACHE"
exec 9>"$UCC_CACHE/.lock"
flock 9
if ! out="$(dotnet build "$HERE/Tool/Ucc.csproj" -c Release -v q --nologo 2>&1)"; then
  echo "$out"; echo "Unity lint: the harness tool itself failed to build"; exit 3
fi
dotnet "$HERE/Tool/bin/Release/net8.0/Ucc.dll" "$HERE" --lint "$@"
