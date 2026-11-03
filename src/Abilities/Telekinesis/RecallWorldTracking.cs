using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Only exact objects registered by a confirmed weapon launch/native item drop
    // participate. This keeps their instances alive, not the surrounding world zone.
    internal sealed class RecallWorldTracking : MonoBehaviour
    {
        private static readonly HashSet<RecallWorldTracking> Tracked = new HashSet<RecallWorldTracking>();
        private RecallService service;
        private RecallService.Shot shot;
        private ZNetView view;
        private Projectile projectile;
        private bool originalSpawnOnTtl, stopped, expiryArmed;
        private Vector3 previous;
        private float stalled, renew;
        private float ttlBeforeExpiry;

        internal void Initialize(RecallService service, RecallService.Shot shot, Projectile projectile = null)
        {
            this.service = service; this.shot = shot; this.projectile = projectile;
            view = GetComponent<ZNetView>(); previous = transform.position;
            if (projectile) { originalSpawnOnTtl = projectile.m_spawnOnTtl; projectile.m_spawnOnTtl = true; }
            Tracked.Add(this);
            Renew();
        }
        private bool Authorized => !stopped && service != null && shot != null && view && view.IsValid()
            && RecallRules.CanRetain(view.IsOwner(), PlayerAuthority.IsWorldReady, service.Available(shot.Owner), shot.State.Phase);
        private void Renew()
        {
            // Keep a landed item instantiated during its delay, but let another
            // player legitimately pick it up before the return starts.
            if (view && view.IsValid() && view.IsOwner() && (projectile || shot.State.Phase == RecallPhase.Returning))
                view.GetZDO().Set(SorceryZdoKeys.Recall.KeepAliveUntil, RecallFlight.Now + TimeSpan.FromSeconds(6).Ticks);
            if (view && view.IsValid() && view.IsOwner())
            {
                var zdo=view.GetZDO();
                var kind=projectile ? RecallObjectKind.Projectile : shot.State.Phase==RecallPhase.Returning ? RecallObjectKind.ReturningItem : RecallObjectKind.LandedItem;
                zdo.Set(SorceryZdoKeys.Recall.OwnershipLease,new RecallLeaseMarker(shot.Id,zdo.m_uid,shot.Owner.GetZDOID(),zdo.GetOwner(),zdo.GetPrefab(),kind,
                    RecallFlight.Now+TimeSpan.FromSeconds(6).Ticks).Encode());
            }
            renew = Time.time + 2;
        }
        private void FixedUpdate()
        {
            try
            {
                if (!Authorized) { Stop(); return; }
                if (Time.time >= renew) Renew();
                if (!projectile || shot.State.Phase != RecallPhase.Thrown || expiryArmed) return;
                var position = projectile.transform.position;
                stalled = RecallRules.StalledSeconds(stalled, Vector3.Distance(previous, position), Time.fixedDeltaTime);
                previous = position;
                if (!RecallRules.EndOutbound(ZNetScene.instance && ZNetScene.instance.OutsideActiveArea(position), stalled)) return;
                // Native FixedUpdate expires only when TTL crosses positive -> zero.
                // Its own SpawnOnHit creates the one real ItemDrop; no copy is made here.
                expiryArmed = true;
                ttlBeforeExpiry = projectile.m_ttl;
                projectile.m_spawnOnTtl = true;
                projectile.m_ttl = Time.fixedDeltaTime;
            }
            catch (Exception error) { service?.Log.LogError("Recall world tracking stopped: " + error); Stop(); }
        }
        // Presentation observes the actual operation across projectile -> ItemDrop handoff.
        // Never retain a cosmetic boolean after the tracked world object has gone away.
        internal static void CollectActiveShots(List<RecallService.Shot> result)
        {
            result.Clear();
            foreach (var tracked in Tracked)
            {
                if (!tracked || !tracked.Authorized) continue;
                var shot = tracked.shot;
                if (!RecallRules.Removed(shot.Owner.GetInventory().ContainsItem(shot.Original), shot.Count, shot.Original.m_stack)) continue;
                if (!result.Contains(shot)) result.Add(shot);
            }
        }
        internal static void KeepLoaded(List<ZDO> currentNearObjects)
        {
            foreach (var tracked in Tracked)
            {
                if (!tracked || !tracked.Authorized) continue;
                var zdo = tracked.view.GetZDO();
                if (!currentNearObjects.Contains(zdo)) currentNearObjects.Add(zdo);
            }
        }
        internal static void Release(GameObject item)
        {
            if (!item) return;
            var tracked = item.GetComponent<RecallWorldTracking>();
            if (tracked) tracked.Stop();
        }
        internal static void PublishReturning(GameObject item)
        {
            var tracked=item ? item.GetComponent<RecallWorldTracking>() : null;
            if(tracked && tracked.Authorized) tracked.Renew();
        }
        internal static void Shutdown()
        {
            foreach (var tracked in new List<RecallWorldTracking>(Tracked)) if (tracked) tracked.Stop();
            Tracked.Clear();
        }
        internal static void ReleaseForTransition(Player player)
        {
            foreach (var tracked in new List<RecallWorldTracking>(Tracked))
                if (tracked && tracked.shot?.Owner == player)
                { tracked.shot.State.MoveTo(RecallPhase.Cancelled); tracked.Stop(); }
        }
        private void Stop()
        {
            if (stopped) return;
            stopped = true; Tracked.Remove(this);
            try
            {
                if (view && view.IsValid() && view.IsOwner())
                {
                    var zdo=view.GetZDO();
                    zdo.Set(SorceryZdoKeys.Recall.KeepAliveUntil, 0L);
                    if(RecallLeaseMarker.TryParse(zdo.GetString(SorceryZdoKeys.Recall.OwnershipLease,""),out var marker)&&marker.Throw==shot.Id)
                        zdo.Set(SorceryZdoKeys.Recall.OwnershipLease, "");
                }
                if (projectile)
                {
                    // Once native respawn was attempted, including an ambiguous
                    // exception, TTL must never authorize another respawn.
                    projectile.m_spawnOnTtl = !shot.State.DropAttempted && originalSpawnOnTtl;
                    // Cancelling an armed expiry before its native callback must not
                    // leave a tiny TTL without item respawn enabled.
                    if (RecallRules.RestoreScheduledExpiry(expiryArmed, shot.State.DropAttempted, shot.State.Phase))
                        projectile.m_ttl = ttlBeforeExpiry;
                }
            }
            catch (Exception error) { service?.Log.LogError("Recall keep-alive cleanup failed; lease will expire: " + error); }
            enabled = false; Destroy(this);
        }
        private void OnDisable() => Stop();
    }
}
