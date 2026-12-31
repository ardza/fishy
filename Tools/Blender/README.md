# Fisher models (Blender)

`fisher_rig.py` builds each fisher in Blender from code: one smooth skinned mesh, a skeleton
with knees and elbows, a separate rain hat, grip bones for rods and weapons, and 16 animations
(Idle, Walk, Run, RodHold, Cast, CastWindup, Reel, Yank, FightReady, AttackLight, AttackHeavy,
Block, Dodge, Hit, Death, Eat). It exports an FBX that the game loads from
`Assets/Fishy/Resources/Fishers/`.

Needs Blender 4.5 as a Python module (`pip install bpy==4.5.18`, Python 3.11) or Blender itself.

```bash
python fisher_rig.py -- Harpooner ../../Assets/Fishy/Resources/Fishers/Fisher_Harpooner.fbx
python fisher_rig.py -- Harpooner out.fbx preview_frames Walk,Cast,Reel   # also renders preview frames
python verify_fbx.py -- ../../Assets/Fishy/Resources/Fishers/Fisher_Harpooner.fbx
```

Kinds: Harpooner, Gutter, Anchor. If the FBX files are removed, the game falls back to the
fishers built from shapes in `FisherBuilder.cs`.
