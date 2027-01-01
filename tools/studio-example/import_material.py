"""Example import script for a studio Injector target.

GL Map Packer runs it after each export, with the exported JSON as its argument.
Replace the body with your engine's own import. The last line printed is shown to
the artist, and any exit code other than 0 counts as a failure.
"""

import json
import os
import sys


def main(preset_path):
    with open(preset_path, "r", encoding="utf-8") as fh:
        preset = json.load(fh)

    missing = [p for p in preset["textures"].values() if not os.path.isfile(p)]
    if missing:
        print("Missing texture: {}".format(missing[0]))
        return 1

    # Here you would create the material in your engine.
    print("Imported {} ({}) with {} textures.".format(
        preset["name"], preset["shader"], len(preset["textures"])))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
