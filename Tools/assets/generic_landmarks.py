"""Landmarks that were stylised from a real building and are now generic buildings (#917).

Each is an ordinary landmark a player can place anywhere: no [landmark] real_name, no
[location], so a map made from a real place never puts it anywhere. Its asset.toml names
the id it had before the rename, so a saved game that placed the old id still loads
(AssetDefinition `former_id`, AssetCatalog alias). They stay held out of release builds
(release_hold.py) until the rights of the designs they were drawn from are checked.

    lines += generic_landmarks.former_lines(a["id"])      # inside the [landmark] table
"""

# new id -> the full id it had (package/asset id)
FORMER = {
    "hollow-cube-arch": "core.landmarks-france/grande-arche",
    "glass-spire-tower": "core.landmarks-uk/the-shard",
    "wave-roof-concert-hall": "core.landmarks-germany/elbphilharmonie",
    "nine-sphere-pavilion": "core.landmarks-north-europe/atomium",
    "twisting-tower": "core.landmarks-north-europe/turning-torso",
    "canopied-station": "core.landmarks-portugal/gare-do-oriente",
}


def former_lines(asset_id):
    """The asset.toml line (in [landmark]) naming the id an asset had before: none, or one."""
    former = FORMER.get(asset_id)
    if former is None:
        return []
    return [f'former_id = "{former}"']
