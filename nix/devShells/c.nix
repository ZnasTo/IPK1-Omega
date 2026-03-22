{ ... }:
{
  perSystem =
    { pkgs, ... }:
    {
      devShells.c = pkgs.mkShell {
        buildInputs = [
          pkgs.libpcap
          pkgs.libnet
        ];

        packages =
          [
            pkgs.gdb
            pkgs.clang
          ]
          ++ pkgs.lib.optional (!pkgs.stdenv.isDarwin) pkgs.valgrind;
      };
    };
}
