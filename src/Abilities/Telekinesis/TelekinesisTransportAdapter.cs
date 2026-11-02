using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisTransportAdapter : TelekinesisTargetAdapter
    {
        private readonly Ship ship;
        private readonly Vagon cart;
        private readonly Container[] containers;
        private readonly Rigidbody[] bodies;
        private readonly ZNetView[] views;

        internal TelekinesisTransportAdapter(Ship ship) : base(ship.GetComponent<Rigidbody>())
        {
            this.ship = ship;
            containers = ship.GetComponentsInChildren<Container>();
            bodies = new[] { Body };
            Bodies = bodies;
            views = ship.GetComponentsInChildren<ZNetView>();
        }

        internal TelekinesisTransportAdapter(Vagon cart) : base(cart.GetComponent<Rigidbody>())
        {
            this.cart = cart;
            containers = cart.GetComponentsInChildren<Container>();
            // Vagon.SetMass divides TOTAL mass between these bodies. Do not add the
            // native cargo contribution again or detach/disable its wheel joints.
            bodies = cart.GetComponentsInChildren<Rigidbody>();
            Bodies = bodies;
            views = cart.GetComponentsInChildren<ZNetView>();
        }

        public override bool CanRequest(Player player)
        {
            if (!base.CanRequest(player)) return false;
            // A harness/helmsman actively controls motion. Refuse instead of fighting that controller.
            if (cart && cart.InUse()) return false;
            if (ship && ((ship.m_shipControlls && ship.m_shipControlls.HaveValidUser())
                || ship.GetSpeedSetting() != Ship.Speed.Stop)) return false;
            foreach (var container in containers)
                if (!container || container.IsInUse()) return false;
            foreach (var view in views)
                if (!view || !view.IsValid()) return false;
            foreach (var body in bodies)
                if (!body || body.isKinematic || !body.gameObject.activeInHierarchy) return false;
            return true;
        }

        public override bool CanControl(Player player)
        {
            if (!base.CanControl(player)) return false;
            foreach (var view in views) if (!view.IsOwner()) return false;
            foreach (var container in containers) if (!container.IsOwner()) return false;
            return true;
        }

        // Opening the native inventory is allowed during passive following. The
        // harness/helm and every native network owner must still be uncontested.
        internal override bool CanFollow(Player player)
        {
            if (!base.CanRequest(player) || !View.IsOwner() || cart && cart.IsAttached()
                || ship && ((ship.m_shipControlls && ship.m_shipControlls.HaveValidUser())
                    || ship.GetSpeedSetting() != Ship.Speed.Stop)) return false;
            foreach (var view in views) if (!view || !view.IsValid() || !view.IsOwner()) return false;
            foreach (var container in containers) if (!container || !container.IsOwner()) return false;
            foreach (var body in bodies) if (!body || body.isKinematic || !body.gameObject.activeInHierarchy) return false;
            return true;
        }

        protected override bool OwnsCollider(Collider collider)
        {
            foreach (var body in bodies) if (collider.attachedRigidbody == body) return true;
            return false;
        }

        public override float EffectiveMass(float cargoMultiplier, float passengerMultiplier)
        {
            var physical = 0f;
            foreach (var body in bodies) physical += body.mass;
            var cargo = 0f;
            foreach (var container in containers) cargo += container.GetInventory().GetTotalWeight();
            var passengers = 0f;
            foreach (var passenger in Player.GetAllPlayers())
            {
                if (!passenger || passenger.IsDead()) continue;
                var ground = passenger.GetLastGroundCollider();
                var attachment = passenger.GetAttachPoint();
                var onBoard = ship ? ship.IsPlayerInBoat(passenger)
                    : (passenger.IsOnGround() && ground && ground.GetComponentInParent<Vagon>() == cart)
                        || (attachment && attachment.IsChildOf(cart.transform));
                if (!onBoard) continue;
                var passengerBody = passenger.GetComponent<Rigidbody>();
                if (passengerBody) passengers += passengerBody.mass;
                // Body mass is available for all passengers. Remote carried inventories are
                // not fully replicated by vanilla; only locally available contents contribute.
                passengers += passenger.GetInventory().GetTotalWeight();
            }
            return TelekinesisBalance.TransportMass(physical, cargo, cart ? cart.m_itemWeightMassFactor : 0f,
                cargoMultiplier, passengers, passengerMultiplier);
        }

        public override void ApplyAcceleration(Vector3 acceleration, Vector3 gravityCompensation)
        {
            // Uniform acceleration at each native centre of mass preserves wheel constraints
            // and introduces no artificial torque. Ship buoyancy/sails and passenger attachments still run.
            foreach (var body in bodies)
                body.AddForce(acceleration + (body.useGravity ? gravityCompensation : Vector3.zero), ForceMode.Acceleration);
        }
    }
}
