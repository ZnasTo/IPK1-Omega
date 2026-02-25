{ inputs, ... }:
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
      supportsVirtualBox = linuxTargetSystem == "x86_64-linux";

      vmModule =
        { pkgs, ... }:
        {
          system.stateVersion = "25.11";

          networking.hostName = "ipk-test";
          time.timeZone = "UTC";

          nix.settings.experimental-features = [
            "nix-command"
            "flakes"
          ];

          users.users.student = {
            isNormalUser = true;
            initialPassword = "student";
            extraGroups = [ "wheel" ];
          };
          security.sudo.wheelNeedsPassword = false;

          services.openssh = {
            enable = true;
            settings = {
              PasswordAuthentication = true;
              PermitRootLogin = "no";
            };
          };

          documentation = {
            enable = false;
            info.enable = false;
            man.enable = false;
          };

          environment.systemPackages = with pkgs; [
            git
            gnumake
            gcc
            pkg-config
            libpcap
            libnet
          ];
        };
    in
    {
      packages = pkgs.lib.mkIf pkgs.stdenv.isLinux (
        {
          vm-qcow =
            (inputs.nixpkgs.lib.nixosSystem {
              system = linuxTargetSystem;
              modules = [
                vmModule
                "${inputs.nixpkgs}/nixos/modules/virtualisation/disk-image.nix"
              ];
            }).config.system.build.image;

          vm-vmware =
            (inputs.nixpkgs.lib.nixosSystem {
              system = linuxTargetSystem;
              modules = [
                vmModule
                "${inputs.nixpkgs}/nixos/modules/virtualisation/vmware-image.nix"
              ];
            }).config.system.build.image;
        }
        // pkgs.lib.optionalAttrs supportsVirtualBox {
          vm-virtualbox =
            (inputs.nixpkgs.lib.nixosSystem {
              system = linuxTargetSystem;
              modules = [
                vmModule
                "${inputs.nixpkgs}/nixos/modules/virtualisation/virtualbox-image.nix"
              ];
            }).config.system.build.image;
        }
      );
    };
}
