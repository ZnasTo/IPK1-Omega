{ ... }:
{
  perSystem =
    { pkgs, ... }:
    let
      dotnet = pkgs.dotnetCorePackages.dotnet_10.sdk;
    in
    {
      devShells.csharp = pkgs.mkShell.override { stdenv = pkgs.stdenvNoCC; } rec {
        packages = [ dotnet ];
        buildInputs = [ pkgs.libpcap ];
        shellHook = ''
          export DOTNET_ROOT="${dotnet.unwrapped}/share/dotnet"
          export LD_LIBRARY_PATH="${dotnet.icu}/lib:${pkgs.lib.makeLibraryPath buildInputs}"
          unset DOTNET_SKIP_FIRST_TIME_EXPERIENCE
        '';
      };
    };
}
