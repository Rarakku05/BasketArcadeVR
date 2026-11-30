using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// Keeps the rack slots filled from a <see cref="BasketballPool"/> and recycles balls that are out of play.
    /// The rack only ever moves balls between the pool and its slots, so a ball can never be spawned twice.
    /// </summary>
    public sealed class BasketballRack : MonoBehaviour
    {
        [SerializeField] BasketballPool m_Pool;
        [Tooltip("Where balls rest in the rack. The rack starts with one ball per slot.")]
        [SerializeField] Transform[] m_Slots = Array.Empty<Transform>();

        [Header("Replenish")]
        [Tooltip("Delay before an emptied slot gets a new ball.")]
        [SerializeField, Range(0f, 5f)] float m_RefillDelay = 0.6f;
        [Tooltip("A slot counts as empty once its ball has moved this far away or been picked up.")]
        [SerializeField, Range(0.05f, 1f)] float m_SlotRadius = 0.2f;
        [Tooltip("When every pooled ball is in use, recycle the oldest free ball so a slot can refill.")]
        [SerializeField] bool m_RecycleOldestWhenEmpty = true;

        [Header("Recycling")]
        [Tooltip("Free balls below this height (world Y) are recycled.")]
        [SerializeField] float m_KillHeight = -2f;
        [Tooltip("Free balls outside this box (rack space) are recycled.")]
        [SerializeField] Bounds m_PlayBounds = new Bounds(new Vector3(0f, 2f, 3f), new Vector3(12f, 8f, 14f));
        [Tooltip("Free balls that have been at rest for this long are recycled.")]
        [SerializeField, Range(0.5f, 30f)] float m_RestReturnTime = 4f;
        [Tooltip("Free balls are recycled after this long regardless of state.")]
        [SerializeField, Range(2f, 120f)] float m_MaxFreeTime = 20f;

        Basketball[] m_Occupants;
        float[] m_EmptySince;
        readonly Dictionary<Basketball, float> m_RestStart = new Dictionary<Basketball, float>();
        readonly List<Basketball> m_Scratch = new List<Basketball>();

        public BasketballPool Pool => m_Pool;
        public int SlotCount => m_Slots.Length;
        public float RefillDelay { get => m_RefillDelay; set => m_RefillDelay = Mathf.Max(0f, value); }

        public event Action<Basketball> BallRecycled;

        public void Configure(BasketballPool pool, Transform[] slots)
        {
            m_Pool = pool;
            m_Slots = slots ?? Array.Empty<Transform>();
            m_Occupants = null;
        }

        void Start()
        {
            if (m_Pool == null)
            {
                Debug.LogError($"{name}: BasketballRack has no pool assigned.", this);
                enabled = false;
                return;
            }

            if (m_Pool.Size < m_Slots.Length)
                Debug.LogWarning($"{name}: pool size {m_Pool.Size} is smaller than the {m_Slots.Length} rack slots.", this);

            ResetRack();
        }

        void EnsureArrays()
        {
            if (m_Occupants != null && m_Occupants.Length == m_Slots.Length)
                return;
            m_Occupants = new Basketball[m_Slots.Length];
            m_EmptySince = new float[m_Slots.Length];
        }

        /// <summary>Returns every ball to the pool and refills all slots immediately.</summary>
        public void ResetRack()
        {
            EnsureArrays();
            m_Pool.Initialize();
            m_Pool.GetInUse(m_Scratch);
            foreach (var ball in m_Scratch)
                m_Pool.Return(ball);
            m_RestStart.Clear();

            for (var i = 0; i < m_Slots.Length; i++)
            {
                m_Occupants[i] = null;
                Fill(i);
            }
        }

        void Update()
        {
            Tick(Time.time);
        }

        /// <summary>One rack update. Public so play mode tests can drive it deterministically.</summary>
        public void Tick(float now)
        {
            EnsureArrays();
            RecycleOutOfPlay(now);

            for (var i = 0; i < m_Slots.Length; i++)
            {
                var occupant = m_Occupants[i];
                if (occupant != null && !IsStillInSlot(occupant, i))
                {
                    m_Occupants[i] = null;
                    m_EmptySince[i] = now;
                }

                if (m_Occupants[i] == null && now - m_EmptySince[i] >= m_RefillDelay)
                    Fill(i);
            }
        }

        bool IsStillInSlot(Basketball ball, int slot)
        {
            if (!ball.gameObject.activeInHierarchy || ball.State != BasketballState.Ready)
                return false;
            return (ball.Body.position - m_Slots[slot].position).sqrMagnitude <= m_SlotRadius * m_SlotRadius;
        }

        void Fill(int slot)
        {
            var target = m_Slots[slot];
            if (target == null)
                return;

            if (!m_Pool.TryTake(target.position, target.rotation, out var ball))
            {
                if (!m_RecycleOldestWhenEmpty || !RecycleOldestFree())
                    return;
                if (!m_Pool.TryTake(target.position, target.rotation, out ball))
                    return;
            }

            m_Occupants[slot] = ball;
            m_RestStart.Remove(ball);
        }

        bool RecycleOldestFree()
        {
            m_Pool.GetInUse(m_Scratch);
            Basketball oldest = null;
            foreach (var ball in m_Scratch)
            {
                if (ball.State != BasketballState.Free)
                    continue;
                if (oldest == null || ball.StateChangedTime < oldest.StateChangedTime)
                    oldest = ball;
            }

            if (oldest == null)
                return false;
            Recycle(oldest);
            return true;
        }

        void RecycleOutOfPlay(float now)
        {
            m_Pool.GetInUse(m_Scratch);
            foreach (var ball in m_Scratch)
            {
                if (ball.State != BasketballState.Free)
                {
                    m_RestStart.Remove(ball);
                    continue;
                }

                // Physics position: the interpolated transform can lag a teleported body by a frame.
                var position = ball.Body.position;
                var outOfBounds = position.y < m_KillHeight ||
                                  !m_PlayBounds.Contains(transform.InverseTransformPoint(position));
                var tooOld = now - ball.StateChangedTime > m_MaxFreeTime;

                var restedTooLong = false;
                if (ball.IsResting)
                {
                    if (!m_RestStart.TryGetValue(ball, out var since))
                        m_RestStart[ball] = now;
                    else
                        restedTooLong = now - since >= m_RestReturnTime;
                }
                else
                {
                    m_RestStart.Remove(ball);
                }

                if (outOfBounds || tooOld || restedTooLong)
                    Recycle(ball);
            }
        }

        void Recycle(Basketball ball)
        {
            m_RestStart.Remove(ball);
            for (var i = 0; i < m_Occupants.Length; i++)
            {
                if (m_Occupants[i] == ball)
                    m_Occupants[i] = null;
            }

            m_Pool.Return(ball);
            BallRecycled?.Invoke(ball);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            foreach (var slot in m_Slots)
            {
                if (slot != null)
                    Gizmos.DrawWireSphere(slot.position, m_SlotRadius);
            }

            Gizmos.color = new Color(0f, 1f, 1f, 0.4f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(m_PlayBounds.center, m_PlayBounds.size);
        }
    }
}
