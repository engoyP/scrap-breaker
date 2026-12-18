using UnityEngine;

namespace ScrapBreaker
{
    public sealed class ScrapPart : MonoBehaviour, IDamageablePart
    {
        public ScrapObjectData data;
        public PartState state;
        public int ApplyDamage(int level, float damage)
        {
            int drops = state.Hit(level, data.tier, damage, data.hp, data.pieces);
            if (state.hp <= 0) gameObject.SetActive(false);
            return drops;
        }
    }
}
