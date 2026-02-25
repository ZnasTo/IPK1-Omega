{ ... }:
{
  perSystem =
    { pkgs, system, ... }:
    let
      linuxTargetSystem =
        if pkgs.lib.hasPrefix "aarch64-" system then
          "aarch64-linux"
        else if pkgs.lib.hasPrefix "x86_64-" system then
          "x86_64-linux"
        else
          "x86_64-linux";
    in
    {
      packages.generate-vm-docker = pkgs.writeShellApplication {
        name = "generate-vm-docker";
        runtimeInputs = [
          pkgs.coreutils
          pkgs.docker
        ];
        text = ''
          set -euo pipefail

          if [ "$(uname -s)" != "Darwin" ]; then
            echo "generate-vm-docker is intended for Darwin hosts." >&2
            echo "Use generate-vm directly on Linux." >&2
            exit 2
          fi

          format=''${1:-qcow}
          shift || true

          case "$format" in
            qcow|virtualbox|vmware) ;;
            *)
              echo "Usage: generate-vm-docker [qcow|virtualbox|vmware] [--flake-ref <ref>] [extra nix build args...]" >&2
              exit 2
              ;;
          esac

          flake_ref=""
          build_args=()
          while [ "$#" -gt 0 ]; do
            case "$1" in
              --flake-ref)
                shift || true
                flake_ref="''${1:-}"
                if [ -z "$flake_ref" ]; then
                  echo "--flake-ref requires a non-empty value." >&2
                  exit 2
                fi
                ;;
              *)
                build_args+=("$1")
                ;;
            esac
            shift || true
          done

          target="${linuxTargetSystem}"
          case "$target" in
            aarch64-linux) docker_platform="linux/arm64" ;;
            x86_64-linux) docker_platform="linux/amd64" ;;
            *)
              echo "Unsupported target: $target" >&2
              exit 2
              ;;
          esac

          if [ "$format" = "virtualbox" ] && [ "$target" != "x86_64-linux" ]; then
            echo "virtualbox images are only supported for x86_64-linux targets." >&2
            echo "Current target: $target" >&2
            exit 2
          fi

          dry_run=false
          for arg in "''${build_args[@]}"; do
            if [ "$arg" = "--dry-run" ]; then
              dry_run=true
              break
            fi
          done

          src="$PWD"
          local_source_mode=true
          nix_target=""
          if [ -n "$flake_ref" ]; then
            local_source_mode=false
            nix_target="$flake_ref#packages.$target.vm-$format"
          else
            if [ ! -f "$src/flake.nix" ]; then
              echo "Run this command from the ipk flake directory (missing $src/flake.nix)," >&2
              echo "or pass --flake-ref <ref>." >&2
              exit 2
            fi
            nix_target="path:/src/ipk#packages.$target.vm-$format"
          fi
          outdir="$PWD/result"
          container="ipk-vm-build-$$"

          cleanup() {
            docker rm -f "$container" >/dev/null 2>&1 || true
          }
          trap cleanup EXIT INT TERM

          docker pull nixos/nix:latest >/dev/null
          started=false
          for _ in 1 2 3; do
            docker rm -f "$container" >/dev/null 2>&1 || true
            if docker run -d \
              --name "$container" \
              --platform "$docker_platform" \
              nixos/nix:latest \
              sleep infinity >/dev/null; then
              started=true
              break
            fi
            sleep 2
          done
          if [ "$started" != true ]; then
            docker image rm -f nixos/nix:latest >/dev/null 2>&1 || true
            docker pull nixos/nix:latest >/dev/null
            for _ in 1 2 3; do
              docker rm -f "$container" >/dev/null 2>&1 || true
              if docker run -d \
                --name "$container" \
                --platform "$docker_platform" \
                nixos/nix:latest \
                sleep infinity >/dev/null; then
                started=true
                break
              fi
              sleep 2
            done
          fi
          if [ "$started" != true ]; then
            echo "Failed to start temporary nixos/nix container after 3 attempts." >&2
            echo "Try restarting Docker Desktop, then rerun." >&2
            exit 1
          fi

          if [ "$local_source_mode" = true ]; then
            docker exec "$container" sh -lc "mkdir -p /src/ipk"
            docker cp "$src/." "$container:/src/ipk"
          fi

          if [ "$dry_run" = true ]; then
            docker exec "$container" sh -lc \
              'exec /nix/var/nix/profiles/default/bin/nix build --extra-experimental-features "nix-command flakes" --option system-features "benchmark big-parallel nixos-test uid-range kvm" "$@"' \
              sh "$nix_target" "''${build_args[@]}"
            echo "Dry-run completed in temporary container."
            exit 0
          fi

          out_path="$(
            docker exec "$container" sh -lc \
              '/nix/var/nix/profiles/default/bin/nix build --extra-experimental-features "nix-command flakes" --option system-features "benchmark big-parallel nixos-test uid-range kvm" --no-link --print-out-paths "$@"' \
              sh "$nix_target" "''${build_args[@]}"
          )"

          if [ -z "$out_path" ]; then
            echo "Build succeeded but no output path was returned." >&2
            exit 1
          fi

          rm -rf "$outdir"
          mkdir -p "$outdir"

          artifact_path=""
          case "$format" in
            vmware) preferred_exts="vmdk img" ;;
            virtualbox) preferred_exts="ova" ;;
            qcow) preferred_exts="qcow2 img" ;;
          esac

          for ext in $preferred_exts; do
            artifact_path="$(
              docker exec "$container" sh -lc '
                out="$1"
                ext="$2"
                for f in "$out"/*."$ext"; do
                  [ -e "$f" ] || continue
                  printf "%s\n" "$f"
                  break
                done
              ' sh "$out_path" "$ext"
            )"
            if [ -n "$artifact_path" ]; then
              break
            fi
          done

          if [ -z "$artifact_path" ]; then
            artifact_path="$(
              docker exec "$container" sh -lc '
                out="$1"
                if [ -f "$out/nix-support/hydra-build-products" ]; then
                  read -r _ _ p < "$out/nix-support/hydra-build-products"
                  if [ -n "$p" ] && [ -e "$p" ]; then
                    printf "%s" "$p"
                  fi
                fi
              ' sh "$out_path"
            )"
          fi

          if [ -z "$artifact_path" ]; then
            artifact_path="$(
              docker exec "$container" sh -lc '
                out="$1"
                for f in "$out"/*; do
                  [ -e "$f" ] || continue
                  case "$f" in
                    */nix-support) continue ;;
                  esac
                  printf "%s\n" "$f"
                  break
                done
              ' sh "$out_path"
            )"
          fi
          if [ -z "$artifact_path" ]; then
            echo "Could not determine VM artifact path." >&2
            exit 1
          fi

          docker exec "$container" sh -lc 'chmod -R a+rX "$1"' sh "$artifact_path"
          docker cp "$container:$artifact_path" "$outdir/"
          chmod -R u+rwX "$outdir" >/dev/null 2>&1 || true

          echo "VM artifact copied to: $outdir"
        '';
      };
    };
}
