using System;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Used only by catalog 2. Source scripts are inspected, never copied or activated.
    internal static class DreamRoomProjection
    {
        internal static bool DecorativeChoice(string stablePath, float chance)
        {
            uint hash=2166136261;
            foreach(char c in stablePath) hash=unchecked((hash^c)*16777619);
            return chance>=100 || chance>0 && hash%10000<chance*100;
        }
        internal static bool Include(Transform node, bool root)
        {
            var scripts=node.GetComponents<MonoBehaviour>();
            if(scripts.Any(c=>c && DreamGeometry.IsContent(c.GetType().Name) && !(c is RandomSpawn))) return false;
            // A rigid body or effect volume is gameplay geometry even if its child model
            // looks static. In particular, never retain torch warmth colliders.
            if(node.GetComponent<Rigidbody>() || node.GetComponent<EffectArea>()) return false;
            var spawn=node.GetComponent<RandomSpawn>();
            if(!spawn) return true;
            if(spawn.m_OffObject || spawn.m_dungeonRequireTheme!=0 || spawn.m_requireBiome!=0 || spawn.m_notInLava
                || spawn.m_minElevation> -10000 || spawn.m_maxElevation<10000) return false;
            if(spawn.m_chanceToSpawn>=100) return true; // structural wrappers; children are checked individually
            // These two native fixture families were audited. Random walls, mud piles,
            // pickups and every other unreviewed optional branch stay excluded.
            var name=node.name; int suffix=name.LastIndexOf(" (",StringComparison.Ordinal);
            if(suffix>=0 && name.EndsWith(")",StringComparison.Ordinal)) name=name.Substring(0,suffix);
            if(name!="CastleKit_groundtorch" && name!="CastleKit_groundtorch_green" && name!="waterflow") return false;
            string path=node.name;
            for(var parent=node.parent;parent;parent=parent.parent) path=parent.name+"/"+path;
            return DecorativeChoice(path,spawn.m_chanceToSpawn);
        }
    }
}
