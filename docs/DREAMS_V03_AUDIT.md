# Dreams v0.3: аудит интеграции

Проверенная база: ветка `dreams`, Utility Sorcery 0.11.0, генератор подземелий 4. Исходное рабочее дерево чистое. Проверялись установленные `assembly_valheim.dll`, Unity assemblies и SoftRef bundles этой машины, а не предполагаемые API другой версии игры.

## Интеграция

Один `DreamRoom`/persistent Solid ZDO содержит утверждённую сервером планировку. `DreamRunRules.Advance`, `previousFloor`, ready ACK, `DreamPersistence` и временный персонаж уже обеспечивают переход и откат. Arena использует этот же путь. Схема 1 и генераторы dungeon 1–4 должны оставаться читаемыми; алгоритм dungeon 4 не меняется.

Изоляция уже проходит через фактические bounds: ShiftDestinationValidator, Player.TeleportTo, TelekinesisPermissions, DreamObjectGuard, серверный Allows и проверки checkpoint. Для Arena нужны собственная поверхность, физический периметр и проверка наклонной геометрии вместо плоского DreamFloorTraversal.

## Окружение Valheim

Проверка IL `EnvMan.SetEnv` показывает обновление RenderSettings.fogColor/fogDensity/ambientMode/ambientLight, directional Light, Shader globals `_SunColor`, `_AmbientColor`, `_SunFogColor`, `_SunDir`, `_SkyboxSunDir`, `_Wet`, `_Rain`. SetEnv также переключает m_currentEnvObject, m_currentPSystems, ambient audio. Update задаёт положение сетевого reference point, ветра и параметры снежных бликов. Время/интерполяция погоды живут в самом EnvMan; IsWet/Cold/Freezing имеют игровые последствия.

Решение: не вызывать SetForceEnvironment, не заменять EnvSetup, не менять время, biome или network state. Выбран непрозрачный холодный фон main camera вместо собственного mesh неба: штатный skybox пропускается этой камерой, облака скрываются на время её рендеринга. Визуальный контекст применяется только вокруг отрисовки main camera с сохранением актуальных значений на этот кадр и восстановлением после него. Погодные renderer подавляются только в этом контексте. Disable/destroy/смена мира должны освобождать и незавершённый контекст. Это локальный визуальный эффект; погода, температура, музыка и календарь не становятся отдельной системой арены.

## Ассеты

В `c4210710` подтверждены Birch1 (TreeBase, ZNetView, LOD, trunk collider), FirTree (TreeBase, capsule), Bush01 (Destructible, DropOnDestroyed), rock4_forest/rock4_coast (Destructible, MeshCollider, дочерние TerrainModifier), Rock_4 и shrub_2. Исходные деревья и камни нельзя Instantiate даже с последующим удалением scripts: TerrainModifier способен изменить мир. Нужна белая проекция MeshFilter/MeshRenderer/solid collider/LOD без MonoBehaviour; viewblock и мелкие collider исключаются. `grasscross` присутствует как clutter mesh; источник доступен через публичный ClutterSystem.m_clutter[].m_prefab, без запуска штатного размещения травы.

Heightmap хранит собственные paint mask, corner biomes, ocean depth и material instance. Поэтому штатный terrain material без этих входов не считается совместимым. Безопасный путь — собственные экземпляры обычного mesh-материала с vanilla ground/rock textures, UV и плавными геометрическими нормалями. Оригинальные материалы не меняются. Проверка внешнего вида выполняется в игре.

## Проверки, требующие игры

Сборка и чистые тесты не исполняют Unity physics/rendering. В игре обязательны: MeshCollider cooking, clearance/flood, видимость швов, туман и sky shell, camera callbacks и particle suppression, восстановление окружения, способности у границ, два клиента, dedicated restart и сохранность персонажа. Игра автоматически не запускается.
