using BasketArcade.Player;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// XR grab behaviour for the basketball. XRI handles pickup and holding; this class replaces XRI's
    /// built-in throw with our own release maths so velocity scaling, clamping and spin follow
    /// <see cref="BasketballThrowSettings"/> and are covered by tests.
    /// Works the same for the left and right hand: whichever interactor holds the ball is sampled.
    /// </summary>
    [RequireComponent(typeof(Basketball))]
    public sealed class BasketballGrabInteractable : XRGrabInteractable
    {
        [SerializeField] BasketballThrowSettings m_ThrowSettings;

        Basketball m_Ball;
        ReleaseVelocityEstimator m_Estimator;
        IXRSelectInteractor m_TrackedInteractor;
        Vector3 m_LocalCentreOffset;
        bool m_HasPendingRelease;
        bool m_SuppressRelease;
        ReleaseResult m_PendingRelease;
        HapticImpulsePlayer m_ReleasingHaptics;

        public BasketballThrowSettings ThrowSettings => m_ThrowSettings;
        public Basketball Ball => m_Ball != null ? m_Ball : m_Ball = GetComponent<Basketball>();

        /// <summary>The interactor currently being sampled, or null when not held.</summary>
        public IXRSelectInteractor TrackedInteractor => m_TrackedInteractor;

        public void SetThrowSettings(BasketballThrowSettings settings)
        {
            m_ThrowSettings = settings;
            CreateEstimator();
        }

        protected override void Awake()
        {
            base.Awake();

            // Our Detach override applies the launch; XRI's own throw must stay off or it would fight it.
            throwOnDetach = false;
            m_Ball = GetComponent<Basketball>();
            CreateEstimator();

            if (m_ThrowSettings == null)
                Debug.LogError($"{name}: BasketballGrabInteractable has no throw settings asset assigned.", this);
        }

        void CreateEstimator()
        {
            var capacity = m_ThrowSettings != null ? m_ThrowSettings.sampleCapacity : 48;
            if (m_Estimator == null || m_Estimator.Capacity != capacity)
                m_Estimator = new ReleaseVelocityEstimator(capacity);
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);

            m_TrackedInteractor = args.interactorObject;
            m_HasPendingRelease = false;
            CreateEstimator();
            m_Estimator.Clear();

            // The ball keeps a fixed offset from the hand's attach point while held, so the ball centre
            // can be reconstructed from the hand pose every frame without waiting for physics.
            var attach = args.interactorObject.GetAttachTransform(this);
            m_LocalCentreOffset = attach.InverseTransformPoint(transform.position);
            RecordSample();

            Ball.NotifyGrabbed();

            if (m_ThrowSettings != null)
            {
                var haptics = FindHaptics(args.interactorObject);
                if (haptics != null)
                    haptics.SendHapticImpulse(m_ThrowSettings.grabHapticAmplitude, m_ThrowSettings.grabHapticDuration);
            }
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
        {
            base.ProcessInteractable(updatePhase);

            if (updatePhase == XRInteractionUpdateOrder.UpdatePhase.Dynamic && isSelected)
                RecordSample();
        }

        protected override void OnSelectExiting(SelectExitEventArgs args)
        {
            // Compute the release before XRI drops the ball, while the hand history is still intact.
            if (!m_SuppressRelease && args.interactorObject == m_TrackedInteractor)
            {
                RecordSample();
                m_PendingRelease = ComputeRelease();
                m_HasPendingRelease = true;
                m_ReleasingHaptics = FindHaptics(args.interactorObject);
            }

            base.OnSelectExiting(args);

            if (interactorsSelecting.Count > 0)
            {
                // Passed to another hand: keep sampling from the new holder.
                m_HasPendingRelease = false;
                OnSelectEnteredByRemaining();
            }
            else
            {
                m_TrackedInteractor = null;
            }
        }

        void OnSelectEnteredByRemaining()
        {
            m_TrackedInteractor = interactorsSelecting[0];
            m_Estimator.Clear();
            var attach = m_TrackedInteractor.GetAttachTransform(this);
            m_LocalCentreOffset = attach.InverseTransformPoint(transform.position);
            RecordSample();
        }

        /// <summary>
        /// Called by XRI at the end of the frame after the ball was dropped, once its rigidbody is dynamic again.
        /// Not called if another hand grabbed the ball in the same frame.
        /// </summary>
        protected override void Detach()
        {
            base.Detach();

            if (!m_HasPendingRelease)
                return;

            m_HasPendingRelease = false;
            Ball.ApplyRelease(m_PendingRelease);

            if (m_ReleasingHaptics != null && m_ThrowSettings != null && !m_PendingRelease.isDrop)
            {
                var strength = Mathf.Clamp01(m_PendingRelease.ReleaseSpeed / Mathf.Max(0.01f, m_ThrowSettings.maxReleaseSpeed));
                m_ReleasingHaptics.SendHapticImpulse(strength * m_ThrowSettings.releaseHapticMaxAmplitude, m_ThrowSettings.releaseHapticDuration);
            }

            m_ReleasingHaptics = null;
        }

        void RecordSample()
        {
            if (m_TrackedInteractor == null || m_Estimator == null)
                return;

            var attach = m_TrackedInteractor.GetAttachTransform(this);
            if (attach == null)
                return;

            m_Estimator.AddSample(Time.timeAsDouble, attach.TransformPoint(m_LocalCentreOffset), attach.rotation);
        }

        ReleaseResult ComputeRelease()
        {
            if (m_ThrowSettings == null)
                return new ReleaseResult(Vector3.zero, Vector3.zero, 0f, false, true, false);

            Vector3 linear, angular;
            bool valid;
            if (m_ThrowSettings.usePeakRelease)
                valid = m_Estimator.TryEstimatePeak(m_ThrowSettings.peakWindow, m_ThrowSettings.peakSmoothing,
                    m_ThrowSettings.minimumSamples, out linear, out angular, out _, m_ThrowSettings.peakMinSpeed);
            else
                valid = m_Estimator.TryEstimate(m_ThrowSettings.sampleWindow, m_ThrowSettings.minimumSamples,
                    out linear, out angular, out _);

            var release = ThrowCalculator.Compute(valid, linear, angular, m_ThrowSettings, ThrowSensitivity.Value);

            if (!TryGetSamplePosition(out var position))
                return release;
            var look = Camera.main != null ? Camera.main.transform.forward : Vector3.forward;
            var target = ThrowAssist.TargetFor(position, release.linearVelocity, look);
            if (target == null)
                return release;

            var damping = Ball.PhysicsSettings != null ? Ball.PhysicsSettings.linearDamping : 0f;
            if (ThrowAssistSetting.IsGodMode)
                return ThrowCalculator.ApplyGodMode(release, position, target.CentrePoint, Physics.gravity,
                    m_ThrowSettings, Time.fixedDeltaTime, damping);
            return ThrowCalculator.ApplyAssist(release, position, target.AimPoint, Physics.gravity,
                ThrowAssistSetting.Strength, m_ThrowSettings, Time.fixedDeltaTime, damping);
        }

        bool TryGetSamplePosition(out Vector3 position)
        {
            position = transform.position;
            if (m_TrackedInteractor == null)
                return true;
            var attach = m_TrackedInteractor.GetAttachTransform(this);
            if (attach != null)
                position = attach.TransformPoint(m_LocalCentreOffset);
            return true;
        }

        /// <summary>
        /// The release the ball would get if it were let go right now (assist included), for the aim preview.
        /// Has no side effects.
        /// </summary>
        public bool TryPreviewRelease(out ReleaseResult release, out Vector3 releasePosition)
        {
            release = default;
            releasePosition = transform.position;
            if (!isSelected || m_TrackedInteractor == null || m_Estimator == null)
                return false;
            TryGetSamplePosition(out releasePosition);
            release = ComputeRelease();
            return release.estimateValid;
        }

        /// <summary>
        /// Takes the ball out of the hand and launches it with the given release instead of the hand's throw
        /// (the dunk: the ball is slammed down through the ring). Returns false if the ball is not held.
        /// </summary>
        public bool ReleaseWith(ReleaseResult release)
        {
            if (!isSelected || interactionManager == null)
                return false;
            var haptics = m_TrackedInteractor != null ? FindHaptics(m_TrackedInteractor) : null;
            m_SuppressRelease = true;
            try
            {
                interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
            }
            finally
            {
                m_SuppressRelease = false;
            }
            m_TrackedInteractor = null;
            // Applied in Detach once the rigidbody is dynamic again, like a normal throw.
            m_PendingRelease = release;
            m_HasPendingRelease = true;
            m_ReleasingHaptics = haptics;
            return true;
        }

        /// <summary>Forces the ball out of any hand without throwing it (used when resetting the rack).</summary>
        public void ForceRelease()
        {
            if (isSelected && interactionManager != null)
            {
                m_SuppressRelease = true;
                try
                {
                    interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);
                }
                finally
                {
                    m_SuppressRelease = false;
                }
            }

            m_HasPendingRelease = false;
            m_TrackedInteractor = null;
        }

        static HapticImpulsePlayer FindHaptics(IXRInteractor interactor)
        {
            if (interactor is Component component)
                return component.GetComponentInParent<HapticImpulsePlayer>();
            return null;
        }
    }
}
