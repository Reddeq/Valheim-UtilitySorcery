using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamNavigationController : MonoBehaviour
    {
        private sealed class Crossing
        {
            internal string Id, Request=Guid.NewGuid().ToString("N");
            internal DreamPoint Before,After;
            internal float Retry,Created;
            internal bool Warned;
        }
        private DreamRoom room;
        private DreamPassageGraph graph;
        private DreamPassageTracking tracking;
        private DreamNavigationEffects effects;
        private readonly HashSet<string> explored=new HashSet<string>(StringComparer.Ordinal);
        private readonly List<Crossing> pending=new List<Crossing>();
        private readonly List<string> failed=new List<string>();
        private Action<DreamPassage,DreamPoint,DreamPoint> crossing;
        private DreamRun observed;
        private bool unavailable,diagnostics;
        private int lastSection=-2;
        private float nextLog;
        private float nextSend;
        private DreamPassageDebug planes;
        internal void Prepare(DreamRoom room)
        {
            this.room=room;graph=new DreamPassageGraph(room.Layout,room.transform.position);tracking=new DreamPassageTracking(graph);crossing=Crossed;
        }
        internal void ResetSample() => tracking?.Reset(true);
        private void Crossed(DreamPassage passage,DreamPoint before,DreamPoint after)
        {
            if(!explored.Add(passage.Id))return;
            pending.Add(new Crossing {Id=passage.Id,Before=before,After=after,Created=Time.realtimeSinceStartup});
        }
        internal void Acknowledge(string request,string id,bool accepted)
        {
            var item=pending.Find(p=>p.Request==request && p.Id==id);
            if(item==null || !accepted)return;
            DreamRunManager.Current?.ConfirmPassage(id);pending.Remove(item);
        }
        private void Update()
        {
            var manager=DreamRunManager.Current;
            bool applies=room && room.Ready && manager && manager.NavigationApplies(room);
            if(!applies)
            {
                tracking?.Reset();effects?.Dispose();effects=null;
                if(planes)planes.gameObject.SetActive(false);
                return;
            }
            var run=manager.NavigationRun;
            if(observed!=run)
            {
                // Inventory receipts/checkpoints replace the run object, not the floor.
                if(observed!=null && (observed.id!=run.id || observed.revision!=run.revision)) {pending.Clear();explored.Clear();}
                observed=run;
                if(run.exploredPassages!=null)foreach(string id in run.exploredPassages)explored.Add(id);
            }
            var player=Player.m_localPlayer;var body=DreamTeleportService.Body();
            if(manager.NavigationTracks && !player.IsTeleporting())
                tracking.Tick(room.transform.InverseTransformPoint(player.transform.position),Time.unscaledDeltaTime,body.radius,body.height,crossing);
            else tracking.Reset(true);
            float now=Time.realtimeSinceStartup;
            if(pending.Count>0 && manager.NavigationTracks && now>=nextSend)
            {
                // A slow receipt must not hold up proofs for more recent doors.
                Crossing item=null;
                foreach(var candidate in pending)if(now>=candidate.Retry){item=candidate;break;}
                if(item!=null)
                {
                    nextSend=now+.06f;
                    item.Retry=now+(item.Warned?5:.4f);
                    manager.SendPassage(item.Request,item.Id,item.Before,item.After);
                    // The host can acknowledge synchronously inside SendPassage.
                    if(pending.Contains(item) && !item.Warned && now-item.Created>6)
                    {
                        // A delayed server receipt must never put fog back over an
                        // actually crossed door. Keep the bounded proof for retries.
                        item.Warned=true;if(failed.Count==8)failed.RemoveAt(0);failed.Add(item.Id);
                        Debug.LogWarning("[DreamNavigation] Passage receipt delayed; retrying: "+item.Id);
                    }
                }
            }
            int selected=graph.Next(tracking.Section);
            if(!unavailable)
            {
                try {effects ??= new DreamNavigationEffects(transform,graph);effects.Tick(tracking.Section,selected,explored,Time.unscaledDeltaTime,now);}
                catch(Exception error) {unavailable=true;effects?.Dispose();effects=null;Debug.LogError("[DreamNavigation] Local effects unavailable: "+error);}
            }
            bool debug=diagnostics && manager.DebugAllowed;
            if(planes)planes.gameObject.SetActive(debug);
            if(debug && tracking.Section!=lastSection && now>=nextLog)
            {lastSection=tracking.Section;nextLog=now+1;Debug.Log(Describe());}
        }
        internal void ToggleDiagnostics()
        {
            diagnostics=!diagnostics;
            if(diagnostics && !planes)planes=DreamPassageDebug.Create(transform,graph.Passages);
            if(planes)planes.gameObject.SetActive(diagnostics);
            Debug.Log(Describe());
        }
        internal string Describe()
        {
            var route=new StringBuilder();int section=tracking.Section;
            for(int count=0;section>=0 && count<=graph.Sections.Count;count++)
            {
                if(count>0)route.Append(" -> ");route.Append(section);
                int edge=graph.Next(section);if(edge<0)break;section=graph.Passages[edge].Other(section);
            }
            int selected=graph.Next(tracking.Section);
            return "[DreamNavigation] section="+tracking.Section+" candle="+graph.Target+" nodes="+graph.Sections.Count+" passages="+graph.Passages.Count
                +" route="+route+" selected="+(selected<0?"none":graph.Passages[selected].Id)+" explored="+explored.Count+" pending="+pending.Count
                +" position_error="+(tracking.Section<0)+" geometry_errors=0 receipt_failures="+string.Join(",",failed)
                +" guidance={"+(effects?.DescribeGuidance()??"not created")+"}";
        }
        private void OnDisable() {tracking?.Reset();effects?.Dispose();effects=null;if(planes)planes.gameObject.SetActive(false);}
        private void OnDestroy() {effects?.Dispose();effects=null;}
    }
}
