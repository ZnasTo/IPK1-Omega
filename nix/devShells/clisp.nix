{ ... }:
{
  perSystem =
    { pkgs, ... }:
    let
      sbcl = pkgs.lispPackages_new.sbclWithPackages (p: [
        p.slynk
        p.alexandria
        p.clingon
        p.iterate
        p.lisp-unit2
        p.str
        p.usocket
      ]);
    in
    {
      devShells.clisp = pkgs.mkShell.override { stdenv = pkgs.stdenvNoCC; } {
        propagatedBuildInputs = [ sbcl ];
      };
    };
}
