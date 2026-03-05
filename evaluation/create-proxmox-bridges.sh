#!/usr/bin/env bash
set -euo pipefail

# Create isolated Proxmox Linux bridges (vmbr-pXX) for student/target pairs.
# Run this script on the Proxmox node as root.
#
# Examples:
#   ./create-proxmox-bridges.sh --pair 1
#   ./create-proxmox-bridges.sh --range 1 20
#   ./create-proxmox-bridges.sh --range 1 20 --dry-run

INTERFACES_FILE="/etc/network/interfaces"
PREFIX="vmbr-p"
DRY_RUN=0
MODE=""
PAIR_ID=""
RANGE_START=""
RANGE_END=""

usage() {
  cat <<'EOF'
Usage:
  create-proxmox-bridges.sh --pair <id> [--dry-run]
  create-proxmox-bridges.sh --range <start> <end> [--dry-run]

Options:
  --pair <id>         Create one bridge for pair ID (e.g. 1 -> vmbr-p01).
  --range <s> <e>     Create bridges for inclusive pair range (e.g. 1 20).
  --dry-run           Print changes without writing files.
  -h, --help          Show this help.
EOF
}

require_root() {
  if [[ "${EUID}" -ne 0 ]]; then
    echo "Error: run as root on Proxmox node." >&2
    exit 1
  fi
}

is_integer() {
  [[ "$1" =~ ^[0-9]+$ ]]
}

parse_args() {
  while [[ $# -gt 0 ]]; do
    case "$1" in
      --pair)
        MODE="pair"
        PAIR_ID="${2:-}"
        shift 2
        ;;
      --range)
        MODE="range"
        RANGE_START="${2:-}"
        RANGE_END="${3:-}"
        shift 3
        ;;
      --dry-run)
        DRY_RUN=1
        shift
        ;;
      -h|--help)
        usage
        exit 0
        ;;
      *)
        echo "Unknown option: $1" >&2
        usage
        exit 2
        ;;
    esac
  done

  if [[ -z "${MODE}" ]]; then
    echo "Error: specify --pair or --range." >&2
    usage
    exit 2
  fi

  if [[ "${MODE}" == "pair" ]]; then
    if [[ -z "${PAIR_ID}" ]] || ! is_integer "${PAIR_ID}"; then
      echo "Error: --pair requires a non-negative integer." >&2
      exit 2
    fi
  else
    if [[ -z "${RANGE_START}" || -z "${RANGE_END}" ]] || \
       ! is_integer "${RANGE_START}" || ! is_integer "${RANGE_END}"; then
      echo "Error: --range requires two non-negative integers." >&2
      exit 2
    fi
    if (( RANGE_END < RANGE_START )); then
      echo "Error: --range end must be >= start." >&2
      exit 2
    fi
  fi
}

bridge_name_for_pair() {
  local pair="$1"
  printf "%s%02d" "${PREFIX}" "${pair}"
}

bridge_exists() {
  local bridge="$1"
  grep -Eq "^auto[[:space:]]+${bridge}\$|^iface[[:space:]]+${bridge}[[:space:]]+inet[[:space:]]+manual\$" "${INTERFACES_FILE}"
}

append_bridge_block() {
  local bridge="$1"
  cat >> "${INTERFACES_FILE}" <<EOF

auto ${bridge}
iface ${bridge} inet manual
    bridge-ports none
    bridge-stp off
    bridge-fd 0
EOF
}

reload_networking() {
  if command -v ifreload >/dev/null 2>&1; then
    ifreload -a
  else
    systemctl restart networking
  fi
}

main() {
  parse_args "$@"
  require_root

  if [[ ! -f "${INTERFACES_FILE}" ]]; then
    echo "Error: ${INTERFACES_FILE} not found." >&2
    exit 1
  fi

  local bridges=()
  if [[ "${MODE}" == "pair" ]]; then
    bridges+=("$(bridge_name_for_pair "${PAIR_ID}")")
  else
    local i
    for (( i=RANGE_START; i<=RANGE_END; i++ )); do
      bridges+=("$(bridge_name_for_pair "${i}")")
    done
  fi

  local missing=()
  local b
  for b in "${bridges[@]}"; do
    if bridge_exists "${b}"; then
      echo "Exists: ${b}"
    else
      missing+=("${b}")
    fi
  done

  if (( ${#missing[@]} == 0 )); then
    echo "No changes needed."
    exit 0
  fi

  echo "Will add bridges: ${missing[*]}"
  if (( DRY_RUN == 1 )); then
    for b in "${missing[@]}"; do
      cat <<EOF

auto ${b}
iface ${b} inet manual
    bridge-ports none
    bridge-stp off
    bridge-fd 0
EOF
    done
    exit 0
  fi

  local backup="${INTERFACES_FILE}.bak.$(date +%Y%m%d-%H%M%S)"
  cp "${INTERFACES_FILE}" "${backup}"
  echo "Backup: ${backup}"

  for b in "${missing[@]}"; do
    append_bridge_block "${b}"
    echo "Added: ${b}"
  done

  reload_networking
  echo "Networking reloaded."
}

main "$@"
