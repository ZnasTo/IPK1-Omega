{ ... }:
{
  perSystem =
    { config, ... }:
    {
      apps.run-vm-qemu = {
        type = "app";
        program = "${config.packages.run-vm-qemu}/bin/run-vm-qemu";
      };
    };
}
