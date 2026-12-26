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


void Awake(){
    Airfoil naca2412 = new Airfoil(CSV_Utils.Read("Airfoils/NACA2412"));

    irLocker = new InfraredHomingSystem();

    antiAirMissile = new Missile(rigidBody, irLocker, new SolidFuelEngine(15000.0, 60.0));
    MissileWings.AddAim120Wings(antiAirMissile, naca2412);
    rigidBody.maxAngularVelocity = 20f;

}


private void Update()
{
    var list = m_registry.getAvailableTargets(irLocker);

    foreach (Target target in list)
    {
        Debug.Log($"IR Locked target name = {target.name}");

        if (Input.GetMouseButtonDown(0) && !irLocker.ValidateLock())
        {
            antiAirMissile.TryLock(target);

            Rigidbody missileRb = CreateMissileRigidbody(target);

            antiAirMissile.Release(missileRb);

            Debug.Log("Missile has been fired!");

            break;
        }
    }
}

void FixedUpdate()
{
    antiAirMissile.computeForces();
}

private Rigidbody CreateMissileRigidbody(Target target)
{
    if(target == null){
        Debug.Log("LOCK FAILED!");
    }
    Vector3 direction =
        (target.RigidBody.worldCenterOfMass - transform.position).normalized;

    // Create a new Rigidbody
    GameObject missile = new GameObject("Missile");

    // Position and orient toward target
    missile.transform.position = transform.position;
    missile.transform.rotation = Quaternion.LookRotation(direction);

    // Add Rigidbody
    Rigidbody rb = missile.AddComponent<Rigidbody>();

    rb.useGravity = true;
    rb.isKinematic = false;

    // Initial velocity toward target
    float initialSpeed = 80f;

    rb.linearVelocity = direction * initialSpeed;

    return rb;
}

}