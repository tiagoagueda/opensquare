"""Assets held out of release builds (#917, docs/LANDMARKS.md "Rights").

A held asset stays in the repository, in the editor and in every CI and local
build; a release build (OPENSQUARE_RELEASE=1) leaves it out of the player. The
generators write the flag from this table, so regenerating keeps it:

    lines += release_hold.hold_lines(a["id"])      # inside the [landmark] table

When a landmark is cleared, renamed or removed, delete its entry here and
regenerate. The reason is shown in the build log and in asset.toml.
"""

HOLD = {
    "eiffel-tower": "design may still be protected; rights not yet checked (#917)",
    "grande-arche": "design may still be protected; rights not yet checked (#917)",
    "the-shard": "design may still be protected; rights not yet checked (#917)",
    "elbphilharmonie": "design may still be protected; rights not yet checked (#917)",
    "atomium": "design may still be protected; rights not yet checked (#917)",
    "turning-torso": "design may still be protected; rights not yet checked (#917)",
    "oslo-opera-house": "design may still be protected; rights not yet checked (#917)",
    "gare-do-oriente": "design may still be protected; rights not yet checked (#917)",
    "pavilhao-de-portugal": "design may still be protected; rights not yet checked (#917)",
}


def hold_lines(asset_id):
    """The asset.toml lines (in [landmark]) that hold an asset out of release builds: none, or one."""
    reason = HOLD.get(asset_id)
    if reason is None:
        return []
    return [f'hold_from_release = "{reason}"']
