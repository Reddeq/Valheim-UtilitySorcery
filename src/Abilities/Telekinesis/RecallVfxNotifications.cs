using System.Collections.Generic;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // One event per actual return. Only announced ZDOIDs can enter the bounded
    // late-arrival queue; ordinary dropped weapons never receive observers.
    internal sealed class RecallVfxNotifications : MonoBehaviour
    {
        private static RecallVfxNotifications current;
        private readonly Dictionary<ZDOID,Pending> pending=new Dictionary<ZDOID,Pending>();
        private readonly List<ZDOID> completed=new List<ZDOID>();
        private struct Pending { internal long Sender; internal float Until; }
        private ZRoutedRpc router;
        private float nextPoll;
        private bool failed;
        private void Awake() { current=this; }
        private void EnsureRouter()
        {
            if(router==ZRoutedRpc.instance)return;
            pending.Clear(); router=ZRoutedRpc.instance;
            // The native API has no Unregister. A static receiver references only
            // current, never a destroyed controller/world; new routers register once.
            if(router!=null)router.Register<ZDOID>(SorceryRpcIds.Recall.VisualStart,Receive);
        }
        internal static void Notify(ZNetView view)
        {
            if(!current||current.failed||!view||!view.IsValid()||!view.IsOwner())return;
            try
            {
                current.EnsureRouter();
                if(current.router!=null)current.router.InvokeRoutedRPC(ZRoutedRpc.Everybody,SorceryRpcIds.Recall.VisualStart,view.GetZDO().m_uid);
            }
            catch(System.Exception error) { current.Fail(error); }
        }
        private static void Receive(long sender,ZDOID id)
        {
            if(!current||current.failed||sender==0||id==ZDOID.None||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            if(current.pending.Count>=128&&!current.pending.ContainsKey(id))return;
            current.pending[id]=new Pending{Sender=sender,Until=Time.realtimeSinceStartup+3};
        }
        private void Update()
        {
            if(failed)return;
            try { Tick(); }
            catch(System.Exception error) { Fail(error); }
        }
        private void Fail(System.Exception error)
        {
            if(failed)return;
            failed=true; pending.Clear();
            RecallService.Current?.Log.LogWarning("Recall VFX notifications disabled after failure; gameplay continues: " + error);
        }
        private void Tick()
        {
            EnsureRouter();
            if(pending.Count==0||Time.realtimeSinceStartup<nextPoll)return;
            nextPoll=Time.realtimeSinceStartup+0.1f; completed.Clear();
            foreach(var pair in pending)
            {
                var zdo=ZDOMan.instance?.GetZDO(pair.Key);
                if(RecallLease.Read(zdo,out var marker,false)&&marker.Kind==RecallObjectKind.ReturningItem&&marker.Owner==pair.Value.Sender)
                {
                    var obj=ZNetScene.instance ? ZNetScene.instance.FindInstance(pair.Key) : null;
                    if(obj)
                    {
                        var item=obj.GetComponent<ItemDrop>();
                        if(item)Attach(item);
                        completed.Add(pair.Key); continue;
                    }
                }
                if(Time.realtimeSinceStartup>=pair.Value.Until)completed.Add(pair.Key);
            }
            foreach(var id in completed)pending.Remove(id);
        }
        internal static void Attach(ItemDrop item)
        {
            if(!item||RecallService.Current==null||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            var view=item.GetComponent<ZNetView>();
            if(view&&view.IsValid()&&RecallLease.ReturningVisual(view.GetZDO())&&!item.GetComponent<RecallItemVfx>())
                item.gameObject.AddComponent<RecallItemVfx>();
        }
        private void OnDestroy() { pending.Clear(); if(current==this)current=null; router=null; }
    }
}
