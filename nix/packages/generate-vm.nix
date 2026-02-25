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
      packages.generate-vm = pkgs.writeShellApplication {
        name = "generate-vm";
        runtimeInputs = [ pkgs.nix ];
        text = ''
          format=''${1:-qcow}
          shift || true

          case "$format" in
            qcow|virtualbox|vmware|proxmox-lxc) ;;
            *)
              echo "Usage: generate-vm [qcow|virtualbox|vmware|proxmox-lxc]" >&2
              exit 2
              ;;
          esac

          ${pkgs.lib.optionalString (linuxTargetSystem != "x86_64-linux") ''
            if [ "$format" = "virtualbox" ]; then
              echo "virtualbox images are only supported for x86_64-linux targets." >&2
              echo "Current target: ${linuxTargetSystem}" >&2
              exit 2
            fi
            if [ "$format" = "proxmox-lxc" ]; then
              echo "proxmox-lxc images are only supported for x86_64-linux targets." >&2
              echo "Current target: ${linuxTargetSystem}" >&2
              exit 2
            fi
          ''}

          exec nix build "${../..}#packages.${linuxTargetSystem}.vm-$format" "$@"
        '';
      };
    };
}
