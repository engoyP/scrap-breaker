using System;

namespace ScrapBreaker
{
    public interface IDamageablePart
    {
        int ApplyDamage(int level, float damage);
    }

    [Serializable]
    public sealed class PartState
    {
        public int id, paidMask;
        public float hp;

        public static int Mask(float health, int maximum)
        {
            if (health <= 0) return 15;
            if (health <= maximum * .25f) return 7;
            if (health <= maximum * .5f) return 3;
            return health <= maximum * .75f ? 1 : 0;
        }

        public static int Paid(int mask, int pieces)
        {
            if (mask == 15) return pieces;
            return (mask & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1);
        }

        public int Hit(int level, int hardness, float damage, int maximum, int pieces)
        {
            if (level < hardness || damage <= 0 || hp <= 0) return 0;
            int before = Paid(paidMask, pieces);
            hp = Math.Max(0, hp - damage);
            paidMask |= Mask(hp, maximum);
            return Paid(paidMask, pieces) - before;
        }
    }
}
