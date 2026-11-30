using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// Fixed-size pool of basketballs. Every ball is created up front, so gameplay never instantiates or destroys balls.
    /// </summary>
    public sealed class BasketballPool : MonoBehaviour
    {
        [SerializeField] Basketball m_Prefab;
        [Tooltip("Total balls that can exist at once (in the rack, in hand or in flight).")]
        [SerializeField, Range(1, 32)] int m_Size = 8;
        [SerializeField] Transform m_Container;

        readonly List<Basketball> m_All = new List<Basketball>();
        readonly Stack<Basketball> m_Available = new Stack<Basketball>();
        readonly HashSet<Basketball> m_InUse = new HashSet<Basketball>();

        public int Size => m_Size;
        public int AvailableCount => m_Available.Count;
        public int InUseCount => m_InUse.Count;
        public IReadOnlyList<Basketball> All => m_All;
        public bool IsInitialized { get; private set; }

        public event Action<Basketball> BallTaken;
        public event Action<Basketball> BallReturned;

        /// <summary>Configures the pool before it initializes (used by setup tools and tests).</summary>
        public void Configure(Basketball prefab, int size, Transform container = null)
        {
            if (IsInitialized)
                throw new InvalidOperationException("Configure must be called before the pool initializes.");
            m_Prefab = prefab;
            m_Size = Mathf.Max(1, size);
            m_Container = container;
        }

        void Awake()
        {
            if (m_Prefab != null)
                Initialize();
        }

        public void Initialize()
        {
            if (IsInitialized)
                return;
            if (m_Prefab == null)
                throw new InvalidOperationException($"{name}: BasketballPool has no prefab.");

            var parent = m_Container != null ? m_Container : transform;
            for (var i = 0; i < m_Size; i++)
            {
                var ball = Instantiate(m_Prefab, parent);
                ball.name = $"{m_Prefab.name}_{i:00}";
                ball.gameObject.SetActive(false);
                m_All.Add(ball);
                m_Available.Push(ball);
            }

            IsInitialized = true;
        }

        /// <summary>Activates a ball at the given pose. Returns false when every ball is already in use.</summary>
        public bool TryTake(Vector3 position, Quaternion rotation, out Basketball ball)
        {
            if (!IsInitialized)
                Initialize();

            if (m_Available.Count == 0)
            {
                ball = null;
                return false;
            }

            ball = m_Available.Pop();
            m_InUse.Add(ball);
            ball.transform.SetPositionAndRotation(position, rotation);
            ball.gameObject.SetActive(true);
            ball.ResetTo(position, rotation);
            BallTaken?.Invoke(ball);
            return true;
        }

        /// <summary>Takes a ball out of play and back into the pool. Releases it from any hand first.</summary>
        public void Return(Basketball ball)
        {
            if (ball == null || !m_InUse.Remove(ball))
                return;

            var grab = ball.GetComponent<BasketballGrabInteractable>();
            if (grab != null)
                grab.ForceRelease();

            if (!ball.Body.isKinematic)
            {
                ball.Body.linearVelocity = Vector3.zero;
                ball.Body.angularVelocity = Vector3.zero;
            }

            ball.gameObject.SetActive(false);
            m_Available.Push(ball);
            BallReturned?.Invoke(ball);
        }

        public bool IsInUse(Basketball ball) => m_InUse.Contains(ball);

        /// <summary>Copies the balls currently in use into <paramref name="results"/> without allocating.</summary>
        public void GetInUse(List<Basketball> results)
        {
            results.Clear();
            foreach (var ball in m_InUse)
                results.Add(ball);
        }
    }
}
