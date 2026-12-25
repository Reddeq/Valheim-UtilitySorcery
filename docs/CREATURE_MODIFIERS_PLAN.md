# Creature modifiers (future)

The standalone branch deliberately disables the legacy Runic Deer and Runic Bear runtime. The feature gate prevents prefab/spawn registration, creature-specific Harmony patches and debug components/RPC registration. The legacy source, assets, configuration definitions and mechanics tests are retained for reuse. Old settings cannot turn the feature on. Existing item prefabs and recipes are retained to avoid removing players' materials. No world-save migration or bulk deletion of saved creature ZDOs is performed.

The future design applies magical traits to existing native creatures rather than cloning a new species prefab for each combination. Examples: Shift on deer or hares, Telekinesis on bears or greydwarfs. The old mechanics can be refactored into reusable behaviors with per-creature applicability and synchronized state. This is deliberately deferred until after spatial anomalies.
