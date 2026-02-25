{ ... }:
{
  perSystem =
    { config, ... }:
    {
      apps.run-proxmox-lxc-deploy = {
        type = "app";
        program = "${config.packages.run-proxmox-lxc-deploy}/bin/run-proxmox-lxc-deploy";
      };
    };
}
