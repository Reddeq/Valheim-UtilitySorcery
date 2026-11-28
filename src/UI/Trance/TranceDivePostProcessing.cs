using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.PostProcessing;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.UI
{
    // Camera.CopyFrom copies Camera fields, not Valheim's image-effect stack.
    // Give each short-lived dive its own native post-processing context and
    // profile snapshot; never toggle the original camera or mutate its profile.
    internal sealed class TranceDivePostProcessing : IDisposable
    {
        private readonly Camera source, destination;
        private readonly ManualLogSource log;
        private PostProcessingBehaviour behaviour;
        private PostProcessingProfile profile, sourceProfile;
        private bool disposed;

        internal TranceDivePostProcessing(Camera source, Camera destination, ManualLogSource log)
        {
            this.source = source; this.destination = destination; this.log = log;
            try { Synchronize(); }
            catch { Dispose(); throw; }
        }

        internal void Synchronize()
        {
            if (disposed || !source || !destination) return;
            var native = source.GetComponent<PostProcessingBehaviour>();
            // The component must be on the camera being rendered, not an
            // unrelated camera in the hierarchy.
            bool active = native && native.isActiveAndEnabled && native.profile;
            destination.allowHDR = source.allowHDR;
            if (!active)
            {
                if (behaviour) behaviour.enabled = false;
                return;
            }

            // Preserve any depth inputs required by AO, DOF, fog and AA.
            // Do not wipe flags requested by the preview's own effect stack.
            destination.depthTextureMode |= source.depthTextureMode;
            if (!profile || sourceProfile != native.profile)
            {
                if (behaviour) { behaviour.enabled = false; behaviour.profile = null; }
                if (profile) Object.Destroy(profile);
                sourceProfile = native.profile;
                profile = Object.Instantiate(sourceProfile);
                profile.name = "Private trance dive post-processing";
                profile.hideFlags = HideFlags.HideAndDontSave;
                if (!behaviour) behaviour = destination.gameObject.AddComponent<PostProcessingBehaviour>();
                behaviour.enabled = false;
                behaviour.profile = profile;
                behaviour.enabled = true;
                log?.LogDebug("[TranceDive] Copied native post-processing profile: " + sourceProfile.name);
            }

            // The active profile may be adjusted by our Clairvoyance effect
            // while the camera is in flight. Mirror those live settings only
            // on the private copy, rather than sharing the native models.
            if (sourceProfile.colorGrading != null && profile.colorGrading != null)
            {
                profile.colorGrading.settings = sourceProfile.colorGrading.settings;
                profile.colorGrading.enabled = sourceProfile.colorGrading.enabled;
            }
            if (sourceProfile.vignette != null && profile.vignette != null)
            {
                profile.vignette.settings = sourceProfile.vignette.settings;
                profile.vignette.enabled = sourceProfile.vignette.enabled;
            }
            if (!behaviour.enabled) behaviour.enabled = true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (behaviour)
            {
                behaviour.enabled = false;
                behaviour.profile = null;
                Object.Destroy(behaviour);
            }
            if (profile) Object.Destroy(profile);
            behaviour = null;
            profile = sourceProfile = null;
        }
    }
}
