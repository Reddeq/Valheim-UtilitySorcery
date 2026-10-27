using ReddeqsUtilitySorcery.Core;
using System;
using HarmonyLib;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Creatures
{
    [DisallowMultipleComponent]
    internal sealed class RunicDeerShift : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Character, float> Altitude = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private static readonly AccessTools.FieldRef<Character, float> GroundTouch = AccessTools.FieldRefAccess<Character, float>("m_lastGroundTouch");
        private static readonly Action<Character> ResetContact = (Action<Character>)Delegate.CreateDelegate(typeof(Action<Character>), AccessTools.Method(typeof(Character), "ResetGroundContact"));
        private static readonly Action<Character> ResetLiquid = (Action<Character>)Delegate.CreateDelegate(typeof(Action<Character>), AccessTools.Method(typeof(Character), "InvalidateCachedLiquidDepth"));
        private static readonly AccessTools.FieldRef<AnimalAI, Character> Target = AccessTools.FieldRefAccess<AnimalAI, Character>("m_target");
        private static readonly AccessTools.FieldRef<Character, Rigidbody> GroundBody = AccessTools.FieldRefAccess<Character, Rigidbody>("m_lastGroundBody");
        private static readonly AccessTools.FieldRef<Character, Rigidbody> AttachBody = AccessTools.FieldRefAccess<Character, Rigidbody>("m_lastAttachBody");
        private static readonly AccessTools.FieldRef<Character, Collider> GroundCollider = AccessTools.FieldRefAccess<Character, Collider>("m_lastGroundCollider");
        private Character deer;
        private ZNetView view;
        private AnimalAI ai;
        private Rigidbody body;
        private ZSyncTransform sync;
        private float nextTechnical, nextMelee, nextFlee, nextProjectileScan;
        private int lastFrame = -1;
        private void Awake()
        { deer = GetComponent<Character>(); view = GetComponent<ZNetView>(); ai = GetComponent<AnimalAI>(); body = GetComponent<Rigidbody>(); sync = GetComponent<ZSyncTransform>(); }
        internal bool TryEvade(Vector3 threat, bool ordinaryPlayerMelee)
        {
            var content = RunicDeerContent.Current;
            if (content == null || !view || !view.IsValid() || !view.IsOwner() || deer.IsDead()
                || !body || !sync || lastFrame == Time.frameCount || Time.time < nextTechnical
                || ordinaryPlayerMelee && Time.time < nextMelee) return false;
            lastFrame = Time.frameCount; nextTechnical = Time.time + 0.2f;
            if (!RunicDeerDestination.Find(deer, transform.position, threat, content.Config.ShiftDistance.Value, out var destination)) return false;
            var origin = transform.position;
            var previousVelocity = body.linearVelocity;
            var previousAngularVelocity = body.angularVelocity;
            var previousAltitude = Altitude(deer);
            try
            {
                sync.SyncNow();
                if (!view.IsOwner() || (transform.position - origin).sqrMagnitude > 0.01f) return false;
                ResetContact(deer); ResetLiquid(deer); GroundTouch(deer) = 1;
                GroundBody(deer) = null; AttachBody(deer) = null; GroundCollider(deer) = null;
                deer.StopMovement(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                body.position = destination; transform.position = destination; Altitude(deer) = destination.y;
                Physics.SyncTransforms(); sync.SyncNow(); deer.ResetCloth();
            }
            catch (Exception error)
            {
                content.Log.LogError("Runic Deer Shift failed; reverting movement: " + error);
                body.position = origin; transform.position = origin; body.linearVelocity = previousVelocity;
                body.angularVelocity = previousAngularVelocity; Altitude(deer) = previousAltitude;
                try { Physics.SyncTransforms(); sync.SyncNow(); }
                catch (Exception rollbackError) { content.Log.LogError("Runic Deer movement rollback sync failed: " + rollbackError); }
                return false;
            }
            if (ordinaryPlayerMelee) nextMelee = Time.time + content.Config.MeleeCooldown.Value;
            nextFlee = Time.time + 8f;
            if (ai) ai.Alert();
            try { view.InvokeRPC(ZNetView.Everybody, SorceryRpcIds.RunicDeer.Shift, origin, destination); }
            catch (Exception error) { content.Log.LogWarning("Runic Deer Shift cosmetic event failed: " + error.Message); }
            return true;
        }
        private void FixedUpdate()
        {
            if (view && view.IsValid() && view.IsOwner() && !deer.IsDead() && Time.time >= nextProjectileScan)
            {
                nextProjectileScan = Time.time + 0.05f;
                if (RunicDeerProjectileProbe.Threat(deer, out var projectile)) TryEvade(projectile, false);
            }
            if (!view || !view.IsValid() || !view.IsOwner() || !ai || !ai.IsAlerted() || Time.time < nextFlee) return;
            nextFlee = Time.time + 8;
            var threat = Target(ai);
            if (threat && ai.CanSenseTarget(threat) && Vector3.Distance(transform.position, threat.transform.position) < 12)
                TryEvade(threat.transform.position, false);
        }
    }
}
