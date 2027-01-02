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
3. `<archive>.sig` is downloaded from the same place and must hold a
   signature of this version, this system and that SHA-256, made with a key
   the game holds ([Signatures](#signatures)). Without one nothing more is
   downloaded.
4. The archive (`-windows-x64.zip` or `-linux-x64.tar.gz`) is downloaded into
   `OpenSquare-upgrade/download/` in the game's folder, and its SHA-256 is
   checked before anything reads it.
5. It is unpacked into `OpenSquare-upgrade/new/` by `PlayerArchive`, which
   refuses names that leave the folder, rooted paths, drives, colons, names
   Windows would read as another (trailing dot or space, `NUL`, `COM1`), the
   same name twice in any case, links, devices, entries larger than they say,
   more than 50,000 entries, and archives that end early. Then
   `pending.txt` marks it ready.
6. **The helper** replaces the game when it has closed: at **Restart now**,
   or at the next start (the old version starts, sees `pending.txt`, starts
   the helper and closes). The helper is text inside the running game, never
   downloaded: Windows PowerShell on Windows, `/bin/sh` on Linux, with every
   path in environment variables, never in a command line. It moves the
   game's files into `OpenSquare-upgrade/old/`, the new ones in, and starts
   the new version, which writes `started.txt` once its menu opens. Then the
   helper deletes the work folder, also when the new version closes again
   straight after it has written `started.txt`.
7. **Rollback.** If a move fails, or the new version closes before it has
   started, the helper moves the old files back, writes `failed.txt` and
   starts the old version, whose menu says so. A start tries one upgrade at
   most twice. If old files are still in `OpenSquare-upgrade/old/`, the game
   never deletes them: the menu says where they are.

No downloaded byte is run before steps 2 to 5 pass, and nothing downloaded
is ever run but the new player itself.

## Signatures

A SHA-256 shows that a file is the one the release lists, not who made it:
someone who controls both the GitHub mirror and the Forgejo server could list
another player. So each archive has a signature beside it (issue #2050),
`OpenSquare-<version>-windows-x64.zip.sig` and
`OpenSquare-<version>-linux-x64.tar.gz.sig`. The code is
`Core/Updates/ReleaseSigning.cs`.

- **The file** has one line per signing key: the key's fingerprint, a space,
  the signature in base64.
- **It covers** this text, with LF line ends, so an older archive, or another
  system's, never passes as the new one:

  ```
  OpenSquare release 1
  version=0.2.0
  platform=windows-x64
  sha256=<the archive's SHA-256>
  ```

- **The method** is that of `ModSigning`: RSA (3072 bits), PKCS#1 v1.5 over
  SHA-256. Ed25519 is not in the game's runtime. The key is not a package key:
  it signs no packages, and package keys sign no release.
- **The game holds the public key** (`ReleaseSigning.Keys`), so only copies
  that already have it can check a release. The first public release has it.

**Who holds the private key.** The maintainer, in the maintainer's password
vault. It is no secret of the build server or of GitHub, it is in no file, and
no script prints it: it goes from the vault to `ossign` through a pipe. Anyone
who has it can sign a player that every copy of the game would install.

**Signing a release.** The last job of the Release workflow uploads the
archives to a draft, prints the command to run with the SHA-256 values of the
players it built, and waits 45 minutes. On the machine that can open the vault,
in a clone of the release's commit:

```
<print the key from the vault> | python3 Tools/ci/release_sign.py --tag v0.2.0 \
    --sha256 windows-x64=<hex> --sha256 linux-x64=<hex>
```

Copy the values from the job's log on Forgejo, not from the draft on GitHub:
the script stops when the two differ. It signs, checks the result as the game
will, and uploads it. The job checks it once more against the key in the
release's own source and only then publishes. If the time is up, the release
stays a draft: sign it, then publish its archives by hand ([CI.md](CI.md),
"Releases"). Do not retry the job.

**Another key.** `ossign release-keygen` prints a new private key into a pipe
and its public half on standard error.

- *To replace it in good time:* add the new public key to `ReleaseSigning.Keys`
  beside the old one, and sign with both until copies from before that change
  are rare: print both private keys, one after the other, into the same
  `release_sign.py`, which writes a line of each into every `.sig`. The job
  publishes only when every key the game lists has signed. Then drop the old
  one.
- *If it is lost:* nobody can sign for the copies that are out. They refuse
  the next version and their players download it once by hand from the release
  page; it holds the new key.
- *If it is stolen:* release at once with only the new key. Older copies still
  trust the stolen one, and there is no way to tell them, so say it on the
  release page and the website and ask for that one download by hand. A thief
  still needs both servers to reach anyone.

### What is not there yet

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
