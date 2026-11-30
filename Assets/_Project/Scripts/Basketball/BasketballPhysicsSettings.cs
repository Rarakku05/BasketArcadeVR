using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// Physical properties of a basketball. Every ball reads its values from one of these assets,
    /// so tuning happens in one place instead of being hardcoded across scripts.
    /// </summary>
    [CreateAssetMenu(menuName = "Basket Arcade/Basketball/Physics Settings", fileName = "BasketballPhysicsSettings")]
    public sealed class BasketballPhysicsSettings : ScriptableObject
    {
        [Header("Body")]
        [Tooltip("Ball diameter in meters. A size 7 basketball is about 0.24 m.")]
        [Range(0.15f, 0.30f)] public float diameter = 0.24f;

        [Tooltip("Ball mass in kilograms. A size 7 basketball is about 0.62 kg.")]
        [Range(0.3f, 1.0f)] public float mass = 0.62f;

        [Tooltip("Air drag. Kept small: a real basketball loses little speed over a 5 m shot.")]
        [Range(0f, 1f)] public float linearDamping = 0.02f;

        [Tooltip("Spin decay in the air and while rolling.")]
        [Range(0f, 5f)] public float angularDamping = 0.15f;

        [Tooltip("Unity clamps angular velocity to 7 rad/s by default, which would kill backspin. " +
                 "A real shot spins at roughly 12-20 rad/s.")]
        [Range(7f, 100f)] public float maxAngularVelocity = 50f;

        [Header("Surface")]
        [Tooltip("Coefficient of restitution. A basketball dropped on hardwood rebounds at about 0.75-0.85.")]
        [Range(0f, 1f)] public float bounciness = 0.78f;

        [Range(0f, 1.5f)] public float dynamicFriction = 0.55f;
        [Range(0f, 1.5f)] public float staticFriction = 0.65f;

        [Tooltip("Maximum makes the ball's bounciness win against surfaces with no bounciness (floor, rim).")]
        public PhysicsMaterialCombine bounceCombine = PhysicsMaterialCombine.Maximum;
        public PhysicsMaterialCombine frictionCombine = PhysicsMaterialCombine.Average;

        [Tooltip("Distance at which PhysX starts generating (speculative) contacts. PhysX skips sweep CCD when a body " +
                 "moves less than about its own size per step, so at 5-10 m/s the ball could sink several cm into the " +
                 "floor or board. A contact offset of roughly speed x fixed step / 2 prevents that.")]
        [Range(0.005f, 0.1f)] public float contactOffset = 0.05f;

        [Header("Solver")]
        [Tooltip("More iterations give steadier contacts on the thin rim.")]
        [Range(4, 30)] public int solverIterations = 12;
        [Range(1, 30)] public int solverVelocityIterations = 4;

        [Header("Recycling")]
        [Tooltip("Speed below which the ball is considered at rest.")]
        [Range(0.01f, 0.5f)] public float restSpeedThreshold = 0.08f;

        public float Radius => diameter * 0.5f;

        PhysicsMaterial m_RuntimeMaterial;

        /// <summary>
        /// One shared material per settings asset, so spawning balls never allocates a new material.
        /// </summary>
        public PhysicsMaterial GetOrCreateMaterial()
        {
            if (m_RuntimeMaterial == null)
            {
                m_RuntimeMaterial = new PhysicsMaterial($"{name} (Runtime)")
                {
                    hideFlags = HideFlags.DontSave
                };
            }

            m_RuntimeMaterial.bounciness = bounciness;
            m_RuntimeMaterial.dynamicFriction = dynamicFriction;
            m_RuntimeMaterial.staticFriction = staticFriction;
            m_RuntimeMaterial.bounceCombine = bounceCombine;
            m_RuntimeMaterial.frictionCombine = frictionCombine;
            return m_RuntimeMaterial;
        }

        /// <summary>Applies these settings to a rigidbody and its sphere collider.</summary>
        public void ApplyTo(Rigidbody body, SphereCollider sphere)
        {
            if (body != null)
            {
                body.mass = mass;
                body.linearDamping = linearDamping;
                body.angularDamping = angularDamping;
                body.maxAngularVelocity = maxAngularVelocity;
                body.useGravity = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.solverIterations = solverIterations;
                body.solverVelocityIterations = solverVelocityIterations;
            }

            if (sphere != null)
            {
                // The collider lives on a unit-scaled object, so the radius is world radius.
                sphere.radius = Radius;
                sphere.center = Vector3.zero;
                sphere.isTrigger = false;
                sphere.contactOffset = contactOffset;
                sphere.sharedMaterial = GetOrCreateMaterial();
            }
        }

        void OnValidate()
        {
            if (staticFriction < dynamicFriction)
                staticFriction = dynamicFriction;
            if (m_RuntimeMaterial != null)
                GetOrCreateMaterial();
        }
    }
}
