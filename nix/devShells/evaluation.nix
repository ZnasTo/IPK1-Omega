{ ... }:
{
  perSystem =
    { pkgs, ... }:
    {
      devShells.evaluation-student = pkgs.mkShell.override { stdenv = pkgs.stdenvNoCC; } {
        packages = [ pkgs.nmap ];
      };

      devShells.evaluation-target = pkgs.mkShell.override { stdenv = pkgs.stdenvNoCC; } {
        packages = [
          pkgs.nmap
          pkgs.yq
          pkgs.python312
          pkgs.python312Packages.pip
        ];
      };
    };
}
