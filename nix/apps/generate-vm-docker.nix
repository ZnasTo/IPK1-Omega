{ ... }:
{
  perSystem =
    { config, ... }:
    {
      apps.generate-vm-docker = {
        type = "app";
        program = "${config.packages.generate-vm-docker}/bin/generate-vm-docker";
      };
    };
}
