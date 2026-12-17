#!/usr/bin/env bash
# Fetches the Unity source repos the compile check reads, into the git-ignored Tests/.cache/src.
# Read-only, shallow, sparse clones of public GitHub repos; nothing here is ever committed.
#   InputSystem      tag 1.14.2            real package source, compiled into Unity.InputSystem.dll
#   uGUI             branch 6000.3         real package source, compiled into UnityEngine.UI.dll
#   Graphics         branch 6000.3/staging URP 17.3 + Core RP source: stubs are verified against it
#   UnityCsReference tag 6000.3.9f1        engine C# source: engine patches are verified against it
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CACHE="${UCC_CACHE:-$HERE/../.cache}"
SRC="$CACHE/src"
mkdir -p "$SRC"

fetch() { # name url ref sparse-paths...
  local name="$1" url="$2" ref="$3"; shift 3
  local dir="$SRC/$name"
  if [ -f "$dir/.ucc-ok" ] && [ "$(cat "$dir/.ucc-ok")" = "$ref" ]; then return 0; fi
  echo "[fetch] $name @ $ref"
  rm -rf "$dir"
  local n
  for n in 1 2 3; do
    local sparse=(); [ "$#" -gt 0 ] && sparse=(--filter=blob:none --sparse)
    if git -c advice.detachedHead=false clone --quiet --depth 1 "${sparse[@]}" --branch "$ref" "$url" "$dir"; then break; fi
    rm -rf "$dir"; [ "$n" = 3 ] && { echo "[fetch] FAILED to clone $url" >&2; return 1; }; sleep 3
  done
  if [ "$#" -gt 0 ]; then git -C "$dir" sparse-checkout set --no-cone "$@" >/dev/null; fi
  git -C "$dir" rev-parse HEAD > "$dir/.ucc-commit"
  echo "$ref" > "$dir/.ucc-ok"
}

fetch InputSystem https://github.com/Unity-Technologies/InputSystem 1.14.2 \
  '/Packages/com.unity.inputsystem/'
fetch uGUI https://github.com/Unity-Technologies/uGUI 6000.3
fetch Graphics https://github.com/Unity-Technologies/Graphics 6000.3/staging \
  '/Packages/com.unity.render-pipelines.core/**/*.cs' '/Packages/com.unity.render-pipelines.core/**/*.asmdef' '/Packages/com.unity.render-pipelines.core/package.json' \
  '/Packages/com.unity.render-pipelines.universal/**/*.cs' '/Packages/com.unity.render-pipelines.universal/**/*.asmdef' '/Packages/com.unity.render-pipelines.universal/package.json' \
  '/Packages/com.unity.render-pipelines.universal/Shaders/' '/Packages/com.unity.render-pipelines.universal/ShaderLibrary/' \
  '/Packages/com.unity.render-pipelines.core/ShaderLibrary/'
fetch UnityCsReference https://github.com/Unity-Technologies/UnityCsReference 6000.3.9f1
echo "[fetch] sources ready in $SRC"
