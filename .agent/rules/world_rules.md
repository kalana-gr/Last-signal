# LAST SIGNAL — World & Asset Rules

- **World Scale**: 1 Unity unit = 1 meter. Island footprint = 1200m x 1200m, Max Height = 180m, Sea Level = 14m.
- **Blender Export**: Always Apply All Transforms before export. FBX settings: Scale 1.0, Apply Scalings = FBX All, Forward = -Z Forward, Up = Y Up.
- **Pivots**: Set every building and prop origin to bottom-center (Z = 0 at lowest vertex).
- **Realism Rule**: Never leave flat untextured primitives. Apply Box/Smart UV Projection and beveled edges (0.02m–0.05m) on all architectural meshes.
- **Colliders**: Use Box Colliders for walls, floors, roofs, and doors. Never use high-poly Mesh Colliders on props.
- **Interactive Parts**: Export doors, lockers, control panels, and Mission 7 lab exhaust vents as separate child objects with hinge/slide pivots.
- **Safety**: Save .blend and Unity scenes before major structural edits.
