{ ... }:
{
  perSystem =
    { pkgs, ... }:
    {
      packages.run-vm-qemu = pkgs.writeShellApplication {
        name = "run-vm-qemu";
        runtimeInputs = [
          pkgs.coreutils
          pkgs.findutils
          pkgs.gawk
          pkgs.gnugrep
          pkgs.git
          pkgs.nix
          pkgs.qemu
        ];
        text = ''
                    set -euo pipefail

                    usage() {
                      code="''${1:-2}"
                      cat >&2 <<'EOF'
          Usage: run-vm-qemu [options]

          Builds qcow image (unless --no-build), prepares runtime overlay+OVMF, and starts QEMU.

          Options:
            --flake REF            Flake reference to use (default: local repo or upstream git URL)
            --no-build             Skip image build step
            --no-reset             Reuse existing runtime overlay and firmware vars if present
            --network MODE         MODE: nat (default) or bridge
            --bridge IFACE         Bridge interface for Linux bridge mode (default: br0)
            --memory MiB           VM memory in MiB (default: 2048)
            --smp N                Number of vCPUs (default: 2)
            -h, --help             Show this help
          EOF
                      exit "$code"
                    }

                    do_build=true
                    reset_runtime=true
                    flake_ref_override=""
                    network=nat
                    bridge_iface=br0
                    memory=2048
                    smp=2

                    while [ "$#" -gt 0 ]; do
                      case "$1" in
                        --flake)
                          shift || usage
                          flake_ref_override="''${1:-}"
                          ;;
                        --no-build) do_build=false ;;
                        --no-reset) reset_runtime=false ;;
                        --network)
                          shift || usage
                          network="''${1:-}"
                          ;;
                        --bridge)
                          shift || usage
                          bridge_iface="''${1:-}"
                          ;;
                        --memory)
                          shift || usage
                          memory="''${1:-}"
                          ;;
                        --smp)
                          shift || usage
                          smp="''${1:-}"
                          ;;
                        -h|--help) usage 0 ;;
                        *) echo "Unknown option: $1" >&2; usage ;;
                      esac
                      shift || true
                    done

                    case "$network" in
                      nat|bridge) ;;
                      *) echo "--network must be 'nat' or 'bridge'" >&2; exit 2 ;;
                    esac

                    if ! printf "%s" "$memory" | grep -Eq '^[0-9]+$'; then
                      echo "--memory must be a positive integer (MiB)" >&2
                      exit 2
                    fi
                    if ! printf "%s" "$smp" | grep -Eq '^[0-9]+$'; then
                      echo "--smp must be a positive integer" >&2
                      exit 2
                    fi
                    [ "$memory" -gt 0 ] || { echo "--memory must be > 0" >&2; exit 2; }
                    [ "$smp" -gt 0 ] || { echo "--smp must be > 0" >&2; exit 2; }

                    host_os="$(uname -s)"
                    is_wsl=false
                    if [ -r /proc/sys/kernel/osrelease ] && grep -qi microsoft /proc/sys/kernel/osrelease; then
                      is_wsl=true
                    fi

                    if [ -n "$flake_ref_override" ]; then
                      flake_ref="$flake_ref_override"
                    else
                      flake_root=""
                      if [ -f "$PWD/flake.nix" ]; then
                        flake_root="$PWD"
                      elif git_root="$(git rev-parse --show-toplevel 2>/dev/null)"; then
                        if [ -f "$git_root/flake.nix" ]; then
                          flake_root="$git_root"
                        fi
                      fi
                      if [ -n "$flake_root" ]; then
                        flake_ref="path:$flake_root"
                      else
                        flake_ref="git+https://git.fit.vutbr.cz/NESFIT/dev-envs.git"
                      fi
                    fi

                    case "$host_os" in
                      Linux|Darwin) ;;
                      *)
                        echo "Unsupported host OS: $host_os" >&2
                        echo "Supported hosts: Linux, macOS, and WSL2 (Linux)." >&2
                        exit 2
                        ;;
                    esac

                    if [ "$is_wsl" = true ] && [ "$network" = bridge ]; then
                      echo "Bridge mode is not supported in WSL2. Use --network nat." >&2
                      exit 2
                    fi

                    if [ "$do_build" = true ]; then
                      if [ "$host_os" = Darwin ]; then
                        echo "Building qcow image via generate-vm-docker..."
                        case "$flake_ref" in
                          path:*)
                            nix run "$flake_ref#generate-vm-docker" -- qcow
                            ;;
                          *)
                            nix run "$flake_ref#generate-vm-docker" -- qcow --flake-ref "$flake_ref"
                            ;;
                        esac
                      else
                        case "$(uname -m)" in
                          x86_64) linux_target_system=x86_64-linux ;;
                          aarch64|arm64) linux_target_system=aarch64-linux ;;
                          *)
                            echo "Unsupported Linux architecture: $(uname -m)" >&2
                            exit 2
                            ;;
                        esac
                        echo "Building qcow image via packages.$linux_target_system.vm-qcow..."
                        nix build "$flake_ref#packages.$linux_target_system.vm-qcow"
                      fi
                    fi

                    image="$(find -L result -maxdepth 2 -type f -name '*.qcow2' | head -n1)"
                    if [ -z "$image" ]; then
                      echo "No .qcow2 image found under ./result" >&2
                      if [ "$do_build" = false ]; then
                        echo "Run without --no-build, or build first via generate-vm/generate-vm-docker." >&2
                      fi
                      exit 1
                    fi
                    case "$image" in
                      /*) ;;
                      *) image="$PWD/$image" ;;
                    esac

                    case "$image" in
                      *-aarch64-linux.qcow2)
                        guest_arch=aarch64
                        qemu_bin=qemu-system-aarch64
                        machine=virt
                        cpu=cortex-a72
                        fw_code_pattern='AAVMF_CODE*.fd'
                        fw_vars_pattern='AAVMF_VARS*.fd'
                        ;;
                      *-x86_64-linux.qcow2)
                        guest_arch=x86_64
                        qemu_bin=qemu-system-x86_64
                        machine=q35
                        cpu=max
                        fw_code_pattern='OVMF_CODE*.fd'
                        fw_vars_pattern='OVMF_VARS*.fd'
                        ;;
                      *)
                        echo "Could not infer guest architecture from image: $image" >&2
                        exit 1
                        ;;
                    esac

                    mkdir -p .vm
                    run_image=".vm/run-$guest_arch.qcow2"
                    fw_vars=".vm/FW_VARS-$guest_arch.fd"
                    rm -f ".vm/"*.lck >/dev/null 2>&1 || true

                    if [ "$reset_runtime" = true ] || [ ! -f "$run_image" ]; then
                      rm -f "$run_image"
                      qemu-img create -f qcow2 -F qcow2 -b "$image" "$run_image" >/dev/null
                    fi

                    firmware_args=()
                    if [ "$host_os" = Darwin ]; then
                      qemu_path="$(command -v "$qemu_bin")"
                      qemu_prefix="''${qemu_path%/bin/*}"
                      qemu_share="$qemu_prefix/share/qemu"
                      case "$guest_arch" in
                        x86_64)
                          fw_code_candidates=(
                            "$qemu_share/edk2-x86_64-code.fd"
                            "$qemu_share/edk2-i386-code.fd"
                            "$qemu_share/edk2-x86_64-secure-code.fd"
                            "$qemu_share/edk2-i386-secure-code.fd"
                          )
                          fw_vars_candidates=(
                            "$qemu_share/edk2-x86_64-vars.fd"
                            "$qemu_share/edk2-i386-vars.fd"
                          )
                          ;;
                        aarch64)
                          fw_code_candidates=(
                            "$qemu_share/edk2-aarch64-code.fd"
                            "$qemu_share/edk2-arm-code.fd"
                          )
                          fw_vars_candidates=(
                            "$qemu_share/edk2-aarch64-vars.fd"
                            "$qemu_share/edk2-arm-vars.fd"
                          )
                          ;;
                        *) echo "Unsupported guest arch: $guest_arch" >&2; exit 1 ;;
                      esac
                      fw_code=""
                      fw_vars_tpl=""
                      for candidate in "''${fw_code_candidates[@]}"; do
                        if [ -f "$candidate" ]; then
                          fw_code="$candidate"
                          break
                        fi
                      done
                      for candidate in "''${fw_vars_candidates[@]}"; do
                        if [ -f "$candidate" ]; then
                          fw_vars_tpl="$candidate"
                          break
                        fi
                      done
                      if [ -z "$fw_code" ]; then
                        echo "Could not find EDK2 CODE firmware in $qemu_share for $guest_arch." >&2
                        echo "Tried code candidates:" >&2
                        for candidate in "''${fw_code_candidates[@]}"; do
                          echo "  $candidate" >&2
                        done
                        echo "Available EDK2 files:" >&2
                        find "$qemu_share" -maxdepth 1 -type f -name 'edk2-*.fd' -print | awk '{print "  " $0}' >&2 || true
                        exit 1
                      fi
                      if [ -z "$fw_vars_tpl" ]; then
                        echo "Could not find EDK2 VARS template in $qemu_share for $guest_arch." >&2
                        echo "Tried vars candidates:" >&2
                        for candidate in "''${fw_vars_candidates[@]}"; do
                          echo "  $candidate" >&2
                        done
                        echo "Available EDK2 files:" >&2
                        find "$qemu_share" -maxdepth 1 -type f -name 'edk2-*.fd' -print | awk '{print "  " $0}' >&2 || true
                        exit 1
                      fi
                      if [ "$reset_runtime" = true ] || [ ! -f "$fw_vars" ]; then
                        cp -f "$fw_vars_tpl" "$fw_vars"
                      fi
                      chmod u+rw "$fw_vars" "$run_image" >/dev/null 2>&1 || true
                      firmware_args=(-drive "if=pflash,format=raw,readonly=on,file=$fw_code" -drive "if=pflash,format=raw,file=$fw_vars")
                    else
                      ovmf_path="${if pkgs.stdenv.isDarwin then "/dev/null" else pkgs.OVMF.fd}"
                      ovmf_code="$(find "$ovmf_path/FV" -maxdepth 1 -type f -name "$fw_code_pattern" | head -n1)"
                      ovmf_vars_tpl="$(find "$ovmf_path/FV" -maxdepth 1 -type f -name "$fw_vars_pattern" | head -n1)"
                      [ -n "$ovmf_code" ] || { echo "$fw_code_pattern not found in $ovmf_path/FV" >&2; exit 1; }
                      [ -n "$ovmf_vars_tpl" ] || { echo "$fw_vars_pattern not found in $ovmf_path/FV" >&2; exit 1; }
                      if [ "$reset_runtime" = true ] || [ ! -f "$fw_vars" ]; then
                        cp -f "$ovmf_vars_tpl" "$fw_vars"
                      fi
                      chmod u+rw "$fw_vars" "$run_image" >/dev/null 2>&1 || true
                      firmware_args=(-drive "if=pflash,format=raw,readonly=on,file=$ovmf_code" -drive "if=pflash,format=raw,file=$fw_vars")
                    fi

                    accel_args=()
                    case "$host_os" in
                      Linux) accel_args=(-accel kvm -accel tcg) ;;
                      Darwin) accel_args=(-accel hvf -accel tcg) ;;
                      *) accel_args=(-accel tcg) ;;
                    esac

                    net_args=()
                    case "$network" in
                      nat)
                        net_args=(-netdev "user,id=n1,hostfwd=tcp::2222-:22" -device "virtio-net-pci,netdev=n1")
                        ;;
                      bridge)
                        if [ "$host_os" = Darwin ]; then
                          if [ "''${EUID:-$(id -u)}" -ne 0 ]; then
                            echo "Bridge mode on macOS requires sudo (vmnet-bridged)." >&2
                            exit 1
                          fi
                          route_cmd=""
                          if command -v route >/dev/null 2>&1; then
                            route_cmd="$(command -v route)"
                          elif [ -x /sbin/route ]; then
                            route_cmd=/sbin/route
                          elif [ -x /usr/sbin/route ]; then
                            route_cmd=/usr/sbin/route
                          fi
                          [ -n "$route_cmd" ] || { echo "Could not find route command on macOS." >&2; exit 1; }
                          primary_if="$("$route_cmd" -n get default 2>/dev/null | awk '/interface:/{print $2; exit}')"
                          [ -n "$primary_if" ] || { echo "Could not detect primary interface on macOS." >&2; exit 1; }
                          net_args=(-nic "vmnet-bridged,ifname=$primary_if,model=virtio-net-pci")
                        else
                          [ -e "/sys/class/net/$bridge_iface" ] || {
                            echo "Bridge interface '$bridge_iface' does not exist." >&2
                            echo "Create it first or use --network nat." >&2
                            exit 1
                          }
                          if [ ! -r /etc/qemu/bridge.conf ] || ! grep -Eq "^[[:space:]]*allow[[:space:]]+$bridge_iface([[:space:]]|$)" /etc/qemu/bridge.conf; then
                            echo "Bridge mode requires /etc/qemu/bridge.conf with: allow $bridge_iface" >&2
                            echo "Use --network nat, or configure bridge helper permissions." >&2
                            exit 1
                          fi
                          net_args=(-netdev "bridge,id=n1,br=$bridge_iface" -device "virtio-net-pci,netdev=n1")
                        fi
                        ;;
                    esac

                    echo "Starting VM"
                    echo "  image:    $image"
                    echo "  runImage: $run_image"
                    echo "  arch:     $guest_arch"
                    echo "  network:  $network"
                    if [ "$network" = nat ]; then
                      echo "  ssh:      ssh -p 2222 student@localhost"
                    fi

                    exec "$qemu_bin" \
                      "''${accel_args[@]}" \
                      -m "$memory" \
                      -smp "$smp" \
                      -machine "$machine" \
                      -cpu "$cpu" \
                      "''${firmware_args[@]}" \
                      -drive "file=$run_image,if=virtio,format=qcow2" \
                      "''${net_args[@]}" \
                      -display none -serial mon:stdio
        '';
      };
    };
}
