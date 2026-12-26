# 0002: Oodle is downloaded when neither the user nor the game has a copy

**Status:** Accepted · **Date:** 2026-12-26 · Amends [0001](0001-oodle-from-the-game-install.md)

## Context

0001 made the user's own copy the only source of Oodle. Most games that need it ship no DLL (Days Gone links it into its executable), so users had to find one in another game. On Linux the gap is wider: a game run through Proton brings at most the Windows DLL, which a Linux worker cannot load.

The bundled retoc already downloads Oodle: its `oodle_loader` crate fetches 2.9.10 from the community mirror [WorkingRobot/OodleUE](https://github.com/WorkingRobot/OodleUE) the first time a container needs it, keeps it beside `retoc.exe`, and checks its hash when it arrives but not when it is loaded later. 0001 did not record this.

## Options

- **Keep 0001 as it is.** No network use in the pak path, but Days Gone paks need a file most users do not have.
- **Decode with an open-source port.** `oozextract` (Rust) is labelled MIT but is a port of `ooz`, whose `kraken.cpp` is GPLv3, so it cannot go into an MIT project without `ooz`'s author agreeing.
- **Download the official library as a last resort.** Works without setup; depends on a third-party host.

## Decision

Download it, after the two sources of 0001 (`OodleDownload` in Core, called by `PakReaderHandle`).

- **Order.** `REPAK_OODLE_DLL`, the game's install, then the download. A `REPAK_OODLE_DLL` that is set but unusable is still an error: it is never worked around by a download.
- **Only when needed.** Nothing is fetched until an entry read has failed for want of Oodle.
- **One exact file.** The address names a commit of the mirror, redirects are refused, and the SHA-256 is the one repak's `oodle_loader` pins; the size is checked too. The hash is checked when the file arrives and again each time a reader is given it; a file that no longer matches is replaced.
- **Cached** in `Tools/oodle/2.9.10` under the cache folder (`UASSETEDITOR_CACHE_DIR`).
- **A failure is an answer, not a crash.** Network errors are tried three times. The read then fails with the reason and how to supply a copy, and the failure is repeated for a minute without asking again, because an unpack asks once per entry. Cancelling an unpack ends a waiting download at once, but never a read already sent to the worker, which would cost every other session in it. The app's own opening of a pak cannot be cancelled; there the timeouts (5 s to connect, 30 s per attempt) are the limit.
- `repak_bind` is unchanged: it loads only the absolute path the host gives its worker and downloads nothing itself.
- Oodle is still never committed, embedded or shipped.

## Consequences

- Legacy Oodle paks open with no setup when the machine is online.
- If the mirror disappears, new installs fall back to 0001's behaviour with an explained error; cached copies keep working.
- The library is under Epic's Unreal Engine EULA, as the mirror states. Whether that EULA covers this use has not been checked by a lawyer; a user who prefers not to download can set `REPAK_OODLE_DLL`.
- 0001's rule that nothing is searched beside a loose pak still holds; such a pak now reaches the download.
