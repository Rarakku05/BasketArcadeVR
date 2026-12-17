using System.Collections;
using UnityEngine;

namespace BasketArcade.Game
{
    /// <summary>
    /// ZONE activation: a yellow shockwave ring bursts out from the player's feet and races across the whole arena
    /// floor (about 0.9 s out to 35 m), fading as it goes, with a deep whoomp. It stays on the floor and passes under
    /// and around the player, so nothing flashes in the player's eyes.
    /// </summary>
    public sealed class ZoneShockwave : MonoBehaviour
    {
        [SerializeField] QuickPlayGame m_Game;
        [SerializeField] Transform m_Head;
        [Tooltip("Additive material for the ring (the VFX particle material works).")]
        [SerializeField] Material m_Material;
        [Tooltip("Ring texture (anime shockwave). A generated ring is used when empty.")]
        [SerializeField] Texture2D m_Texture;
        [SerializeField] AudioClip m_Whoomp;
        [SerializeField] Color m_Colour = new Color(1f, 0.85f, 0.15f);
        [SerializeField] float m_Radius = 35f;
        [SerializeField] float m_Duration = 0.9f;
        [SerializeField] float m_FloorY = 0.03f;

        static Texture2D s_Ring;
        static AudioClip s_Whoomp;

        /// <summary>How many shockwaves have been sent out (for tests).</summary>
        public int Emitted { get; private set; }
        public float Radius => m_Radius;

        void OnEnable()
        {
            if (m_Game != null)
                m_Game.ZoneActivated += OnZone;
        }

        void OnDisable()
        {
            if (m_Game != null)
                m_Game.ZoneActivated -= OnZone;
        }

        void OnZone()
        {
            var head = m_Head != null ? m_Head : Camera.main != null ? Camera.main.transform : null;
            Emit(head != null ? head.position : transform.position);
        }

        /// <summary>Sends a shockwave out from a point (on the floor below it). Returns the ring object.</summary>
        public GameObject Emit(Vector3 from)
        {
            Emitted++;
            var ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ring.name = "ZONE Shockwave";
            var collider = ring.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }
            ring.transform.SetParent(transform, true);
            ring.transform.position = new Vector3(from.x, m_FloorY, from.z);
            ring.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // flat on the floor, facing up
            ring.transform.localScale = Vector3.one * 0.5f;
            var renderer = ring.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (m_Material != null)
            {
                var material = new Material(m_Material);
                var texture = m_Texture != null ? m_Texture : RingTexture();
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
                renderer.sharedMaterial = material;
            }
            if (Application.isPlaying)
            {
                StartCoroutine(Expand(ring, renderer));
                var whoomp = m_Whoomp != null ? m_Whoomp : WhoompClip();
                AudioSource.PlayClipAtPoint(whoomp, from, 1f);
            }
            return ring;
        }

        IEnumerator Expand(GameObject ring, Renderer renderer)
        {
            var block = new MaterialPropertyBlock();
            for (var t = 0f; t < m_Duration; t += Time.deltaTime)
            {
                var k = t / m_Duration;
                // Fast out, slowing down: covers most of the arena in the first half.
                var size = Mathf.Lerp(0.5f, m_Radius * 2f, 1f - (1f - k) * (1f - k) * (1f - k));
                ring.transform.localScale = new Vector3(size, size, 1f);
                var colour = m_Colour * Mathf.Lerp(2.2f, 0f, k * k);
                colour.a = 1f - k;
                renderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", colour);
                block.SetColor("_Color", colour);
                renderer.SetPropertyBlock(block);
                yield return null;
            }
            Destroy(ring);
        }

        /// <summary>A soft bright ring with a glow on the inside edge, like an anime shockwave.</summary>
        static Texture2D RingTexture()
        {
            if (s_Ring != null)
                return s_Ring;
            const int size = 256;
            s_Ring = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "ZONE Ring (generated)", wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var u = x / (size - 1f) * 2f - 1f;
                var v = y / (size - 1f) * 2f - 1f;
                var r = Mathf.Sqrt(u * u + v * v);
                var edge = Mathf.Clamp01(1f - Mathf.Abs(r - 0.94f) / 0.04f);
                var trail = r < 0.94f ? Mathf.Pow(Mathf.Clamp01((r - 0.6f) / 0.34f), 3f) * 0.45f : 0f;
                var a = Mathf.Clamp01(edge + trail);
                s_Ring.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            s_Ring.Apply();
            return s_Ring;
        }

        /// <summary>A deep whoomp: a low sine sweeping down with a soft noise burst.</summary>
        static AudioClip WhoompClip()
        {
            if (s_Whoomp != null)
                return s_Whoomp;
            const int rate = 44100;
            const float length = 0.9f;
            var samples = new float[(int)(rate * length)];
            var phase = 0f;
            var noise = new System.Random(7);
            for (var i = 0; i < samples.Length; i++)
            {
                var t = i / (float)rate;
                var freq = Mathf.Lerp(120f, 38f, t / length);
                phase += 2f * Mathf.PI * freq / rate;
                var env = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 4f);
                var hiss = ((float)noise.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 14f) * 0.25f;
                samples[i] = (Mathf.Sin(phase) * 0.8f + hiss) * env;
            }
            s_Whoomp = AudioClip.Create("ZONE Whoomp", samples.Length, 1, rate, false);
            s_Whoomp.SetData(samples, 0);
            return s_Whoomp;
        }
    }
}
