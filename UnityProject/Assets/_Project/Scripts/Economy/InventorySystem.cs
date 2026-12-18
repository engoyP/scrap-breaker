using System;

namespace ScrapBreaker
{
    [Serializable]
    public sealed class InventorySystem
    {
        public int capacity;
        public int count;
        public int baseValue;

        public InventorySystem(int capacity) => this.capacity = capacity;
        public bool Valid => capacity > 0 && count >= 0 && count <= capacity &&
            baseValue >= count && baseValue <= count * 45;

        public void Clear()
        {
            count = 0;
            baseValue = 0;
        }
    }
}
