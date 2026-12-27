using UnityEngine;
using System.Collections.Generic;



public class HomingHelper : MonoBehaviour{

[SerializeField] private TargetRegistry m_registry;
[SerializeField] private Transform m_transform;

private InfraredHomingSystem irLocker;
private SemiActiveHomingSystem radarLocker1;
private ActiveHomingSystem radarLocker;

[SerializeField]private Rigidbody rigidBody;
private Missile antiAirMissile;
private bool missileLaunched;


void Awake(){
    Airfoil naca2412 = new Airfoil(CSV_Utils.Read("Airfoils/NASA_AMES_63A108_MOD_Re1e6"));

    irLocker = new InfraredHomingSystem();

    antiAirMissile = new LQRAntiAirMissile(rigidBody, irLocker, new SolidFuelEngine(15000.0, 60.0));
    MissileWings.AddAim120Wings(antiAirMissile, naca2412);
    rigidBody.maxAngularVelocity = 100f;

}


private void Update()
{
    var list = m_registry.getAvailableTargets(irLocker);

    foreach (Target target in list)
    {
        Debug.Log($"IR Locked target name = {target.name}");

        if (Input.GetMouseButtonDown(0) && !irLocker.ValidateLock())
        {
            Vector3 direction = GetTargetDirection(target);
            if (direction.sqrMagnitude < 0.00001f)
                continue;

            antiAirMissile.TryLock(target);
            antiAirMissile.Attack();

            Rigidbody platformRb = rigidBody.transform.parent != null
                ? rigidBody.transform.parent.GetComponentInParent<Rigidbody>()
                : null;
            antiAirMissile.Release(platformRb, Vector3.up, 350f);
            missileLaunched = true;

            Debug.Log("Missile has been fired!");

            break;
        }
    }
}

void FixedUpdate()
{
    if (missileLaunched)
        antiAirMissile.computeForces();
}

private Vector3 GetTargetDirection(Target target)
{
    if (target == null)
    {
        Debug.LogError("LOCK FAILED!");
        return Vector3.zero;
    }

    return (target.RigidBody.worldCenterOfMass - rigidBody.position).normalized;
}

}
