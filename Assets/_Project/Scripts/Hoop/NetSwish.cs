using System;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Hoop
{
    /// <summary>
    /// Plays a net mesh's "Swish" blend shape (0 → 100 → 0) every time its hoop scores.
    /// Used with the Buzzer Arena nets, which are modelled with that shape.
    /// </summary>
    [RequireComponent(typeof(SkinnedMeshRenderer))]
    public sealed class NetSwish : MonoBehaviour
    {
        public const string ShapeName = "Swish";

        [SerializeField] HoopScoreDetector m_Detector;
        [Tooltip("Seconds for the whole 0 → 100 → 0 swish.")]
        [SerializeField, Range(0.1f, 2f)] float m_Duration = 0.5f;
        [Tooltip("Share of the duration spent going down to 100 (the rest springs back).")]
        [SerializeField, Range(0.05f, 0.9f)] float m_DownShare = 0.3f;

        SkinnedMeshRenderer m_Renderer;
        int m_Shape = -1;
        float m_Start = float.NegativeInfinity;
        Action<Ball, int> m_Handler;

        public bool HasShape => m_Shape >= 0;
        public bool IsPlaying => Time.time - m_Start < m_Duration;

        void Awake()
        {
            m_Renderer = GetComponent<SkinnedMeshRenderer>();
            if (m_Renderer.sharedMesh != null)
                m_Shape = m_Renderer.sharedMesh.GetBlendShapeIndex(ShapeName);
            if (m_Shape < 0)
                Debug.LogWarning($"[BasketArcade] {name} has no '{ShapeName}' blend shape; the net will not swish.");
            m_Handler = (_, __) => Play();
        }

        void OnEnable()
        {
            if (m_Detector != null)
                m_Detector.Scored += m_Handler;
        }

        void OnDisable()
        {
            if (m_Detector != null)
                m_Detector.Scored -= m_Handler;
            SetWeight(0f);
        }

        /// <summary>Starts (or restarts) the swish.</summary>
        public void Play() => m_Start = Time.time;

        /// <summary>Blend shape weight (0-100) at a time into the swish: a quick pull down, then a springy return.</summary>
        public static float WeightAt(float t, float duration, float downShare)
        {
            if (t <= 0f || t >= duration)
                return 0f;
            var down = duration * downShare;
            if (t < down)
                return 100f * Mathf.SmoothStep(0f, 1f, t / down);
            var k = (t - down) / (duration - down);
            return 100f * (1f - k) * (1f - k) * Mathf.Cos(k * Mathf.PI * 1.5f) * 0.5f + 100f * (1f - k) * 0.5f * (1f - k);
        }

        void Update()
        {
            if (m_Shape < 0)
                return;
            var t = Time.time - m_Start;
            SetWeight(t < m_Duration ? WeightAt(t, m_Duration, m_DownShare) : 0f);
        }

        void SetWeight(float weight)
        {
            if (m_Renderer != null && m_Shape >= 0 && !Mathf.Approximately(m_Renderer.GetBlendShapeWeight(m_Shape), weight))
                m_Renderer.SetBlendShapeWeight(m_Shape, Mathf.Clamp(weight, 0f, 100f));
        }
    }
}
