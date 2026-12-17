using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// Pull the trigger with an empty hand and a ball appears in it, so the player never has to walk back to the rack
    /// on the big court. It takes a ball that is lying around (thrown more than a moment ago), else one from the rack,
    /// else a fresh one from the pool. Keyboard: R (right hand) / F (left hand).
    /// </summary>
    public sealed class BallRecall : MonoBehaviour
    {
        [SerializeField] BasketballPool m_Pool;
        [SerializeField] XRInteractionManager m_Manager;
        [Tooltip("Left hand, then right hand.")]
        [SerializeField] XRDirectInteractor[] m_Hands = new XRDirectInteractor[2];
        [Tooltip("A thrown ball can only be recalled this long after it left the hand (so a shot in the air is safe).")]
        [SerializeField, Range(0f, 5f)] float m_MinFlightTime = 1.2f;

        InputAction[] m_Actions;
        readonly List<Basketball> m_Scratch = new List<Basketball>();

        public event System.Action<Basketball> Recalled;

        void Awake()
        {
            m_Actions = new[]
            {
                new InputAction("Recall Ball Left", InputActionType.Button),
                new InputAction("Recall Ball Right", InputActionType.Button)
            };
            m_Actions[0].AddBinding("<XRController>{LeftHand}/{TriggerButton}");
            m_Actions[0].AddBinding("<Keyboard>/f");
            m_Actions[1].AddBinding("<XRController>{RightHand}/{TriggerButton}");
            m_Actions[1].AddBinding("<Keyboard>/r");
            m_Actions[0].performed += _ => Recall(0);
            m_Actions[1].performed += _ => Recall(1);
            if (m_Manager == null)
                m_Manager = FindFirstObjectByType<XRInteractionManager>();
        }

        void OnEnable()
        {
            foreach (var action in m_Actions)
                action.Enable();
        }

        void OnDisable()
        {
            foreach (var action in m_Actions)
                action.Disable();
        }

        void OnDestroy()
        {
            foreach (var action in m_Actions)
                action.Dispose();
        }

        /// <summary>Puts a ball in the given hand (0 = left, 1 = right) if it is empty. Public for tests.</summary>
        public bool Recall(int hand)
        {
            if (m_Pool == null || m_Manager == null || hand < 0 || hand >= m_Hands.Length)
                return false;
            var interactor = m_Hands[hand];
            if (interactor == null || !interactor.isActiveAndEnabled || interactor.hasSelection)
                return false;

            var attach = interactor.attachTransform != null ? interactor.attachTransform : interactor.transform;
            var ball = PickBall(attach.position);
            if (ball == null)
                return false;

            ball.ResetTo(attach.position, attach.rotation);
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            if (grab == null)
                return false;
            m_Manager.SelectEnter((IXRSelectInteractor)interactor, (IXRSelectInteractable)grab);
            Recalled?.Invoke(ball);
            return true;
        }

        Basketball PickBall(Vector3 hand)
        {
            m_Pool.GetInUse(m_Scratch);
            Basketball best = null;
            var bestScore = float.MaxValue;
            foreach (var ball in m_Scratch)
            {
                if (ball == null || !ball.gameObject.activeInHierarchy || ball.State == BasketballState.Held)
                    continue;
                if (ball.State == BasketballState.Free && Time.time - ball.LastReleaseTime < m_MinFlightTime)
                    continue;
                // Loose balls first (they are the ones far away), then rack balls.
                var score = (ball.Body.position - hand).sqrMagnitude + (ball.State == BasketballState.Ready ? 10000f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = ball;
                }
            }
            if (best != null)
                return best;
            return m_Pool.TryTake(hand, Quaternion.identity, out var fresh) ? fresh : null;
        }
    }
}
