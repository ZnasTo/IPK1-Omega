# Adding a New Dev Shell

This directory contains flake modules that define `devShells.<name>`.
Each `*.nix` file is auto-loaded by `flake.nix` (via Haumea), so you only need to add a new file here.
It is permitted, and highly recommended, to use an LLM coding agent to help create or modify dev shells (recommended: Codex CLI, GitHub Copilot Chat, Cursor, or Claude Code).

## 1. Create a new module file

Create `nix/devShells/<language>.nix` (for example `rust.nix`).

Use this template:

```nix
{ ... }:
{
  perSystem =
    { pkgs, ... }:
    {
      devShells.<language> = pkgs.mkShell.override { stdenv = pkgs.stdenvNoCC; } {
        packages = [
          # CLI tools, compilers, SDKs
          # pkgs.<tool>
        ];

        buildInputs = [
          # Native/system libraries if needed by build/linking
          # pkgs.<lib>
        ];

        shellHook = ''
          # Optional environment setup
        '';
      };
    };
}
```

## 2. Pick the shell name

Use a short, stable name because users enter it directly:

```bash
nix develop .#<language>
```

## 3. Add only required tools

- Put developer tools/CLIs into `packages`.
- Put link-time/runtime native libs into `buildInputs`.
- Prefer pinned packages from `pkgs` instead of ad-hoc installers.

## 4. Validate locally

```bash
nix flake show --all-systems | rg "devShells\\..*\\.<language>"
nix develop .#<language> -c sh -lc 'command -v <tool>'
```

- `rg` is ripgrep (fast recursive text search), 
- `sh -lc` runs the given command in a login shell so standard shell environment initialization is applied,
- `command -v <tool>` checks whether the tool is in `PATH` and prints the resolved executable path.

## 5. Document usage

Update the top-level [README.md](../../README.md).

## 6. Find packages and libraries

Use the Nix package search:

- Web UI: https://search.nixos.org/packages
- CLI:

```bash
nix search nixpkgs <name>
```

Useful checks:

```bash
# Verify the package provides the expected binary
nix shell nixpkgs#<attr> -c sh -lc 'command -v <binary>'
```

How to decide placement:

- Put tools you execute directly (`gcc`, `dotnet`, `nmap`, `yq`) into `packages`.
- Put native libraries used for linking/runtime (`libpcap`, `openssl`, `zlib`) into `buildInputs`.

## 7. Recommendations for Coding Agents

- Reuse patterns from existing modules (`c.nix`, `clisp.nix`, `csharp.nix`, `evaluation.nix`) before introducing new structure.
- Keep edits minimal and scoped; avoid touching unrelated dev shells or docs.
- Prefer deterministic Nix packages from `pkgs`; do not install tools via curl/bash in `shellHook`.
- Keep shell names stable and clear (`devShells.<language>`), unless role-based naming is explicitly requested.
- Ensure examples are copy-paste runnable (`nix develop .#<shell> -c ...`) and update docs in the same change.
- Add a brief rationale when adding non-obvious dependencies.
