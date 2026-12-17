using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BasketArcade.UI
{
    /// <summary>
    /// Fades the headset view to black and back. Sits on a small sphere around the camera.
    /// A scene with one fades in from black when it starts; <see cref="FadeAndLoad"/> fades out, then loads a scene.
    /// </summary>
    public sealed class ScreenFade : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] Renderer m_Renderer;
        [Tooltip("Seconds for one fade (out or in).")]
        [SerializeField, Range(0.05f, 3f)] float m_Duration = 0.5f;
        [Tooltip("Start black and fade in when the scene starts.")]
        [SerializeField] bool m_FadeInOnStart = true;
        [SerializeField] Color m_Color = Color.black;

        MaterialPropertyBlock m_Block;
        float m_Alpha;
        bool m_Loading;
        Coroutine m_Routine;

        /// <summary>The fade in the active scene, if it has one.</summary>
        public static ScreenFade Instance { get; private set; }

        public float Alpha => m_Alpha;
        public bool IsLoading => m_Loading;
        public float Duration => m_Duration;

        void Awake()
        {
            Instance = this;
            m_Block = new MaterialPropertyBlock();
            SetAlpha(m_FadeInOnStart ? 1f : 0f);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void Start()
        {
            if (m_FadeInOnStart)
                FadeTo(0f);
        }

        /// <summary>Fades to <paramref name="alpha"/> (0 = clear, 1 = black).</summary>
        public void FadeTo(float alpha)
        {
            if (m_Routine != null)
                StopCoroutine(m_Routine);
            m_Routine = StartCoroutine(Fade(alpha));
        }

        /// <summary>Fades to black, then loads <paramref name="scene"/>. Ignored while a load is already under way.</summary>
        public void FadeAndLoad(string scene)
        {
            if (m_Loading)
                return;
            m_Loading = true;
            if (m_Routine != null)
                StopCoroutine(m_Routine);
            m_Routine = StartCoroutine(LoadRoutine(scene));
        }

        IEnumerator LoadRoutine(string scene)
        {
            yield return Fade(1f);
            SceneManager.LoadScene(scene);
        }

        IEnumerator Fade(float target)
        {
            var from = m_Alpha;
            var speed = 1f / Mathf.Max(0.01f, m_Duration);
            var k = 0f;
            while (k < 1f)
            {
                k = Mathf.Min(1f, k + Time.unscaledDeltaTime * speed);
                SetAlpha(Mathf.Lerp(from, target, k));
                yield return null;
            }
            m_Routine = null;
        }

        void SetAlpha(float alpha)
        {
            m_Alpha = Mathf.Clamp01(alpha);
            if (m_Renderer == null)
                return;
            m_Renderer.enabled = m_Alpha > 0.001f;
            var color = m_Color;
            color.a = m_Alpha;
            m_Renderer.GetPropertyBlock(m_Block);
            m_Block.SetColor(ColorId, color);
            m_Renderer.SetPropertyBlock(m_Block);
        }
    }
}
