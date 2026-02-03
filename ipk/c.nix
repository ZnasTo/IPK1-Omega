{
  mkShell,
  pkg-config,
  libpcap,
  libnet,
  valgrind,
  gdb,
  clang,
  lib,
  stdenv,
}:
mkShell {
  buildInputs = [
    libpcap
    libnet
  ];

  packages =
    [
      gdb
      clang
    ]
    ++ lib.optional (!stdenv.isDarwin) valgrind;
}
