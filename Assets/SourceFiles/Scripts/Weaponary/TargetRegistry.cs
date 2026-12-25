using System.Collections.Generic;
using UnityEngine;

// Attach to an empty GameObject
public class TargetRegistry : MonoBehaviour
{
    public IReadOnlyList<Target> Targets => Target.Active;
    public int Count => Target.Active.Count;

    // Returns null if there are no targets
    public Target GetClosest(Vector3 position)
    {
        Target closest = null;
        float bestSqrDistance = float.PositiveInfinity;

        foreach (Target target in Target.Active)
        {
            float sqrDistance = (target.transform.position - position).sqrMagnitude;
            if (sqrDistance < bestSqrDistance)
            {
                bestSqrDistance = sqrDistance;
                closest = target;
            }
        }

        return closest;
    }

    // Fills a list you supply, so repeated calls don't allocate a new one
    public void GetInRange(Vector3 position, float radius, List<Target> results)
    {
        results.Clear();
        float sqrRadius = radius * radius;

        foreach (Target target in Target.Active)
        {
            if ((target.transform.position - position).sqrMagnitude <= sqrRadius)
                results.Add(target);
        }
    }

    public List<Target> getAvailableTargets(HomingSystem homingSystem){
        var results = new List<Target>();
        foreach (Target target in Target.Active)
        {
            if(homingSystem.TryLock(target))
                results.Add(target);
                homingSystem.ReleaseLock();
        }

        return results;
    }

}