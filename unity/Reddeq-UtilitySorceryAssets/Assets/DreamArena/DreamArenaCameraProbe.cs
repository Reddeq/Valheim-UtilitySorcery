using System;
using UnityEngine;

// Editor verification scene only; never included in the shader bundle or mod assembly.
[ExecuteAlways]
public sealed class DreamArenaCameraProbe : MonoBehaviour
{
    public static Action<string> Trace;
    private void OnPreCull() => Trace?.Invoke("component.PreCull");
    private void OnPreRender() => Trace?.Invoke("component.PreRender");
    private void OnPostRender() => Trace?.Invoke("component.PostRender");
    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    { Trace?.Invoke("component.RenderImage"); Graphics.Blit(source, destination); }
}
