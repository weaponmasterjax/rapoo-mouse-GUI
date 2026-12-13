#!/usr/bin/env bash
set -euo pipefail
umask 022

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

parse_changelog_version() {
    head -n 1 "${ROOT_DIR}/debian/changelog" | sed -E 's/^[^ ]+ \(([^)]+)\).*/\1/'
}

ARCH=""
VERSION="$(parse_changelog_version)"
OUTPUT_DIR="${ROOT_DIR}/dist"
STAGE_ONLY=""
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
        --output-dir)
            OUTPUT_DIR="${2:?Missing argument for --output-dir}"
            shift 2
            ;;
        --stage-only)
            STAGE_ONLY="${2:?Missing argument for --stage-only}"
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
Usage: packaging/debian/build-deb.sh [OPTIONS]

Options:
  --arch amd64|arm64       Target Debian architecture (default: host arch)
  --version VER            Package version (default: from debian/changelog)
  --output-dir DIR         Output directory for .deb (default: dist)
  --stage-only DIR         Populate FHS + DEBIAN staging tree without running dpkg-deb
  --framework-dependent    Publish framework-dependent (Depends: dotnet-runtime-8.0)
  --skip-tests             Skip running dotnet test before publishing
EOF
            exit 0
            ;;
        *)
            echo "Unknown option: $1" >&2
            exit 2
            ;;
    esac
done

if [ -z "${ARCH}" ]; then
    if command -v dpkg-architecture >/dev/null 2>&1; then
        ARCH="$(dpkg-architecture -qDEB_HOST_ARCH)"
    else
        case "$(uname -m)" in
            x86_64|amd64) ARCH="amd64" ;;
            aarch64|arm64) ARCH="arm64" ;;
            *) echo "Unsupported host architecture: $(uname -m)" >&2; exit 1 ;;
        esac
    fi
fi

case "${ARCH}" in
    amd64) RID="linux-x64" ;;
    arm64) RID="linux-arm64" ;;
    *) echo "Unsupported Debian arch '${ARCH}' (expected amd64 or arm64)" >&2; exit 1 ;;
esac

DOTNET_BIN="$(find_dotnet)"
PKG_NAME="rapoo-legacy-config"
UPSTREAM_VER="${VERSION%%-*}"

if [ "${SKIP_TESTS}" != "true" ]; then
    echo "==> Running unit tests..."
    "${DOTNET_BIN}" test "${ROOT_DIR}/RapooConfig.sln" -c Release --nologo
fi

TMP_WORK=""
if [ -n "${STAGE_ONLY}" ]; then
    STAGE_DIR="${STAGE_ONLY}"
    rm -rf "${STAGE_DIR}"
    mkdir -p "${STAGE_DIR}"
else
    TMP_WORK="$(mktemp -d)"
    trap 'rm -rf "${TMP_WORK}"' EXIT
    STAGE_DIR="${TMP_WORK}/stage"
    mkdir -p "${STAGE_DIR}"
fi

PUB_DIR="${STAGE_DIR}/usr/lib/${PKG_NAME}"
mkdir -p \
    "${PUB_DIR}" \
    "${STAGE_DIR}/usr/bin" \
    "${STAGE_DIR}/usr/libexec" \
    "${STAGE_DIR}/usr/lib/systemd/system" \
    "${STAGE_DIR}/usr/lib/udev/rules.d" \
    "${STAGE_DIR}/usr/share/applications" \
    "${STAGE_DIR}/usr/share/metainfo" \
    "${STAGE_DIR}/usr/share/icons/hicolor/scalable/apps" \
    "${STAGE_DIR}/usr/share/man/man1" \
    "${STAGE_DIR}/usr/share/doc/${PKG_NAME}" \
    "${STAGE_DIR}/DEBIAN"

echo "==> Publishing RapooConfig (${RID}, self-contained=${SELF_CONTAINED})..."
"${DOTNET_BIN}" publish "${ROOT_DIR}/src/RapooConfig.App/RapooConfig.App.csproj" \
    -c Release \
    -r "${RID}" \
    --self-contained "${SELF_CONTAINED}" \
    -p:Version="${UPSTREAM_VER}" \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -p:PublishTrimmed=false \
    -o "${PUB_DIR}" \
    --nologo

# Strip any stray debug symbols and normalize permissions
find "${PUB_DIR}" -type f -name '*.pdb' -delete
find "${PUB_DIR}" -type d -exec chmod 0755 {} +
find "${PUB_DIR}" -type f -exec chmod 0644 {} +
chmod 0755 "${PUB_DIR}/RapooConfig"
find "${PUB_DIR}" -type f -name '*.so*' -exec chmod 0644 {} +

# CLI launcher
cat > "${STAGE_DIR}/usr/bin/${PKG_NAME}" <<'EOF'
#!/bin/sh
exec /usr/lib/rapoo-legacy-config/RapooConfig "$@"
EOF
chmod 0755 "${STAGE_DIR}/usr/bin/${PKG_NAME}"

# udev rules (priority 60 < 73-seat-late.rules)
install -m 0644 "${ROOT_DIR}/debian/60-${PKG_NAME}.rules" \
    "${STAGE_DIR}/usr/lib/udev/rules.d/60-${PKG_NAME}.rules"

# UPower UHID battery bridge + systemd socket activation (for KDE & GNOME power panels)
install -m 0755 "${ROOT_DIR}/packaging/linux/rapoo-upower-bridge.py" \
    "${STAGE_DIR}/usr/libexec/rapoo-upower-bridge"
install -m 0644 "${ROOT_DIR}/packaging/linux/rapoo-upower-bridge.socket" \
    "${STAGE_DIR}/usr/lib/systemd/system/rapoo-upower-bridge.socket"
install -m 0644 "${ROOT_DIR}/packaging/linux/rapoo-upower-bridge.service" \
    "${STAGE_DIR}/usr/lib/systemd/system/rapoo-upower-bridge.service"

# Desktop entry & AppStream metainfo
install -m 0644 "${ROOT_DIR}/debian/${PKG_NAME}.desktop" \
    "${STAGE_DIR}/usr/share/applications/${PKG_NAME}.desktop"
install -m 0644 "${ROOT_DIR}/debian/io.github.weaponmasterjax.${PKG_NAME}.metainfo.xml" \
    "${STAGE_DIR}/usr/share/metainfo/io.github.weaponmasterjax.${PKG_NAME}.metainfo.xml"

# Hicolor icons
for px in 16 24 32 48 64 128 256 512; do
    icon_dir="${STAGE_DIR}/usr/share/icons/hicolor/${px}x${px}/apps"
    mkdir -p "${icon_dir}"
    install -m 0644 "${ROOT_DIR}/packaging/assets/hicolor/${px}x${px}/${PKG_NAME}.png" \
        "${icon_dir}/${PKG_NAME}.png"
done
install -m 0644 "${ROOT_DIR}/packaging/assets/${PKG_NAME}.svg" \
    "${STAGE_DIR}/usr/share/icons/hicolor/scalable/apps/${PKG_NAME}.svg"

# Manpage & documentation
gzip -9n -c "${ROOT_DIR}/debian/${PKG_NAME}.1" > "${STAGE_DIR}/usr/share/man/man1/${PKG_NAME}.1.gz"
chmod 0644 "${STAGE_DIR}/usr/share/man/man1/${PKG_NAME}.1.gz"

install -m 0644 "${ROOT_DIR}/debian/copyright" "${STAGE_DIR}/usr/share/doc/${PKG_NAME}/copyright"
gzip -9n -c "${ROOT_DIR}/debian/changelog" > "${STAGE_DIR}/usr/share/doc/${PKG_NAME}/changelog.Debian.gz"
chmod 0644 "${STAGE_DIR}/usr/share/doc/${PKG_NAME}/changelog.Debian.gz"
install -m 0644 "${ROOT_DIR}/README.md" "${STAGE_DIR}/usr/share/doc/${PKG_NAME}/README.md"

# Maintainer scripts
install -m 0755 "${ROOT_DIR}/debian/postinst" "${STAGE_DIR}/DEBIAN/postinst"
install -m 0755 "${ROOT_DIR}/debian/postrm" "${STAGE_DIR}/DEBIAN/postrm"

# Normalize all non-DEBIAN directory permissions to 0755
find "${STAGE_DIR}/usr" -type d -exec chmod 0755 {} +
chmod 0755 "${STAGE_DIR}"

# Generate DEBIAN/md5sums with deterministic sorted relative paths
(
    cd "${STAGE_DIR}"
    find usr -type f | LC_ALL=C sort | xargs md5sum > DEBIAN/md5sums
    chmod 0644 DEBIAN/md5sums
)

if [ -n "${STAGE_ONLY}" ]; then
    echo "==> Staged package tree in ${STAGE_DIR}"
    exit 0
fi

INSTALLED_SIZE="$(du -sk "${STAGE_DIR}/usr" | awk '{print $1}')"
DEPENDS="libc6 (>= 2.34), libgcc-s1, libstdc++6, zlib1g, libfontconfig1, libfreetype6, libx11-6, libice6, libsm6, libgl1, libicu76 | libicu74 | libicu72 | libicu70 | libicu67 | libicu66, python3, udev"
if [ "${SELF_CONTAINED}" != "true" ]; then
    DEPENDS="dotnet-runtime-8.0, ${DEPENDS}"
fi

cat > "${STAGE_DIR}/DEBIAN/control" <<EOF
Package: ${PKG_NAME}
Version: ${VERSION}
Architecture: ${ARCH}
Maintainer: Weaponmasterjax <42597871+weaponmasterjax@users.noreply.github.com>
Installed-Size: ${INSTALLED_SIZE}
Depends: ${DEPENDS}
Recommends: desktop-file-utils, libayatana-appindicator3-1 | libappindicator3-1, libglib2.0-bin | libnotify-bin, xdg-utils
Section: utils
Priority: optional
Homepage: https://github.com/weaponmasterjax/rapoo_mouse_legacy
Description: Open-source configurator for legacy Rapoo mice and keyboards
 Rapoo Legacy Configurator is an offline, cross-platform desktop utility
 covering 131 legacy Rapoo gaming mouse, wireless receiver, and mechanical
 keyboard PIDs (VID 0x24AE) over native Linux hidraw.
 .
 Features include live battery and firmware telemetry, 7-stage DPI tuning,
 polling rates up to 8000 Hz, LOD and sensor calibration, button remapping,
 macros, multi-zone RGB lighting, and 64x48 / 128x32 OLED pixel editing.
EOF
chmod 0644 "${STAGE_DIR}/DEBIAN/control"

mkdir -p "${OUTPUT_DIR}"
OUT_DEB="${OUTPUT_DIR}/${PKG_NAME}_${VERSION}_${ARCH}.deb"
echo "==> Building ${OUT_DEB}..."
dpkg-deb --root-owner-group --build "${STAGE_DIR}" "${OUT_DEB}"
echo "==> Done: ${OUT_DEB}"
