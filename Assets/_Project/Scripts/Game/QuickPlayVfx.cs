using System.Collections;
using System.Collections.Generic;
using BasketArcade.Basketball;
using BasketArcade.Hoop;
using BasketArcade.Player;
using TMPro;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Game
{
    /// <summary>
    /// Quick Play effects, built at runtime from two materials the scene builder creates plus the anime sheets
    /// (impact burst, SWISH! / ドーン! stickers, fire flipbook, sparkles, speed lines) when they are set:
    /// confetti and sparks from the net on a basket, a glowing ring pulse on the rim, floating "+2 / +3" text,
    /// a fire trail on the balls while ON FIRE, gold sparkle on the money ball and an aim arc on EASY assist.
    /// Particle counts are kept small for Quest.
    /// </summary>
    public sealed class QuickPlayVfx : MonoBehaviour
    {
        [SerializeField] HoopScoreDetector m_Detector;
        [SerializeField] BasketballPool m_Pool;
        [Tooltip("Additive URP particle material with a soft dot texture.")]
        [SerializeField] Material m_AdditiveMaterial;
        [Tooltip("Alpha-blended URP particle material (confetti, aim arc).")]
        [SerializeField] Material m_AlphaMaterial;

        [Header("Anime sheets (Art/VFX/Anime); the plain particles are used when empty")]
        [Tooltip("Starburst behind the rim on a basket.")]
        [SerializeField] Texture2D m_ImpactBurst;
        [Tooltip("Manga speed lines flashed around the view on dunks, buzzer beaters and ZONE.")]
        [SerializeField] Texture2D m_SpeedLines;
        [Tooltip("4x4 fire flipbook for the ON FIRE / ZONE ball.")]
        [SerializeField] Texture2D m_FireSheet;
        [Tooltip("Four-point sparkle for the money ball.")]
        [SerializeField] Texture2D m_Sparkle;
        [Tooltip("Four stickers in a row: SWISH! / ドーン! / スパッ! / BOOM!")]
        [SerializeField] Texture2D m_Onomatopoeia;

        static readonly Color Gold = new Color(1f, 0.78f, 0.2f);
        static readonly Color FireYellow = new Color(1f, 0.85f, 0.3f);
        static readonly Color FireRed = new Color(1f, 0.25f, 0.05f);

        sealed class BallFx
        {
            public Ball ball;
            public TrailRenderer trail;
            public ParticleSystem flame;
            public ParticleSystem.MainModule flameMain;
            public ParticleSystemRenderer flameRenderer;
            public bool flameIsFire = true;
            public bool money;
            public bool trailOn;
            public Renderer[] renderers;
            public BallSkin skin;
        }

        readonly Dictionary<Ball, BallFx> m_Balls = new Dictionary<Ball, BallFx>();
        readonly List<TextMeshPro> m_Popups = new List<TextMeshPro>();
        readonly Dictionary<TextMeshPro, Coroutine> m_PopupRoutines = new Dictionary<TextMeshPro, Coroutine>();
        ParticleSystem m_Confetti, m_Sparks, m_Burst, m_Sticker;
        Material m_FireMaterial, m_SparkleMaterial;
        MeshRenderer m_SpeedLinesQuad;
        Material m_SpeedLinesMaterial;
        Coroutine m_SpeedLinesRoutine;
        LineRenderer m_RimRing, m_AimArc;
        Coroutine m_RingRoutine;
        MaterialPropertyBlock m_Block;
        bool m_OnFire;
        readonly Vector3[] m_ArcPoints = new Vector3[20];

        public bool OnFire => m_OnFire;

        /// <summary>The floating text objects (the game sets their font for the language).</summary>
        public IReadOnlyList<TextMeshPro> Texts
        {
            get
            {
                EnsureInitialized();
                return m_Popups;
            }
        }

        bool m_Initialized;

        void Start() => EnsureInitialized();

        /// <summary>Builds the effects once. Called from Start and from the public API (whichever runs first).</summary>
        void EnsureInitialized()
        {
            if (m_Initialized)
                return;
            m_Initialized = true;
            m_Block = new MaterialPropertyBlock();
            var anchor = m_Detector != null && m_Detector.Rim != null ? m_Detector.Rim : transform;

            m_Confetti = MakeBurstSystem("Basket Confetti", anchor, m_AlphaMaterial, false);
            m_Sparks = MakeBurstSystem("Basket Sparks", anchor, m_AdditiveMaterial, true);
            m_RimRing = MakeRimRing(anchor);
            m_AimArc = MakeAimArc();
            if (m_FireSheet != null)
                m_FireMaterial = SheetMaterial(m_AlphaMaterial, m_FireSheet, "Anime Fire");
            if (m_Sparkle != null)
                m_SparkleMaterial = SheetMaterial(m_AdditiveMaterial, m_Sparkle, "Anime Sparkle");
            if (m_ImpactBurst != null)
                m_Burst = MakeSpriteSystem("Anime Impact Burst", anchor, SheetMaterial(m_AdditiveMaterial, m_ImpactBurst, "Anime Burst"), 1, 1);
            if (m_Onomatopoeia != null)
                m_Sticker = MakeSpriteSystem("Anime Sticker", anchor, SheetMaterial(m_AlphaMaterial, m_Onomatopoeia, "Anime Sticker"), 4, 1);

            for (var i = 0; i < 4; i++)
                m_Popups.Add(MakePopup(i));

            if (m_Pool != null)
            {
                m_Pool.Initialize();
                foreach (var ball in m_Pool.All)
                    m_Balls[ball] = MakeBallFx(ball);
            }
        }

        // ---------- Public API used by QuickPlayGame ----------

        /// <summary>Confetti + sparks from the net, a rim pulse and floating points text.</summary>
        public void PlayBasket(int points, bool big, string popup, Color popupColor) =>
            PlayBasket(points, big, popup, popupColor,
                m_Detector != null && m_Detector.Rim != null ? m_Detector.Rim.position : transform.position);

        /// <summary>Same, at the given hoop (rim centre).</summary>
        public void PlayBasket(int points, bool big, string popup, Color popupColor, Vector3 rim)
        {
            EnsureInitialized();
            if (m_RimRing != null)
                m_RimRing.transform.position = rim + Vector3.up * 0.005f;

            if (m_Confetti != null)
            {
                m_Confetti.transform.position = rim + Vector3.down * 0.25f;
                var main = m_Confetti.main;
                main.startColor = big ? GoldGradient() : PartyGradient();
                main.startSpeed = new ParticleSystem.MinMaxCurve(big ? 2.2f : 1.6f, big ? 4.6f : 3.4f);
                m_Confetti.Emit(big ? 90 : 45);
            }

            if (m_Sparks != null)
            {
                m_Sparks.transform.position = rim;
                var main = m_Sparks.main;
                main.startColor = big ? new ParticleSystem.MinMaxGradient(Gold, Color.white)
                    : new ParticleSystem.MinMaxGradient(new Color(0.5f, 0.9f, 1f), Color.white);
                m_Sparks.Emit(big ? 60 : 25);
            }

            PulseRing(big ? Gold : new Color(0.45f, 1f, 0.6f), big ? 1.8f : 1.45f);
            ShowPopup(popup, popupColor, rim + Vector3.up * 0.35f, points >= 3 || big ? 1.35f : 1f);
        }

        /// <summary>The four stickers on the onomatopoeia sheet, in order.</summary>
        public enum Sticker { Swish = 0, Doon = 1, Spa = 2, Boom = 3 }

        /// <summary>Anime pop on a basket: a starburst behind the rim and a sticker (SWISH! / ドーン! / スパッ! / BOOM!).</summary>
        public void PlayAnime(Vector3 rim, Sticker sticker, bool big)
        {
            EnsureInitialized();
            var cam = Camera.main;
            var toward = cam != null ? (cam.transform.position - rim).normalized : Vector3.back;
            if (m_Burst != null)
            {
                m_Burst.transform.position = rim - toward * 0.05f;
                var p = new ParticleSystem.EmitParams { startSize = big ? 1.4f : 0.9f, startLifetime = 0.35f, startColor = Color.white };
                p.position = m_Burst.transform.position;
                p.applyShapeToPosition = false;
                p.velocity = Vector3.zero;
                m_Burst.Emit(p, 1);
            }
            if (m_Sticker != null)
            {
                var sheet = m_Sticker.textureSheetAnimation;
                sheet.startFrame = new ParticleSystem.MinMaxCurve((int)sticker);
                var at = rim + Vector3.up * 0.55f + toward * 0.25f + Vector3.Cross(Vector3.up, toward).normalized * 0.35f;
                var size = big ? 0.95f : 0.7f;
                var p = new ParticleSystem.EmitParams
                {
                    position = at, applyShapeToPosition = false, velocity = Vector3.up * 0.25f,
                    startSize3D = new Vector3(size * 0.444f, size, 1f), startLifetime = 1.1f, startColor = Color.white,
                    rotation = Random.Range(-12f, 12f),
                };
                m_Sticker.Emit(p, 1);
            }
        }

        /// <summary>Manga speed lines around the edge of the view for a moment (dunks, buzzer beaters, ZONE).</summary>
        public void FlashSpeedLines(float seconds)
        {
            EnsureInitialized();
            if (m_SpeedLines == null)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;
            if (m_SpeedLinesQuad == null)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Anime Speed Lines";
                var collider = quad.GetComponent<Collider>();
                if (collider != null)
                    Destroy(collider);
                m_SpeedLinesQuad = quad.GetComponent<MeshRenderer>();
                m_SpeedLinesMaterial = SheetMaterial(m_AlphaMaterial, m_SpeedLines, "Anime Speed Lines");
                m_SpeedLinesQuad.sharedMaterial = m_SpeedLinesMaterial;
                m_SpeedLinesQuad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                m_SpeedLinesQuad.receiveShadows = false;
            }
            var t = m_SpeedLinesQuad.transform;
            t.SetParent(cam.transform, false);
            t.localPosition = new Vector3(0f, 0f, 0.6f);
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one * 1.9f;
            if (m_SpeedLinesRoutine != null)
                StopCoroutine(m_SpeedLinesRoutine);
            m_SpeedLinesRoutine = StartCoroutine(SpeedLinesRoutine(seconds));
        }

        IEnumerator SpeedLinesRoutine(float seconds)
        {
            m_SpeedLinesQuad.enabled = true;
            var start = Time.time;
            seconds = Mathf.Max(0.1f, seconds);
            while (Time.time - start < seconds)
            {
                var k = (Time.time - start) / seconds;
                // Snap in, hold, fade; the lines spin a little and pulse so they feel alive. Kept faint for comfort.
                var alpha = (k < 0.1f ? k / 0.1f : 1f - Mathf.Clamp01((k - 0.5f) / 0.5f)) * 0.55f;
                SetTint(m_SpeedLinesMaterial, new Color(1f, 1f, 1f, alpha));
                m_SpeedLinesQuad.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 40f) * 2f);
                m_SpeedLinesQuad.transform.localScale = Vector3.one * (1.9f + 0.05f * Mathf.Sin(Time.time * 55f));
                yield return null;
            }
            m_SpeedLinesQuad.enabled = false;
            m_SpeedLinesRoutine = null;
        }

        static void SetTint(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        }

        /// <summary>A copy of a particle material with an anime sheet on it.</summary>
        static Material SheetMaterial(Material template, Texture2D texture, string name)
        {
            Material material;
            if (template != null)
                material = new Material(template);
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                material = new Material(shader);
            }
            material.name = name;
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            SetTint(material, Color.white);
            return material;
        }

        /// <summary>A one-shot billboard system for sheet sprites (pops in, grows a little, fades).</summary>
        ParticleSystem MakeSpriteSystem(string name, Transform parent, Material material, int columns, int rows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 6;
            main.startSize3D = columns > 1;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            var pop = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.12f, 1.15f), new Keyframe(0.25f, 1f), new Keyframe(1f, 1.08f));
            size.size = new ParticleSystem.MinMaxCurve(1f, pop);
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            if (columns * rows > 1)
            {
                var sheet = ps.textureSheetAnimation;
                sheet.enabled = true;
                sheet.numTilesX = columns;
                sheet.numTilesY = rows;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                sheet.cycleCount = 1;
            }
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingFudge = -10f; // in front of confetti
            return ps;
        }

        /// <summary>Fire trails on every ball while the streak multiplier is active.</summary>
        public void SetOnFire(bool onFire) => m_OnFire = onFire;

        /// <summary>Tints a ball gold and gives it a sparkle trail (money ball), or clears it.</summary>
        public void SetMoneyBall(Ball ball, bool money)
        {
            EnsureInitialized();
            if (ball == null || !m_Balls.TryGetValue(ball, out var fx))
                return;
            fx.money = money;
            foreach (var r in fx.renderers)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(m_Block);
                if (money)
                {
                    m_Block.SetColor("_BaseColor", new Color(1f, 0.85f, 0.35f));
                    m_Block.SetColor("_EmissionColor", new Color(0.35f, 0.24f, 0.02f));
                }
                else
                {
                    m_Block.Clear();
                }
                r.SetPropertyBlock(m_Block);
            }
        }

        // ---------- Per-frame ----------

        void LateUpdate()
        {
            if (!m_Initialized)
                return;
            foreach (var pair in m_Balls)
                UpdateBallFx(pair.Value);
            UpdateAimArc();
        }

        void UpdateBallFx(BallFx fx)
        {
            var ball = fx.ball;
            var active = ball != null && ball.gameObject.activeInHierarchy;
            var moving = active && ball.State != BasketballState.Ready;
            // ZONE: the ball in hand (and the shot in the air) is on fire until the ZONE basket goes in.
            var zone = moving && ThrowAssistSetting.GodModeArmed;
            var fire = moving && (m_OnFire || zone);
            var sparkle = active && fx.money;
            // The ON FIRE skin shows on every ball (in the rack and in hand too) while the streak lasts.
            if (fx.skin != null && active)
                fx.skin.SetOnFire(m_OnFire || zone);
            // A God Mode shot leaves a gold trail while it flies.
            var god = active && ball.State == BasketballState.Free && ball.LastRelease.wasGodMode &&
                      Time.time - ball.LastReleaseTime < 3f;
            var on = fire || (sparkle && moving) || god;

            if (fx.trail != null)
            {
                if (on && !fx.trailOn)
                    fx.trail.Clear();
                fx.trail.emitting = on;
                if (on)
                    fx.trail.colorGradient = fire ? FireTrail() : GoldTrail();
                fx.trail.widthMultiplier = god && !fire ? 1.4f : 1f;
            }
            fx.trailOn = on;

            if (fx.flame != null)
            {
                var emit = fire || sparkle;
                if (emit)
                {
                    if (fx.flameIsFire != fire)
                        UseFlameLook(fx, fire);
                    // The fire flipbook has its own colours; the plain dots are tinted.
                    var sheet = fire ? m_FireMaterial != null : m_SparkleMaterial != null;
                    fx.flameMain.startColor = sheet
                        ? new ParticleSystem.MinMaxGradient(Color.white)
                        : fire
                            ? new ParticleSystem.MinMaxGradient(FireYellow, FireRed)
                            : new ParticleSystem.MinMaxGradient(Gold, Color.white);
                    if (!fx.flame.isPlaying)
                        fx.flame.Play();
                }
                else if (fx.flame.isPlaying)
                {
                    fx.flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        void UpdateAimArc()
        {
            if (m_AimArc == null)
                return;

            var show = false;
            var level = ThrowAssistSetting.Level;
            var god = level == ThrowAssistLevel.GodMode;
            if ((level == ThrowAssistLevel.Easy || god) && m_Pool != null)
            {
                if (god != m_ArcIsGold)
                {
                    m_ArcIsGold = god;
                    m_AimArc.colorGradient = god ? GoldArc() : BlueArc();
                    m_AimArc.widthMultiplier = god ? 0.02f : 0.014f;
                }
                foreach (var pair in m_Balls)
                {
                    var ball = pair.Key;
                    if (ball == null || ball.State != BasketballState.Held)
                        continue;
                    var grab = ball.GetComponent<BasketballGrabInteractable>();
                    if (grab == null || !grab.TryPreviewRelease(out var release, out var from) || !release.wasAssisted)
                        continue;
                    show = BuildArc(from, release.linearVelocity);
                    if (show)
                        break;
                }
            }

            m_AimArc.enabled = show;
        }

        bool BuildArc(Vector3 from, Vector3 velocity)
        {
            var gravity = Physics.gravity;
            var rimY = m_Detector != null && m_Detector.Rim != null ? m_Detector.Rim.position.y : from.y;
            // Time when the ball comes back down through rim height (or 1.5 s).
            var vy = velocity.y;
            var g = -gravity.y;
            var dy = rimY - from.y;
            var end = 1.5f;
            if (g > 1e-3f)
            {
                var disc = vy * vy - 2f * g * dy;
                if (disc >= 0f)
                    end = Mathf.Clamp((vy + Mathf.Sqrt(disc)) / g, 0.1f, 2f);
            }

            var count = m_ArcPoints.Length;
            for (var i = 0; i < count; i++)
            {
                var t = end * i / (count - 1);
                m_ArcPoints[i] = from + velocity * t + 0.5f * t * t * gravity;
            }
            m_AimArc.positionCount = count;
            m_AimArc.SetPositions(m_ArcPoints);
            return true;
        }

        // ---------- Builders ----------

        ParticleSystem MakeBurstSystem(string name, Transform parent, Material material, bool sparks)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = sparks ? 150 : 250;
            main.startLifetime = sparks ? new ParticleSystem.MinMaxCurve(0.25f, 0.55f) : new ParticleSystem.MinMaxCurve(0.9f, 1.5f);
            main.startSpeed = sparks ? new ParticleSystem.MinMaxCurve(2.5f, 5.5f) : new ParticleSystem.MinMaxCurve(1.6f, 3.4f);
            main.startSize = sparks ? new ParticleSystem.MinMaxCurve(0.02f, 0.04f) : new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
            main.gravityModifier = sparks ? 0.4f : 0.55f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = sparks ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Hemisphere;
            shape.radius = sparks ? 0.2f : 0.15f;
            shape.rotation = sparks ? Vector3.zero : new Vector3(-90f, 0f, 0f); // hemisphere opens upward

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;

            if (!sparks)
            {
                var rotation = ps.rotationOverLifetime;
                rotation.enabled = true;
                rotation.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.6f;
                noise.frequency = 1.2f;
                noise.quality = ParticleSystemNoiseQuality.Low;
            }
            else
            {
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (sparks)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.06f;
                renderer.lengthScale = 1.5f;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }
            return ps;
        }

        LineRenderer MakeRimRing(Transform rim)
        {
            var go = new GameObject("Rim Glow Ring");
            go.transform.SetParent(rim, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            const int segments = 40;
            var radius = 0.24f;
            line.positionCount = segments;
            for (var i = 0; i < segments; i++)
            {
                var a = i / (float)segments * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0.005f, Mathf.Sin(a) * radius));
            }
            line.widthMultiplier = 0.05f;
            line.sharedMaterial = m_AdditiveMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;
            line.enabled = false;
            return line;
        }

        void PulseRing(Color color, float scale)
        {
            if (m_RimRing == null)
                return;
            if (m_RingRoutine != null)
                StopCoroutine(m_RingRoutine);
            m_RingRoutine = StartCoroutine(RingRoutine(color, scale));
        }

        IEnumerator RingRoutine(Color color, float scale)
        {
            const float duration = 0.55f;
            var t = m_RimRing.transform;
            m_RimRing.enabled = true;
            var start = Time.time;
            while (Time.time - start < duration)
            {
                var k = (Time.time - start) / duration;
                t.localScale = Vector3.one * Mathf.Lerp(1f, scale, 1f - (1f - k) * (1f - k));
                var c = color;
                c.a = 1f - k;
                m_RimRing.startColor = c;
                m_RimRing.endColor = c;
                m_RimRing.widthMultiplier = Mathf.Lerp(0.06f, 0.015f, k);
                yield return null;
            }
            m_RimRing.enabled = false;
            t.localScale = Vector3.one;
            m_RingRoutine = null;
        }

        LineRenderer MakeAimArc()
        {
            var go = new GameObject("Aim Arc (EASY assist)");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = m_ArcPoints.Length;
            line.widthMultiplier = 0.014f;
            line.sharedMaterial = m_AdditiveMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            line.colorGradient = BlueArc();
            line.enabled = false;
            return line;
        }

        bool m_ArcIsGold;

        static Gradient BlueArc()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(0.5f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.6f, 1f, 0.7f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.35f, 0.15f), new GradientAlphaKey(0.3f, 0.8f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        static Gradient GoldArc()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(Gold, 0.5f), new GradientColorKey(new Color(1f, 0.6f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.12f), new GradientAlphaKey(0.55f, 0.85f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        BallFx MakeBallFx(Ball ball)
        {
            var fx = new BallFx { ball = ball, renderers = ball.GetComponentsInChildren<Renderer>(true), skin = ball.GetComponent<BallSkin>() };

            var trail = ball.gameObject.GetComponent<TrailRenderer>();
            if (trail == null)
                trail = ball.gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.minVertexDistance = 0.04f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(1f, 0f));
            trail.sharedMaterial = m_AdditiveMaterial;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
            trail.colorGradient = FireTrail();
            fx.trail = trail;

            var flameObject = new GameObject("Fire Particles");
            flameObject.transform.SetParent(ball.transform, false);
            var flame = flameObject.AddComponent<ParticleSystem>();
            flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = flame.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
            main.gravityModifier = -0.15f; // flames rise
            var emission = flame.emission;
            emission.rateOverTime = 45f;
            var shape = flame.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.1f;
            var size = flame.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
            var color = flame.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            var renderer = flameObject.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = m_AdditiveMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            fx.flame = flame;
            fx.flameMain = main;
            fx.flameRenderer = renderer;
            fx.flameIsFire = false;
            UseFlameLook(fx, true);

            // Only the ball's own mesh is tinted for the money ball, not the effects.
            var meshes = new List<Renderer>();
            foreach (var r in fx.renderers)
            {
                if (r is MeshRenderer)
                    meshes.Add(r);
            }
            fx.renderers = meshes.ToArray();
            return fx;
        }

        /// <summary>The ball's particles as the fire flipbook (ON FIRE / ZONE) or sparkles (money ball).</summary>
        void UseFlameLook(BallFx fx, bool fire)
        {
            fx.flameIsFire = fire;
            var material = fire ? m_FireMaterial : m_SparkleMaterial;
            fx.flameRenderer.sharedMaterial = material != null ? material : m_AdditiveMaterial;
            var sheet = fx.flame.textureSheetAnimation;
            sheet.enabled = fire && m_FireMaterial != null;
            if (sheet.enabled)
            {
                sheet.numTilesX = 4;
                sheet.numTilesY = 4;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 3f);
            }
            var main = fx.flameMain;
            if (fire && m_FireMaterial != null)
            {
                main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.26f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.45f);
                main.startRotation = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            }
            else if (!fire && m_SparkleMaterial != null)
            {
                main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 0.6f);
            }
            else
            {
                main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f);
            }
        }

        TextMeshPro MakePopup(int index)
        {
            var go = new GameObject($"Points Popup {index}");
            go.transform.SetParent(transform, false);
            var text = go.AddComponent<TextMeshPro>();
            text.enableAutoSizing = false;
            text.fontSize = 3f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.rectTransform.sizeDelta = new Vector2(2.4f, 0.6f);
            text.richText = true;
            text.enabled = false;
            return text;
        }

        void ShowPopup(string label, Color color, Vector3 position, float size)
        {
            if (string.IsNullOrEmpty(label) || m_Popups.Count == 0)
                return;
            TextMeshPro text = null;
            foreach (var candidate in m_Popups)
            {
                if (!candidate.enabled)
                {
                    text = candidate;
                    break;
                }
            }
            if (text == null)
                text = m_Popups[0];
            if (m_PopupRoutines.TryGetValue(text, out var running) && running != null)
                StopCoroutine(running);
            m_PopupRoutines[text] = StartCoroutine(PopupRoutine(text, label, color, position, size));
        }

        IEnumerator PopupRoutine(TextMeshPro text, string label, Color color, Vector3 position, float size)
        {
            const float duration = 1.1f;
            var t = text.transform;
            text.text = label;
            text.enabled = true;
            var start = Time.time;
            while (Time.time - start < duration)
            {
                var k = (Time.time - start) / duration;
                var p = position + Vector3.up * (0.55f * (1f - (1f - k) * (1f - k)));
                t.position = p;
                var cam = Camera.main;
                if (cam != null)
                    t.rotation = Quaternion.LookRotation(p - cam.transform.position, Vector3.up);
                var pop = k < 0.15f ? Mathf.Lerp(0.3f, 1.2f, k / 0.15f) : Mathf.Lerp(1.2f, 1f, Mathf.Clamp01((k - 0.15f) / 0.2f));
                t.localScale = Vector3.one * (pop * size);
                var c = color;
                c.a = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
                text.color = c;
                yield return null;
            }
            text.enabled = false;
            m_PopupRoutines[text] = null;
        }

        // ---------- Colours ----------

        static ParticleSystem.MinMaxGradient PartyGradient()
        {
            var g = new Gradient();
            g.SetKeys(new[]
                {
                    new GradientColorKey(new Color(1f, 0.3f, 0.3f), 0f),
                    new GradientColorKey(new Color(1f, 0.85f, 0.2f), 0.25f),
                    new GradientColorKey(new Color(0.3f, 1f, 0.45f), 0.5f),
                    new GradientColorKey(new Color(0.3f, 0.7f, 1f), 0.75f),
                    new GradientColorKey(new Color(0.85f, 0.4f, 1f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }

        static ParticleSystem.MinMaxGradient GoldGradient()
        {
            var g = new Gradient();
            g.SetKeys(new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f),
                    new GradientColorKey(Gold, 0.5f),
                    new GradientColorKey(new Color(1f, 0.55f, 0.1f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }

        static Gradient s_FireTrail, s_GoldTrail;

        static Gradient FireTrail()
        {
            if (s_FireTrail != null)
                return s_FireTrail;
            s_FireTrail = new Gradient();
            s_FireTrail.SetKeys(
                new[] { new GradientColorKey(FireYellow, 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 0.4f), new GradientColorKey(FireRed, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            return s_FireTrail;
        }

        static Gradient GoldTrail()
        {
            if (s_GoldTrail != null)
                return s_GoldTrail;
            s_GoldTrail = new Gradient();
            s_GoldTrail.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Gold, 0.5f), new GradientColorKey(new Color(1f, 0.6f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
            return s_GoldTrail;
        }
    }
}
