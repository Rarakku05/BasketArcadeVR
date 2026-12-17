using UnityEngine;

namespace BasketArcade.Basketball
{
    /// <summary>
    /// Swaps the ball's look between the normal arcade skin and the ON FIRE skin (same mesh, two materials).
    /// The money-ball tint is a property block, so it survives the swap.
    /// </summary>
    public sealed class BallSkin : MonoBehaviour
    {
        [SerializeField] Renderer m_Renderer;
        [SerializeField] Material m_Normal;
        [SerializeField] Material m_OnFire;

        bool m_IsOnFire;

        public bool IsOnFire => m_IsOnFire;
        public Renderer Renderer => m_Renderer;

        public void SetOnFire(bool onFire)
        {
            if (m_IsOnFire == onFire && m_Renderer != null &&
                m_Renderer.sharedMaterial == (onFire ? m_OnFire : m_Normal))
                return;
            m_IsOnFire = onFire;
            var material = onFire ? m_OnFire : m_Normal;
            if (m_Renderer != null && material != null)
                m_Renderer.sharedMaterial = material;
        }

        void OnDisable() => SetOnFire(false);
    }
}
