#!/usr/bin/env bash
#
# Fish Fish Pop in the browser: the Web2 build (Fade.MonoGame.Web2, MonoGame's own WebGL2
# platform). It has to be built with -p:FadeMonoGamePlatform=Web2, which reaches every project it
# references; this passes it.
#
#     ./build/web2.sh build      [dotnet build options]   build it (Debug unless -c is given)
#     ./build/web2.sh run        [dotnet run options]     build it and serve it; open the address it prints
#     ./build/web2.sh publish    [dotnet publish options] a Release site in publish/web2/wwwroot
#
# Needs the .NET 10 SDK and its wasm-tools workload (dotnet workload install wasm-tools), and the
# bucket assets (build/fetch-assets.sh). The page has to be served over http; opening the
# index.html as a file does not work.
set -euo pipefail
cd "$(dirname "$0")/.."

PROJECT=Fade.MonoGame.Web2/Fade.MonoGame.Web2.csproj
PLATFORM=-p:FadeMonoGamePlatform=Web2

# SoLoud for the page, the first time (build/soloud-wasm.sh)
./build/soloud-wasm.sh

what="${1:-}"
[ $# -gt 0 ] && shift
case "$what" in
    build)   dotnet build "$PROJECT" "$PLATFORM" "$@" ;;
    run)     dotnet run --project "$PROJECT" "$PLATFORM" "$@" ;;
    # from an empty folder: publish adds to what is there, and the whole folder is what gets uploaded
    publish) rm -rf publish/web2
             dotnet publish "$PROJECT" "$PLATFORM" -c Release -o publish/web2 "$@"
             echo "The site is in publish/web2/wwwroot." ;;
    *) echo "usage: build/web2.sh build|run|publish [dotnet options]"; exit 2 ;;
esac
