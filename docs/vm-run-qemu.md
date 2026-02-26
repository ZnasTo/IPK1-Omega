# VM Run Guide (QEMU, All Platforms)

This guide shows how to run the generated VM image with QEMU on:
- Linux
- macOS
- Windows via WSL2

Assume Nix is already installed.

## 1. Build a QCOW image

From the repository root, build `qcow` first (recommended for QEMU).

Single-command alternative (build + prepare + run):

```bash
nix run .#run-vm-qemu
```

Optional flags:

```bash
nix run .#run-vm-qemu -- --no-build
nix run .#run-vm-qemu -- --network bridge --bridge br0
```

Linux:

```bash
nix run .#generate-vm -- qcow
```

macOS:

```bash
nix run .#generate-vm-docker -- qcow
```

Linux direct package build:

```bash
nix build .#packages.$(nix eval --impure --raw --expr builtins.currentSystem).vm-qcow
```

macOS direct package build is not supported, because VM image packages are exposed only for Linux systems in this flake.

The output is usually linked at `./result` (a `.qcow2` artifact).

## 2. Prepare Image, Overlay, and Firmware

Inspect the `result` symlink first:

```bash
ls -lah result
```

The following block prepares runtime inputs for QEMU. It finds the built QCOW2 image,
detects guest architecture from its filename, creates a writable overlay in `.vm/`,
and prepares OVMF firmware files required for EFI boot.

```bash
IMAGE="$(find -L result -maxdepth 2 -type f -name '*.qcow2' | head -n1)"
[ -n "$IMAGE" ] || { echo "No .qcow2 image found under ./result" >&2; exit 1; }
case "$IMAGE" in
  /*) ;;
  *) IMAGE="$(pwd)/$IMAGE" ;;
esac
echo "$IMAGE"

case "$IMAGE" in
  *-aarch64-linux.qcow2) GUEST_ARCH=aarch64 ;;
  *-x86_64-linux.qcow2) GUEST_ARCH=x86_64 ;;
  *)
    echo "Could not infer guest architecture from image name." >&2
    echo "Expected suffix: -x86_64-linux.qcow2 or -aarch64-linux.qcow2" >&2
    exit 1
    ;;
esac
echo "$GUEST_ARCH"

# result points to /nix/store (read-only), so run QEMU from a writable overlay.
mkdir -p .vm
RUN_IMAGE=".vm/run.qcow2"
rm -f "$RUN_IMAGE"
nix shell nixpkgs#qemu -c qemu-img create -f qcow2 -F qcow2 -b "$IMAGE" "$RUN_IMAGE"
echo "$RUN_IMAGE"

# The generated qcow image is EFI-based.
# Linux/WSL2: use OVMF from nixpkgs.
# macOS: use EDK2 firmware bundled with qemu.
HOST_OS="$(uname -s)"
if [ "$HOST_OS" = Darwin ]; then
  if [ "$GUEST_ARCH" = x86_64 ]; then
    OVMF_CODE="$(nix shell nixpkgs#qemu -c sh -lc 'qbin=$(command -v qemu-system-x86_64); p=${qbin%/bin/*}; echo "$p/share/qemu/edk2-x86_64-code.fd"')"
  else
    OVMF_CODE="$(nix shell nixpkgs#qemu -c sh -lc 'qbin=$(command -v qemu-system-aarch64); p=${qbin%/bin/*}; echo "$p/share/qemu/edk2-aarch64-code.fd"')"
  fi
  [ -f "$OVMF_CODE" ] || { echo "Firmware not found: $OVMF_CODE" >&2; exit 1; }
  USE_PFLASH=false
else
  OVMF="$(nix build --no-link --print-out-paths nixpkgs#OVMF.fd)"
  OVMF_CODE="$(find "$OVMF/FV" -maxdepth 1 -type f -name 'OVMF_CODE*.fd' | head -n1)"
  OVMF_VARS_TEMPLATE="$(find "$OVMF/FV" -maxdepth 1 -type f -name 'OVMF_VARS*.fd' | head -n1)"
  [ -n "$OVMF_CODE" ] || { echo "OVMF_CODE*.fd not found in $OVMF/FV" >&2; exit 1; }
  [ -n "$OVMF_VARS_TEMPLATE" ] || { echo "OVMF_VARS*.fd not found in $OVMF/FV" >&2; exit 1; }
  cp -f "$OVMF_VARS_TEMPLATE" .vm/OVMF_VARS.fd
  USE_PFLASH=true
fi

# If you previously ran QEMU as root and see "Permission denied" on .vm files:
# rm -rf .vm && repeat this section.
# Or repair ownership/permissions in place:
# sudo chown -R "$USER:$USER" .vm
# chmod u+rw .vm/OVMF_VARS.fd .vm/run.qcow2
```

## 3. Start VM with QEMU

Use QEMU from nixpkgs (no global install required).  
Pick commands for your host platform only.

### Linux host (`x86_64-linux`/`aarch64-linux`)

Default acceleration: `-accel kvm -accel tcg` (KVM first, TCG fallback).

Use `qemu-system-x86_64` for `GUEST_ARCH=x86_64`, or `qemu-system-aarch64` for `GUEST_ARCH=aarch64`.

Bridged default (requires host bridge setup):

```bash
sudo mkdir -p /etc/qemu
echo "allow br0" | sudo tee /etc/qemu/bridge.conf
ip link show br0

if [ "$GUEST_ARCH" = x86_64 ]; then
  QEMU_BIN=qemu-system-x86_64
  MACHINE_TYPE=q35
  CPU_MODEL=max
else
  QEMU_BIN=qemu-system-aarch64
  MACHINE_TYPE=virt
  CPU_MODEL=cortex-a72
fi

nix shell nixpkgs#qemu -c \
  "$QEMU_BIN" \
  -accel kvm -accel tcg \
  -m 2048 \
  -smp 2 \
  -machine "$MACHINE_TYPE" \
  -cpu "$CPU_MODEL" \
  $( [ "$USE_PFLASH" = true ] && printf '%s ' '-drive' "if=pflash,format=raw,readonly=on,file=$OVMF_CODE" '-drive' 'if=pflash,format=raw,file=.vm/OVMF_VARS.fd' || printf '%s ' '-bios' "$OVMF_CODE" ) \
  -drive if=pflash,format=raw,readonly=on,file="$OVMF_CODE" \
  -drive if=pflash,format=raw,file=".vm/OVMF_VARS.fd" \
  -drive "file=$RUN_IMAGE,if=virtio,format=qcow2" \
  -netdev bridge,id=n1,br=br0 \
  -device virtio-net-pci,netdev=n1 \
  -display none -serial mon:stdio
```

NAT fallback (no bridge setup needed):

```bash
if [ "$GUEST_ARCH" = x86_64 ]; then
  QEMU_BIN=qemu-system-x86_64
  MACHINE_TYPE=q35
  CPU_MODEL=max
else
  QEMU_BIN=qemu-system-aarch64
  MACHINE_TYPE=virt
  CPU_MODEL=cortex-a72
fi

nix shell nixpkgs#qemu -c \
  "$QEMU_BIN" \
  -accel kvm -accel tcg \
  -m 2048 \
  -smp 2 \
  -machine "$MACHINE_TYPE" \
  -cpu "$CPU_MODEL" \
  $( [ "$USE_PFLASH" = true ] && printf '%s ' '-drive' "if=pflash,format=raw,readonly=on,file=$OVMF_CODE" '-drive' 'if=pflash,format=raw,file=.vm/OVMF_VARS.fd' || printf '%s ' '-bios' "$OVMF_CODE" ) \
  -drive if=pflash,format=raw,readonly=on,file="$OVMF_CODE" \
  -drive if=pflash,format=raw,file=".vm/OVMF_VARS.fd" \
  -drive "file=$RUN_IMAGE,if=virtio,format=qcow2" \
  -netdev user,id=n1,hostfwd=tcp::2222-:22 \
  -device virtio-net-pci,netdev=n1 \
  -display none -serial mon:stdio
```

### macOS host (`x86_64-darwin`/`aarch64-darwin`)

Default acceleration: `-accel hvf -accel tcg` (HVF first, TCG fallback).

Use `qemu-system-x86_64` for `GUEST_ARCH=x86_64`, or `qemu-system-aarch64` for `GUEST_ARCH=aarch64`.

Bridged default (vmnet):

```bash
if [ "$GUEST_ARCH" = x86_64 ]; then
  QEMU_BIN=qemu-system-x86_64
  MACHINE_TYPE=q35
  CPU_MODEL=max
else
  QEMU_BIN=qemu-system-aarch64
  MACHINE_TYPE=virt
  CPU_MODEL=cortex-a72
fi

sudo nix shell nixpkgs#qemu -c \
  "$QEMU_BIN" \
  -accel hvf -accel tcg \
  -m 2048 \
  -smp 2 \
  -machine "$MACHINE_TYPE" \
  -cpu "$CPU_MODEL" \
  -bios "$OVMF_CODE" \
  -drive "file=$RUN_IMAGE,if=virtio,format=qcow2" \
  -nic "vmnet-bridged,ifname=$(route -n get default 2>/dev/null | awk '/interface:/{print $2; exit}'),model=virtio-net-pci" \
  -display none -serial mon:stdio
```

NAT fallback:

```bash
if [ "$GUEST_ARCH" = x86_64 ]; then
  QEMU_BIN=qemu-system-x86_64
  MACHINE_TYPE=q35
  CPU_MODEL=max
else
  QEMU_BIN=qemu-system-aarch64
  MACHINE_TYPE=virt
  CPU_MODEL=cortex-a72
fi

nix shell nixpkgs#qemu -c \
  "$QEMU_BIN" \
  -accel hvf -accel tcg \
  -m 2048 \
  -smp 2 \
  -machine "$MACHINE_TYPE" \
  -cpu "$CPU_MODEL" \
  -bios "$OVMF_CODE" \
  -drive "file=$RUN_IMAGE,if=virtio,format=qcow2" \
  -netdev user,id=n1,hostfwd=tcp::2222-:22 \
  -device virtio-net-pci,netdev=n1 \
  -display none -serial mon:stdio
```

### Windows host via WSL2

Default acceleration: `-accel tcg` (WSL2 usually has no `/dev/kvm`).

Use NAT (recommended in WSL2):

```bash
if [ "$GUEST_ARCH" = x86_64 ]; then
  QEMU_BIN=qemu-system-x86_64
  MACHINE_TYPE=q35
  CPU_MODEL=max
else
  QEMU_BIN=qemu-system-aarch64
  MACHINE_TYPE=virt
  CPU_MODEL=cortex-a72
fi

nix shell nixpkgs#qemu -c \
  "$QEMU_BIN" \
  -accel tcg \
  -m 2048 \
  -smp 2 \
  -machine "$MACHINE_TYPE" \
  -cpu "$CPU_MODEL" \
  $( [ "$USE_PFLASH" = true ] && printf '%s ' '-drive' "if=pflash,format=raw,readonly=on,file=$OVMF_CODE" '-drive' 'if=pflash,format=raw,file=.vm/OVMF_VARS.fd' || printf '%s ' '-bios' "$OVMF_CODE" ) \
  -drive if=pflash,format=raw,readonly=on,file="$OVMF_CODE" \
  -drive if=pflash,format=raw,file=".vm/OVMF_VARS.fd" \
  -drive "file=$RUN_IMAGE,if=virtio,format=qcow2" \
  -netdev user,id=n1,hostfwd=tcp::2222-:22 \
  -device virtio-net-pci,netdev=n1 \
  -display none -serial mon:stdio
```

Notes:
- `-display none -serial mon:stdio` keeps boot and serial logs visible in terminal.
- Default lab user is `student` with password `student4lab` (root: `root` / `root4lab`).
- Bridged mode gives the VM a LAN IP.
- NAT mode uses SSH forwarding to `127.0.0.1:2222`.
- UEFI boot is required for `nixos-image-efi-*`; these commands use OVMF to avoid SeaBIOS/iPXE boot stalls.
- Do not combine `-monitor stdio` with `-serial stdio`; both need the same stdio backend and QEMU will fail.
- For NAT mode, verify boot from a second terminal:
  `ssh -p 2222 student@localhost`

## 4. Connect over SSH

Bridged mode:

If you do not know the guest IP yet, log in via local console first and query it:

```bash
# inside the VM console
ip -4 -br addr show
```

or (single primary address):

```bash
# inside the VM console
ip -4 route get 1.1.1.1 | awk '{for (i=1;i<=NF;i++) if ($i=="src") {print $(i+1); exit}}'
```

Then from your host:

```bash
ssh -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null student@<vm-lan-ip>
```

NAT mode:

```bash
ssh -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null -p 2222 student@localhost
```

Default login:
- user: `student`
- password: `student4lab`

Optional shorthand:

```bash
SSH_OPTS="-o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null"
ssh $SSH_OPTS student@<vm-lan-ip>
ssh $SSH_OPTS -p 2222 student@localhost
```

## 5. Shutdown VM cleanly

Inside the VM:

```bash
sudo shutdown -h now
```

Wait until the VM powers off and QEMU exits.

## 6. Terminate a stuck QEMU instance

Foreground run:

```bash
# In the same terminal running QEMU:
Ctrl+C
```

From another terminal (graceful stop):

```bash
pkill -f "qemu-system-.*$RUN_IMAGE" || true
```

If it does not stop, force stop:

```bash
pkill -9 -f "qemu-system-.*$RUN_IMAGE" || true
```

Cleanup stale runtime state (optional):

```bash
rm -f .vm/run.qcow2.lck .vm/OVMF_VARS.fd.lck
```

## Platform Notes

### Linux

- Best performance requires KVM acceleration.
- Check availability:
  `ls -l /dev/kvm`
- If `/dev/kvm` is missing or inaccessible, QEMU falls back to TCG and will be much slower.

### macOS

- KVM is not available on macOS.
- This guide enables `-accel hvf -accel tcg` by default:
  - QEMU tries HVF first.
  - If HVF is not available, it falls back to TCG automatically.
- macOS bridged networking uses the `vmnet-bridged` backend and is independent of Linux `bridge.conf` setup.
- `sudo` is typically required for vmnet bridged mode.

### Windows (WSL2)

- Run the commands in your WSL2 shell.
- WSL2 typically has no `/dev/kvm`, so emulation is slower.
- Keep `-display none -serial mon:stdio` for terminal-visible logs.
- Bridged mode is usually not practical in WSL2; use NAT fallback.

## Optional: use a desktop window instead of terminal

Replace `-display none -serial mon:stdio` with:

```bash
-display gtk
```
or `-display cocoa` on macOS.
