using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Presentation only: copy render meshes, NEVER instantiate the item prefab,
    // its ItemDrop, ZNetView, scripts, collider or networked rigidbody.
    internal sealed class QuickThrowShoulderPreview : MonoBehaviour
    {
        private Player owner;
        private GameObject prefab;
        private Rigidbody body;
        private TelekinesisVFXController effect;
        private AudioSource remoteHold;
        private float started,nextAimSample;
        private Vector3? aimPoint;
        internal Vector3? AimPoint=>aimPoint;
        internal void SetRemoteAim(Vector3? aim)
        {
            if(owner&&owner!=Player.m_localPlayer)aimPoint=aim;
        }
        private bool closed;
        internal static QuickThrowShoulderPreview Create(Player player,GameObject source,Vector3? remoteAim=null)
        {
            GameObject root=null;
            try
            {
                root=new GameObject("QuickThrowShoulderPreview");
                root.transform.position=InventoryQuickThrowExtraction.ShoulderPosition(player,source);
                var aim=player==Player.m_localPlayer?QuickThrowSpawnGeometry.SampleAim(player,source):remoteAim;
                root.transform.rotation=ShoulderRotation(player,source,root.transform.position,aim);
                Copy(source.transform,root.transform);
                var preview=root.AddComponent<QuickThrowShoulderPreview>();
                preview.owner=player;preview.prefab=source;preview.started=Time.time;
                preview.aimPoint=aim;preview.nextAimSample=Time.unscaledTime+1f/30f;
                preview.body=root.AddComponent<Rigidbody>();
                preview.body.isKinematic=true;preview.body.useGravity=false;preview.body.detectCollisions=false;
                preview.effect=SorceryEffectSystem.Current?.CreateShoulderEffect(player,preview.body);
                if(player==Player.m_localPlayer)SorceryEffectSystem.Current?.StartShoulderHold(player,preview.body);
                else preview.remoteHold=SorceryEffectSystem.Current?.CreateRemoteShoulderAudio(root);
                return preview;
            }
            catch(Exception error)
            {
                if(root)Destroy(root);
                TelekinesisNetworkManager.Current?.Log.LogWarning("Quick Throw shoulder preview unavailable: "+error.Message);
                return null;
            }
        }
        private static Quaternion ShoulderRotation(Player player,GameObject source,Vector3 position,Vector3? aim)
            => QuickThrowSpawnGeometry.Rotation(player,source,position,aim);
        private static void Copy(Transform source,Transform target)
        {
            var filter=source.GetComponent<MeshFilter>();
            var renderer=source.GetComponent<MeshRenderer>();
            if(filter && filter.sharedMesh && renderer && renderer.enabled)
            {
                target.gameObject.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                target.gameObject.AddComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            }
            foreach(Transform child in source)
            {
                if(!child.gameObject.activeSelf)continue;
                var node=new GameObject(child.name).transform;
                node.SetParent(target,false);
                node.localPosition=child.localPosition;node.localRotation=child.localRotation;node.localScale=child.localScale;
                Copy(child,node);
            }
        }
        private void LateUpdate()
        {
            if(closed)return;
            if(!owner || !prefab || owner.IsDead() || owner.IsTeleporting()){Close();return;}
            var age=Time.time-started;
            var position=InventoryQuickThrowExtraction.ShoulderPosition(owner,prefab)
                +Vector3.up*(Mathf.Sin(age*2.5f)*0.035f);
            transform.position=Vector3.Lerp(owner.GetCenterPoint(),position,Mathf.SmoothStep(0,1,Mathf.Clamp01(age/0.18f)));
            if(owner==Player.m_localPlayer&&Time.unscaledTime>=nextAimSample)
            {
                nextAimSample=Time.unscaledTime+1f/30f;
                aimPoint=QuickThrowSpawnGeometry.SampleAim(owner,prefab);
            }
            var desired=ShoulderRotation(owner,prefab,transform.position,aimPoint);
            transform.rotation=Quaternion.Slerp(transform.rotation,desired,1f-Mathf.Exp(-20f*Time.unscaledDeltaTime));
            if(remoteHold)remoteHold.volume=(SorceryEffectSystem.Current?.RemoteShoulderVolume??0f)*Mathf.Clamp01(age/0.12f);
            try { effect?.Tick(); }
            catch(Exception error)
            {
                effect?.Dispose();effect=null;
                TelekinesisNetworkManager.Current?.Log.LogWarning("Quick Throw shoulder effect stopped: "+error.Message);
            }
        }
        internal void Close()
        {
            if(closed)return;closed=true;
            SorceryEffectSystem.Current?.StopShoulderHold(body);
            if(remoteHold)remoteHold.Stop();
            try { effect?.Dispose(); }
            finally {effect=null;gameObject.SetActive(false);Destroy(gameObject);}
        }
        private void OnDisable(){SorceryEffectSystem.Current?.StopShoulderHold(body);if(remoteHold)remoteHold.Stop();}
        private void OnDestroy(){SorceryEffectSystem.Current?.StopShoulderHold(body);if(remoteHold)remoteHold.Stop();effect?.Dispose();effect=null;}
    }
}
