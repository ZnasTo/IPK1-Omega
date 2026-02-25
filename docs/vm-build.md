# VM Build Guide

This repository provides VM image builds via Nix flake packages:

- `vm-qcow`
- `vm-vmware`
- `vm-virtualbox` (only for `x86_64-linux` target)

It also provides helper apps:

- `generate-vm`
- `generate-vm-docker`

## Prerequisites

- Nix with flakes enabled (`nix-command` + `flakes`)
- Docker (required for macOS flow)

## Windows (WSL2, `x86_64-linux`)

Use WSL as Linux host.

1. Enter the repository in WSL.
2. Build directly:

```bash
nix build .#packages.x86_64-linux.vm-qcow
nix build .#packages.x86_64-linux.vm-vmware
nix build .#packages.x86_64-linux.vm-virtualbox
```

Or use helper app:

```bash
nix run .#generate-vm -- qcow
nix run .#generate-vm -- vmware
nix run .#generate-vm -- virtualbox
```

## Linux (`x86_64-linux`, `aarch64-linux`)

### Linux host `x86_64-linux`

```bash
nix build .#packages.x86_64-linux.vm-qcow
nix build .#packages.x86_64-linux.vm-vmware
nix build .#packages.x86_64-linux.vm-virtualbox
```

or:

```bash
nix run .#generate-vm -- qcow
nix run .#generate-vm -- vmware
nix run .#generate-vm -- virtualbox
```

### Linux host `aarch64-linux`

```bash
nix build .#packages.aarch64-linux.vm-qcow
nix build .#packages.aarch64-linux.vm-vmware
```

`virtualbox` is not supported for `aarch64-linux` target.

or:

```bash
nix run .#generate-vm -- qcow
nix run .#generate-vm -- vmware
```

## macOS

### Apple Silicon (`aarch64-darwin`)

Build Linux VM images through Docker:

```bash
nix run .#generate-vm-docker -- qcow
nix run .#generate-vm-docker -- vmware
```

`virtualbox` is not supported when target is `aarch64-linux`.

### Intel Mac (`x86_64-darwin`)

Build Linux VM images through Docker:

```bash
nix run .#generate-vm-docker -- qcow
nix run .#generate-vm-docker -- vmware
nix run .#generate-vm-docker -- virtualbox
```

## Output

Built artifacts are linked in `./result` when using `nix build`.

When using `generate-vm-docker`, artifact files are copied into `./result/`.
