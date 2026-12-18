using System.Collections.Generic;
using UnityEngine;

namespace ScrapBreaker
{
    public sealed class ObjectPool
    {
        readonly Stack<ScrapPickupPile>[] free;
        readonly GameObject[] models;

        public ObjectPool(GameObject[] prefabs)
        {
            models = prefabs;
            free = new Stack<ScrapPickupPile>[models.Length];
            for (int i = 0; i < free.Length; i++) free[i] = new Stack<ScrapPickupPile>();
        }

        public ScrapPickupPile Rent(PileState data)
        {
            var pool = free[data.kind];
            var item = pool.Count > 0 ? pool.Pop() :
                Object.Instantiate(models[data.kind]).AddComponent<ScrapPickupPile>();
            item.state = data;
            item.transform.position = data.position;
            item.gameObject.SetActive(true);
            return item;
        }

        public void Release(ScrapPickupPile item)
        {
            item.gameObject.SetActive(false);
            free[item.state.kind].Push(item);
        }
    }
}
