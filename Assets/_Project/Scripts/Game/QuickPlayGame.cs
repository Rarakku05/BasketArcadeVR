using System;
using System.Collections;
using System.Collections.Generic;
using BasketArcade.Basketball;
using BasketArcade.Hoop;
using BasketArcade.Player;
using BasketArcade.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Game
{
    /// <summary>
    /// Quick Play arcade loop: free play scoring, a 60 second challenge (B / X / Enter), combo multiplier (x2 / x3),
    /// gold money balls worth double, +5 s for 3 in a row, a moving hoop for the last 20 s, an end grade,
    /// the ZONE skill (R-stick click / Tab when charged: the ball catches fire and the next shot is perfect),
    /// English / Japanese text (L-stick click / L), best score saved on this machine, scoreboard text, net bounce,
    /// haptics and generated sounds.
    /// </summary>
    public sealed class QuickPlayGame : MonoBehaviour
    {
        enum Phase { FreePlay, Countdown, Playing, Finished }

        const string BestKey = GameLaunch.BestKey;

        [Tooltip("The main hoop (it moves at the end of the challenge).")]
        [SerializeField] HoopScoreDetector m_Detector;
        [Tooltip("Other hoops on the court. Baskets there count the same.")]
        [SerializeField] HoopScoreDetector[] m_OtherDetectors = Array.Empty<HoopScoreDetector>();
        [Tooltip("More scoreboards showing the same text (centre court, other hoop).")]
        [SerializeField] TextMeshPro[] m_ExtraScoreTexts = Array.Empty<TextMeshPro>();
        [SerializeField] MusicPlayer m_Music;
        [Tooltip("Music that replaces the game music while ZONE is on.")]
        [SerializeField] AudioClip m_ZoneMusic;
        [SerializeField] BallRecall m_Recall;

        [Header("Sounds (generated fallbacks are used for any left empty)")]
        [SerializeField] AudioClip m_SwishClip;
        [Tooltip("Swish for baskets scored while ZONE is on (replaces the normal swish).")]
        [SerializeField] AudioClip m_ZoneSwishClip;
        [SerializeField] AudioClip m_RimClip;
        [SerializeField] AudioClip m_BoardClip;
        [SerializeField] AudioClip m_BounceClip;
        [Tooltip("Single court bounces (random pick, ±5% pitch); m_BounceClip when empty.")]
        [SerializeField] AudioClip[] m_BounceClips = new AudioClip[0];
        [SerializeField] AudioClip m_BeepClip;
        [Tooltip("Flags dunks for the show (rim bend, DUNK!! flash).")]
        [SerializeField] DunkDetector m_Dunk;
        [SerializeField] AudioClip m_GoClip;
        [SerializeField] AudioClip m_BuzzerClip;
        [SerializeField] AudioClip m_CheerClip;
        [SerializeField] AudioClip m_MoneyClip;
        [SerializeField] AudioClip m_FireClip;
        [SerializeField] AudioClip m_GrabClip;
        [SerializeField] BasketballPool m_Pool;
        [SerializeField] BasketballRack m_Rack;
        [SerializeField] TextMeshPro m_ScoreText;
        [SerializeField] TextMeshPro m_MessageText;
        [Tooltip("How To Play board; its text follows the language.")]
        [SerializeField] TextMeshPro m_HelpText;
        [SerializeField] Transform m_Net;
        [SerializeField] HapticImpulsePlayer[] m_Haptics = Array.Empty<HapticImpulsePlayer>();
        [SerializeField] AudioSource m_Audio;
        [SerializeField] QuickPlayVfx m_Vfx;
        [SerializeField] HoopMover m_HoopMover;
        [SerializeField, Range(10f, 180f)] float m_RoundLength = 60f;
        [Tooltip("Makes in a row for the x2 combo (ON FIRE).")]
        [SerializeField, Range(2, 10)] int m_FireStreak = 3;
        [Tooltip("Makes in a row for the x3 combo.")]
        [SerializeField, Range(3, 20)] int m_SuperStreak = 6;

        [Header("Challenge twists")]
        [Tooltip("The hoop slides side to side for this many seconds at the end of the challenge.")]
        [SerializeField, Range(0f, 60f)] float m_MovingHoopTime = 20f;
        [Tooltip("Every Nth ball the rack hands out is a gold MONEY BALL worth double.")]
        [SerializeField, Range(2, 20)] int m_MoneyBallEvery = 5;
        [Tooltip("Seconds added each time you make 3 in a row during the challenge.")]
        [SerializeField, Range(0f, 15f)] float m_BonusSeconds = 5f;
        [Tooltip("Score needed for grade S, A and B (otherwise C).")]
        [SerializeField] Vector3Int m_GradeThresholds = new Vector3Int(60, 40, 20);

        Phase m_Phase = Phase.FreePlay;
        float m_PhaseEnd;
        int m_Score, m_Made, m_Attempts, m_Streak, m_Best, m_BestStreak, m_ZoneUses;
        bool m_LastNewBest;
        int m_LastCountdownBeep;
        int m_BallsHandedOut;
        bool m_HoopMovingAnnounced;
        string m_LastGrade;
        readonly Dictionary<TMP_Text, TMP_FontAsset> m_OriginalFonts = new Dictionary<TMP_Text, TMP_FontAsset>();

        readonly Dictionary<Ball, int> m_ResolvedShot = new Dictionary<Ball, int>();
        readonly Dictionary<Ball, int> m_TouchedShot = new Dictionary<Ball, int>();
        readonly HashSet<Ball> m_MoneyBalls = new HashSet<Ball>();

        InputAction m_StartAction, m_AssistAction, m_LanguageAction, m_MenuAction;
        AudioClip m_Swish, m_Clank, m_Beep, m_Go, m_Buzzer, m_Chime;
        readonly Dictionary<Ball, float> m_ReleasedAt = new Dictionary<Ball, float>();
        readonly Dictionary<Ball, int> m_MissedShot = new Dictionary<Ball, int>();
        float m_RoundEndedAt = float.NegativeInfinity;
        readonly Dictionary<HoopScoreDetector, Action<Ball, int>> m_ScoreHandlers = new Dictionary<HoopScoreDetector, Action<Ball, int>>();

        // ---------- Public state and events (arena screens, crowd, lights) ----------

        /// <summary>What a basket was worth and why, for the arena presentation.</summary>
        public struct BasketInfo
        {
            public int points, total, multiplier;
            public bool swish, money, comboUp, buzzerBeater, dunk;
            public Vector3 hoop;
        }

        public event Action<BasketInfo> Basket;
        /// <summary>A released shot came down on the floor without scoring or touching the rim/board first.</summary>
        public event Action<Ball> ShotMissed;
        public event Action CountdownStarted;
        public event Action RoundStarted;
        /// <summary>The challenge buzzer; true when the score is a new best.</summary>
        public event Action<bool> RoundEnded;

        // ---------- Matches (1vs1 / 3vs3 / 5vs5): the match director keeps the score ----------

        /// <summary>In a match the director scores baskets; this keeps the ZONE skill, language, menu and boards.</summary>
        public bool MatchMode { get; set; }
        /// <summary>In a match: true when a basket was the player's own shot (only those charge ZONE).</summary>
        public Func<Ball, bool> MatchShotIsPlayers { get; set; }
        /// <summary>Replaces the score board text (the match board).</summary>
        public Func<string> BoardOverride { get; set; }

        /// <summary>Shows a message on the message board. Public for the match director.</summary>
        public void Announce(string text, Color color, float seconds) => ShowMessage(text, color, seconds);
        public void RefreshBoards() => Refresh();

        public int Score => m_Score;
        public int Best => m_Best;
        public int Made => m_Made;
        public int Attempts => m_Attempts;
        public int Streak => m_Streak;
        /// <summary>Longest run of baskets this round.</summary>
        public int BestStreak => m_BestStreak;
        /// <summary>ZONE activations this round.</summary>
        public int ZoneUses => m_ZoneUses;
        /// <summary>Whether the last finished challenge set a new best.</summary>
        public bool LastNewBest => m_LastNewBest;
        /// <summary>The challenge is over (results showing) until the next round or the first free throw.</summary>
        public bool RoundOver => m_Phase == Phase.Finished;
        /// <summary>A challenge finished (or was re-settled by a buzzer beater): the results panel shows it.</summary>
        public event Action ChallengeResults;
        public string LastGrade => m_LastGrade;
        public bool IsCountdown => m_Phase == Phase.Countdown;
        public bool IsPlaying => m_Phase == Phase.Playing;
        public bool IsFinished => m_Phase == Phase.Finished;
        public float CountdownLeft => m_Phase == Phase.Countdown ? Mathf.Max(0f, m_PhaseEnd - Time.time) : 0f;
        public float TimeLeft => m_Phase == Phase.Playing ? Mathf.Max(0f, m_PhaseEnd - Time.time) : 0f;
        /// <summary>Seconds taken off the challenge clock for a shot-clock violation.</summary>
        public const float ShotClockPenalty = 2f;
        readonly Dictionary<Ball, float> m_LastBounce = new Dictionary<Ball, float>();
        Coroutine m_MessageRoutine, m_NetRoutine;
        Vector3 m_NetScale = Vector3.one;

        void Awake()
        {
            try { m_Best = PlayerPrefs.GetInt(BestKey, 0); } catch { m_Best = 0; }

            m_StartAction = new InputAction("Start Quick Play Round", InputActionType.Button);
            m_StartAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");
            m_StartAction.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");
            m_StartAction.AddBinding("<Keyboard>/enter");
            m_StartAction.performed += OnStartPressed;

            // ZONE skill (EASY throw assist is always on).
            ThrowAssistSetting.GodModeArmed = false;
            m_AssistAction = new InputAction("Activate ZONE", InputActionType.Button);
            m_AssistAction.AddBinding("<XRController>{RightHand}/{Primary2DAxisClick}");
            m_AssistAction.AddBinding("<Keyboard>/tab");
            m_AssistAction.performed += OnAssistPressed;

            m_LanguageAction = new InputAction("Toggle Language", InputActionType.Button);
            m_LanguageAction.AddBinding("<XRController>{LeftHand}/{Primary2DAxisClick}");
            m_LanguageAction.AddBinding("<Keyboard>/l");
            m_LanguageAction.performed += OnLanguagePressed;

            // Short press of the left menu button (a 1 s hold is height calibration) or Esc: back to the main menu.
            m_MenuAction = new InputAction("Back To Menu", InputActionType.Button);
            m_MenuAction.AddBinding("<XRController>{LeftHand}/{MenuButton}", interactions: "Tap(duration=0.5)");
            m_MenuAction.AddBinding("<Keyboard>/escape");
            m_MenuAction.performed += _ => { if (!UI.NameEntryKeyboard.IsOpen) BackToMenu(); };

            m_Swish = m_SwishClip != null ? m_SwishClip : MakeClip("Swish", 0.4f, Swish);
            m_Chime = MakeClip("Chime", 0.5f, Chime);
            m_Clank = m_RimClip != null ? m_RimClip : MakeClip("Clank", 0.35f, Clank);
            m_Beep = m_BeepClip != null ? m_BeepClip : MakeClip("Beep", 0.12f, t => Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.4f * Fade(t, 0.12f));
            m_Go = m_GoClip != null ? m_GoClip : MakeClip("Go", 0.35f, t => Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.4f * Fade(t, 0.35f));
            m_Buzzer = m_BuzzerClip != null ? m_BuzzerClip : MakeClip("Buzzer", 0.9f, Buzzer);
            if (m_MoneyClip == null) m_MoneyClip = m_Chime;
            if (m_FireClip == null) m_FireClip = m_Chime;
            if (m_BoardClip == null) m_BoardClip = m_Clank;

            if (m_Net != null)
                m_NetScale = m_Net.localScale;
        }

        void OnEnable()
        {
            m_StartAction.Enable();
            m_AssistAction.Enable();
            m_LanguageAction.Enable();
            m_MenuAction.Enable();
            foreach (var detector in AllDetectors())
            {
                var d = detector;
                Action<Ball, int> handler = (ball, points) => OnScored(ball, points, d);
                m_ScoreHandlers[d] = handler;
                d.Scored += handler;
            }
        }

        void OnDisable()
        {
            m_StartAction.Disable();
            m_AssistAction.Disable();
            m_LanguageAction.Disable();
            m_MenuAction.Disable();
            foreach (var pair in m_ScoreHandlers)
            {
                if (pair.Key != null)
                    pair.Key.Scored -= pair.Value;
            }
            m_ScoreHandlers.Clear();
        }

        IEnumerable<HoopScoreDetector> AllDetectors()
        {
            if (m_Detector != null)
                yield return m_Detector;
            foreach (var detector in m_OtherDetectors)
            {
                if (detector != null && detector != m_Detector)
                    yield return detector;
            }
        }

        /// <summary>Back to the main menu scene (if it is in Build Settings).</summary>
        public void BackToMenu()
        {
            if (Application.CanStreamedLevelBeLoaded(GameLaunch.MenuScene))
                GameLaunch.Load(GameLaunch.MenuScene);
        }

        void OnAssistPressed(InputAction.CallbackContext _) => ActivateZone();

        static readonly Color ZoneGold = new Color(1f, 0.82f, 0.2f);

        // ---------- ZONE skill ----------

        readonly ZoneSkill m_Skill = new ZoneSkill();

        public ZoneSkill Skill => m_Skill;
        /// <summary>The skill just became READY.</summary>
        public event Action ZoneReady;
        /// <summary>The player turned ZONE on (the ball is on fire).</summary>
        public event Action ZoneActivated;
        /// <summary>The ZONE basket went in; the ball is back to normal and the cooldown restarts.</summary>
        public event Action ZoneUsed;

        /// <summary>Right stick click / Tab: turns ZONE on when it is READY. Public for tests and UI.</summary>
        /// <summary>Which anime sticker a basket gets: ドーン! for a dunk, SWISH! for a swish, BOOM! for a three or ON FIRE, スパッ! otherwise.</summary>
        public static QuickPlayVfx.Sticker StickerFor(bool dunk, bool swish, int points, bool onFire) =>
            dunk ? QuickPlayVfx.Sticker.Doon
            : swish ? QuickPlayVfx.Sticker.Swish
            : points >= 3 || onFire ? QuickPlayVfx.Sticker.Boom
            : QuickPlayVfx.Sticker.Spa;

        public bool ActivateZone()
        {
            // Practice has no end: pressing again turns ZONE off and the cooldown starts.
            if (m_Skill.IsActive && !MatchMode && m_Phase == Phase.FreePlay)
            {
                EndZone();
                return false;
            }
            // ZONE lasts one play of its music (or until the game ends, if that comes first).
            if (!m_Skill.Activate(ZoneDuration))
            {
                // Not ready yet: a short beep and how much is left.
                if (!m_Skill.IsActive)
                {
                    Play(m_Beep, 0.4f);
                    ShowMessage(Loc.Format("msg.zoneCharging", Mathf.RoundToInt(m_Skill.Charge * 100f)), new Color(0.6f, 0.7f, 0.8f), 1f);
                }
                return false;
            }
            ThrowAssistSetting.GodModeArmed = true;
            m_ZoneUses++;
            // The activation sound plays with the shockwave (ZoneShockwave); then the ZONE music takes over.
            if (m_Music != null && m_ZoneMusic != null)
                m_Music.SetOverride(m_ZoneMusic, 0.6f);
            Pulse(1f, 0.3f);
            if (m_Vfx != null)
                m_Vfx.FlashSpeedLines(1.2f);
            ShowMessage(Loc.Get("msg.zoneActivated"), ZoneGold, 1.8f);
            Refresh();
            ZoneActivated?.Invoke();
            return true;
        }

        /// <summary>Seconds a ZONE lasts: the length of the ZONE music (untimed when there is none).</summary>
        public float ZoneDuration => m_ZoneMusic != null ? m_ZoneMusic.length : 0f;

        /// <summary>
        /// ZONE ends when its music ends, or earlier when the game ends (the challenge buzzer, the end of a match, or pressed again in Practice):
        /// the ball goes back to normal, the game music comes back and the cooldown starts. Public for the match director.
        /// </summary>
        public void EndZone()
        {
            if (!m_Skill.IsActive)
                return;
            m_Skill.Consume();
            ThrowAssistSetting.GodModeArmed = false;
            if (m_Music != null)
                m_Music.ClearOverride();
            Refresh();
            ZoneUsed?.Invoke();
        }

        void OnZoneReady()
        {
            Play(m_Chime, 1f);
            Pulse(0.6f, 0.2f);
            ShowMessage(Loc.Get("msg.zoneReady"), ZoneGold, 1.8f);
            ZoneReady?.Invoke();
        }

        /// <summary>A basket: the ZONE one uses the skill up, any other one charges it.</summary>
        void ChargeOrConsumeSkill(Ball ball)
        {
            // While ZONE is on (until the game ends) baskets don't charge it.
            if (m_Skill.IsActive)
                return;
            if (m_Skill.OnBasket())
            {
                OnZoneReady();
            }
        }

        void OnLanguagePressed(InputAction.CallbackContext _) { if (!UI.NameEntryKeyboard.IsOpen) ToggleLanguage(); }

        /// <summary>English ↔ Japanese, saved on this machine. Public for tests and UI.</summary>
        public void ToggleLanguage()
        {
            Loc.Toggle();
            ApplyLanguage();
            Play(m_Beep, 0.6f);
            ShowMessage(Loc.Get("msg.language"), new Color(0.5f, 0.85f, 1f), 1.4f);
        }

        /// <summary>Puts the right font on every text and rewrites the boards in the current language.</summary>
        void ApplyLanguage()
        {
            var japanese = Loc.IsJapanese ? JapaneseFont.Get() : null;
            SetFont(m_ScoreText, japanese);
            SetFont(m_MessageText, japanese);
            SetFont(m_HelpText, japanese);
            foreach (var extra in m_ExtraScoreTexts)
                SetFont(extra, japanese);
            if (m_Vfx != null)
            {
                foreach (var text in m_Vfx.Texts)
                    SetFont(text, japanese);
            }
            if (m_HelpText != null)
                m_HelpText.text = Loc.Get("help");
            Refresh();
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

        void Start()
        {
            if (m_Pool != null)
            {
                m_Pool.Initialize();
                foreach (var ball in m_Pool.All)
                {
                    ball.Released += OnReleased;
                    ball.Grabbed += OnGrabbed;
                    ball.Impacted += OnImpacted;
                }
                m_Pool.BallReturned += OnBallReturned;
                m_Pool.BallTaken += OnBallTaken;
            }

            ApplyLanguage();
            ShowMessage(Loc.Get("msg.grab"), new Color(1f, 0.85f, 0.3f), 3f);
            Refresh();
            if (GameLaunch.ConsumeStartChallenge())
                StartRound();
        }

        void OnDestroy()
        {
            // Leaving the game (back to the title) ends ZONE: the next game starts with a normal ball.
            ThrowAssistSetting.GodModeArmed = false;
            m_StartAction?.Dispose();
            m_AssistAction?.Dispose();
            m_LanguageAction?.Dispose();
            m_MenuAction?.Dispose();
            if (m_Pool == null)
                return;
            foreach (var ball in m_Pool.All)
            {
                if (ball == null)
                    continue;
                ball.Released -= OnReleased;
                ball.Grabbed -= OnGrabbed;
                ball.Impacted -= OnImpacted;
            }
            m_Pool.BallReturned -= OnBallReturned;
            m_Pool.BallTaken -= OnBallTaken;
        }

        /// <summary>The rack hands out a ball: every Nth one is a gold MONEY BALL worth double.</summary>
        void OnBallTaken(Ball ball)
        {
            m_BallsHandedOut++;
            SetMoney(ball, m_BallsHandedOut % m_MoneyBallEvery == 0);
        }

        void SetMoney(Ball ball, bool money)
        {
            if (money)
                m_MoneyBalls.Add(ball);
            else
                m_MoneyBalls.Remove(ball);
            if (m_Vfx != null)
                m_Vfx.SetMoneyBall(ball, money);
        }

        public int Multiplier => m_Streak >= m_SuperStreak ? 3 : m_Streak >= m_FireStreak ? 2 : 1;

        void OnStartPressed(InputAction.CallbackContext _) { if (!UI.NameEntryKeyboard.IsOpen) StartRound(); }

        /// <summary>Starts a timed round after a 3 second countdown. Public for tests and UI.</summary>
        public void StartRound()
        {
            if (MatchMode || m_Phase == Phase.Countdown || m_Phase == Phase.Playing)
                return;
            m_Score = m_Made = m_Attempts = m_Streak = m_BestStreak = m_ZoneUses = 0;
            // Every challenge starts with the same part-charged ZONE.
            EndZone();
            m_Skill.Restart();
            ThrowAssistSetting.GodModeArmed = false;
            m_Phase = Phase.Countdown;
            m_PhaseEnd = Time.time + 3f;
            m_LastCountdownBeep = 4;
            m_HoopMovingAnnounced = false;
            if (m_Music != null)
                m_Music.Duck(4f);
            m_LastGrade = null;
            if (m_HoopMover != null)
                m_HoopMover.ResetHome();
            if (m_Rack != null)
                m_Rack.ResetRack();
            UpdateFire();
            Refresh();
            CountdownStarted?.Invoke();
        }

        /// <summary>
        /// The 24 s shot clock ran out while a ball was held: the streak ends and, in the challenge, 2 seconds come
        /// off the game clock. Public for the arena shot clocks and tests.
        /// </summary>
        public void ShotClockViolation()
        {
            if (!CountsNow)
                return;
            var penalty = m_Phase == Phase.Playing;
            if (penalty)
                m_PhaseEnd -= ShotClockPenalty;
            m_Streak = 0;
            UpdateFire();
            Pulse(1f, 0.35f);
            var text = Loc.Get("msg.shotClock");
            if (penalty)
                text += "\n<size=70%>" + Loc.Format("msg.shotClockPenalty", ShotClockPenalty.ToString("0")) + "</size>";
            ShowMessage(text, new Color(1f, 0.3f, 0.25f), 1.8f);
            Refresh();
        }

        void UpdateFire()
        {
            if (m_Vfx != null)
                m_Vfx.SetOnFire(CountsNow && m_Streak >= m_FireStreak);
        }

        public static string GradeFor(int score, Vector3Int thresholds) =>
            score >= thresholds.x ? "S" : score >= thresholds.y ? "A" : score >= thresholds.z ? "B" : "C";

        int m_LastSkillPercent = -1;

        void Update()
        {
            // ZONE charges over time (not during the countdown or after the buzzer).
            if (m_Phase != Phase.Countdown && m_Phase != Phase.Finished && m_Skill.Tick(Time.deltaTime))
                OnZoneReady();
            if (m_Skill.TickActive(Time.deltaTime))
                EndZone(); // the ZONE music has finished
            var percent = m_Skill.IsActive ? 1000 + Mathf.CeilToInt(m_Skill.ActiveRemaining) : Mathf.FloorToInt(m_Skill.Charge * 100f);
            if (percent != m_LastSkillPercent)
            {
                m_LastSkillPercent = percent;
                Refresh();
            }

            switch (m_Phase)
            {
                case Phase.Countdown:
                {
                    var remaining = m_PhaseEnd - Time.time;
                    var whole = Mathf.CeilToInt(remaining);
                    if (whole < m_LastCountdownBeep && whole > 0)
                    {
                        m_LastCountdownBeep = whole;
                        Play(m_Beep, 0.8f);
                        ShowMessage(whole.ToString(), Color.white, 0.9f);
                    }
                    if (remaining <= 0f)
                    {
                        m_Phase = Phase.Playing;
                        m_PhaseEnd = Time.time + m_RoundLength;
                        Play(m_Go, 0.9f);
                        Pulse(0.7f, 0.15f);
                        ShowMessage(Loc.Get("msg.go"), new Color(0.4f, 1f, 0.5f), 1f);
                        RoundStarted?.Invoke();
                    }
                    Refresh();
                    break;
                }
                case Phase.Playing:
                {
                    var left = m_PhaseEnd - Time.time;
                    if (m_HoopMover != null && m_MovingHoopTime > 0f && left <= m_MovingHoopTime && left > 0f && !m_HoopMovingAnnounced)
                    {
                        m_HoopMovingAnnounced = true;
                        m_HoopMover.StartMoving();
                        Play(m_Chime, 0.8f);
                        ShowMessage(Loc.Get("msg.hoopMoving"), new Color(1f, 0.5f, 0.9f), 2f);
                    }
                    // Once moving it keeps moving to the end, even if a time bonus pushes the clock back up.
                    if (Time.time >= m_PhaseEnd)
                        EndRound();
                    Refresh();
                    break;
                }
            }
        }

        void EndRound()
        {
            m_Phase = Phase.Finished;
            m_RoundEndedAt = Time.time;
            if (m_HoopMover != null)
                m_HoopMover.StopMoving();
            if (m_Music != null)
                m_Music.Duck(3f);
            Play(m_Buzzer, 1f);
            Pulse(1f, 0.5f);
            EndZone(); // ZONE lasts until the buzzer
            m_Streak = 0;
            UpdateFire();
            var newBest = SettleScore();
            AnnounceResult(newBest, null);
            RoundEnded?.Invoke(newBest);
        }

        /// <summary>Saves a new best and sets the grade. True when it is a new best.</summary>
        bool SettleScore()
        {
            var newBest = m_Score > m_Best;
            if (newBest)
            {
                m_Best = m_Score;
                try { PlayerPrefs.SetInt(BestKey, m_Best); PlayerPrefs.Save(); } catch { /* best score is a convenience */ }
            }
            m_LastGrade = GradeFor(m_Score, m_GradeThresholds);
            return newBest;
        }

        void AnnounceResult(bool newBest, string prefix)
        {
            m_LastNewBest = newBest;
            ChallengeResults?.Invoke();
            var head = Loc.Get(newBest ? "msg.newBest" : "msg.timeUp");
            var grade = Loc.Format("msg.grade", m_LastGrade);
            var message = $"{head} {m_Score}\n{grade}";
            if (prefix != null)
                message = prefix + "\n" + message;
            ShowMessage(message, GradeColor(m_LastGrade), 5f);
            if (m_Vfx != null && (m_LastGrade == "S" || newBest))
                m_Vfx.PlayBasket(3, true, grade, GradeColor(m_LastGrade));
        }

        static Color GradeColor(string grade)
        {
            switch (grade)
            {
                case "S": return new Color(1f, 0.82f, 0.2f);
                case "A": return new Color(0.4f, 1f, 0.5f);
                case "B": return new Color(0.5f, 0.85f, 1f);
                default: return new Color(0.85f, 0.85f, 0.9f);
            }
        }

        bool CountsNow => m_Phase == Phase.FreePlay || m_Phase == Phase.Playing;

        void OnReleased(Ball ball, ReleaseResult _)
        {
            m_ReleasedAt[ball] = Time.time;
            // Shots still in the air at the buzzer get a few seconds to drop before a new throw clears the board.
            if (m_Phase == Phase.Finished && Time.time - m_RoundEndedAt <= BuzzerBeater.Grace)
                return;
            if (m_Phase == Phase.Finished)
            {
                // First throw after a round: back to free play with a clean board (the best score stays).
                m_Phase = Phase.FreePlay;
                m_Score = m_Made = m_Attempts = m_Streak = m_BestStreak = m_ZoneUses = 0;
                if (m_HoopMover != null)
                    m_HoopMover.StopMoving();
                UpdateFire();
            }
            if (CountsNow)
                m_Attempts++;
            Refresh();
        }

        void OnGrabbed(Ball ball)
        {
            ResolveMiss(ball);
            PlayAt(m_GrabClip, ball.Body.position, 0.6f);
        }

        void OnBallReturned(Ball ball)
        {
            ResolveMiss(ball);
            if (m_MoneyBalls.Contains(ball))
                SetMoney(ball, false);
        }

        /// <summary>A released shot that ends (picked up again or recycled) without scoring breaks the streak.</summary>
        void ResolveMiss(Ball ball)
        {
            if (ball.ShotId == 0)
                return;
            if (m_ResolvedShot.TryGetValue(ball, out var resolved) && resolved == ball.ShotId)
                return;
            m_ResolvedShot[ball] = ball.ShotId;
            if (m_Streak > 0)
            {
                var wasOnFire = m_Streak >= m_FireStreak;
                m_Streak = 0;
                UpdateFire();
                if (wasOnFire && CountsNow)
                    ShowMessage(Loc.Get("msg.comboLost"), new Color(0.8f, 0.8f, 0.85f), 0.9f);
                Refresh();
            }
        }

        void OnImpacted(Ball ball, Collision collision, float speed)
        {
            var other = collision.collider != null ? collision.collider.name : string.Empty;
            var isRim = other.StartsWith("Rim");
            var isBoard = other.StartsWith("Backboard") || other.StartsWith("Board");
            var position = ball.Body.position;
            if (!isRim && !isBoard)
            {
                CheckClearMiss(ball, position);
                // Floor (and anything else) bounce: volume by speed, at most every 0.08 s per ball.
                if (speed < 0.5f || (m_BounceClip == null && m_BounceClips.Length == 0))
                    return;
                if (m_LastBounce.TryGetValue(ball, out var last) && Time.time - last < 0.08f)
                    return;
                m_LastBounce[ball] = Time.time;
                BounceSound.Play(m_BounceClips, m_BounceClip, position, Mathf.Clamp01(speed / 6f));
                return;
            }
            m_TouchedShot[ball] = ball.ShotId;
            if (isRim && speed > 0.6f)
                PlayAt(m_Clank, position, Mathf.Clamp01(speed / 6f));
            else if (isBoard && speed > 0.6f)
                PlayBoard(ball, position, speed);
        }

        /// <summary>
        /// A real shot (thrown, not dropped) that first comes down low on the floor without scoring is a clear miss:
        /// the crowd groans. Reported once per shot.
        /// </summary>
        void CheckClearMiss(Ball ball, Vector3 position)
        {
            if (!CountsNow || ball.ShotId == 0 || position.y > 0.5f)
                return;
            if (m_MissedShot.TryGetValue(ball, out var missed) && missed == ball.ShotId)
                return;
            if (m_ResolvedShot.TryGetValue(ball, out var resolved) && resolved == ball.ShotId)
                return;
            if (!m_ReleasedAt.TryGetValue(ball, out var releasedAt) || Time.time - releasedAt < 0.3f)
                return;
            if (ball.LastRelease.linearVelocity.magnitude < 2.5f)
                return;
            m_MissedShot[ball] = ball.ShotId;
            ShotMissed?.Invoke(ball);
        }

        void OnScored(Ball ball, int points, HoopScoreDetector detector)
        {
            if (MatchMode)
            {
                var players = MatchShotIsPlayers == null || MatchShotIsPlayers(ball);
                var matchHoop = detector != null && detector.Rim != null ? detector.Rim.position : transform.position;
                PlaySwish(matchHoop, players && m_Skill.IsActive);
                if (players)
                    ChargeOrConsumeSkill(ball);
                if (detector == m_Detector)
                    BounceNet();
                return;
            }
            var hoop = detector != null && detector.Rim != null ? detector.Rim.position : transform.position;
            var wasMultiplier = Multiplier;
            var buzzerBeater = false;
            if (m_Phase == Phase.Finished)
            {
                // Released before the buzzer and in within the grace time: it counts.
                if (!m_ReleasedAt.TryGetValue(ball, out var releasedAt) || !BuzzerBeater.Counts(releasedAt, m_RoundEndedAt, Time.time))
                    return;
                if (m_ResolvedShot.TryGetValue(ball, out var done) && done == ball.ShotId)
                    return;
                buzzerBeater = true;
            }
            else if (!CountsNow)
                return;
            m_ResolvedShot[ball] = ball.ShotId;
            var swish = !(m_TouchedShot.TryGetValue(ball, out var touched) && touched == ball.ShotId);
            var dunk = m_Dunk != null && m_Dunk.IsDunk(ball);
            if (dunk)
            {
                swish = false;
                m_Dunk.PlayImpact(detector, Camera.main != null ? Camera.main.transform.position : hoop);
            }

            ChargeOrConsumeSkill(ball);
            m_Streak++;
            m_BestStreak = Mathf.Max(m_BestStreak, m_Streak);
            m_Made++;
            var multiplier = Multiplier;
            var onFire = multiplier > 1;
            var money = m_MoneyBalls.Contains(ball);
            var total = points * multiplier * (money ? 2 : 1);
            m_Score += total;
            if (money)
                SetMoney(ball, false); // a money ball pays out once

            var bonus = m_Phase == Phase.Playing && m_BonusSeconds > 0f && m_Streak % 3 == 0;
            if (bonus)
                m_PhaseEnd += m_BonusSeconds;
            UpdateFire();

            if (m_Phase == Phase.FreePlay && m_Score > m_Best)
            {
                // Free play also keeps a best, so the board always has something to chase.
                m_Best = m_Score;
                try { PlayerPrefs.SetInt(BestKey, m_Best); } catch { }
            }

            PlaySwish(hoop, m_Skill.IsActive);
            PlayAt(m_CheerClip, hoop, points == 3 || onFire ? 1f : 0.5f);
            if (money)
                PlayAt(m_MoneyClip, hoop, 1f);
            else if (bonus)
                PlayAt(m_Chime, hoop, 0.9f);
            if (multiplier > wasMultiplier && multiplier > 1)
                Play(m_FireClip, 0.9f);
            var bigPlay = points == 3 || swish || money || onFire || buzzerBeater || dunk;
            Pulse(bigPlay ? 1f : 0.75f, buzzerBeater ? 0.5f : bigPlay ? 0.25f : 0.15f);
            if (detector == m_Detector)
                BounceNet();

            var info = new BasketInfo
            {
                points = points, total = total, multiplier = multiplier, swish = swish, money = money,
                comboUp = multiplier > wasMultiplier && multiplier > 1, buzzerBeater = buzzerBeater, dunk = dunk, hoop = hoop,
            };

            if (buzzerBeater)
            {
                // The buzzer already sounded: re-settle the result with these points in it.
                var newBest = SettleScore();
                AnnounceResult(newBest, $"<color=#FF5A4A>{Loc.Get("msg.buzzerBeater")}</color> +{total}");
                if (m_Vfx != null)
                {
                    m_Vfx.PlayBasket(points, true, $"+{total}", new Color(1f, 0.35f, 0.25f), hoop);
                    m_Vfx.PlayAnime(hoop, QuickPlayVfx.Sticker.Boom, true);
                    m_Vfx.FlashSpeedLines(0.8f);
                }
                Refresh();
                Basket?.Invoke(info);
                return;
            }

            var label = $"+{total}";
            if (dunk) label = $"<size=150%>{Loc.Get("msg.dunk")}</size>  +{total}";
            if (points == 3) label += "  " + Loc.Get("msg.three");
            if (swish) label += "  " + Loc.Get("msg.swish");
            if (money) label += "\n<color=#FFD54A>" + Loc.Get("msg.moneyBall") + "</color>";
            if (onFire) label += "\n" + Loc.Format("msg.onFire", multiplier);
            if (bonus) label += "\n<color=#7FD8FF>" + Loc.Format("msg.bonus", m_BonusSeconds.ToString("0")) + "</color>";
            var color = onFire ? new Color(1f, 0.45f, 0.2f) : new Color(0.4f, 1f, 0.5f);
            ShowMessage(label, color, 1.6f);

            if (m_Vfx != null)
            {
                var big = points == 3 || swish || money || dunk;
                var popupColor = money ? new Color(1f, 0.82f, 0.2f) : points == 3 ? new Color(1f, 0.75f, 0.25f) : color;
                m_Vfx.PlayBasket(points, big, $"+{total}", popupColor, hoop);
                m_Vfx.PlayAnime(hoop, StickerFor(dunk, swish, points, onFire), big);
                if (dunk)
                    m_Vfx.FlashSpeedLines(0.7f);
            }
            Refresh();
            Basket?.Invoke(info);
        }

        void Refresh()
        {
            if (m_ScoreText == null)
                return;

            string header;
            switch (m_Phase)
            {
                case Phase.Countdown:
                    header = $"<color=#FFD54A>{Loc.Get("board.getReady")}</color>";
                    break;
                case Phase.Playing:
                    var left = Mathf.Max(0f, m_PhaseEnd - Time.time);
                    var color = left <= 10f ? "#FF5A4A" : "#FFD54A";
                    header = $"<color={color}>{Loc.Format("board.time", left.ToString("0.0"))}</color>";
                    break;
                case Phase.Finished:
                    header = $"<color=#FFD54A>{Loc.Format("board.timeUpGrade", m_LastGrade)}</color>  <size=60%>{Loc.Get("board.again")}</size>";
                    break;
                default:
                    header = $"<color=#7FD8FF>{Loc.Get("board.freePlay")}</color>  <size=60%>{Loc.Get("board.challengeHint")}</size>";
                    break;
            }

            var multiplier = Multiplier;
            var streak = Loc.Get("board.streak");
            var combo = multiplier > 1 ? $"<color=#FF7A3A>x{multiplier} {streak} {m_Streak}</color>" : $"x1 {streak} {m_Streak}";
            var assist = ZoneText();
            var assistColor = m_Skill.IsActive ? "#FF7A3A" : m_Skill.IsReady ? "#FFD54A" : "#7FD8FF";
            var text = BoardOverride != null ? BoardOverride() :
                $"{header}\n" +
                $"<size=150%>{Loc.Get("board.score")} {m_Score}</size>   <size=80%>{Loc.Get("board.best")} {m_Best}</size>\n" +
                $"<size=70%>{Loc.Get("board.made")} {m_Made}/{m_Attempts}   {combo}   <color={assistColor}>{assist}</color></size>";
            m_ScoreText.text = text;
            foreach (var extra in m_ExtraScoreTexts)
            {
                if (extra != null)
                    extra.text = text;
            }
        }

        /// <summary>The ZONE skill state for the boards: charge %, READY or ON.</summary>
        public string ZoneText()
        {
            if (m_Skill.IsActive)
                return m_Skill.ActiveDuration > 0f
                    ? $"<b>{Loc.Format("board.zoneTime", Mathf.CeilToInt(m_Skill.ActiveRemaining))}</b>"
                    : $"<b>{Loc.Get("board.zoneActive")}</b>";
            if (m_Skill.IsReady)
                return $"<b>{Loc.Get("board.zoneReady")}</b>";
            return Loc.Format("board.zoneCharge", Mathf.FloorToInt(m_Skill.Charge * 100f));
        }

        void ShowMessage(string text, Color color, float seconds)
        {
            if (m_MessageText == null)
                return;
            if (m_MessageRoutine != null)
                StopCoroutine(m_MessageRoutine);
            m_MessageRoutine = StartCoroutine(MessageRoutine(text, color, seconds));
        }

        IEnumerator MessageRoutine(string text, Color color, float seconds)
        {
            var t = m_MessageText.transform;
            var baseScale = Vector3.one;
            m_MessageText.text = text;
            m_MessageText.color = color;
            m_MessageText.enabled = true;
            var start = Time.time;
            while (Time.time - start < seconds)
            {
                var k = (Time.time - start) / 0.25f;
                t.localScale = baseScale * (k < 1f ? Mathf.Lerp(0.4f, 1.15f, k) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01(k - 1f)));
                yield return null;
            }
            t.localScale = baseScale;
            m_MessageText.enabled = false;
            m_MessageRoutine = null;
        }

        void BounceNet()
        {
            if (m_Net == null)
                return;
            if (m_NetRoutine != null)
                StopCoroutine(m_NetRoutine);
            m_NetRoutine = StartCoroutine(NetRoutine());
        }

        IEnumerator NetRoutine()
        {
            const float duration = 0.45f;
            var start = Time.time;
            while (Time.time - start < duration)
            {
                var k = (Time.time - start) / duration;
                var squash = 1f + Mathf.Sin(k * Mathf.PI * 3f) * 0.18f * (1f - k);
                m_Net.localScale = new Vector3(m_NetScale.x / Mathf.Sqrt(squash), m_NetScale.y * squash, m_NetScale.z / Mathf.Sqrt(squash));
                yield return null;
            }
            m_Net.localScale = m_NetScale;
            m_NetRoutine = null;
        }

        void Pulse(float amplitude, float duration)
        {
            foreach (var haptics in m_Haptics)
            {
                if (haptics != null)
                    haptics.SendHapticImpulse(amplitude, duration);
            }
        }

        void Play(AudioClip clip, float volume)
        {
            if (m_Audio != null && clip != null)
                m_Audio.PlayOneShot(clip, volume);
        }

        /// <summary>A sound at a place on the court (the main hoop's source when it is near it).</summary>
        AudioSource m_ZoneSwishSource, m_SwishSource, m_BoardSource;
        readonly Dictionary<Ball, float> m_LastBoardHit = new Dictionary<Ball, float>();

        /// <summary>Backboard hit (both hoops): louder for harder hits, ±5% pitch, at most every 0.12 s per ball.</summary>
        void PlayBoard(Ball ball, Vector3 position, float speed)
        {
            if (m_BoardClip == null)
                return;
            if (m_LastBoardHit.TryGetValue(ball, out var last) && Time.time - last < 0.12f)
                return;
            m_LastBoardHit[ball] = Time.time;
            if (m_BoardSource == null)
            {
                m_BoardSource = new GameObject("Backboard Audio").AddComponent<AudioSource>();
                m_BoardSource.transform.SetParent(transform, false);
                m_BoardSource.playOnAwake = false;
                m_BoardSource.spatialBlend = 0.6f;
                m_BoardSource.minDistance = 4f;
            }
            m_BoardSource.transform.position = position;
            m_BoardSource.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
            m_BoardSource.PlayOneShot(m_BoardClip, Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(0.6f, 8f, speed)));
        }
        float m_ZoneSwishOnset = -1f;

        /// <summary>The normal swish, or Ace's ZONE swish while ZONE is on (leading silence skipped, restarts on the next basket).</summary>
        void PlaySwish(Vector3 hoop, bool zone)
        {
            if (!zone || m_ZoneSwishClip == null)
            {
                // A slightly different pitch each time (±5%) so repeated baskets don't sound identical.
                if (m_SwishSource == null)
                {
                    m_SwishSource = new GameObject("Swish Audio").AddComponent<AudioSource>();
                    m_SwishSource.transform.SetParent(transform, false);
                    m_SwishSource.playOnAwake = false;
                    m_SwishSource.spatialBlend = 0.6f;
                    m_SwishSource.minDistance = 4f;
                }
                m_SwishSource.transform.position = hoop;
                m_SwishSource.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
                m_SwishSource.PlayOneShot(m_Swish, 1f);
                return;
            }
            if (m_ZoneSwishSource == null)
            {
                m_ZoneSwishSource = gameObject.AddComponent<AudioSource>();
                m_ZoneSwishSource.playOnAwake = false;
                m_ZoneSwishSource.spatialBlend = 0f;
                m_ZoneSwishSource.priority = 16;
                m_ZoneSwishOnset = AudioOnset(m_ZoneSwishClip);
            }
            // A quick next basket cuts the previous tail and starts its own hit.
            m_ZoneSwishSource.Stop();
            m_ZoneSwishSource.clip = m_ZoneSwishClip;
            m_ZoneSwishSource.volume = 1f;
            m_ZoneSwishSource.time = Mathf.Clamp(m_ZoneSwishOnset, 0f, m_ZoneSwishClip.length - 0.05f);
            m_ZoneSwishSource.Play();
        }

        /// <summary>Seconds of near-silence at the start of a clip (0 if the samples cannot be read).</summary>
        public static float AudioOnset(AudioClip clip, float threshold = 0.04f)
        {
            if (clip == null || clip.samples == 0)
                return 0f;
            try
            {
                var count = Mathf.Min(clip.samples, clip.frequency * 2) * clip.channels;
                var data = new float[count];
                if (!clip.GetData(data, 0))
                    return 0f;
                for (var i = 0; i < data.Length; i++)
                {
                    if (Mathf.Abs(data[i]) >= threshold)
                        return Mathf.Max(0f, (i / clip.channels) / (float)clip.frequency - 0.01f);
                }
            }
            catch { /* streamed clips cannot be read: play from the start */ }
            return 0f;
        }

        void PlayAt(AudioClip clip, Vector3 position, float volume)
        {
            if (clip == null || volume <= 0f)
                return;
            if (m_Audio != null && (m_Audio.transform.position - position).sqrMagnitude < 4f)
                m_Audio.PlayOneShot(clip, volume);
            else
                AudioSource.PlayClipAtPoint(clip, position, volume);
        }

        // ---------- Generated sounds (no audio assets needed) ----------

        const int SampleRate = 44100;
        static readonly System.Random s_Noise = new System.Random(1234);

        static AudioClip MakeClip(string name, float seconds, Func<float, float> sample)
        {
            var count = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[count];
            for (var i = 0; i < count; i++)
                data[i] = Mathf.Clamp(sample(i / (float)SampleRate), -1f, 1f);
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Fade(float t, float length) => Mathf.Clamp01((length - t) / (length * 0.3f)) * Mathf.Clamp01(t / 0.005f);

        static float s_SwishState;
        static float Swish(float t)
        {
            var noise = (float)(s_Noise.NextDouble() * 2.0 - 1.0);
            s_SwishState = Mathf.Lerp(s_SwishState, noise, 0.25f);
            var shape = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.4f));
            return (noise - s_SwishState) * shape * shape * 0.9f;
        }

        static float Clank(float t)
        {
            var decay = Mathf.Exp(-t * 14f);
            return (Mathf.Sin(2f * Mathf.PI * 523f * t) * 0.5f +
                    Mathf.Sin(2f * Mathf.PI * 1217f * t) * 0.3f +
                    Mathf.Sin(2f * Mathf.PI * 2153f * t) * 0.2f) * decay * 0.8f;
        }

        static float Chime(float t)
        {
            // Two bright notes (E6 then B6), bell-like decay.
            var first = Mathf.Sin(2f * Mathf.PI * 1318.5f * t) * Mathf.Exp(-t * 9f);
            var second = t > 0.09f ? Mathf.Sin(2f * Mathf.PI * 1975.5f * (t - 0.09f)) * Mathf.Exp(-(t - 0.09f) * 8f) : 0f;
            return (first * 0.35f + second * 0.35f) * Fade(t, 0.5f);
        }

        static float Buzzer(float t)
        {
            var square = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 190f * t)) * 0.6f + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 95f * t)) * 0.4f;
            return square * 0.25f * Fade(t, 0.9f);
        }
    }
}
