# 0003: The CLI and the MCP server run on Linux, the desktop app does not

**Status:** Accepted · **Date:** 2026-12-26

## Context

Games run on Linux through Proton, and their files can be modded there. Core, `uacli` and the MCP server are plain .NET, but pak reading and IoStore conversion depend on two native programs that were only vendored for Windows (`repak_bind` and retoc), and path checks were written for Windows' rules. The app is WPF, which exists on Windows only.

## Options

- **Leave Linux to Wine.** No work, but an agent or script on Linux then has to run a Windows program for every call.
- **Port everything.** The app would need another UI framework (Avalonia), which is most of the work and serves few users.
- **Port the command-line tool and the MCP server.** Covers scripts and agents; the app stays as it is.

## Decision

Port `uacli` and the MCP server for x64.

- The Linux `librepak_bind.so` and `retoc` are built from the same commits as the Windows ones and vendored beside them (`THIRD_PARTY_NOTICES.md`). They need glibc 2.34 or newer, and retoc zlib.
- File paths are compared by the system's own case rule (`FinalPaths.PathComparison`), and hard links are recognised by device and inode. Linux cannot list a file's other names, so no pack or repack writes its output in place: a pak, like a container, is built under another name and moved over the output, which leaves every other link to the old file alone.
- The merged view retoc reads is made of symbolic links on Linux, hard links on Windows.
- Oodle is `liboo2corelinux64.so.<n>` there (0001, 0002). A Windows DLL found in a game's install is passed over.
- Marvel Rivals' logs are looked for in the game's Proton prefix, in every Steam library.
- Releases carry one `UAssetEditor-linux-x64.tar.gz`, built and tested on Ubuntu from the tag. Between releases Linux is tested locally.

## Consequences

- A change to the native libraries means two builds to vendor.
- Tests that depend on Windows behaviour (8.3 names, `\\?\` paths, locked files, job objects) do nothing on Linux.
- Linux has no job objects: a pak worker ends when its host does because its pipe closes, but a running retoc finishes on its own when the host is killed.
- Revisit the app if there is demand; Avalonia is the candidate.
