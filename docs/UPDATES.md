# New versions and upgrades

How the game learns of a new version and replaces itself (issue #869). The
code is `Core/Updates/` (Unity-free, tested in .NET) and
`UI/Menu/UpdateNotice.cs` (the menu's thin caller).

## What the player sees

- **An arrow on the main menu**, beside the version line, when a newer
  version is out. Hover: "Version 0.2.0 is out". A click opens a small card:
  the version, the first lines of its notes, and icon buttons (their names on
  mouse-over):
  - **Upgrade**: downloads the new version and checks it, in the background,
    with the megabytes so far and a button to stop. When it is ready: **Restart
    now**, or leave it and it is installed **when the game next starts**.
    **Cancel the upgrade** throws the download away.
  - **Open the release page**, in place of Upgrade when this copy cannot
    replace itself; the tooltip says why (installed by a store or the itch.io
    app, by Flatpak, Snap, an AppImage or a system package, a folder the game
    cannot write to, a development build, or macOS, which has no build yet).
  - **Later**: quiet for a week. **Skip this version**: quiet until a newer
    one is out.
- **After an upgrade**, the menu says "Upgraded to version 0.2.0." If the new
  version did not start, the old one is back and the menu says so, with the
  reason on mouse-over.
- **Settings > General > New versions**: the switch "Check for new versions"
  (on in release builds; development builds never check), and the two
  addresses, the release server and the downloads.

Saves, settings, packages and translations live in the player's data folder,
not in the game's folder, so an upgrade never touches them.

## The check

At most once a day, at start, a release build asks the release server for
its latest release: one HTTPS GET with the game's User-Agent and nothing
else ([PRIVACY.md](PRIVACY.md), "The update check"). The default is
Forgejo's `releases/latest`, which never lists drafts or pre-releases; any
server that answers with the same fields (GitHub's API does) can replace it.
Never in a scripted or batch launch (any `-os` switch, `-osfreshsettings`,
`-batchmode`), so CI and screenshot runs make no request. A failure, or no
answer within 8 seconds, is silent.

The answer is treated as hostile: at most 1 MB; the tag must be `v` and a
version (it builds the download's address, so nothing else is accepted); the
notes are kept as plain text, cut, without control characters or
bidirectional overrides; the release page is kept only if it is https on
the server that was asked.

## The upgrade

1. The game asks the release server again, then downloads
   `OpenSquare-<version>-SHA256SUMS.txt` from `<downloads>/v<version>/`
   (GitHub's release downloads by default). `release_publish.py` uploads it
   with every release ([CI.md](CI.md), "Releases").
2. The SHA-256 the checksum file gives for the archive must equal the one in
   the release notes (`SHA-256 of <file>: \`<hex>\``). The two come from
   different servers (GitHub and Forgejo), so one of them alone cannot change
   the player.
3. The archive (`-windows-x64.zip` or `-linux-x64.tar.gz`) is downloaded into
   `OpenSquare-upgrade/download/` in the game's folder, and its SHA-256 is
   checked before anything reads it.
4. It is unpacked into `OpenSquare-upgrade/new/` by `PlayerArchive`, which
   refuses names that leave the folder, rooted paths, drives, colons, names
   Windows would read as another (trailing dot or space, `NUL`, `COM1`), the
   same name twice in any case, links, devices, entries larger than they say,
   more than 50,000 entries, and archives that end early. Then
   `pending.txt` marks it ready.
5. **The helper** replaces the game when it has closed: at **Restart now**,
   or at the next start (the old version starts, sees `pending.txt`, starts
   the helper and closes). The helper is text inside the running game, never
   downloaded: Windows PowerShell on Windows, `/bin/sh` on Linux, with every
   path in environment variables, never in a command line. It moves the
   game's files into `OpenSquare-upgrade/old/`, the new ones in, and starts
   the new version, which writes `started.txt` once its menu opens. Then the
   helper deletes the work folder, also when the new version closes again
   straight after it has written `started.txt`.
6. **Rollback.** If a move fails, or the new version closes before it has
   started, the helper moves the old files back, writes `failed.txt` and
   starts the old version, whose menu says so. A start tries one upgrade at
   most twice. If old files are still in `OpenSquare-upgrade/old/`, the game
   never deletes them: the menu says where they are.

No downloaded byte is run before steps 2 to 4 pass, and nothing downloaded
is ever run but the new player itself.

### What is not there yet

- **No signed players.** A SHA-256 shows that a file is the one the release
  lists, not who made it. Someone who controls both the GitHub mirror and the
  Forgejo server could ship another player. Signing (an Ed25519 key kept
  offline, the public key in the game, a detached signature per archive, as
  `ModSigning` does for mods) is a follow-up.
- **No macOS build**, so no macOS upgrade.
- **No test-build channel:** pre-releases are never offered.

## Testing it by hand

The .NET tests feed every hostile case above to a scripted web, and run the
Linux helper for real when they run on Linux (as in CI). The Windows helper
and the whole loop need a real, normal (not pre-) release, once, before the
upgrade is announced:

1. Unzip a release build older than the latest release into a folder of its
   own: an earlier release, or a dry-run build of the Release workflow with
   a lower version typed in (it is a release build, `OPENSQUARE_RELEASE=1`).
2. Start it from that folder. Within a few seconds the arrow appears. Open
   the card, press Upgrade, wait for Ready, then Restart now. The new version
   must start and say "Upgraded to version ...", and the `OpenSquare-upgrade`
   folder must be gone a few seconds later. Do it once on Windows and once on
   Linux.
3. A refusal: in Settings, point **Downloads** at an https server of your
   own that serves another file under the archive's name. Upgrade must end
   with "The upgrade was refused", and the game's folder must be as it was.
