{ ... }:
{
  perSystem =
    { config, ... }:
    {
      apps.generate-vm = {
        type = "app";
        program = "${config.packages.generate-vm}/bin/generate-vm";
      };
    };
}
