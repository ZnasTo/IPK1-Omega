{ inputs, ... }:
let
  lib = inputs.nixpkgs.lib;
  proxmoxLxcModulePath = "${inputs.nixpkgs}/nixos/modules/virtualisation/proxmox-lxc.nix";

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
      programs.nix-ld.enable = true;

      # Keep boot logs visible when running QEMU with serial console.
      boot.kernelParams = [
        "console=tty0"
        "console=ttyS0,115200n8"
      ];
      boot.initrd.availableKernelModules = [
        "ahci"
        "sd_mod"
        "virtio_pci"
        "virtio_blk"
        "virtio_scsi"
      ];

      users.users.root.initialPassword = "root4lab";

      users.users.student = {
        isNormalUser = true;
        initialPassword = "student4lab";
        extraGroups = [ "wheel" ];
      };
      security.sudo.wheelNeedsPassword = false;

      services.openssh = {
        enable = true;
        settings = {
          AllowTcpForwarding = true;
          AllowAgentForwarding = true;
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
        curl
        wget
        unzip
        zip
        gnutar
        gzip
        xz
        which
        gnugrep
        gnused
        procps
        gnumake
        gcc
        pkg-config
        libpcap
        libnet
      ];
    };

  studentRoleModule = {
    networking.hostName = "ipk-student";
    networking.interfaces.eth1 = {
      ipv4.addresses = [
        {
          address = "192.168.56.201";
          prefixLength = 24;
        }
      ];
      ipv6.addresses = [
        {
          address = "fd00:1::201";
          prefixLength = 64;
        }
      ];
    };
  };

  targetRoleModule = {
    networking.hostName = "ipk-target";
    networking.interfaces.eth1 = {
      ipv4.addresses = [
        {
          address = "192.168.56.102";
          prefixLength = 24;
        }
        {
          address = "192.168.56.129";
          prefixLength = 24;
        }
        {
          address = "192.168.56.130";
          prefixLength = 24;
        }
        {
          address = "192.168.56.202";
          prefixLength = 24;
        }
      ];
      ipv6.addresses = [
        {
          address = "fd00:1::101";
          prefixLength = 64;
        }
        {
          address = "fd00:1::11d";
          prefixLength = 64;
        }
        {
          address = "fd00:1::11e";
          prefixLength = 64;
        }
        {
          address = "fd00:1::152";
          prefixLength = 64;
        }
        {
          address = "fd00:1::202";
          prefixLength = 64;
        }
      ];
    };
  };

  proxmoxRoleModule = {
    users.users.student.openssh.authorizedKeys.keyFiles = [
      ../../keys/team_nesfit_ed25519.pub
      ../../keys/vondracek.pub
    ];
    proxmoxLXC = {
      enable = true;
      manageNetwork = false;
      manageHostName = false;
      privileged = false;
    };
    services.openssh.settings = {
      PasswordAuthentication = lib.mkForce false;
      KbdInteractiveAuthentication = lib.mkForce false;
    };
  };

  mkRoleProxmoxConfig =
    system: roleModule:
    lib.nixosSystem {
      inherit system;
      modules = [
        vmModule
        roleModule
        proxmoxRoleModule
        proxmoxLxcModulePath
      ];
    };
in
{
  flake.nixosConfigurations = {
    student = mkRoleProxmoxConfig "x86_64-linux" studentRoleModule;
    target = mkRoleProxmoxConfig "x86_64-linux" targetRoleModule;
  };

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
      supportsProxmoxLXC = linuxTargetSystem == "x86_64-linux";
    in
    {
      packages = pkgs.lib.mkIf pkgs.stdenv.isLinux (
        {
          vm-qcow =
            (inputs.nixpkgs.lib.nixosSystem {
              system = linuxTargetSystem;
              modules = [
                vmModule
                ({ lib, ... }: {
                  virtualisation.diskSize = lib.mkForce (8 * 1024);
                })
                "${inputs.nixpkgs}/nixos/modules/virtualisation/disk-image.nix"
              ];
            }).config.system.build.image;

          vm-vmware =
            (inputs.nixpkgs.lib.nixosSystem {
              system = linuxTargetSystem;
              modules = [
                vmModule
                ({ lib, ... }: {
                  vmware.baseImageSize = lib.mkForce (12 * 1024);
                })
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
                ({ lib, ... }: {
                  virtualisation.diskSize = lib.mkForce (12 * 1024);
                  virtualbox.baseImageFreeSpace = lib.mkForce (4 * 1024);
                })
                "${inputs.nixpkgs}/nixos/modules/virtualisation/virtualbox-image.nix"
              ];
            }).config.system.build.image;
        }
        // pkgs.lib.optionalAttrs supportsProxmoxLXC {
          vm-proxmox-lxc = (mkRoleProxmoxConfig linuxTargetSystem studentRoleModule).config.system.build.image;
          vm-proxmox-lxc-student = (mkRoleProxmoxConfig linuxTargetSystem studentRoleModule).config.system.build.image;
          vm-proxmox-lxc-target = (mkRoleProxmoxConfig linuxTargetSystem targetRoleModule).config.system.build.image;
        }
      );
    };
}
