namespace ScrapBreaker
{
    public static class RunSeed
    {
        public static int Index(int seed, int draft, int slot, int range)
        {
            uint x = unchecked((uint)seed + (uint)draft * 0x9e3779b9u + (uint)slot * 0x85ebca6bu);
            x ^= x >> 16;
            x = unchecked(x * 0x7feb352du);
            x ^= x >> 15;
            return (int)(x % (uint)range);
        }
    }
}
