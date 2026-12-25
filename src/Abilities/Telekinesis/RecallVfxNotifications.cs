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
        private readonly RecallVisualQueue pending=new RecallVisualQueue();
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
                // Local visuals start without waiting for the routed notification.
                Attach(view.GetComponent<ItemDrop>());
                Effects.RecallHandVfx.Current?.RefreshReturn();
                current.EnsureRouter();
                if(current.router!=null)current.router.InvokeRoutedRPC(ZRoutedRpc.Everybody,SorceryRpcIds.Recall.VisualStart,view.GetZDO().m_uid);
            }
            catch(System.Exception error) { current.Fail(error); }
        }
        private static void Receive(long sender,ZDOID id)
        {
            if(!current||current.failed||sender==0||id==ZDOID.None||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            current.pending.Announce(id,sender,Time.realtimeSinceStartup);
        }
        internal static void NetworkDataReceived(ZDO zdo)
        {
            if(!current||current.failed||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            try
            {
                // Ignore normal ZDOs before any queue entry or component allocation.
                if(RecallLease.Read(zdo,out var marker,false))
                {
                    Effects.RecallHandVfx.Current?.Observe(zdo,marker);
                    if(marker.Kind==RecallObjectKind.ReturningItem)
                    {
                        current.EnsureRouter();
                        if(!TryAttach(marker.Object,marker.Owner))Receive(marker.Owner,marker.Object);
                    }
                }
            }
            catch(System.Exception error) { current.Fail(error); }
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
            RecallTransferTransaction.Report(e=>RecallService.Current?.Log.LogWarning("Recall VFX notifications disabled after failure; gameplay continues: " + e),error);
        }
        private void Tick()
        {
            EnsureRouter();
            if(pending.Count==0||Time.realtimeSinceStartup<nextPoll)return;
            nextPoll=Time.realtimeSinceStartup+0.1f;
            pending.Poll(Time.realtimeSinceStartup,TryAttach);
        }
        private static bool TryAttach(ZDOID id,long sender)
        {
            var zdo=ZDOMan.instance?.GetZDO(id);
            if(RecallLease.Read(zdo,out var marker,false)&&marker.Kind==RecallObjectKind.ReturningItem&&marker.Owner==sender)
            {
                var obj=ZNetScene.instance ? ZNetScene.instance.FindInstance(id) : null;
                if(obj)
                {
                    var item=obj.GetComponent<ItemDrop>();
                    if(item) { Attach(item); return item.GetComponent<RecallItemVfx>(); }
                }
            }
            return false;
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
