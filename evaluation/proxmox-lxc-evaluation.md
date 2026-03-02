# Proxmox LXC Build (Evaluation Only)

This is a separate evaluation flow for generating a Proxmox LXC template.
It is intended for `x86_64-linux` only.

## Build

From a local clone:

```bash
nix build .#packages.x86_64-linux.vm-proxmox-lxc
```

Single-command automation (build + fixed-name template + rsync + OpenTofu apply):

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
nix build --refresh "git+https://git.fit.vutbr.cz/NESFIT/dev-envs.git#packages.x86_64-linux.vm-proxmox-lxc"
```

The build result is a `.tar.xz` LXC template, usually linked under `./result`.

## Normalize to a Fixed Template Name

Use one stable filename so OpenTofu config does not need updates between builds.

```bash
TEMPLATE_NAME="ipk-eval-lxc.tar.xz"
ARTIFACT="$(find -L result -maxdepth 2 -type f -name '*.tar.xz' | head -n1)"
[ -n "$ARTIFACT" ] || { echo "No .tar.xz artifact found in ./result" >&2; exit 1; }
cp -f "$ARTIFACT" "./$TEMPLATE_NAME"
echo "Prepared: $TEMPLATE_NAME"
```

## Import to Proxmox (example)

Copy the built template to a Proxmox node:

```bash
chmod 600 ./keys/team_nesfit_ed25519
rsync -av --progress -e "ssh -i ./keys/team_nesfit_ed25519" \
  ./ipk-eval-lxc.tar.xz \
  root@anton7.fit.vutbr.cz:/var/lib/vz/template/cache/
```

Create a container from the template:

```bash
pct create <vmid> local:vztmpl/ipk-eval-lxc.tar.xz \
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
Current template reference is:

```json
"ostemplate": "local:vztmpl/ipk-eval-lxc.tar.xz"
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
