using System;

namespace ScrapBreaker
{
    public static class SawHeat
    {
        // Heat belongs to the saw even when holstered. Only cooling can release the lock.
        public static bool Tick(ref float heat, ref bool locked, float dt, int cooling, bool held, bool push, bool validContact)
        {
            
            if (validContact && !locked && (held || push))
            {
                heat = push ? heat * .5f : Math.Min(1f, heat + dt * .17f);
                locked = heat >= 1f;
                return true;
            }
            heat = Math.Max(0f, heat - dt * (.32f + .08f * cooling));
            if (heat <= .15f) locked = false;
            return false;
        }
    }
}
