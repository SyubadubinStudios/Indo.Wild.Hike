"""Rebuild every model. See README.md in this folder."""
import os

folder = os.path.join(globals()["IWH_ROOT"], "tools", "blender") if "IWH_ROOT" in globals() else os.path.dirname(os.path.abspath(__file__))
for script in ("common", "plants", "structures", "rig", "characters", "animals"):
    with open(os.path.join(folder, f"{script}.py"), encoding="utf-8") as source:
        exec(compile(source.read(), os.path.join(folder, f"{script}.py"), "exec"))

build_plants()
build_structures()
build_people()
build_clips()
build_animals()
