#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

find_dotnet() {
    if command -v dotnet >/dev/null 2>&1; then
        command -v dotnet
        return 0
    fi
    if [ -x "${HOME}/.dotnet/dotnet" ]; then
        printf '%s\n' "${HOME}/.dotnet/dotnet"
        return 0
    fi
    echo "Error: dotnet SDK 8.0 not found in PATH or \$HOME/.dotnet/dotnet" >&2
    exit 1
}

read_props_version() {
    local ver
    ver="$(sed -n 's:.*<Version>\([^<]*\)</Version>.*:\1:p' "${ROOT_DIR}/Directory.Build.props" | head -n 1)"
    ver="${ver:-1.0.0}"
    if [[ "${ver}" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
        printf '%s.0\n' "${ver}"
    else
        printf '%s\n' "${ver}"
    fi
}

ARCH="x64"
VERSION="$(read_props_version)"
IDENTITY_NAME="Weaponmasterjax.RapooLegacyConfig"
PUBLISHER="CN=Weaponmasterjax"
DISPLAY_NAME="Rapoo Legacy Configurator"
PUBLISHER_DISPLAY_NAME="Weaponmasterjax"
OUTPUT_DIR="${ROOT_DIR}/dist"
SELF_CONTAINED="true"
SKIP_TESTS="false"

while [ $# -gt 0 ]; do
    case "$1" in
        --arch)
            ARCH="${2:?Missing argument for --arch}"
            shift 2
            ;;
        --version)
            VERSION="${2:?Missing argument for --version}"
            shift 2
            ;;
        --identity-name)
            IDENTITY_NAME="${2:?Missing argument for --identity-name}"
            shift 2
            ;;
        --publisher)
            PUBLISHER="${2:?Missing argument for --publisher}"
            shift 2
            ;;
        --output-dir)
            OUTPUT_DIR="${2:?Missing argument for --output-dir}"
            shift 2
            ;;
        --framework-dependent)
            SELF_CONTAINED="false"
            shift
            ;;
        --skip-tests)
            SKIP_TESTS="true"
            shift
            ;;
        -h|--help)
            cat <<'EOF'
Usage: packaging/windows/build-msix.sh [OPTIONS]

Options:
  --arch x64|arm64            Target Windows architecture (default: x64)
  --version X.Y.Z.W           4-part MSIX version (default: from Directory.Build.props)
  --identity-name NAME        Package Identity Name (default: Weaponmasterjax.RapooLegacyConfig)
  --publisher DISTINGUISHED   Publisher DN (default: CN=Weaponmasterjax)
  --output-dir DIR            Output directory (default: dist)
  --framework-dependent       Publish framework-dependent instead of self-contained
  --skip-tests                Skip running dotnet test before publishing
EOF
            exit 0
            ;;
        *)
            echo "Unknown option: $1" >&2
            exit 2
            ;;
    esac
done

case "${ARCH}" in
    x64) RID="win-x64" ;;
    arm64) RID="win-arm64" ;;
    *) echo "Unsupported Windows arch '${ARCH}' (expected x64 or arm64)" >&2; exit 1 ;;
esac

DOTNET_BIN="$(find_dotnet)"
THREE_PART_VER="${VERSION%.*}"

if [ "${SKIP_TESTS}" != "true" ]; then
    echo "==> Running unit tests..."
    "${DOTNET_BIN}" test "${ROOT_DIR}/RapooConfig.sln" -c Release --nologo
fi

TMP_WORK="$(mktemp -d)"
trap 'rm -rf "${TMP_WORK}"' EXIT
STAGE_DIR="${TMP_WORK}/stage"
mkdir -p "${STAGE_DIR}/Assets"

echo "==> Publishing RapooConfig (${RID}, self-contained=${SELF_CONTAINED})..."
"${DOTNET_BIN}" publish "${ROOT_DIR}/src/RapooConfig.App/RapooConfig.App.csproj" \
    -c Release \
    -r "${RID}" \
    --self-contained "${SELF_CONTAINED}" \
    -p:Version="${THREE_PART_VER}" \
    -p:AssemblyVersion="${VERSION}" \
    -p:FileVersion="${VERSION}" \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -p:PublishTrimmed=false \
    -o "${STAGE_DIR}" \
    --nologo

find "${STAGE_DIR}" -type f -name '*.pdb' -delete

cp "${ROOT_DIR}/packaging/windows/Assets/"*.png "${STAGE_DIR}/Assets/"

python3 - "${ROOT_DIR}/packaging/windows/AppxManifest.xml.in" "${STAGE_DIR}/AppxManifest.xml" \
    "${IDENTITY_NAME}" "${PUBLISHER}" "${VERSION}" "${ARCH}" "${DISPLAY_NAME}" "${PUBLISHER_DISPLAY_NAME}" <<'PY'
import sys
from xml.sax.saxutils import escape

tpl_path, out_path, ident, pub, ver, arch, disp, pub_disp = sys.argv[1:]
with open(tpl_path, "r", encoding="utf-8") as f:
    text = f.read()

replacements = {
    "@IDENTITY_NAME@": escape(ident, {'"': "&quot;"}),
    "@PUBLISHER@": escape(pub, {'"': "&quot;"}),
    "@VERSION@": escape(ver, {'"': "&quot;"}),
    "@ARCH@": escape(arch, {'"': "&quot;"}),
    "@DISPLAY_NAME@": escape(disp, {'"': "&quot;"}),
    "@PUBLISHER_DISPLAY_NAME@": escape(pub_disp, {'"': "&quot;"}),
}
for k, v in replacements.items():
    text = text.replace(k, v)

with open(out_path, "w", encoding="utf-8") as f:
    f.write(text)
PY

mkdir -p "${OUTPUT_DIR}"
OUT_MSIX="${OUTPUT_DIR}/RapooLegacyConfig_${VERSION}_${ARCH}.msix"
echo "==> Generating and verifying ${OUT_MSIX}..."
python3 "${ROOT_DIR}/packaging/windows/build-msix.py" pack \
    --source "${STAGE_DIR}" \
    --output "${OUT_MSIX}" \
    --verify

echo "==> Note: Unsigned MSIX generated cross-platform."
echo "    On Windows, sign before installing with:"
echo "      .\\packaging\\windows\\build-msix.ps1 -SignOnly \"${OUT_MSIX}\" -SelfSign"
