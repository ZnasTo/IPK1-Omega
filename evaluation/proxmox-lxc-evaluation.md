# Proxmox LXC Build (Evaluation Only)

This is a separate evaluation flow for generating a Proxmox LXC template.
It is intended for `x86_64-linux` only.

## Build

From a local clone:

```bash
nix build .#packages.x86_64-linux.vm-proxmox-lxc-student
nix build .#packages.x86_64-linux.vm-proxmox-lxc-target
```

Equivalent direct builds via `nixosConfigurations`:

```bash
nix build .#nixosConfigurations.student.config.system.build.image
nix build .#nixosConfigurations.target.config.system.build.image
```

Single-command automation (build both templates + rsync + OpenTofu apply):

```bash
nix run .#run-proxmox-lxc-deploy
```

Useful variants:

```bash
# Build + rsync + tofu plan only
nix run .#run-proxmox-lxc-deploy -- --tofu-action plan

# Skip build and only rsync + apply
nix run .#run-proxmox-lxc-deploy -- --no-build

# Destroy and deploy again in one command
nix run .#run-proxmox-lxc-deploy -- --tofu-action redeploy --auto-approve
```

Or via helper app:

```bash
nix run .#generate-vm -- proxmox-lxc
```

Without cloning this repo:

```bash
nix build --refresh "git+https://git.fit.vutbr.cz/NESFIT/dev-envs.git#packages.x86_64-linux.vm-proxmox-lxc-student"
nix build --refresh "git+https://git.fit.vutbr.cz/NESFIT/dev-envs.git#packages.x86_64-linux.vm-proxmox-lxc-target"
```

Each build result is a `.tar.xz` LXC template, usually linked under `./result`.

## Normalize to a Fixed Template Name

Use stable filenames expected by `evaluation/lxc.tf.json`.

```bash
nix build .#packages.x86_64-linux.vm-proxmox-lxc-student
cp -f "$(find -L result -maxdepth 2 -type f -name '*.tar.xz' | head -n1)" ./ipk-eval-lxc-student.tar.xz

nix build .#packages.x86_64-linux.vm-proxmox-lxc-target
cp -f "$(find -L result -maxdepth 2 -type f -name '*.tar.xz' | head -n1)" ./ipk-eval-lxc-target.tar.xz
```

## Import to Proxmox (example)

Copy the built template to a Proxmox node:

```bash
chmod 600 ./keys/team_nesfit_ed25519
rsync -av --progress -e "ssh -i ./keys/team_nesfit_ed25519" \
  ./ipk-eval-lxc-student.tar.xz \
  ./ipk-eval-lxc-target.tar.xz \
  root@anton7.fit.vutbr.cz:/var/lib/vz/template/cache/
```

Create a container from the template:

```bash
pct create <vmid> local:vztmpl/ipk-eval-lxc-student.tar.xz \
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

## OpenTofu Deploy

Use the evaluation OpenTofu config from this repository:

```bash
cd evaluation
```

Example environment variables for Proxmox root authentication:

Password-based:

```bash
export PM_USER="root@pam"
export PM_PASS="<root-password>"
```

Ensure `lxc.tf.json` matches your target node/network/template name.
Current template references are:

```json
"ostemplate": "local:vztmpl/ipk-eval-lxc-student.tar.xz"
"ostemplate": "local:vztmpl/ipk-eval-lxc-target.tar.xz"
```

Run OpenTofu via Nix (no global install needed):

```bash
nix shell nixpkgs#opentofu -c tofu version
```

Initialize provider/plugins:

```bash
nix shell nixpkgs#opentofu -c tofu init
```

Preview changes:

```bash
nix shell nixpkgs#opentofu -c tofu plan
```

Apply:

```bash
nix shell nixpkgs#opentofu -c tofu apply
```

Show managed resources:

```bash
nix shell nixpkgs#opentofu -c tofu state list
```

Destroy when done:

```bash
nix shell nixpkgs#opentofu -c tofu destroy -auto-approve
```

## NAT Port Forwards (10 Pairs)

Template format:

```text
#<EXTERNAL_PORT> <INTERNAL_PORT> <PROTOCOL> <INTERNAL_HOST>
```

Suggested SSH forwards for pairs `p01..p10` (VMID base `8000`):

```text
# IPK eval (10 pairs)
# p01
10122   22      tcp     10.7.80.1   # vmid 8001 student
10222   22      tcp     10.7.80.2   # vmid 8002 target
# p02
10322   22      tcp     10.7.80.3   # vmid 8003 student
10422   22      tcp     10.7.80.4   # vmid 8004 target
# p03
10522   22      tcp     10.7.80.5   # vmid 8005 student
10622   22      tcp     10.7.80.6   # vmid 8006 target
# p04
10722   22      tcp     10.7.80.7   # vmid 8007 student
10822   22      tcp     10.7.80.8   # vmid 8008 target
# p05
10922   22      tcp     10.7.80.9   # vmid 8009 student
11022   22      tcp     10.7.80.10  # vmid 8010 target
# p06
11122   22      tcp     10.7.80.11  # vmid 8011 student
11222   22      tcp     10.7.80.12  # vmid 8012 target
# p07
11322   22      tcp     10.7.80.13  # vmid 8013 student
11422   22      tcp     10.7.80.14  # vmid 8014 target
# p08
11522   22      tcp     10.7.80.15  # vmid 8015 student
11622   22      tcp     10.7.80.16  # vmid 8016 target
# p09
11722   22      tcp     10.7.80.17  # vmid 8017 student
11822   22      tcp     10.7.80.18  # vmid 8018 target
# p10
11922   22      tcp     10.7.80.19  # vmid 8019 student
12022   22      tcp     10.7.80.20  # vmid 8020 target
```

Apply/update NAT rules on Proxmox with the helper script:

```bash
scp -i keys/team_nesfit_ed25519 evaluation/update-port-forwards.sh \
  root@anton7.fit.vutbr.cz:/root/update_port_forwards.sh
ssh -i keys/team_nesfit_ed25519 root@anton7.fit.vutbr.cz 'chmod +x /root/update_port_forwards.sh && /root/update_port_forwards.sh'
```

Notes:
- The script prefers `iptables-nft` when available, so rules land in the active nftables path.
- Configuration source is `/mnt/pve/cephfs/snippets/scripts/nat/<hostname>/nat_port_forwards`.

Test SSH access (port-forwarded) with key auth and host fingerprint checks disabled:

```bash
ssh -p 10122 \
  -i keys/team_nesfit_ed25519 \
  -o StrictHostKeyChecking=no \
  -o UserKnownHostsFile=/dev/null \
  student@anton7.fit.vutbr.cz
```

## Evaluation Dev Shells

Two dedicated dev shells are available for local test tooling:

Student machine tools (`nmap`):

```bash
nix develop .#evaluation-student
```

Target machine tools (`ncat`, `yq`, `python3.12`, `python3.12-venv`, `pip`):

```bash
nix develop .#evaluation-target
```

Notes:
- `ncat` is provided by the `nmap` package.
- `python3.12-venv` maps to Python's built-in `venv` module (`python3.12 -m venv ...`).

### Combining Dev Shells in One Command

When you need tools from multiple shells at once (for example `evaluation-student` + `c`), you can nest `nix develop`:

```bash
nix develop .#evaluation-student -c \
  nix develop .#c -c \
  make
```

Example with an explicit target:

```bash
nix develop .#evaluation-student -c \
  nix develop .#c -c \
  make all
```

This is useful when your `Makefile` builds a C program (from shell `c`) and your test flow still needs `nmap`/`ncat` tools (from shell `evaluation-student`).
