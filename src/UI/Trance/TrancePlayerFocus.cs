using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Render only the existing local player's live meshes into a transparent
    // texture, then composite them above the trance fog and below the runes.
    // No layers, materials, renderers, animator state or world cameras are
    // modified on the actual player. Never creates a networked character clone.
    internal sealed class TrancePlayerFocus : MonoBehaviour
    {
        private const int MaxTextureWidth = 1920;
        private const int MaxTextureHeight = 1080;
        private static bool warned;

        private Player player;
        private ManualLogSource logger;
        private RawImage image;
        private Camera sourceCamera, portraitCamera;
        private RenderTexture texture;
        private CommandBuffer commands;
        private int textureWidth, textureHeight;

        internal static TrancePlayerFocus Create(Transform overlay, Player player, ManualLogSource log)
        {
            if (!player || !overlay) return null;
            GameObject root = null;
            try
            {
                root = new GameObject("AstralTrancePlayerFocus", typeof(RectTransform), typeof(RawImage));
                root.layer = overlay.gameObject.layer;
                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(overlay, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var focus = root.AddComponent<TrancePlayerFocus>();
                focus.player = player;
                focus.logger = log;
                focus.image = root.GetComponent<RawImage>();
                focus.image.raycastTarget = false;
                focus.image.color = Color.white;
                focus.image.enabled = false;
                return focus;
            }
            catch (Exception error)
            {
                if (root) Destroy(root);
                if (!warned) { warned = true; log?.LogWarning("Astral Trance player focus unavailable: " + error); }
                return null; // The original fog/menu must keep working.
            }
        }

        private static Camera FindCamera()
        {
            // The full player silhouette must match the normal third-person
            // view (including zoom and seated pose), not the virtual rune gaze.
            var camera = GameCamera.instance ? GameCamera.instance.GetComponent<Camera>() : null;
            return camera ? camera : Camera.main;
        }

        internal static Vector2Int TextureSize(int width, int height)
        {
            if (width < 1 || height < 1) return Vector2Int.zero;
            float scale = Mathf.Min(1f, Mathf.Min((float)MaxTextureWidth / width, (float)MaxTextureHeight / height));
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(width * scale)),
                Mathf.Max(1, Mathf.RoundToInt(height * scale)));
        }

        private void LateUpdate()
        {
            if (!player || !image) { if (image) image.enabled = false; return; }
            try
            {
                var current = FindCamera();
                if (!current) { image.enabled = false; return; }
                if (!portraitCamera) CreateCamera(current);
                if (!portraitCamera) return;
                sourceCamera = current;
                ResizeTexture();
                if (!texture) return;

                var source = sourceCamera.transform;
                portraitCamera.transform.SetPositionAndRotation(source.position, source.rotation);
                portraitCamera.projectionMatrix = sourceCamera.projectionMatrix;
                portraitCamera.nearClipPlane = sourceCamera.nearClipPlane;
                portraitCamera.farClipPlane = sourceCamera.farClipPlane;
                portraitCamera.orthographic = sourceCamera.orthographic;
                portraitCamera.orthographicSize = sourceCamera.orthographicSize;
                portraitCamera.fieldOfView = sourceCamera.fieldOfView;
                RebuildCommands();
                image.enabled = true;
            }
            catch (Exception error)
            {
                image.enabled = false;
                if (!warned) { warned = true; logger?.LogWarning("Astral Trance player silhouette disabled: " + error); }
                enabled = false;
                Cleanup();
            }
        }

        private void CreateCamera(Camera source)
        {
            var obj = new GameObject("AstralTrancePlayerRenderCamera", typeof(Camera));
            obj.hideFlags = HideFlags.HideAndDontSave;
            portraitCamera = obj.GetComponent<Camera>();
            portraitCamera.CopyFrom(source);
            portraitCamera.cullingMask = 0; // Never render walls or any other character.
            portraitCamera.clearFlags = CameraClearFlags.SolidColor;
            portraitCamera.backgroundColor = new Color(0, 0, 0, 0);
            portraitCamera.allowHDR = false;
            portraitCamera.allowMSAA = false;
            portraitCamera.useOcclusionCulling = false;
            portraitCamera.depthTextureMode = DepthTextureMode.None;
            commands = new CommandBuffer { name = "AstralTrancePlayerOnly" };
            portraitCamera.AddCommandBuffer(CameraEvent.AfterEverything, commands);
        }

        private void ResizeTexture()
        {
            var size = TextureSize(Screen.width, Screen.height);
            if (size.x < 1 || size.y < 1) return;
            if (texture && size.x == textureWidth && size.y == textureHeight) return;
            if (texture)
            {
                portraitCamera.targetTexture = null;
                image.texture = null;
                texture.Release();
                Destroy(texture);
                texture = null;
            }
            textureWidth = size.x; textureHeight = size.y;
            texture = new RenderTexture(textureWidth, textureHeight, 16, RenderTextureFormat.ARGB32)
            {
                name = "AstralTrancePlayerTexture",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.Create();
            portraitCamera.targetTexture = texture;
            image.texture = texture;
        }

        private void RebuildCommands()
        {
            commands.Clear();
            // A fresh transparent surface every frame; there is deliberately
            // no depth buffer from the ordinary world to hide the player.
            commands.ClearRenderTarget(true, true, new Color(0, 0, 0, 0));
            // Equipment and armor have their own child SkinnedMeshRenderers.
            // Draw the ACTUAL renderers, so seated animations and worn items
            // stay in sync; changing the character's layer would break physics.
            var renderers = player.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers)
            {
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
                    continue;
                var materials = renderer.sharedMaterials;
                if (materials == null) continue;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i])
                        commands.DrawRenderer(renderer, materials[i], i, 0);
            }
        }

        private void Cleanup()
        {
            if (portraitCamera)
            {
                portraitCamera.enabled = false;
                if (commands != null) portraitCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, commands);
                portraitCamera.targetTexture = null;
                Destroy(portraitCamera.gameObject);
                portraitCamera = null;
            }
            if (commands != null) { commands.Release(); commands = null; }
            if (image) image.texture = null;
            if (texture)
            {
                texture.Release();
                Destroy(texture);
                texture = null;
            }
        }

        private void OnDisable() => Cleanup();
        private void OnDestroy() => Cleanup();
    }
}
