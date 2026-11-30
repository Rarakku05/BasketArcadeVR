using System;
using UnityEngine;

namespace BasketArcade.Basketball
{
    public enum BasketballState
    {
        /// <summary>Sitting in the rack or otherwise waiting to be picked up.</summary>
        Ready,
        /// <summary>In a player's hand.</summary>
        Held,
        /// <summary>Released and moving under physics.</summary>
        Free
    }

    /// <summary>
    /// The physical basketball. Owns its rigidbody setup, its state and a shot counter that later
    /// milestones (scoring) use to make sure each throw can only count once.
    /// XR grabbing lives in <see cref="BasketballGrabInteractable"/>; this component knows nothing about XR.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public sealed class Basketball : MonoBehaviour
    {
        [SerializeField] BasketballPhysicsSettings m_PhysicsSettings;

        Rigidbody m_Body;
        SphereCollider m_Collider;

        public BasketballPhysicsSettings PhysicsSettings => m_PhysicsSettings;
        public Rigidbody Body => m_Body != null ? m_Body : m_Body = GetComponent<Rigidbody>();
        public SphereCollider Collider => m_Collider != null ? m_Collider : m_Collider = GetComponent<SphereCollider>();

        public BasketballState State { get; private set; } = BasketballState.Ready;

        /// <summary>Increments on every release. A scoring system stores the id it has already counted.</summary>
        public int ShotId { get; private set; }

        public ReleaseResult LastRelease { get; private set; }
        public Vector3 LastReleasePosition { get; private set; }
        public float LastReleaseTime { get; private set; } = float.NegativeInfinity;

        /// <summary>Time the ball last changed state, used by the recycler to find abandoned balls.</summary>
        public float StateChangedTime { get; private set; }

        public event Action<Basketball> Grabbed;
        public event Action<Basketball, ReleaseResult> Released;
        public event Action<Basketball> ResetToRack;
        /// <summary>Raised for collisions; the float is the impact speed along the contact normal.</summary>
        public event Action<Basketball, Collision, float> Impacted;

        public bool IsResting
        {
            get
            {
                var threshold = m_PhysicsSettings != null ? m_PhysicsSettings.restSpeedThreshold : 0.08f;
                return Body.isKinematic || Body.linearVelocity.sqrMagnitude < threshold * threshold;
            }
        }

        void Awake()
        {
            ApplyPhysicsSettings();
            StateChangedTime = Time.time;
        }

        /// <summary>Lets tests and setup tools assign the settings asset.</summary>
        public void SetPhysicsSettings(BasketballPhysicsSettings settings)
        {
            m_PhysicsSettings = settings;
            ApplyPhysicsSettings();
        }

        public void ApplyPhysicsSettings()
        {
            if (m_PhysicsSettings == null)
            {
                Debug.LogError($"{name}: Basketball has no physics settings asset assigned.", this);
                return;
            }

            m_PhysicsSettings.ApplyTo(Body, Collider);
        }

        internal void NotifyGrabbed()
        {
            SetState(BasketballState.Held);
            Grabbed?.Invoke(this);
        }

        /// <summary>
        /// Launches the ball with the given release. Called by the grab interactable once the rigidbody is dynamic again,
        /// and directly by physics tests.
        /// </summary>
        public void ApplyRelease(ReleaseResult release)
        {
            if (Body.isKinematic)
            {
                Debug.LogError($"{name}: cannot apply a release to a kinematic rigidbody.", this);
                return;
            }

            Body.linearVelocity = release.linearVelocity;
            Body.angularVelocity = release.angularVelocity;

            ShotId++;
            LastRelease = release;
            LastReleasePosition = Body.position;
            LastReleaseTime = Time.time;
            SetState(BasketballState.Free);
            Released?.Invoke(this, release);
        }

        /// <summary>Puts the ball at a pose with no motion, ready to be picked up.</summary>
        public void ResetTo(Vector3 position, Quaternion rotation)
        {
            if (!Body.isKinematic)
            {
                Body.linearVelocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }

            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            SetState(BasketballState.Ready);
            ResetToRack?.Invoke(this);
        }

        void SetState(BasketballState state)
        {
            State = state;
            StateChangedTime = Time.time;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Impacted == null)
                return;

            var normalSpeed = 0f;
            if (collision.contactCount > 0)
                normalSpeed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(0).normal));
            Impacted.Invoke(this, collision, normalSpeed);
        }
    }
}
