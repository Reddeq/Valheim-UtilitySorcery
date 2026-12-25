using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisDamagePolicy
    {
        internal static float Multiplier(GameObject root, TelekinesisConfig config) => root.GetComponent<Character>()
            ? config.CharacterDamageMultiplier.Value : root.GetComponent<WearNTear>() ? config.StructureDamageMultiplier.Value : config.ResourceDamageMultiplier.Value;

        internal static bool PermittedPrefab(GameObject root, TelekinesisConfig config)
        {
            if (!root || root.GetComponent<PrivateArea>() || root.GetComponent<MineRock>() || root.GetComponent<MineRock5>()) return false;
            if (root.GetComponent<Character>()) return true; // Actual PvP state is checked at the moment of damage.
            var log = root.GetComponent<TreeLog>(); if (log) return log.m_minToolTier == 0;
            var tree = root.GetComponent<TreeBase>(); if (tree) return tree.m_minToolTier == 0;
            var piece = root.GetComponent<WearNTear>(); if (piece) return piece.m_minToolTier == 0;
            var simple = root.GetComponent<Destructible>();
            if (!simple || simple.m_minToolTier > 0) return false;
            var name = Utils.GetPrefabName(root);
            foreach (var entry in config.AllowedResourcePrefabs.Value.Split(',')) if (entry.Trim() == name) return true;
            var drops = root.GetComponent<DropOnDestroyed>();
            if (!drops || drops.m_dropWhenDestroyed.m_drops.Count == 0) return false;
            foreach (var drop in drops.m_dropWhenDestroyed.m_drops)
            {
                if (!drop.m_item) return false;
                var resource = drop.m_item.name;
                if (resource != "Stone" && resource != "Wood" && resource != "Resin" && resource != "RoundLog") return false;
            }
            return true;
        }

        internal static bool TryDamage(Collider collider, Player attacker, Vector3 point, Vector3 direction,
            HitData.DamageTypes baseDamage, TelekinesisConfig config, out float damageBeforeResistance)
        {
            damageBeforeResistance = 0;
            if (!collider || !attacker || !TelekinesisThrowDamage.Valid(baseDamage) || baseDamage.GetTotalDamage() <= 0) return false;
            var root = Projectile.FindHitObject(collider);
            var destructible = root ? root.GetComponent<IDestructible>() : null;
            var component = destructible as Component;
            if (!component || !PermittedPrefab(root, config)) return false;
            if (component is Player victim && (victim == attacker || !victim.IsPVPEnabled() || !attacker.IsPVPEnabled())) return false;
            var character = component as Character;
            var view = character && character.m_nViewOverride ? character.m_nViewOverride : root.GetComponent<ZNetView>();
            // Called only by the server-authorized recipient. Public Damage dispatches
            // the local-owner RPC synchronously, so the receipt measures actual health loss.
            if (!view || !view.IsValid() || !view.IsOwner()) return false;
            if (!TelekinesisPermissions.Allowed(attacker.GetPlayerID(), point, component.transform.position, 0, true)) return false;
            float multiplier;
            float fallbackHealth;
            if (character)
            {
                if (character == attacker || character.IsDead()) return false;
                multiplier = config.CharacterDamageMultiplier.Value;
                fallbackHealth = character.GetHealth();
            }
            else if (component is TreeLog log)
            {
                if (log.m_minToolTier > 0) return false;
                multiplier = config.ResourceDamageMultiplier.Value;
                fallbackHealth = 0; // TreeLog initializes its ZDO health in Awake.
            }
            else if (component is TreeBase tree)
            {
                if (tree.m_minToolTier > 0) return false;
                multiplier = config.ResourceDamageMultiplier.Value;
                fallbackHealth = tree.m_health;
            }
            else if (component is WearNTear piece)
            {
                if (piece.m_minToolTier > 0) return false;
                multiplier = config.StructureDamageMultiplier.Value;
                fallbackHealth = piece.m_health;
            }
            else if (component is Destructible simple)
            {
                if (simple.m_minToolTier > 0) return false;
                multiplier = config.ResourceDamageMultiplier.Value;
                fallbackHealth = simple.m_health * (1 + Game.m_worldLevel * Game.instance.m_worldLevelMineHPMultiplier);
            }
            else return false;
            var zdo = view.GetZDO();
            var before = character ? character.GetHealth() : zdo.GetFloat(ZDOVars.s_health, fallbackHealth);
            if (before <= 0 || !TelekinesisBalance.Finite(before)) return false;
            var damage=baseDamage;damage.Modify(multiplier);
            if(!TelekinesisThrowDamage.Valid(damage)||damage.GetTotalDamage()<=0)return false;
            var hit = new HitData
            {
                m_point = point, m_dir = direction.normalized, m_hitCollider = collider,
                m_blockable = true, m_dodgeable = true, m_ranged = true, m_ignorePVP = false,
                m_toolTier = 0, m_pushForce = 0, m_backstabBonus = 1, m_skillRaiseAmount = 0,
                m_hitType = HitData.HitType.PlayerHit
            };
            hit.m_damage = damage;
            hit.SetAttacker(attacker);
            destructible.Damage(hit);
            var destroyed = !component || !view || !view.IsValid();
            var after = destroyed ? 0 : character ? character.GetHealth() : zdo.GetFloat(ZDOVars.s_health, fallbackHealth);
            if (!TelekinesisBalance.Finite(after) || after >= before) return false;
            damageBeforeResistance = damage.GetTotalDamage();
            return true;
        }

    }
}
