using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // One render only: EnvMan remains the source of truth as weather changes.
    internal sealed class CatsEyeWeatherFog : MonoBehaviour
    {
        private const float DensityScale = .45f;
        private bool rendering, applied, linear;
        private int nestedCameras;
        private float density, start, end;

        private void OnEnable()
        {
            Camera.onPreCull += BeforeNestedCamera;
            Camera.onPostRender += AfterNestedCamera;
        }

        private void OnPreRender() { rendering = true; Apply(); }
        private void OnPostRender() { rendering = false; nestedCameras = 0; Restore(); }

        // Reflections and other nested renders must see the native weather.
        private void BeforeNestedCamera(Camera other)
        {
            if (rendering && other.gameObject != gameObject && ++nestedCameras == 1) Restore();
        }
        private void AfterNestedCamera(Camera other)
        {
            if (rendering && other.gameObject != gameObject && nestedCameras > 0 && --nestedCameras == 0) Apply();
        }

        private void Apply()
        {
            if (applied || !RenderSettings.fog) return;
            linear = RenderSettings.fogMode == FogMode.Linear;
            if (linear)
            {
                start = RenderSettings.fogStartDistance;
                end = RenderSettings.fogEndDistance;
                if (end <= start) return;
                RenderSettings.fogEndDistance = start + (end - start) / DensityScale;
            }
            else
            {
                density = RenderSettings.fogDensity;
                if (density <= 0f) return;
                RenderSettings.fogDensity = density * DensityScale;
            }
            applied = true;
        }

        private void Restore()
        {
            if (!applied) return;
            if (linear) RenderSettings.fogEndDistance = end;
            else RenderSettings.fogDensity = density;
            applied = false;
        }
        private void OnDisable()
        {
            Camera.onPreCull -= BeforeNestedCamera;
            Camera.onPostRender -= AfterNestedCamera;
            OnPostRender();
        }
    }
}
