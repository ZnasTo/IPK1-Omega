{
  mkShell,
  pkg-config,
  libpcap,
  libnet,
  valgrind,
  gdb,
  clang,
}:
mkShell {
  buildInputs = [
    libpcap
    libnet
  ];

  packages = [
    valgrind
    gdb
    clang
  ];
}
