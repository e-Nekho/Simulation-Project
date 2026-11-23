using Simulation.Creatures;
using Simulation.World;
using UnityEngine;

namespace Simulation.Visuals
{
    /// <summary>Поза жителя: покачивание при ходьбе, лёжа во сне, полено в руках, если несёт дрова.</summary>
    [RequireComponent(typeof(Creature))]
    public class VillagerVisual : MonoBehaviour
    {
        public Transform body;
        public GameObject carriedWood;
        public GameObject carriedFood;

        Creature creature;
        Vector3 bodyPos;
        Quaternion bodyRot;
        float phase;

        void Awake()
        {
            creature = GetComponent<Creature>();
            if (body != null) { bodyPos = body.localPosition; bodyRot = body.localRotation; }
        }

        void Update()
        {
            if (body == null) return;
            bool sleeping = creature.IsAlive && creature.IsSleeping;
            bool dead = !creature.IsAlive;
            Vector3 targetPos = bodyPos;
            Quaternion targetRot = bodyRot;
            if (sleeping || dead)
            {
                targetPos = new Vector3(0f, 0.35f, 0f);
                targetRot = Quaternion.Euler(90f, 0f, 0f);
            }
            else if (creature.IsMoving)
            {
                phase += Time.deltaTime * 10f;
                targetPos += new Vector3(0f, Mathf.Abs(Mathf.Sin(phase)) * 0.12f, 0f);
                targetRot = bodyRot * Quaternion.Euler(Mathf.Sin(phase) * 4f, 0f, 0f);
            }
            body.localPosition = Vector3.Lerp(body.localPosition, targetPos, Time.deltaTime * 8f);
            body.localRotation = Quaternion.Slerp(body.localRotation, targetRot, Time.deltaTime * 8f);

            if (carriedWood != null) carriedWood.SetActive(!sleeping && creature.Inventory.Has(ItemType.Wood));
            if (carriedFood != null)
                carriedFood.SetActive(!sleeping && (creature.Inventory.Has(ItemType.Berries) || creature.Inventory.Has(ItemType.WildBerries) || creature.Inventory.Has(ItemType.CookedFood)));
        }
    }
}
