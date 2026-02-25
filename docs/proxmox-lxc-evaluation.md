# Proxmox LXC Build (Evaluation Only)

This is a separate evaluation flow for generating a Proxmox LXC template.
It is intended for `x86_64-linux` only.

## Build

From a local clone:

```bash
nix build .#packages.x86_64-linux.vm-proxmox-lxc
```

Or via helper app:

```bash
nix run .#generate-vm -- proxmox-lxc
```

Without cloning this repo:

```bash
nix build --refresh "git+https://git.fit.vutbr.cz/NESFIT/dev-envs.git#packages.x86_64-linux.vm-proxmox-lxc"
```

The build result is a `.tar.xz` LXC template, usually linked under `./result`.

## Locate Artifact

```bash
find -L result -maxdepth 2 -type f -name '*.tar.xz' -print
```

## Import to Proxmox (example)

Copy the built template to a Proxmox node:

```bash
scp ./result/*.tar.xz root@<proxmox-host>:/var/lib/vz/template/cache/
```

Create a container from the template:

```bash
pct create <vmid> local:vztmpl/<template-name>.tar.xz \
  --hostname ipk-eval \
  --cores 2 \
  --memory 2048 \
  --rootfs local-lvm:8 \
  --net0 name=eth0,bridge=vmbr0,ip=dhcp
```

Start container:

```bash
pct start <vmid>
pct console <vmid>
```
