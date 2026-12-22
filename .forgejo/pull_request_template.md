<!-- Delete what does not apply. Details: CONTRIBUTING.md. -->

**What and why**

**How it was tested** (the edit-mode or .NET tests, or what you did in the game)

- [ ] `Tools/ci/check.sh` passes (or I say below which check I could not run)
- [ ] A screenshot or clip, for anything the player can see
- [ ] Anything copied or third-party: its licence is allowed, and its line is in `Assets/ThirdParty/CREDITS.md`
- [ ] After a text change: the template is extracted (`dotnet run --project DotNet/OpenSquare.I18n -- extract`) and I did not edit any `.po` file
- [ ] After a change to `README.md`: `python3 Tools/ci/github_readme.py` was run and `.github/README.md` is committed
- [ ] Saves or the wire format changed: the section's version is bumped and `docs/SAVES.md` says so

If this pull request is from the `weblate` branch, merge it with a merge commit, never squash or rebase (see [docs/TRANSLATING.md](../docs/TRANSLATING.md)).
