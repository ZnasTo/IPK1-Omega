{
  description = "IPK Developer Environment";

  inputs = {
    nixpkgs.url = "github:NixOS/nixpkgs/nixos-25.11";
    nixpkgs-unstable.url = "github:NixOS/nixpkgs/nixos-unstable";

    haumea.url = "github:nix-community/haumea";
    flake-parts.url = "github:hercules-ci/flake-parts";
    treefmt-nix.url = "github:numtide/treefmt-nix";
  };

  outputs = inputs:
    let
      inherit (inputs.nixpkgs) lib;
      h = inputs.haumea.lib;
    in
    inputs.flake-parts.lib.mkFlake { inherit inputs; } {
      imports =
        [
          inputs.treefmt-nix.flakeModule
        ]
        ++ (lib.collect builtins.isPath (h.load {
          src = ./nix;
          loader = h.loaders.path;
        }));

      systems = [
        "x86_64-linux"
        "aarch64-linux"
        "x86_64-darwin"
        "aarch64-darwin"
      ];

      perSystem =
        { system, ... }:
        {
          _module.args = {
            pkgs = import inputs.nixpkgs {
              inherit system;
              config.allowUnfree = true;
            };
          };

          treefmt = {
            projectRootFile = "flake.nix";
            programs.nixpkgs-fmt.enable = true;
          };
        };
    };
}
