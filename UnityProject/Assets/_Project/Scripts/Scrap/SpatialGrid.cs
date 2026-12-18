using System.Collections.Generic;
using UnityEngine;

namespace ScrapBreaker
{
    public sealed class SpatialGrid
    {
        const float CellSize = 4;
        readonly Dictionary<Vector2Int,List<ScrapPickupPile>> cells = new Dictionary<Vector2Int,List<ScrapPickupPile>>();
        readonly ObjectPool pool;
        public SpatialGrid(GameObject[] prefabs) => pool = new ObjectPool(prefabs);
        static Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));

        public void Add(PileState state)
        {
            var key = Cell(state.position);
            if (!cells.TryGetValue(key, out var items))
                cells.Add(key, items = new List<ScrapPickupPile>());
            items.Add(pool.Rent(state));
        }

        public int Collect(Vector3 position, float radius, InventorySystem bag)
        {
            int before = bag.count;
            var center = Cell(position);
            int span = Mathf.CeilToInt(radius / CellSize);
            for (int x = -span; x <= span; x++)
            for (int z = -span; z <= span; z++)
            {
                if (!cells.TryGetValue(center + new Vector2Int(x,z), out var items)) continue;
                for (int i = items.Count - 1; i >= 0 && bag.count < bag.capacity; i--)
                {
                    var pile = items[i];
                    if ((position - pile.state.position).sqrMagnitude > radius * radius) continue;
                    ScrapTransferService.TryTransferScrap(pile.state.stock, bag);
                    if (pile.state.stock.count != 0) continue;
                    pool.Release(pile);
                    items.RemoveAt(i);
                }
            }
            return bag.count - before;
        }

        public bool TryNearest(Vector3 origin, out Vector3 point)
        {
            float best = float.PositiveInfinity;
            point = origin;
            foreach (var bucket in cells.Values)
            foreach (var pile in bucket)
            {
                float distance = (pile.state.position - origin).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                point = pile.state.position;
            }
            return !float.IsPositiveInfinity(best);
        }

        public PileState[] Snapshot()
        {
            var all = new List<PileState>();
            foreach (var bucket in cells.Values)
                foreach (var pile in bucket) all.Add(pile.state);
            return all.ToArray();
        }
    }
}
