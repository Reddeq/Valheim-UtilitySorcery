using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Registration is explicit: unknown movement controllers must opt in through an adapter.
    public static class TelekinesisTargets
    {
        private static readonly List<Func<Rigidbody, TelekinesisTargetAdapter>> adapters = new List<Func<Rigidbody, TelekinesisTargetAdapter>>();
        private static readonly List<Predicate<Rigidbody>> exclusions = new List<Predicate<Rigidbody>>();
        public static void RegisterAdapter(Func<Rigidbody, TelekinesisTargetAdapter> factory) => adapters.Add(factory ?? throw new ArgumentNullException(nameof(factory)));
        public static void RegisterExclusion(Predicate<Rigidbody> excluded) => exclusions.Add(excluded ?? throw new ArgumentNullException(nameof(excluded)));
        public static void UnregisterAdapter(Func<Rigidbody, TelekinesisTargetAdapter> factory) => adapters.Remove(factory);
        public static void UnregisterExclusion(Predicate<Rigidbody> excluded) => exclusions.Remove(excluded);

        internal static TelekinesisTargetAdapter Resolve(Rigidbody body)
        {
            if (!body || body.GetComponentInParent<Character>()) return null;
            foreach (var exclude in exclusions) if (exclude(body)) return null;
            foreach (var factory in adapters)
            {
                var adapter = factory(body);
                if (adapter != null) return adapter;
            }
            var ship = body.GetComponentInParent<Ship>();
            if (ship) return new TelekinesisTransportAdapter(ship);
            var cart = body.GetComponentInParent<Vagon>();
            if (cart) return new TelekinesisTransportAdapter(cart);
            if (body.GetComponent<ItemDrop>() || body.GetComponent<TreeLog>()) return new TelekinesisTargetAdapter(body);
            return null;
        }
    }

    public class TelekinesisTargetAdapter
    {
        public Rigidbody Body { get; }
        public ZNetView View { get; }
        public Rigidbody[] Bodies { get; protected set; }
        public virtual bool AllowsQuickThrow => Bodies.Length==1 && !(this is TelekinesisTransportAdapter)
            && !Body.GetComponentInParent<Ship>()&&!Body.GetComponentInParent<Vagon>();
        public bool IsLargeProjectile
        {
            get
            {
                if (Body.GetComponent<TreeLog>() || Body.GetComponent<Ship>() || Body.GetComponent<Vagon>()) return true;
                var bounds = new Bounds(Body.worldCenterOfMass, Vector3.zero);
                foreach (var collider in colliders)
                    if (collider && collider.enabled && !collider.isTrigger && OwnsCollider(collider)) bounds.Encapsulate(collider.bounds);
                return bounds.size.sqrMagnitude > 4f;
            }
        }
        private readonly Collider[] colliders;
        internal Collider[] ShapeColliders=>colliders;
        private readonly ZSyncTransform sync;
        private readonly ItemDrop item;
        public TelekinesisTargetAdapter(Rigidbody body)
        {
            Body = body ? body : throw new ArgumentNullException(nameof(body));
            Bodies = new[] { Body };
            View = body.GetComponent<ZNetView>();
            sync = body.GetComponent<ZSyncTransform>();
            colliders = body.GetComponentsInChildren<Collider>();
            item = body.GetComponent<ItemDrop>();
        }

        public virtual bool CanControl(Player player) => CanRequest(player) && View.IsOwner();

        internal virtual bool CanFollow(Player player) => CanControl(player);

        public virtual bool CanRequest(Player player) => Body && !Body.isKinematic && Body.gameObject.activeInHierarchy
            && View && View.IsValid() && sync && sync.enabled && sync.m_syncPosition
            && sync.m_syncRotation && !Body.GetComponentInParent<Character>()
            && (!item || (item.m_itemData != null && (item.m_itemData.m_stack > 0 || TelekinesisLaunchCost.ChargedZero(View)) && !RecallFlight.Locked(item)));

        public virtual float EffectiveMass(float cargoMultiplier, float passengerMultiplier) =>
            item ? Mathf.Max(Body.mass, item.m_itemData.GetWeight()) : Body.mass;

        public virtual void ApplyAcceleration(Vector3 acceleration, Vector3 gravityCompensation)
        {
            // Acceleration mode deliberately leaves native mass unchanged. The controller already
            // accounts for effective mass (including stacks) when calculating this acceleration.
            Body.AddForce(acceleration + (Body.useGravity ? gravityCompensation : Vector3.zero), ForceMode.Acceleration);
        }

        public virtual void ApplyImpulse(Vector3 velocityGain)
        {
            foreach (var body in Bodies) body.AddForce(velocityGain * body.mass, ForceMode.Impulse);
        }

        protected virtual bool OwnsCollider(Collider collider) => collider.attachedRigidbody == Body;

        public float DistanceTo(Vector3 point)
        {
            var squared = float.PositiveInfinity;
            foreach (var collider in colliders)
                if (collider && collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy
                    && OwnsCollider(collider)&&TelekinesisGeometry.SupportsClosest(collider))
                    squared = Mathf.Min(squared, (collider.ClosestPoint(point) - point).sqrMagnitude);
            return Mathf.Sqrt(squared);
        }
    }
}
