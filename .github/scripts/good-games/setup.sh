# Sourced: installs the .NET SDK from global.json and, with "godot", the pinned Godot .NET editor and iOS template (Mac only).
download() { # url file sha512
  curl -sSfL --retry 3 -o "$2" "$1"
  echo "$3  $2" | if command -v sha512sum > /dev/null; then sha512sum -c -; else shasum -a 512 -c -; fi
}
tools="$RUNNER_TEMP/good-gulp-tools"; mkdir -p "$tools"
arch=$(uname -m)

if ! dotnet --version > /dev/null 2>&1; then # global.json asks for an exact version
  sdk=11.0.101
  grep -q "\"$sdk\"" global.json || { echo "::error::Update the SDK checksums in setup.sh with global.json."; exit 1; }
  case "$(uname -s)-$arch" in
    Linux-x86_64) rid=linux-x64 hash=295c0ef8402bc44557afca3ec502aae5cff0fd3b0311e3aa617b15b04d5346bec039012c109fc27f116ab4db2b96f3af0846d72b38dfc5fd7d1aa2c0fc2d6c06 ;;
    Darwin-arm64) rid=osx-arm64 hash=17157f56307df0688f6c9fc0d1ef7904288b7c61b61a05c7cd046056aa22ba6421ab4b2f8dd9ad5baba7a4292e80f4a92e0f028c6c57b62d6853d285b5fdfbd1 ;;
    *) echo "::error::No pinned .NET SDK for this runner."; exit 1 ;;
  esac
  download "https://builds.dotnet.microsoft.com/dotnet/Sdk/$sdk/dotnet-sdk-$sdk-$rid.tar.gz" "$tools/dotnet.tar.gz" $hash
  mkdir -p "$tools/dotnet"; tar -xzf "$tools/dotnet.tar.gz" -C "$tools/dotnet"; rm "$tools/dotnet.tar.gz"
  export DOTNET_ROOT="$tools/dotnet" PATH="$tools/dotnet:$PATH"
fi
echo ".NET $(dotnet --version)"

if [ "${1:-}" = godot ]; then
  [ "$arch" = arm64 ] || { echo "::error::Needs an Apple Silicon Mac."; exit 1; }
  base=https://github.com/godotengine/godot/releases/download/4.8-stable
  # From SHA512-SUMS.txt of the official release.
  download "$base/Godot_v4.8-stable_mono_macos.arm64.zip" "$tools/editor.zip" bc0f45b37ae5ba971d2d679f6094801ed7dce044e8fe83d09079fc2d4ab5b0263a22b642e5a55c57ba5922b18028d0e52f60c13b9355bbcd8de11cf65961ef11
  download "$base/Godot_v4.8-stable_mono_export_templates.tpz" "$tools/templates.tpz" 50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c
  ditto -x -k "$tools/editor.zip" "$tools/godot"
  templates="$HOME/Library/Application Support/Godot/export_templates/4.8.stable.mono"
  mkdir -p "$templates"
  unzip -q -o -j "$tools/templates.tpz" templates/ios.zip templates/version.txt templates/icudt_godot.dat -d "$templates"
  rm "$tools/editor.zip" "$tools/templates.tpz"
  GODOT=$(find "$tools/godot" -path '*/Contents/MacOS/*' -type f -perm +111 | head -1)
  export GODOT
  "$GODOT" --version
  xcodebuild -version
fi
