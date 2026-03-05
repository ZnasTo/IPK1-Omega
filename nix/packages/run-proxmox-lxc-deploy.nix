{ ... }:
{
  perSystem =
    { pkgs, ... }:
    {
      packages.run-proxmox-lxc-deploy = pkgs.writeShellApplication {
        name = "run-proxmox-lxc-deploy";
        runtimeInputs = [
          pkgs.coreutils
          pkgs.findutils
          pkgs.gnugrep
          pkgs.git
          pkgs.nix
          pkgs.openssh
          pkgs.rsync
        ];
        text = ''
                    set -euo pipefail

                    usage() {
                      code="''${1:-2}"
                      cat >&2 <<'EOF'
          Usage: run-proxmox-lxc-deploy [options]

          Builds role-specific Proxmox LXC templates, prepares fixed template files,
          rsyncs them to Proxmox,
          then runs OpenTofu deployment from evaluation/lxc.tf.json.

          Options:
            --flake REF            Flake reference to use for image build
            --student-template NAME  Local student template filename (default: ipk-eval-lxc-student.tar.xz)
            --target-template NAME   Local target template filename (default: ipk-eval-lxc-target.tar.xz)
            --ssh-key PATH         SSH private key for rsync (default: ./keys/team_nesfit_ed25519)
            --remote-user USER     Proxmox SSH user (default: root)
            --remote-host HOST     Proxmox SSH host (default: anton7.fit.vutbr.cz)
            --remote-path PATH     Remote template cache path (default: /var/lib/vz/template/cache/)
            --tofu-dir DIR         OpenTofu config dir (default: ./evaluation)
            --tofu-action ACTION   apply|plan|destroy|redeploy|none (default: apply; destroy skips build/rsync)
            --tofu-parallelism N   OpenTofu parallelism (default: 2)
            --auto-approve         Pass -auto-approve for apply/destroy
            --no-build             Skip nix build
            --no-rsync             Skip rsync upload
            -h, --help             Show this help
          EOF
                      exit "$code"
                    }

                    flake_ref_override=""
                    student_template_name="ipk-eval-lxc-student.tar.xz"
                    target_template_name="ipk-eval-lxc-target.tar.xz"
                    ssh_key="./keys/team_nesfit_ed25519"
                    remote_user="root"
                    remote_host="anton7.fit.vutbr.cz"
                    remote_path="/var/lib/vz/template/cache/"
                    tofu_dir="./evaluation"
                    tofu_action="apply"
                    tofu_parallelism=2
                    auto_approve=false
                    do_build=true
                    do_rsync=true

                    while [ "$#" -gt 0 ]; do
                      case "$1" in
                        --flake) shift || usage; flake_ref_override="''${1:-}" ;;
                        --student-template) shift || usage; student_template_name="''${1:-}" ;;
                        --target-template) shift || usage; target_template_name="''${1:-}" ;;
                        --ssh-key) shift || usage; ssh_key="''${1:-}" ;;
                        --remote-user) shift || usage; remote_user="''${1:-}" ;;
                        --remote-host) shift || usage; remote_host="''${1:-}" ;;
                        --remote-path) shift || usage; remote_path="''${1:-}" ;;
                        --tofu-dir) shift || usage; tofu_dir="''${1:-}" ;;
                        --tofu-action) shift || usage; tofu_action="''${1:-}" ;;
                        --tofu-parallelism) shift || usage; tofu_parallelism="''${1:-}" ;;
                        --auto-approve) auto_approve=true ;;
                        --no-build) do_build=false ;;
                        --no-rsync) do_rsync=false ;;
                        -h|--help) usage 0 ;;
                        *) echo "Unknown option: $1" >&2; usage ;;
                      esac
                      shift || true
                    done

                    case "$tofu_action" in
                      apply|plan|destroy|redeploy|none) ;;
                      *) echo "--tofu-action must be one of: apply|plan|destroy|redeploy|none" >&2; exit 2 ;;
                    esac
                    if ! printf "%s" "$tofu_parallelism" | grep -Eq '^[0-9]+$'; then
                      echo "--tofu-parallelism must be a positive integer" >&2
                      exit 2
                    fi
                    [ "$tofu_parallelism" -gt 0 ] || {
                      echo "--tofu-parallelism must be > 0" >&2
                      exit 2
                    }

                    if [ "$tofu_action" = destroy ]; then
                      if [ "$do_build" = true ]; then
                        echo "Skipping build for --tofu-action destroy."
                        do_build=false
                      fi
                      if [ "$do_rsync" = true ]; then
                        echo "Skipping rsync for --tofu-action destroy."
                        do_rsync=false
                      fi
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

                    if [ "$do_build" = true ] || [ "$do_rsync" = true ]; then
                      if [ "$do_build" = true ]; then
                        echo "Building vm-proxmox-lxc-student..."
                        nix build "$flake_ref#packages.x86_64-linux.vm-proxmox-lxc-student"
                        student_artifact="$(find -L result -maxdepth 2 -type f -name '*.tar.xz' | head -n1)"
                        [ -n "$student_artifact" ] || {
                          echo "No student .tar.xz artifact found in ./result" >&2
                          exit 1
                        }
                        cp -f "$student_artifact" "$student_template_name"
                        echo "Prepared local student template: $student_template_name"

                        echo "Building vm-proxmox-lxc-target..."
                        nix build "$flake_ref#packages.x86_64-linux.vm-proxmox-lxc-target"
                        target_artifact="$(find -L result -maxdepth 2 -type f -name '*.tar.xz' | head -n1)"
                        [ -n "$target_artifact" ] || {
                          echo "No target .tar.xz artifact found in ./result" >&2
                          exit 1
                        }
                        cp -f "$target_artifact" "$target_template_name"
                        echo "Prepared local target template: $target_template_name"
                      fi

                      if [ "$do_rsync" = true ]; then
                        [ -f "$ssh_key" ] || { echo "SSH key not found: $ssh_key" >&2; exit 1; }
                        [ -f "$student_template_name" ] || {
                          echo "Student template not found: $student_template_name (run without --no-build, or provide file)" >&2
                          exit 1
                        }
                        [ -f "$target_template_name" ] || {
                          echo "Target template not found: $target_template_name (run without --no-build, or provide file)" >&2
                          exit 1
                        }
                        chmod 600 "$ssh_key" || true
                        echo "Uploading templates via rsync..."
                        rsync -av --progress -e "ssh -i $ssh_key" \
                          "$student_template_name" \
                          "$target_template_name" \
                          "$remote_user@$remote_host:$remote_path"
                      fi
                    fi

                    if [ "$tofu_action" = "none" ]; then
                      echo "Skipping OpenTofu (--tofu-action none)."
                      exit 0
                    fi

                    [ -d "$tofu_dir" ] || { echo "OpenTofu dir not found: $tofu_dir" >&2; exit 1; }
                    [ -f "$tofu_dir/lxc.tf.json" ] || {
                      echo "Expected config not found: $tofu_dir/lxc.tf.json" >&2
                      exit 1
                    }

                    echo "Running OpenTofu init..."
                    nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" init

                    case "$tofu_action" in
                      plan)
                        nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" plan -parallelism="$tofu_parallelism"
                        ;;
                      apply)
                        nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" plan -parallelism="$tofu_parallelism"
                        if [ "$auto_approve" = true ]; then
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" apply -parallelism="$tofu_parallelism" -auto-approve
                        else
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" apply -parallelism="$tofu_parallelism"
                        fi
                        ;;
                      destroy)
                        if [ "$auto_approve" = true ]; then
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" destroy -parallelism="$tofu_parallelism" -auto-approve
                        else
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" destroy -parallelism="$tofu_parallelism"
                        fi
                        ;;
                      redeploy)
                        if [ "$auto_approve" = true ]; then
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" destroy -parallelism="$tofu_parallelism" -auto-approve
                        else
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" destroy -parallelism="$tofu_parallelism"
                        fi
                        nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" plan -parallelism="$tofu_parallelism"
                        if [ "$auto_approve" = true ]; then
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" apply -parallelism="$tofu_parallelism" -auto-approve
                        else
                          nix shell nixpkgs#opentofu -c tofu -chdir="$tofu_dir" apply -parallelism="$tofu_parallelism"
                        fi
                        ;;
                    esac
        '';
      };
    };
}
