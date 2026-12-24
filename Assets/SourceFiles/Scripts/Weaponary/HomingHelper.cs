using UnityEngine;
using System.Collections.Generic;



public class HomingHelper : MonoBehaviour{

[SerializeField] private TargetRegistry m_registry;
[SerializeField] private Transform m_transform;

private InfraredHomingSystem irLocker;
private SemiActiveHomingSystem radarLocker1;
private ActiveHomingSystem radarLocker;

void Awake(){

}


private void Update()
{
    Target nearest = m_registry.GetClosest(m_transform.position);
    if (nearest != null)
    {
        Debug.Log($"{m_registry.Count} targets, nearest is {nearest.name}");
    }
}

}