using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BepInEx.Configuration;
using BepInEx.Logging;
using Jotunn;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Core
{
    internal sealed class ConfigReloadService : IDisposable
    {
        private readonly ConfigFile config;
        private readonly ManualLogSource log;
        private readonly Action<IReadOnlyCollection<ConfigDefinition>> apply;
        private readonly Dictionary<ConfigDefinition, object> applied = new Dictionary<ConfigDefinition, object>();
        private readonly Dictionary<ConfigDefinition, object> localLayout = new Dictionary<ConfigDefinition, object>();
        private readonly ConfigFileWatcher watcher;
        private int requested;
        private bool dirty, loading, disposed;
        private float reloadAt;
        private string lastContent;
        private int retries;
        private bool receivedServerConfig;

        internal ConfigReloadService(ConfigFile config, ManualLogSource log,
            Action<IReadOnlyCollection<ConfigDefinition>> apply)
        {
            this.config = config; this.log = log; this.apply = apply;
            // Sanitize non-finite startup values before gameplay systems start using them.
            var save = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                foreach (var pair in config)
                {
                    if (!ConfigReloadValidation.Valid(pair.Value, pair.Value.BoxedValue))
                    {
                        log.LogWarning("Invalid startup setting " + pair.Key + "; using its existing default.");
                        pair.Value.BoxedValue = pair.Value.DefaultValue;
                    }
                    applied.Add(pair.Key, pair.Value.BoxedValue);
                    if (ConfigReloadValidation.Timing(pair.Key) == ConfigApplyTiming.Restart && pair.Value.IsSyncable())
                        localLayout.Add(pair.Key, pair.Value.BoxedValue);
                }
            }
            finally { config.SaveOnConfigSet = save; }
            config.SettingChanged += SettingChanged;
            config.ConfigReloaded += ConfigReloaded;
            SynchronizationManager.OnConfigurationSynchronized += Synchronized;
            // 2.30.2 has no before-reload hook or IDisposable. Watch an unregistered,
            // unbound ConfigFile at the same path: its automatic Reload has no gameplay
            // values and cannot synchronize balance. Our callback only queues work.
            // Zero delay lets our trailing debounce observe every write/rename event.
            try
            {
                watcher = new ConfigFileWatcher(new ConfigFile(config.ConfigFilePath, false) { SaveOnConfigSet = false }, 0);
                watcher.OnConfigFileReloaded += RequestReload;
                log.LogInfo("Config hot reload enabled (Jotunn ConfigFileWatcher; 500 ms debounce). sorcery config reload forces a read.");
            }
            catch (Exception error)
            {
                log.LogWarning("Config file watching unavailable; use sorcery config reload: " + error);
            }
        }

        internal void RequestReload() => Interlocked.Exchange(ref requested, 1);

        internal void Tick()
        {
            if (disposed) return;
            if (receivedServerConfig && (!ZNet.instance || ZNet.instance.IsServer()))
            {
                // Jotunn restores client-local values on disconnect. The restart baseline
                // must also return to the local layout before entering a different world.
                foreach (var pair in localLayout) applied[pair.Key] = pair.Value;
                receivedServerConfig = false;
                dirty = true;
                lastContent = null; // The same file must be eligible after authority changes.
            }
            if (Interlocked.Exchange(ref requested, 0) != 0) { reloadAt = Time.realtimeSinceStartup + 0.5f; retries = 0; }
            if (reloadAt > 0 && Time.realtimeSinceStartup >= reloadAt)
            {
                reloadAt = 0;
                Reload(false);
            }
            if (dirty && !loading)
            {
                try { ApplyChanges("settings/synchronization"); }
                catch (Exception error)
                {
                    // Jotunn may already have broadcast these values. Do not silently
                    // revert server balance on only this peer after an application fault.
                    log.LogError("Configuration values changed, but applying them to a running system failed. Retry sorcery config reload: " + error);
                }
            }
        }

        internal bool Reload(bool force)
        {
            if (disposed || loading) return false;
            if (force) { Interlocked.Exchange(ref requested, 0); reloadAt = 0; retries = 0; }
            loading = true;
            var save = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            var before = config.ToDictionary(pair => pair.Key, pair => pair.Value.BoxedValue);
            try
            {
                // Keep a read-only sharing handle until BepInEx finishes rereading.
                // Writers/atomic replacement cannot race validation and live Reload.
                using (var stream = new FileStream(config.ConfigFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new StreamReader(stream))
                {
                    var text = reader.ReadToEnd();
                    if (!force && text == lastContent) return true;
                    var client = ZNet.instance && !ZNet.instance.IsServer();
                    var staged = ConfigReloadValidation.Parse(text, config, entry => !client || !entry.IsSyncable());
                    if (client)
                    {
                        // Jotunn permits admin disk reloads to upload server changes. Never
                        // invoke Config.Reload on a remote client, including an admin client.
                        foreach (var value in staged) config[value.Key].BoxedValue = value.Value;
                        PreserveRestartSettings();
                        log.LogInfo("Config reload: client-local settings only; server-authoritative settings retained.");
                    }
                    else config.Reload(); // Existing Jotunn ConfigReloaded hook broadcasts server changes.
                    lastContent = text;
                }
                retries = 0;
                ApplyChanges(force ? "command" : "file");
                return true;
            }
            catch (IOException error)
            {
                Restore(before);
                log.LogWarning("Config reload rejected; previous settings retained: " + error.Message);
                if (!force && ++retries <= 3)
                    reloadAt = Time.realtimeSinceStartup + 0.5f;
                return false;
            }
            catch (InvalidDataException error)
            {
                Restore(before);
                log.LogWarning("Config reload rejected; previous settings retained: " + error.Message);
                return false;
            }
            catch (Exception error)
            {
                Restore(before);
                log.LogError("Config reload failed; previous settings retained: " + error);
                return false;
            }
            finally { config.SaveOnConfigSet = save; loading = false; }
        }

        private void Restore(Dictionary<ConfigDefinition, object> values)
        {
            foreach (var value in values) config[value.Key].BoxedValue = value.Value;
            dirty = false;
        }

        private void SettingChanged(object sender, SettingChangedEventArgs args) => dirty = true;

        private void ConfigReloaded(object sender, EventArgs args)
        {
            // Subscribed during plugin Awake, before Jotunn subscribes on world startup.
            // Freeze structural changes before its ConfigReloaded broadcast runs.
            PreserveRestartSettings();
            dirty = true;
        }

        private void PreserveRestartSettings()
        {
            foreach (var pair in config)
                if (ConfigReloadValidation.Timing(pair.Key) == ConfigApplyTiming.Restart
                    && !Equals(pair.Value.BoxedValue, applied[pair.Key]))
                {
                    log.LogWarning("Config " + pair.Key + " requires restart; active value retained. Saved value will be read on restart.");
                    pair.Value.BoxedValue = applied[pair.Key];
                }
        }

        private void Synchronized(object sender, ConfigurationSynchronizationEventArgs args)
        {
            if (!args.UpdatedPluginGUIDs.Contains(ModConstants.PluginGuid)) return;
            if (ZNet.instance && !ZNet.instance.IsServer()) receivedServerConfig = true;
            // Client layout must match the server at initial connection, rather than
            // keeping that client's startup disk coordinates. Subsequent server reloads
            // retain the server's active layout above.
            if (args.InitialSynchronization)
                foreach (var pair in config)
                    if (ConfigReloadValidation.Timing(pair.Key) == ConfigApplyTiming.Restart)
                        applied[pair.Key] = pair.Value.BoxedValue;
            dirty = true;
        }

        private void ApplyChanges(string source)
        {
            dirty = false;
            var save = config.SaveOnConfigSet;
            config.SaveOnConfigSet = false;
            try
            {
                PreserveRestartSettings();
                var changed = new List<ConfigDefinition>();
                foreach (var pair in config)
                {
                    if (!ConfigReloadValidation.Valid(pair.Value, pair.Value.BoxedValue))
                    {
                        log.LogWarning("Invalid setting " + pair.Key + "; previous value retained.");
                        pair.Value.BoxedValue = applied[pair.Key];
                    }
                    if (!Equals(pair.Value.BoxedValue, applied[pair.Key])) changed.Add(pair.Key);
                }
                apply(changed);
                foreach (var key in changed)
                {
                    applied[key] = config[key].BoxedValue;
                    log.LogDebug("Config applied " + key + " (" + ConfigReloadValidation.Timing(key) + ").");
                }
                log.LogInfo("Config applied (" + source + "): immediate="
                    + changed.Count(key => ConfigReloadValidation.Timing(key) == ConfigApplyTiming.Immediate)
                    + ", next action=" + changed.Count(key => ConfigReloadValidation.Timing(key) == ConfigApplyTiming.NextAction)
                    + ". Prefabs/content were not registered again.");
            }
            finally { config.SaveOnConfigSet = save; dirty = false; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (watcher != null) watcher.OnConfigFileReloaded -= RequestReload;
            config.SettingChanged -= SettingChanged;
            config.ConfigReloaded -= ConfigReloaded;
            SynchronizationManager.OnConfigurationSynchronized -= Synchronized;
        }
    }
}
