{ ... }:
{
  perSystem =
    { pkgs, config, ... }:
    {
      packages =
        if pkgs.stdenv.isLinux then
          { default = config.packages.vm-qcow; }
        else if pkgs.stdenv.isDarwin then
          { default = config.packages.generate-vm; }
        else
          { };
    };
}
