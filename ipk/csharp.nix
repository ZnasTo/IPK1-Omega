{
  lib,
  mkShell,
  stdenvNoCC,
  dotnetCorePackages,
  libpcap,
}: let
  dotnet = dotnetCorePackages.dotnet_10.sdk;
in
  mkShell.override
  {stdenv = stdenvNoCC;}
  rec {
    packages = [dotnet];
    buildInputs = [libpcap];
    shellHook = ''
      export DOTNET_ROOT="${dotnet.unwrapped}/share/dotnet"
      export LD_LIBRARY_PATH="${dotnet.icu}/lib:${lib.makeLibraryPath buildInputs}"
      unset DOTNET_SKIP_FIRST_TIME_EXPERIENCE
    '';
  }
