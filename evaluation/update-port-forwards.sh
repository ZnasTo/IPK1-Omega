#!/usr/bin/env bash
set -euo pipefail

HOSTNAME="$(hostname)"
CONFIG_DIR="/mnt/pve/cephfs/snippets/scripts/nat/${HOSTNAME}"
CFG="${CONFIG_DIR}/nat_port_forwards"
LOCK="${CONFIG_DIR}/nat_port_forwards.lock"

if [[ ! -f "${CFG}" ]]; then
  echo "${CFG} does not exist, please create the configuration file first."
  exit 1
fi

# Prefer nft backend explicitly; fallback to iptables when unavailable.
if command -v iptables-nft >/dev/null 2>&1; then
  IPT="iptables-nft"
else
  IPT="iptables"
fi

echo "Using firewall command: ${IPT}"

delete_rule() {
  local src_port="$1"
  local dst_port="$2"
  local proto="$3"
  local dst_host="$4"
  local src_iface="${5:-vmbr0}"

  "${IPT}" -t nat -D PREROUTING -i "${src_iface}" \
    -p "${proto}" --dport "${src_port}" \
    -j DNAT --to-destination "${dst_host}:${dst_port}" 2>/dev/null || true
}

add_rule() {
  local src_port="$1"
  local dst_port="$2"
  local proto="$3"
  local dst_host="$4"
  local src_iface="${5:-vmbr0}"

  "${IPT}" -t nat -A PREROUTING -i "${src_iface}" \
    -p "${proto}" --dport "${src_port}" \
    -j DNAT --to-destination "${dst_host}:${dst_port}"
}

apply_from_file() {
  local file="$1"
  local mode="$2"
  local line src_port dst_port proto dst_host src_iface

  while IFS= read -r line || [[ -n "${line}" ]]; do
    line="${line%%#*}"
    [[ -z "${line//[[:space:]]/}" ]] && continue

    read -r src_port dst_port proto dst_host src_iface _ <<< "${line}"
    src_iface="${src_iface:-vmbr0}"

    if [[ "${mode}" == "delete" ]]; then
      delete_rule "${src_port}" "${dst_port}" "${proto}" "${dst_host}" "${src_iface}"
    else
      add_rule "${src_port}" "${dst_port}" "${proto}" "${dst_host}" "${src_iface}"
      echo "${src_port} ${dst_port} ${proto} ${dst_host} ${src_iface}" >> "${LOCK}"
    fi
  done < "${file}"
}

if [[ -f "${LOCK}" ]]; then
  echo "Removing existing committed configuration..."
  apply_from_file "${LOCK}" "delete"
else
  echo "There is no previously committed configuration."
fi

: > "${LOCK}"

echo
echo "Applying new configuration..."
apply_from_file "${CFG}" "add"

echo "Applied and committed configuration:"
cat "${LOCK}"

echo
echo "Current NAT rules:"
"${IPT}" -t nat -L PREROUTING -n -v --line-numbers

# Flush conntrack entries so changed NAT rules apply immediately.
conntrack -F || true
