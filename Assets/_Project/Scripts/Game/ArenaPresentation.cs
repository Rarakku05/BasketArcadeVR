using System.Collections.Generic;
using BasketArcade.Basketball;
using BasketArcade.UI;
using TMPro;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Game
{
    /// <summary>
    /// Makes the arena react like a real game: the hanging jumbotron shows score, game clock, best and combo with big
    /// flashes on plays; both hoops get a working 24-second shot clock; the LED ribbons scroll and change colour;
    /// the arena lights flash on big plays and dim for the countdown; the crowd builds with the streak, roars,
    /// groans and blows the air horn; confetti falls from the jumbotron.
    /// </summary>
    public sealed class ArenaPresentation : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");

        [SerializeField] QuickPlayGame m_Game;
        [SerializeField] BasketballPool m_Pool;

        [Header("Jumbotron (hanging scoreboard faces)")]
        [SerializeField] TextMeshPro[] m_JumboTexts = System.Array.Empty<TextMeshPro>();
        [SerializeField] Renderer[] m_JumboBackings = System.Array.Empty<Renderer>();

        [Header("Shot clocks (one per hoop)")]
        [SerializeField] TextMeshPro[] m_ShotClockTexts = System.Array.Empty<TextMeshPro>();

        [Header("Arena")]
        [SerializeField] Renderer[] m_Ribbons = System.Array.Empty<Renderer>();
        [SerializeField] Renderer[] m_Glows = System.Array.Empty<Renderer>();
        [SerializeField] Light[] m_CourtLights = System.Array.Empty<Light>();
        [SerializeField] Light m_Sun;
        [SerializeField] Transform m_ConfettiOrigin;
        [SerializeField] Material m_ConfettiMaterial;

        [Header("Crowd")]
        [SerializeField] AudioClip m_Ambience;
        [SerializeField] AudioClip m_Chant;
        [SerializeField] AudioClip m_Roar;
        [SerializeField] AudioClip m_Groan;
        [SerializeField] AudioClip m_AirHorn;
        [Tooltip("Used for the shot-clock violation when there is no air horn.")]
        [SerializeField] AudioClip m_HornFallback;
        [SerializeField, Range(0f, 1f)] float m_AmbienceVolume = 0.22f;
        [SerializeField, Range(0f, 1f)] float m_ChantVolume = 0.45f;

        [Header("Final 10 seconds")]
        [Tooltip("One tick per second of the last 10.")]
        [SerializeField] AudioClip m_Tick;
        [Tooltip("Optional crowd chanting each number: element 0 = ONE .. element 9 = TEN. Played on the second the clock shows it, so it stays in sync when the clock stops.")]
        [SerializeField] AudioClip[] m_CountClips = System.Array.Empty<AudioClip>();

        readonly ShotClock m_ShotClock = new ShotClock();
        readonly List<Ball> m_Balls = new List<Ball>();
        readonly Dictionary<TMP_Text, TMP_FontAsset> m_OriginalFonts = new Dictionary<TMP_Text, TMP_FontAsset>();
        MaterialPropertyBlock m_Block;
        AudioSource m_AmbienceSource, m_ChantSource, m_FxSource;
        ParticleSystem m_Confetti;
        Color[] m_GlowBase = System.Array.Empty<Color>();
        Color m_RibbonEmission = Color.white;
        float[] m_CourtLightBase = System.Array.Empty<float>();
        float m_SunBase = 1f;
        float m_SessionStart;
        float m_RibbonScroll;

        string m_FlashText;
        Color m_FlashColor;
        float m_FlashUntil = float.NegativeInfinity;
        float m_GoldUntil = float.NegativeInfinity, m_RedUntil = float.NegativeInfinity, m_StrobeUntil = float.NegativeInfinity;
        float m_ShotClockFlashUntil = float.NegativeInfinity;
        float m_LastGroan = float.NegativeInfinity;
        int m_MissStreak;
        float m_LightLevel = 1f;
        string m_LastJumbo, m_LastShotClock;

        readonly FinalCountdown m_Final = new FinalCountdown();
        TextMeshPro m_ViewNumber;
        float m_NumberAt = float.NegativeInfinity;
        System.Func<float> m_ClockLeft;
        System.Func<bool> m_ClockRunning;

        /// <summary>A match replaces the jumbotron board (HOME vs AWAY) when set.</summary>
        public System.Func<string> JumboOverride { get; set; }
        /// <summary>A match runs its own shot clock and shows it here when set.</summary>
        public System.Func<string> ShotClockOverride { get; set; }

        /// <summary>A big moment on the jumbotron, with the crowd and confetti. Public for the match director.</summary>
        public void Show(string flash, Color color, float seconds, float roar = 0f, int confetti = 0)
        {
            Flash(flash, color, seconds);
            if (roar > 0f)
                Play(m_Roar, roar);
            if (confetti > 0)
                EmitConfetti(confetti);
            m_StrobeUntil = Time.time + Mathf.Min(1f, seconds * 0.5f);
        }

        public void PlayHorn() => Play(m_AirHorn != null ? m_AirHorn : m_HornFallback, 1f);
        public void PlayGroan() => Play(m_Groan, 0.7f);

        /// <summary>The number of the final countdown on show (10 .. 0), or -1.</summary>
        public int FinalNumber => m_Final.Current;

        /// <summary>Lets another game mode (a match) drive the final countdown. Default: the 60s challenge.</summary>
        public void SetClock(System.Func<float> timeLeft, System.Func<bool> running)
        {
            m_ClockLeft = timeLeft;
            m_ClockRunning = running;
            m_Final.Reset();
        }

        float ClockLeft => m_ClockLeft != null ? m_ClockLeft() : m_Game != null && m_Game.IsPlaying ? m_Game.TimeLeft : float.PositiveInfinity;
        bool ClockRunning => m_ClockRunning != null ? m_ClockRunning() : m_Game != null && m_Game.IsPlaying;

        public ShotClock ShotClock => m_ShotClock;
        public bool IsFlashing => Time.time < m_FlashUntil;
        public string FlashText => m_FlashText;

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
            m_SessionStart = Time.time;
            m_AmbienceSource = MakeSource("Crowd Ambience", m_Ambience, true);
            m_ChantSource = MakeSource("Crowd Chant", m_Chant, true);
            m_FxSource = MakeSource("Crowd FX", null, false);

            m_GlowBase = new Color[m_Glows.Length];
            for (var i = 0; i < m_Glows.Length; i++)
                m_GlowBase[i] = m_Glows[i] != null && m_Glows[i].sharedMaterial != null && m_Glows[i].sharedMaterial.HasProperty(EmissionColorId)
                    ? m_Glows[i].sharedMaterial.GetColor(EmissionColorId) : Color.white;
            if (m_Ribbons.Length > 0 && m_Ribbons[0] != null && m_Ribbons[0].sharedMaterial != null && m_Ribbons[0].sharedMaterial.HasProperty(EmissionColorId))
                m_RibbonEmission = m_Ribbons[0].sharedMaterial.GetColor(EmissionColorId);
            m_CourtLightBase = new float[m_CourtLights.Length];
            for (var i = 0; i < m_CourtLights.Length; i++)
                m_CourtLightBase[i] = m_CourtLights[i] != null ? m_CourtLights[i].intensity : 1f;
            if (m_Sun != null)
                m_SunBase = m_Sun.intensity;
            BuildConfetti();
        }

        AudioSource MakeSource(string sourceName, AudioClip clip, bool loop)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 0f; // the crowd is all around you
            source.volume = 0f;
            source.priority = 32;
            if (loop && clip != null)
                source.Play();
            return source;
        }

        void OnEnable()
        {
            if (m_Game != null)
            {
                m_Game.Basket += OnBasket;
                m_Game.ShotMissed += OnMissed;
                m_Game.CountdownStarted += OnCountdown;
                m_Game.RoundStarted += OnRoundStarted;
                m_Game.RoundEnded += OnRoundEnded;
                m_Game.ZoneActivated += OnZone;
            }
            Loc.Changed += OnLanguage;
        }

        void OnDisable()
        {
            if (m_Game != null)
            {
                m_Game.Basket -= OnBasket;
                m_Game.ShotMissed -= OnMissed;
                m_Game.CountdownStarted -= OnCountdown;
                m_Game.RoundStarted -= OnRoundStarted;
                m_Game.RoundEnded -= OnRoundEnded;
                m_Game.ZoneActivated -= OnZone;
            }
            Loc.Changed -= OnLanguage;
            foreach (var ball in m_Balls)
            {
                if (ball != null)
                    ball.Released -= OnReleased;
            }
        }

        void Start()
        {
            if (m_Pool != null)
            {
                m_Pool.Initialize();
                foreach (var ball in m_Pool.All)
                {
                    m_Balls.Add(ball);
                    ball.Released += OnReleased;
                }
            }
            OnLanguage(Loc.Current);
        }

        void OnLanguage(Language _)
        {
            var japanese = Loc.IsJapanese ? JapaneseFont.Get() : null;
            foreach (var text in m_JumboTexts)
                SetFont(text, japanese);
            m_LastJumbo = null;
        }

        void SetFont(TMP_Text text, TMP_FontAsset japanese)
        {
            if (text == null)
                return;
            if (!m_OriginalFonts.ContainsKey(text))
                m_OriginalFonts[text] = text.font;
            var font = japanese != null ? japanese : m_OriginalFonts[text];
            if (font != null && text.font != font)
                text.font = font;
        }

        // ---------- Events ----------

        void OnReleased(Ball ball, ReleaseResult _) => m_ShotClock.Reset();

        void OnBasket(QuickPlayGame.BasketInfo info)
        {
            m_ShotClock.Reset();
            m_MissStreak = 0;
            m_GoldUntil = Time.time + 1.2f;

            var big = info.points == 3 || info.swish || info.money || info.comboUp || info.buzzerBeater || info.dunk;
            string flash;
            Color color;
            if (info.buzzerBeater) { flash = Loc.Get("msg.buzzerBeater"); color = new Color(1f, 0.3f, 0.2f); }
            else if (info.dunk) { flash = Loc.Get("msg.dunk"); color = new Color(1f, 0.55f, 0.1f); }
            else if (info.money) { flash = Loc.Get("jumbo.money"); color = new Color(1f, 0.82f, 0.2f); }
            else if (info.comboUp && info.multiplier > 1) { flash = Loc.Get("jumbo.onFire"); color = new Color(1f, 0.45f, 0.15f); }
            else if (info.points == 3) { flash = Loc.Get("jumbo.threePointer"); color = new Color(1f, 0.75f, 0.25f); }
            else if (info.swish) { flash = Loc.Get("msg.swish"); color = new Color(0.45f, 1f, 0.6f); }
            else { flash = $"+{info.total}"; color = new Color(0.45f, 1f, 0.6f); }
            Flash(flash, color, big ? 1.6f : 1f);

            if (big)
            {
                Play(m_Roar, info.buzzerBeater || info.money ? 1f : 0.8f);
                m_StrobeUntil = Time.time + 0.7f;
            }
            if (info.buzzerBeater)
                Play(m_AirHorn, 1f);
            if (info.points == 3 || info.buzzerBeater || info.dunk)
                EmitConfetti(info.buzzerBeater ? 400 : info.dunk ? 260 : 160);
        }

        void OnMissed(Ball ball)
        {
            m_MissStreak++;
            if (m_MissStreak >= 2)
                m_RedUntil = Time.time + 1f;
            if (Time.time - m_LastGroan > 1.5f)
            {
                m_LastGroan = Time.time;
                Play(m_Groan, 0.7f);
            }
        }

        void OnCountdown() => m_ShotClock.Reset();

        void OnZone()
        {
            Flash(Loc.Get("jumbo.zone"), new Color(1f, 0.4f, 0.1f), 1.8f);
            m_GoldUntil = Time.time + 0.9f; // the ribbons flash gold as the shockwave passes
            Play(m_Roar, 0.7f);
            m_StrobeUntil = Time.time + 0.6f;
        }

        void OnRoundStarted() => m_StrobeUntil = Time.time + 0.5f;

        void OnRoundEnded(bool newBest)
        {
            Play(m_AirHorn, 1f);
            Flash(Loc.Get(newBest ? "msg.newBest" : "msg.timeUp"), newBest ? new Color(1f, 0.82f, 0.2f) : Color.white, 3f);
            if (newBest)
            {
                Play(m_Roar, 1f);
                EmitConfetti(500);
                m_StrobeUntil = Time.time + 1f;
            }
        }

        void ShotClockViolation()
        {
            m_ShotClockFlashUntil = Time.time + 2f;
            Play(m_AirHorn != null ? m_AirHorn : m_HornFallback, 0.9f);
            if (m_Game != null)
                m_Game.ShotClockViolation();
        }

        void Flash(string text, Color color, float seconds)
        {
            m_FlashText = text;
            m_FlashColor = color;
            m_FlashUntil = Time.time + seconds;
            m_LastJumbo = null;
        }

        void Play(AudioClip clip, float volume)
        {
            if (clip != null && m_FxSource != null)
                m_FxSource.PlayOneShot(clip, volume);
        }

        // ---------- Per frame ----------

        void Update()
        {
            var holding = false;
            foreach (var ball in m_Balls)
            {
                if (ball != null && ball.gameObject.activeInHierarchy && ball.State == BasketballState.Held)
                {
                    holding = true;
                    break;
                }
            }
            var countdown = m_Game != null && m_Game.IsCountdown;
            var live = m_Game == null || !(countdown || m_Game.IsFinished);
            if (ShotClockOverride == null && m_ShotClock.Tick(Time.deltaTime, holding && live))
                ShotClockViolation();

            UpdateShotClocks();
            UpdateJumbotron();
            UpdateRibbons();
            UpdateLights(countdown);
            UpdateCrowd();
            UpdateFinalCountdown();
        }

        // ---------- Final 10 seconds ----------

        void UpdateFinalCountdown()
        {
            var left = ClockLeft;
            var running = ClockRunning;
            var reached = m_Final.Update(left, running);
            if (reached >= 0)
                OnFinalNumber(reached);

            UpdateViewNumber();
        }

        void OnFinalNumber(int number)
        {
            m_NumberAt = Time.time;
            m_LastJumbo = null;
            if (number > 0)
            {
                var chant = number <= m_CountClips.Length ? m_CountClips[number - 1] : null;
                Play(m_Tick, chant != null ? 0.35f : number <= 3 ? 1f : 0.7f);
                Play(chant, 1f);
                m_StrobeUntil = Mathf.Max(m_StrobeUntil, Time.time + (number <= 3 ? 0.35f : 0.15f));
            }
            else
            {
                // Zero: the game sounds the buzzer; the crowd erupts.
                Play(m_Roar, 1f);
                m_StrobeUntil = Time.time + 1f;
            }
        }

        void UpdateViewNumber()
        {
            var number = m_Final.Current;
            var show = number > 0;
            if (show && m_ViewNumber == null)
                m_ViewNumber = MakeViewNumber();
            if (m_ViewNumber == null)
                return;
            m_ViewNumber.gameObject.SetActive(show);
            if (!show)
                return;
            // Anime pop: punches in big on every new number, then settles.
            var age = Time.time - m_NumberAt;
            var punch = 1f + 0.6f * Mathf.Exp(-age * 9f) * Mathf.Cos(age * 22f);
            m_ViewNumber.transform.localScale = Vector3.one * punch;
            m_ViewNumber.text = number.ToString();
            var color = number <= 3 ? new Color(1f, 0.25f, 0.2f) : new Color(1f, 0.85f, 0.3f);
            color.a = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(age / 0.9f));
            m_ViewNumber.color = color;
        }

        TextMeshPro MakeViewNumber()
        {
            var camera = Camera.main;
            if (camera == null)
                return null;
            var go = new GameObject("Final Countdown (view)");
            go.transform.SetParent(camera.transform, false);
            // High in view so it never hides the hoop; TMP reads correctly facing away from the viewer.
            go.transform.localPosition = new Vector3(0f, 0.32f, 1.4f);
            go.transform.localRotation = Quaternion.identity;
            var text = go.AddComponent<TextMeshPro>();
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = 3.2f;
            text.fontStyle = FontStyles.Bold;
            text.outlineWidth = 0.25f;
            text.outlineColor = new Color32(40, 10, 0, 255);
            text.rectTransform.sizeDelta = new Vector2(1.2f, 0.6f);
            text.enableWordWrapping = false;
            return text;
        }

        void UpdateShotClocks()
        {
            var flashing = Time.time < m_ShotClockFlashUntil;
            var text = ShotClockOverride != null ? ShotClockOverride() :
                flashing && Mathf.Repeat(Time.time * 4f, 1f) < 0.5f ? "" : m_ShotClock.Display;
            if (text == m_LastShotClock)
                return;
            m_LastShotClock = text;
            foreach (var clock in m_ShotClockTexts)
            {
                if (clock != null)
                    clock.text = text;
            }
        }

        void UpdateJumbotron()
        {
            if (m_JumboTexts.Length == 0 || m_Game == null)
                return;
            string text;
            Color backing;
            if (m_Final.Current > 0 && ClockLeft > 0f)
            {
                // The final countdown takes over the screen: one giant number.
                var age = Time.time - m_NumberAt;
                var red = m_Final.Current <= 3;
                text = $"<size=330%><b><color={(red ? "#FF3A2A" : "#FFD54A")}>{m_Final.Current}</color></b></size>\n" +
                       (JumboOverride != null ? "" : $"<size=80%>{Loc.Get("board.score")} {m_Game.Score}</size>");
                backing = Color.Lerp(red ? new Color(0.45f, 0.02f, 0.02f) : new Color(0.25f, 0.18f, 0f), Color.black, Mathf.Clamp01(age * 2f));
            }
            else if (IsFlashing)
            {
                var pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 10f);
                text = $"<size=210%><b><color=#{ColorUtility.ToHtmlStringRGB(m_FlashColor)}>{m_FlashText}</color></b></size>\n" +
                       (JumboOverride != null ? "" : $"<size=90%>{Loc.Get("board.score")} {m_Game.Score}</size>");
                backing = Color.Lerp(Color.black, m_FlashColor * 0.35f, pulse);
            }
            else
            {
                text = JumboOverride != null ? JumboOverride() : JumbotronText();
                backing = Color.black;
            }
            if (text != m_LastJumbo)
            {
                m_LastJumbo = text;
                foreach (var jumbo in m_JumboTexts)
                {
                    if (jumbo != null)
                        jumbo.text = text;
                }
            }
            foreach (var r in m_JumboBackings)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(BaseColorId, backing);
                r.SetPropertyBlock(m_Block);
            }
        }

        string JumbotronText()
        {
            var g = m_Game;
            string clock;
            if (g.IsCountdown)
                clock = $"<color=#FFD54A>{Loc.Get("board.getReady")} {Mathf.CeilToInt(g.CountdownLeft)}</color>";
            else if (g.IsPlaying)
                clock = $"<color={(g.TimeLeft <= 10f ? "#FF5A4A" : "#FFD54A")}>{GameClock.Format(g.TimeLeft)}</color>";
            else if (g.IsFinished)
                clock = $"<color=#FFD54A>{Loc.Format("board.timeUpGrade", g.LastGrade)}</color>";
            else
                clock = $"<color=#7FD8FF>{Loc.Get("board.freePlay")}  {GameClock.FormatElapsed(Time.time - m_SessionStart)}</color>";
            var combo = g.Multiplier > 1 ? $"<color=#FF7A3A>x{g.Multiplier} {Loc.Get("board.streak")} {g.Streak}</color>" : $"{Loc.Get("board.streak")} {g.Streak}";
            return $"<size=85%>{clock}</size>\n" +
                   $"<size=200%><b>{g.Score}</b></size>\n" +
                   $"<size=60%>{Loc.Get("board.best")} {g.Best}   {combo}   {Loc.Get("board.made")} {g.Made}/{g.Attempts}</size>\n" +
                   $"<size=55%><color={(g.Skill.IsActive ? "#FF7A3A" : g.Skill.IsReady ? "#FFD54A" : "#7FD8FF")}>{g.ZoneText()}</color></size>";
        }

        void UpdateRibbons()
        {
            if (m_Ribbons.Length == 0)
                return;
            var now = Time.time;
            var onFire = m_Game != null && m_Game.Multiplier > 1;
            m_RibbonScroll = Mathf.Repeat(m_RibbonScroll + Time.deltaTime * (onFire ? 0.12f : 0.04f), 1f);
            Color tint;
            float glow;
            if (now < m_GoldUntil)
            {
                var k = Mathf.Abs(Mathf.Sin(now * 9f));
                tint = new Color(1f, 0.82f, 0.25f);
                glow = 1.2f + 1.4f * k;
            }
            else if (now < m_RedUntil)
            {
                tint = new Color(1f, 0.15f, 0.12f);
                glow = 1.4f;
            }
            else if (onFire)
            {
                var k = 0.5f + 0.5f * Mathf.Sin(now * 6f);
                tint = Color.Lerp(new Color(1f, 0.25f, 0.05f), new Color(1f, 0.75f, 0.2f), k);
                glow = 1.6f;
            }
            else
            {
                tint = Color.white;
                glow = 1f;
            }
            foreach (var r in m_Ribbons)
            {
                if (r == null)
                    continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetVector(BaseMapStId, new Vector4(1f, 1f, m_RibbonScroll, 0f));
                m_Block.SetColor(BaseColorId, tint);
                m_Block.SetColor(EmissionColorId, m_RibbonEmission * tint * glow);
                r.SetPropertyBlock(m_Block);
            }
        }

        void UpdateLights(bool countdown)
        {
            // Countdown: the arena dims and the spotlights take the court. Big plays: a few soft pulses (no fast strobe).
            m_LightLevel = Mathf.MoveTowards(m_LightLevel, countdown ? 0.3f : 1f, Time.deltaTime * 1.5f);
            var strobe = Time.time < m_StrobeUntil ? 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f * 3f) : 0f;
            if (m_Sun != null)
                m_Sun.intensity = m_SunBase * m_LightLevel;
            for (var i = 0; i < m_CourtLights.Length; i++)
            {
                if (m_CourtLights[i] != null)
                    m_CourtLights[i].intensity = m_CourtLightBase[i] * ((countdown ? 1.35f : 1f) + strobe * 0.8f);
            }
            for (var i = 0; i < m_Glows.Length; i++)
            {
                var r = m_Glows[i];
                if (r == null)
                    continue;
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(EmissionColorId, m_GlowBase[i] * (m_LightLevel * (1f + strobe * 2f)));
                r.SetPropertyBlock(m_Block);
            }
        }

        void UpdateCrowd()
        {
            if (m_Game == null)
                return;
            var lastTen = m_Game.IsPlaying && m_Game.TimeLeft <= 10f;
            var hype = Mathf.Min(m_Game.Streak, 6) * 0.05f + (lastTen ? 0.15f : 0f);
            if (m_AmbienceSource != null && m_AmbienceSource.clip != null)
                m_AmbienceSource.volume = Mathf.MoveTowards(m_AmbienceSource.volume, m_AmbienceVolume + hype, Time.deltaTime * 0.5f);
            if (m_ChantSource != null && m_ChantSource.clip != null)
            {
                var chant = m_Game.Multiplier > 1 || lastTen ? m_ChantVolume : 0f;
                m_ChantSource.volume = Mathf.MoveTowards(m_ChantSource.volume, chant, Time.deltaTime * 0.6f);
            }
        }

        // ---------- Confetti ----------

        void BuildConfetti()
        {
            if (m_ConfettiOrigin == null || m_ConfettiMaterial == null)
                return;
            var go = new GameObject("Jumbotron Confetti");
            go.transform.SetParent(m_ConfettiOrigin, false);
            m_Confetti = go.AddComponent<ParticleSystem>();
            m_Confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = m_Confetti.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 900;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 2.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.11f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.12f;
            main.startColor = new ParticleSystem.MinMaxGradient(Confetti());
            var emission = m_Confetti.emission;
            emission.rateOverTime = 0f;
            var shape = m_Confetti.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(8f, 0.3f, 8f);
            var rotation = m_Confetti.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
            var drag = m_Confetti.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.2f;
            var noise = m_Confetti.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.4f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = m_ConfettiMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static Gradient Confetti()
        {
            var gradient = new Gradient { mode = GradientMode.Fixed };
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.82f, 0.2f), 0.25f), new GradientColorKey(new Color(1f, 0.25f, 0.2f), 0.5f),
                    new GradientColorKey(Color.white, 0.75f), new GradientColorKey(new Color(0.3f, 0.7f, 1f), 1f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        void EmitConfetti(int count)
        {
            if (m_Confetti != null)
                m_Confetti.Emit(count);
        }
    }
}
