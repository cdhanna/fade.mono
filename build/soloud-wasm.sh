#!/usr/bin/env bash
#
# SoLoud for the browser: builds Fade.MonoGame.Web2/native/soloud.a, which the Web2 build links into the page
# (a NativeFileReference in Fade.MonoGame.Web2.csproj), so the sounds play through SoLoud there as they do in a
# desktop Debug build, filters and all. SoLoudSharp ships SoLoud for the desktop and Android, not for WebAssembly.
#
#     ./build/soloud-wasm.sh          build it if it is not there (build/web2.sh runs this)
#     ./build/soloud-wasm.sh --force  build it again
#
# It compiles SoLoud at SOLOUD_COMMIT with the Emscripten that .NET's wasm-tools workload installs (the one
# that links the page, so the two agree), with miniaudio as its backend: miniaudio plays through Web Audio
# without threads, which the page does not have. The archive is named soloud.a, not libsoloud.a: .NET finds a
# DllImport's library by the archive's file name, and SoLoudNative imports "soloud".
set -euo pipefail
cd "$(dirname "$0")/.."

SOLOUD_REPO=https://github.com/jarikomppa/soloud.git
SOLOUD_COMMIT=e82fd32c1f62183922f08c14c814a02b58db1873   # master, 2024-08-13
OUT=Fade.MonoGame.Web2/native/soloud.a
WORK=obj/soloud-wasm

if [ -f "$OUT" ] && [ "${1:-}" != "--force" ]; then exit 0; fi

# the Emscripten of the wasm-tools workload of the SDK that `dotnet` runs here (global.json picks it, when there is
# one): the one that links the page. several can be installed side by side, one for each SDK, and they do not mix.
# its version is in that SDK's workload manifest; without the manifest, the newest one installed.
SDK_VERSION=$(dotnet --version)
# (each lookup ends in `|| true`: under pipefail, a folder that is not there would end the script without a word)
SDK_DIR=$(dotnet --list-sdks | grep -F "$SDK_VERSION [" | tail -1 | sed -E 's/.*\[(.*)\]/\1/' || true)
[ -n "$SDK_DIR" ] || SDK_DIR=$(dotnet --list-sdks | tail -1 | sed -E 's/.*\[(.*)\]/\1/')
DOTNET_DIR="$(dirname "$SDK_DIR")"
PACKS="$DOTNET_DIR/packs"
arch=$(uname -m); [ "$arch" = arm64 ] || arch=x64
case "$(uname -s)" in Darwin) os=osx;; *) os=linux;; esac
BAND=$(echo "$SDK_VERSION" | sed -E 's/^([0-9]+\.[0-9]+\.[0-9])[0-9]{2}.*/\100/')
ver=""
for m in "$DOTNET_DIR/sdk-manifests/$BAND" "$HOME/.dotnet/sdk-manifests/$BAND"; do
    f=$(ls "$m"/microsoft.net.workload.emscripten.current/*/WorkloadManifest.json 2>/dev/null | sort -V | tail -1 || true)
    [ -n "$f" ] || continue
    ver=$(grep -oE 'Microsoft\.NET\.Runtime\.Emscripten\.[0-9.]+\.Sdk' "$f" | head -1 | sed -E 's/Microsoft\.NET\.Runtime\.Emscripten\.([0-9.]+)\.Sdk/\1/' || true)
    if [ -n "$ver" ]; then echo "SDK $SDK_VERSION: Emscripten $ver, from $f"; break; fi
done
if [ -n "$ver" ]; then
    SDK=$(ls -d "$PACKS"/Microsoft.NET.Runtime.Emscripten.$ver.Sdk.$os-$arch/*/tools 2>/dev/null | tail -1 || true)
else
    echo "SDK $SDK_VERSION: no Emscripten manifest in $DOTNET_DIR/sdk-manifests/$BAND or ~/.dotnet; taking the newest Emscripten in $PACKS"
    SDK=$(ls -d "$PACKS"/Microsoft.NET.Runtime.Emscripten.*.Sdk.$os-$arch/*/tools 2>/dev/null | sort -V | tail -1 || true)
    [ -n "$SDK" ] && ver=$(basename "$(dirname "$(dirname "$SDK")")" | sed -E 's/Microsoft\.NET\.Runtime\.Emscripten\.([0-9.]+)\.Sdk.*/\1/')
fi
if [ -z "$SDK" ]; then
    echo "No Emscripten ${ver:-at all} in $PACKS for SDK $SDK_VERSION: dotnet workload install wasm-tools" >&2
    ls -d "$PACKS"/Microsoft.NET.Runtime.Emscripten.* >&2 2>/dev/null || true
    exit 1
fi
pack() { ls -d "$PACKS"/Microsoft.NET.Runtime.Emscripten.$ver.$1.$os-$arch/*/tools | tail -1; }
export DOTNET_EMSCRIPTEN_LLVM_ROOT="$SDK/bin"
export DOTNET_EMSCRIPTEN_BINARYEN_ROOT="$SDK"
export DOTNET_EMSCRIPTEN_NODE_JS="$(pack Node)/bin/node"
export EM_CACHE="$(pack Cache)/emscripten/cache"
export EMSDK_PYTHON="$(pack Python)/bin/python3"
export PYTHONUTF8=1
export PATH="$SDK/bin:$SDK/emscripten:$PATH"
echo "Building SoLoud ${SOLOUD_COMMIT:0:8} with Emscripten $ver"

mkdir -p "$WORK"
if [ ! -d "$WORK/soloud/.git" ]; then
    git clone --quiet "$SOLOUD_REPO" "$WORK/soloud"
fi
git -C "$WORK/soloud" -c advice.detachedHead=false checkout --quiet "$SOLOUD_COMMIT" 2>/dev/null || {
    git -C "$WORK/soloud" fetch --quiet origin
    git -C "$WORK/soloud" -c advice.detachedHead=false checkout --quiet "$SOLOUD_COMMIT"
}
# miniaudio's JavaScript makes its global by assigning to an undeclared name, which .NET's runtime, a strict-mode
# module, refuses ("miniaudio is not defined"): it is made on window instead.
MA="$WORK/soloud/src/backend/miniaudio/miniaudio.h"
git -C "$WORK/soloud" checkout --quiet -- src/backend/miniaudio/miniaudio.h
sed -i.orig 's/^\( *\)miniaudio = {};/\1window.miniaudio = {};/' "$MA" && rm -f "$MA.orig"
grep -q 'window.miniaudio = {};' "$MA" || { echo "could not patch $MA" >&2; exit 1; }

# and SoLoud's backend leaves miniaudio to pick its buffer, which in a browser is 2048 frames, ~90 ms before a sound
# is heard (a ScriptProcessorNode holds two): in the browser it takes the one SoLoud is given (SoLoudAudio.Configure).
MB="$WORK/soloud/src/backend/miniaudio/soloud_miniaudio.cpp"
git -C "$WORK/soloud" checkout --quiet -- src/backend/miniaudio/soloud_miniaudio.cpp
sed -i.orig 's#^\( *\)//config.periodSizeInFrames = aBuffer;.*#&\
\1\#ifdef __EMSCRIPTEN__\
\1config.periodSizeInFrames = aBuffer;\
\1\#endif#' "$MB" && rm -f "$MB.orig"
grep -q '^ *config.periodSizeInFrames = aBuffer;' "$MB" || { echo "could not patch $MB" >&2; exit 1; }

SRC="$WORK/soloud/src"
OBJ="$WORK/obj"
rm -rf "$OBJ"; mkdir -p "$OBJ"

# everything soloud_c.cpp (the C API) refers to, so the page links; but openmpt, which needs libopenmpt.
# MA_NO_*: miniaudio only plays here, SoLoud decodes.
FLAGS=(-O2 -DWITH_MINIAUDIO -DMA_NO_DECODING -DMA_NO_ENCODING -DMA_NO_GENERATION -I"$WORK/soloud/include" -w)
while read -r f; do
    o="$OBJ/$(echo "${f#$SRC/}" | tr / _).o"
    case "$f" in
        *.c) emcc -c "${FLAGS[@]}" "$f" -o "$o" ;;
        *)   em++ -c -std=c++11 "${FLAGS[@]}" "$f" -o "$o" ;;
    esac
done < <(ls "$SRC"/core/*.cpp "$SRC"/filter/*.cpp "$SRC"/c_api/soloud_c.cpp "$SRC"/backend/miniaudio/*.cpp
         find "$SRC"/audiosource \( -name '*.cpp' -o -name '*.c' \) | grep -v openmpt/soloud_openmpt_dll)

mkdir -p "$(dirname "$OUT")"
rm -f "$OUT"
emar rcs "$OUT" "$OBJ"/*.o
echo "Built $OUT ($(ls "$OBJ" | wc -l | tr -d ' ') files)"
