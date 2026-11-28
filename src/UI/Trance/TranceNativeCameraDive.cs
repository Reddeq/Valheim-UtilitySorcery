using System;
using BepInEx.Logging;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    // Scope the visual pose to the actual game's render pass. No second
    // camera, render texture, copied profile, manual Camera.Render or
    // modifications to any post-processing behaviour.
    internal sealed class TranceNativeCameraDive : IDisposable
    {
        private readonly Camera camera;
        private readonly Func<float> depth;
        private readonly Func<Vector3> eye;
        private readonly Func<Quaternion> rotation;
        private readonly ManualLogSource log;
        private Vector3 position, appliedPosition;
        private Quaternion orientation, appliedOrientation;
        private float fov, appliedFov, near, appliedNear;
        private bool shifted, disposed;

        internal TranceNativeCameraDive(Camera camera,Func<float> depth,Func<Vector3> eye,
            Func<Quaternion> rotation,ManualLogSource log)
        {
            this.camera=camera;this.depth=depth;this.eye=eye;this.rotation=rotation;this.log=log;
            Camera.onPreCull+=BeforeRender;
            Camera.onPostRender+=AfterRender;
            log?.LogInfo("[TranceDive] Using native camera render pose; no auxiliary camera or profile.");
        }

        private void BeforeRender(Camera current)
        {
            if(disposed || !camera || current!=camera)return;
            Restore();
            try
            {
                float t=Mathf.Clamp01(depth());
                if(t<=.0001f)return;
                var tr=camera.transform;
                position=tr.position;orientation=tr.rotation;
                fov=camera.fieldOfView;near=camera.nearClipPlane;
                appliedPosition=Vector3.Lerp(position,eye(),t);
                appliedOrientation=Quaternion.Slerp(orientation,rotation(),t);
                appliedFov=Mathf.Lerp(fov,TrancePlayerFocus.AstralFov,t);
                appliedNear=Mathf.Lerp(near,Mathf.Min(near,.03f),t);
                shifted=true;
                tr.SetPositionAndRotation(appliedPosition,appliedOrientation);
                camera.fieldOfView=appliedFov;
                camera.nearClipPlane=appliedNear;
            }
            catch(Exception e)
            {
                Restore();
                Dispose();
                log?.LogWarning("[TranceDive] Native camera pose unavailable; retaining fog fade: "+e.Message);
            }
        }

        private void AfterRender(Camera current)
        { if(current==camera)Restore(); }

        internal void Restore()
        {
            if(!shifted)return;
            shifted=false;
            if(!camera)return;
            // Do not overwrite another mod's newer camera pose or setting.
            var tr=camera.transform;
            if((tr.position-appliedPosition).sqrMagnitude<.000001f)tr.position=position;
            if(Quaternion.Angle(tr.rotation,appliedOrientation)<.02f)tr.rotation=orientation;
            if(Mathf.Abs(camera.fieldOfView-appliedFov)<.01f)camera.fieldOfView=fov;
            if(Mathf.Abs(camera.nearClipPlane-appliedNear)<.0001f)camera.nearClipPlane=near;
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            Camera.onPreCull-=BeforeRender;
            Camera.onPostRender-=AfterRender;
            Restore();
        }
    }
}
