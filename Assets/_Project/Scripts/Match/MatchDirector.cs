using System.Collections.Generic;
using BasketArcade.Basketball;
using BasketArcade.Game;
using BasketArcade.Hoop;
using BasketArcade.UI;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Match
{
    /// <summary>
    /// Runs a 1vs1 / 3vs3 / 5vs5 match against AI bots on the arena court, like a real game: a tip-off, possessions both
    /// ways (HOME attacks the main hoop), one 2:00 quarter (a setting), the 24 / 14 s shot clock, inbounds after
    /// baskets and out of bounds, shooting fouls with free throws, the final buzzer (shots in the air still count) and a
    /// FINAL board with the result and the MVP. One ball; the rack is put away. Does nothing in Practice / Challenge.
    /// </summary>
    public sealed class MatchDirector : MonoBehaviour
    {
        enum Phase { Off, TipOff, Live, Inbound, FreeThrows, Final }

        [SerializeField] QuickPlayGame m_Game;
        [SerializeField] ArenaPresentation m_Presentation;
        [SerializeField] BasketballPool m_Pool;
        [SerializeField] BasketballRack m_Rack;
        [SerializeField] RackResetInput m_RackReset;
        [SerializeField] BallRecall m_Recall;
        [Tooltip("The hoop HOME attacks (the main hoop, +Z).")]
        [SerializeField] HoopScoreDetector m_HomeHoop;
        [Tooltip("The hoop AWAY attacks.")]
        [SerializeField] HoopScoreDetector m_AwayHoop;
        [SerializeField] XROrigin m_Origin;
        [SerializeField] Material m_BotMaterial;
        [Tooltip("Half the court size: x = half width, y = half length (metres).")]
        [SerializeField] Vector2 m_CourtHalf = new Vector2(7.5f, 14f);
        [SerializeField] MatchSettings m_Settings = MatchSettings.Default;
        [SerializeField] AudioClip m_Whistle;
        [SerializeField] AudioClip m_Buzzer;
        [Tooltip("Ace's start horn, at the tip-off toss (the whistle when empty).")]
        [SerializeField] AudioClip m_StartHorn;
        [Tooltip("Ace's player models for the bots (Art/Characters/Bot/Player_Bot_A/B/C), mixed across the teams.")]
        [SerializeField] GameObject[] m_BotModels;
        [Tooltip("One model for every bot (older setup); capsules when this and the list are empty.")]
        [SerializeField] GameObject m_BotModel;
        [SerializeField] DunkDetector m_Dunk;
        [Tooltip("Your shout when you call for the ball (X with empty hands). Silent when empty: a placeholder slot.")]
        [SerializeField] AudioClip m_CallClip;

        static readonly Color HomeColour = new Color(0.95f, 0.45f, 0.1f);
        static readonly Color AwayColour = new Color(0.15f, 0.4f, 0.95f);

        MatchState m_State;
        Phase m_Phase = Phase.Off;
        Ball m_Ball;
        PlayerStats m_PlayerStats;
        readonly List<MatchBot> m_Bots = new List<MatchBot>();
        readonly List<MatchBot> m_Home = new List<MatchBot>();
        readonly List<MatchBot> m_Away = new List<MatchBot>();
        AudioSource m_Audio;
        InputAction m_Rematch;
        InputAction m_PassOrCall;
        MatchBot m_PassTarget;
        float m_PassTargetUntil;
        MatchBot m_PendingQuickPass;
        float m_PlayerCallUntil;
        TMPro.TextMeshPro m_PlayerCallLabel;

        float m_PhaseTime;
        Team m_InboundTeam;
        Vector3 m_InboundSpot;
        MatchBot m_Inbounder;
        Team m_LastTouch = Team.Home;
        PlayerStats m_LastReleaseBy;
        bool m_LastReleaseWasShot;
        int m_ShotHoop; // 0 none, 1 home hoop, 2 away hoop
        PlayerStats m_PassFrom;
        float m_PassTime;
        float m_ReleaseTime = float.NegativeInfinity;
        bool m_ShotLive;
        (PlayerStats fouler, PlayerStats shooter, int value)? m_PendingFoul;
        bool m_FreeThrowInAir;
        float m_FreeThrowReleased;
        float m_BotDecisionAt;
        float m_FinalAt;

        public MatchState State => m_State;
        public bool IsMatch => m_Phase != Phase.Off;
        public IReadOnlyList<MatchBot> Bots => m_Bots;
        public string PhaseName => m_Phase.ToString();
        /// <summary>The teammate a pass is on its way to, or null.</summary>
        public MatchBot PassTarget => Time.time < m_PassTargetUntil ? m_PassTarget : null;
        /// <summary>True while the player's "HERE!" call is up.</summary>
        public bool PlayerCalling => Time.time < m_PlayerCallUntil;
        /// <summary>How long a call for the ball lasts (seconds).</summary>
        public const float CallTime = 2.5f;

        float Difficulty01 => GameLaunch.Difficulty == BotDifficulty.Easy ? 0f : GameLaunch.Difficulty == BotDifficulty.Hard ? 1f : 0.5f;

        void Start()
        {
            var size = GameLaunch.TeamSize(GameLaunch.Mode);
            if (size <= 0 || m_Pool == null || m_HomeHoop == null || m_AwayHoop == null)
            {
                enabled = false;
                return;
            }
            Begin(size);
        }

        void OnDestroy()
        {
            m_Rematch?.Dispose();
            m_PassOrCall?.Dispose();
            if (m_Ball != null)
            {
                m_Ball.Released -= OnReleased;
                m_Ball.Grabbed -= OnPlayerGrabbed;
            }
            if (m_HomeHoop != null) m_HomeHoop.Scored -= OnHomeHoopScored;
            if (m_AwayHoop != null) m_AwayHoop.Scored -= OnAwayHoopScored;
        }

        // ---------- Setup ----------

        /// <summary>Starts a match with <paramref name="teamSize"/> per side (the player is one of HOME). Public for tests.</summary>
        public void Begin(int teamSize)
        {
            m_State = new MatchState(m_Settings);
            m_State.ShotClockViolation += OnShotClockViolation;
            m_State.QuarterEnded += OnQuarterEnded;
            m_State.Final += OnFinal;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            if (m_Whistle == null)
                m_Whistle = MakeWhistle();
            m_Rematch = new InputAction("Rematch", InputActionType.Button);
            m_Rematch.AddBinding("<XRController>{RightHand}/{SecondaryButton}");
            m_Rematch.AddBinding("<Keyboard>/enter");
            m_Rematch.performed += _ => { if (m_Phase == Phase.Final && Time.time - m_FinalAt > 3f && !NameEntryKeyboard.IsOpen) GameLaunch.Launch(GameLaunch.Mode); };
            m_Rematch.Enable();
            // X (left hand): with the ball, pass to the teammate you look at; without it, call for the ball.
            m_PassOrCall = new InputAction("Pass / Call", InputActionType.Button);
            m_PassOrCall.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");
            m_PassOrCall.AddBinding("<Keyboard>/p");
            m_PassOrCall.performed += _ => PassOrCall();
            m_PassOrCall.Enable();

            // One ball: the rack, its reset and the trigger recall are put away.
            if (m_Rack != null)
                m_Rack.enabled = false;
            if (m_RackReset != null)
                m_RackReset.enabled = false;
            if (m_Recall != null)
                m_Recall.enabled = false;
            m_Pool.Initialize();
            var scratch = new List<Ball>();
            m_Pool.GetInUse(scratch);
            foreach (var ball in scratch)
                m_Pool.Return(ball);
            m_Pool.TryTake(new Vector3(0f, 1.5f, 0f), Quaternion.identity, out m_Ball);
            if (m_Ball != null)
            {
                m_Ball.Released += OnReleased;
                m_Ball.Grabbed += OnPlayerGrabbed;
            }
            m_HomeHoop.Scored += OnHomeHoopScored;
            m_AwayHoop.Scored += OnAwayHoopScored;

            MatchBot.Model = m_BotModel;
            MatchBot.Models = m_BotModels;
            m_PlayerStats = m_State.AddPlayer(Loc.Get("match.you"), Team.Home, true);
            var botsRoot = new GameObject("Bots").transform;
            botsRoot.SetParent(transform, false);
            var d = Difficulty01;
            for (var i = 0; i < teamSize * 2 - 1; i++)
            {
                var team = i < teamSize - 1 ? Team.Home : Team.Away;
                var number = team == Team.Home ? 2 + i * 3 : 3 + (i - teamSize + 1) * 4;
                var stats = m_State.AddPlayer($"#{number}", team, false);
                var bot = MatchBot.Create(botsRoot, team, number, stats, team == Team.Home ? HomeColour : AwayColour, m_BotMaterial);
                bot.Speed = Mathf.Lerp(3.0f, 4.6f, d) + Random.Range(-0.2f, 0.2f);
                // Your teammates are a little better than the bots you play against on Easy, equal on Hard.
                bot.Skill = Mathf.Clamp01(Mathf.Lerp(0.38f, 0.62f, d) + (team == Team.Home ? Mathf.Lerp(0.08f, 0f, d) : 0f) + Random.Range(-0.08f, 0.08f));
                bot.BallSide = Random.value < 0.15f ? -1 : 1; // a lefty now and then
                m_Bots.Add(bot);
                (team == Team.Home ? m_Home : m_Away).Add(bot);
            }

            if (m_Game != null)
            {
                m_Game.MatchMode = true;
                m_Game.MatchShotIsPlayers = b => m_LastReleaseBy == m_PlayerStats;
                m_Game.BoardOverride = BoardText;
            }
            if (m_Presentation != null)
            {
                m_Presentation.JumboOverride = JumboText;
                m_Presentation.ShotClockOverride = () => m_State.ShotClockOff || m_State.Possession == null ? "" : Mathf.CeilToInt(m_State.ShotClock - 1e-4f).ToString();
                m_Presentation.SetClock(() => m_State.GameClock, () => m_State.ClockRunning);
            }
            StartTipOff();
        }

        // ---------- Tip-off ----------

        void StartTipOff()
        {
            m_Phase = Phase.TipOff;
            m_PhaseTime = Time.time;
            // You stand at the centre circle facing the hoop you attack; the bots line up around it.
            PlacePlayer(new Vector3(0f, 0f, -1.3f), Vector3.forward);
            for (var i = 0; i < m_Bots.Count; i++)
            {
                var bot = m_Bots[i];
                var own = bot.Team == Team.Home ? -1f : 1f;
                var index = (bot.Team == Team.Home ? m_Home : m_Away).IndexOf(bot);
                var x = (index - 1.5f) * 2.4f;
                var spot = index == 0 && bot.Team == Team.Away ? new Vector3(0f, 0f, 1.3f) : new Vector3(x, 0f, own * (3f + index * 0.6f));
                bot.transform.position = spot;
                bot.Target = spot;
                bot.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 0f, -own));
            }
            HoldBallAt(new Vector3(0f, 1.6f, 0f));
            m_Game?.Announce(Loc.Get("match.tipOff"), new Color(1f, 0.85f, 0.3f), 2.5f);
        }

        void TossTipOff()
        {
            ReleaseHeldBall(new Vector3(Random.Range(-0.3f, 0.3f), 7.2f, Random.Range(-0.3f, 0.3f)));
            m_Phase = Phase.Live;
            m_LastReleaseWasShot = false;
            m_LastReleaseBy = null;
            m_State.SetLive(false);
            Play(m_StartHorn != null ? m_StartHorn : m_Whistle);
            foreach (var bot in m_Bots)
            {
                if ((bot.Position - Vector3.zero).magnitude < 2f)
                    bot.Jump();
            }
        }

        // ---------- Per frame ----------

        void Update()
        {
            if (m_Phase == Phase.Off || m_State == null)
                return;
            var dt = Time.deltaTime;

            switch (m_Phase)
            {
                case Phase.TipOff:
                    if (Time.time - m_PhaseTime > 3f)
                        TossTipOff();
                    break;
                case Phase.Live:
                    m_State.Tick(dt);
                    CheckOutOfBounds();
                    ResolveFouledMiss();
                    break;
                case Phase.Inbound:
                    UpdateInbound();
                    break;
                case Phase.FreeThrows:
                    UpdateFreeThrows();
                    break;
                case Phase.Final:
                    if (m_State.BuzzerGrace && Time.time - m_FinalAt > BuzzerBeater.Grace)
                        m_State.BuzzerGrace = false;
                    break;
            }

            UpdateBots(dt);
            UpdatePlayerCallLabel();
            if (Mathf.Repeat(Time.time, 0.25f) < dt)
                m_Game?.RefreshBoards();
        }

        // ---------- Ball handling ----------

        MatchBot Holder
        {
            get
            {
                foreach (var bot in m_Bots)
                {
                    if (bot.Ball == m_Ball)
                        return bot;
                }
                return null;
            }
        }

        bool PlayerHolding => m_Ball != null && m_Ball.State == BasketballState.Held;
        bool BallLoose => m_Ball != null && !PlayerHolding && Holder == null && m_Ball.gameObject.activeInHierarchy;
        Vector3 PlayerPosition => m_Origin != null && m_Origin.Camera != null ? Flat(m_Origin.Camera.transform.position) : Vector3.zero;
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        HoopScoreDetector HoopFor(Team team) => team == Team.Home ? m_HomeHoop : m_AwayHoop;
        Vector3 RimFor(Team team) => HoopFor(team).Rim.position;

        void HoldBallAt(Vector3 position)
        {
            if (m_Ball == null)
                return;
            var grab = m_Ball.GetComponent<BasketballGrabInteractable>();
            if (grab != null)
            {
                grab.ForceRelease();
                grab.enabled = false;
            }
            m_Ball.ResetTo(position, Quaternion.identity);
            m_Ball.Body.isKinematic = true;
        }

        void ReleaseHeldBall(Vector3 velocity)
        {
            if (m_Ball == null)
                return;
            m_Ball.Body.isKinematic = false;
            var grab = m_Ball.GetComponent<BasketballGrabInteractable>();
            if (grab != null)
                grab.enabled = true;
            m_Ball.ApplyRelease(new ReleaseResult(velocity, Vector3.zero, velocity.magnitude, false, false, true));
        }

        bool m_BotLaunching;

        void BotLaunch(MatchBot bot, Vector3 velocity, bool shot)
        {
            m_BotLaunching = true;
            try
            {
                m_LastReleaseBy = bot.Stats;
                m_LastReleaseWasShot = shot;
                bot.Launch(velocity, shot ? -bot.transform.right * 6f : Vector3.zero);
            }
            finally
            {
                m_BotLaunching = false;
            }
        }

        void OnReleased(Ball ball, ReleaseResult release)
        {
            m_ReleaseTime = Time.time;
            if (m_BotLaunching || m_Phase == Phase.TipOff)
            {
                if (m_LastReleaseWasShot)
                    OnShotReleased(m_LastReleaseBy, ball.LastReleasePosition);
                return;
            }
            if (m_Phase == Phase.FreeThrows)
            {
                m_FreeThrowInAir = true;
                m_FreeThrowReleased = Time.time;
                if (m_State.FreeThrowsLeft == 1)
                {
                    // The last free throw is live if it misses.
                    m_ShotLive = true;
                }
                return;
            }
            if (m_PlayerStats == null)
                return;
            m_LastReleaseBy = m_PlayerStats;
            if (m_PendingQuickPass != null)
            {
                // The X pass: already aimed at the teammate.
                var to = m_PendingQuickPass;
                m_PendingQuickPass = null;
                m_LastReleaseWasShot = false;
                m_PassFrom = m_PlayerStats;
                m_PassTime = Time.time;
                SendPassTo(to, ball.Body.position);
                if (m_Phase == Phase.Inbound && m_InboundTeam == Team.Home)
                    GoLive();
                return;
            }
            // The player's throw: a shot when it heads for the hoop HOME attacks, otherwise a pass.
            var rim = RimFor(Team.Home);
            var toRim = Flat(rim - ball.LastReleasePosition);
            var dir = Flat(release.linearVelocity);
            m_LastReleaseWasShot = toRim.magnitude < 11f && dir.sqrMagnitude > 0.01f && Vector3.Angle(dir, toRim) < 35f;
            if (m_LastReleaseWasShot)
                OnShotReleased(m_PlayerStats, ball.LastReleasePosition);
            else
            {
                m_PassFrom = m_PlayerStats;
                m_PassTime = Time.time;
                // A throw roughly at a teammate is helped to their hands.
                if (MatchPassing.IsPassSpeed(release.linearVelocity))
                {
                    var mate = PickTeammate(ball.LastReleasePosition, release.linearVelocity, MatchPassing.AssistCone);
                    if (mate != null)
                        SendPassTo(mate, ball.Body.position);
                }
            }
            if (m_Phase == Phase.Inbound && m_InboundTeam == Team.Home)
                GoLive();
        }

        // ---------- Passing and calling for the ball ----------

        MatchBot PickTeammate(Vector3 from, Vector3 direction, float cone)
        {
            var positions = new List<Vector3>(m_Home.Count);
            foreach (var bot in m_Home)
                positions.Add(bot.Position);
            var index = MatchPassing.PickInCone(from, direction, positions, cone);
            return index >= 0 ? m_Home[index] : null;
        }

        /// <summary>Sends the loose ball to a teammate's chest; the teammate stops and catches it.</summary>
        void SendPassTo(MatchBot mate, Vector3 from)
        {
            if (mate == null || m_Ball == null || m_Ball.Body.isKinematic)
                return;
            m_Ball.Body.linearVelocity = MatchPassing.Velocity(from, mate.ChestPoint, Physics.gravity, out var time);
            m_PassTarget = mate;
            m_PassTargetUntil = Time.time + time + 0.6f;
        }

        /// <summary>X: with the ball, pass to the teammate you look at; with empty hands, call for the ball.</summary>
        public void PassOrCall()
        {
            if (NameEntryKeyboard.IsOpen || (m_Phase != Phase.Live && m_Phase != Phase.Inbound))
                return;
            if (PlayerHolding)
                QuickPass();
            else
                CallForBall();
        }

        /// <summary>One-press pass to the teammate you look at (or the nearest one to where you look).</summary>
        public bool QuickPass()
        {
            if (!PlayerHolding || m_Home.Count == 0 || m_Origin == null || m_Origin.Camera == null)
                return false;
            var look = m_Origin.Camera.transform.forward;
            var mate = PickTeammate(PlayerPosition, look, MatchPassing.LookCone) ?? PickTeammate(PlayerPosition, look, 180f);
            if (mate == null)
                return false;
            var grab = m_Ball.GetComponent<BasketballGrabInteractable>();
            if (grab == null)
                return false;
            var from = m_Ball.Body.position;
            var velocity = MatchPassing.Velocity(from, mate.ChestPoint, Physics.gravity, out _);
            m_PendingQuickPass = mate;
            if (grab.ReleaseWith(new ReleaseResult(velocity, Vector3.zero, velocity.magnitude, false, false, true, true)))
                return true;
            m_PendingQuickPass = null;
            return false;
        }

        /// <summary>"HERE!": a teammate with the ball passes to you soon if the lane is open.</summary>
        public void CallForBall()
        {
            m_PlayerCallUntil = Time.time + CallTime;
            var holder = Holder;
            if (holder != null && holder.Team == Team.Home)
                m_BotDecisionAt = Mathf.Min(m_BotDecisionAt, Time.time + 0.25f);
            if (m_CallClip != null && m_Audio != null)
                m_Audio.PlayOneShot(m_CallClip, 0.9f);
            if (m_Origin != null)
            {
                foreach (var haptics in m_Origin.GetComponentsInChildren<HapticImpulsePlayer>())
                    haptics.SendHapticImpulse(0.35f, 0.08f);
            }
        }

        /// <summary>True when the lane from <paramref name="from"/> to <paramref name="to"/> has no opponent of <paramref name="team"/> in it.</summary>
        bool LaneOpen(Vector3 from, Vector3 to, Team team)
        {
            var opponents = new List<Vector3>();
            foreach (var m in Members(MatchState.Other(team)))
                opponents.Add(m.position);
            return MatchPassing.LaneOpen(from, to, opponents);
        }

        void UpdatePlayerCallLabel()
        {
            var show = PlayerCalling && m_Origin != null && m_Origin.Camera != null;
            if (show && m_PlayerCallLabel == null)
                m_PlayerCallLabel = MatchBot.MakeCallLabel(transform, "Player Call (HERE!)");
            if (m_PlayerCallLabel == null)
                return;
            m_PlayerCallLabel.enabled = show;
            if (!show)
                return;
            var head = m_Origin.Camera.transform.position;
            MatchBot.PlaceCallLabel(m_PlayerCallLabel, head + Vector3.up * 0.55f);
        }

        void OnShotReleased(PlayerStats shooter, Vector3 from)
        {
            if (shooter == null)
                return;
            m_State.ShotAttempt(shooter, Flat(from - RimFor(shooter.team)).magnitude > ThreePointRadius);
            m_ShotLive = true;
            m_ShotHoop = shooter.team == Team.Home ? 1 : 2;
            // A defender right on the shooter may foul.
            var shooterPos = Flat(from);
            MatchBot closest = null;
            var best = float.MaxValue;
            foreach (var bot in shooter.team == Team.Home ? m_Away : m_Home)
            {
                var dist = (bot.Position - shooterPos).magnitude;
                if (dist < best)
                {
                    best = dist;
                    closest = bot;
                }
            }
            if (closest != null)
                closest.Jump();
            var foulChance = Mathf.Lerp(0.12f, 0.24f, Difficulty01);
            if (closest != null && best < 0.95f && Random.value < foulChance && m_Phase == Phase.Live)
            {
                var hoop = HoopFor(shooter.team);
                var lateral = Mathf.Abs(Vector3.Dot(from - hoop.Rim.position, Vector3.right));
                var distance = Flat(from - hoop.Rim.position).magnitude;
                var value = HoopScoreDetector.IsThreePoint(distance, lateral, hoop.ThreePointDistance, 0f) ? 3 : 2;
                m_PendingFoul = (closest.Stats, shooter, value);
                Play(m_Whistle);
                m_Game?.Announce(Loc.Get("match.foul"), new Color(1f, 0.85f, 0.3f), 1.5f);
            }
        }

        void OnPlayerGrabbed(Ball ball)
        {
            if (m_Phase == Phase.FreeThrows || m_Phase == Phase.TipOff)
                return;
            OnCaught(m_PlayerStats);
        }

        /// <summary>Somebody got the ball: a rebound, a completed pass, a steal or a tip-off win.</summary>
        void OnCaught(PlayerStats by)
        {
            if (by == null)
                return;
            m_LastTouch = by.team;
            if (m_Phase == Phase.Live && m_State.Possession == null)
            {
                m_State.SetPossession(by.team, PossessionChange.TipOff);
                m_State.SetLive(true);
            }
            else if (m_ShotLive && Time.time - m_ReleaseTime > 0.15f)
            {
                m_ShotLive = false;
                if (m_PendingFoul.HasValue)
                {
                    AwardFoul(false);
                    return;
                }
                m_State.Rebound(by);
                m_State.SetLive(true);
            }
            else if (m_State.Possession != by.team)
            {
                m_State.Steal(by);
            }
            if (!m_LastReleaseWasShot && m_LastReleaseBy != null && m_LastReleaseBy.team == by.team && m_LastReleaseBy != by)
            {
                m_PassFrom = m_LastReleaseBy;
                m_PassTime = Time.time;
            }
        }

        // ---------- Scoring ----------

        void OnHomeHoopScored(Ball ball, int points) => OnScored(Team.Home, ball, points);
        void OnAwayHoopScored(Ball ball, int points) => OnScored(Team.Away, ball, points);

        void OnScored(Team team, Ball ball, int points)
        {
            if (ball != m_Ball)
                return;
            if (m_Phase == Phase.FreeThrows && m_FreeThrowInAir)
            {
                ResolveFreeThrow(true);
                return;
            }
            if (m_Phase == Phase.Final && !m_State.BuzzerGrace)
                return;
            if (m_Phase != Phase.Live && m_Phase != Phase.Final)
                return;
            m_ShotLive = false;
            var scorer = m_LastReleaseBy != null && m_LastReleaseBy.team == team ? m_LastReleaseBy : null;
            var assister = scorer != null && m_PassFrom != null && m_PassFrom.team == team && m_PassFrom != scorer &&
                           Time.time - m_PassTime < 8f ? m_PassFrom : null;
            var buzzer = m_Phase == Phase.Final;
            m_State.Basket(team, points, scorer, assister);
            var dunk = IsDunk(ball) || IsBotDunk(scorer);
            if (scorer != null && dunk)
                scorer.dunks++;
            Celebrate(team, scorer);

            var home = team == Team.Home;
            var flash = buzzer ? Loc.Get("msg.buzzerBeater") : points == 3 ? Loc.Get("jumbo.threePointer") : $"+{points}";
            var colour = home ? HomeColour : AwayColour;
            if (m_Presentation != null)
            {
                // The crowd cheers every basket, whichever team scores: bigger for threes, dunks and buzzer beaters.
                m_Presentation.Show($"{(home ? Loc.Get("match.home") : Loc.Get("match.away"))} {flash}", colour, 1.6f,
                    CrowdRoar(points, buzzer, dunk), points == 3 || buzzer ? 200 : 0);
            }
            var who = scorer != null ? scorer.name : "";
            m_Game?.Announce($"{who} +{points}" + (assister != null ? $"\n<size=70%>{Loc.Format("match.assistBy", assister.name)}</size>" : ""), colour, 1.6f);

            if (m_PendingFoul.HasValue)
            {
                AwardFoul(true);
                return;
            }
            if (!buzzer)
                StartInbound(MatchState.Other(team), BaselineSpot(MatchState.Other(team)), 1.2f);
        }

        /// <summary>The scorer celebrates, the whole team grins.</summary>
        void Celebrate(Team team, PlayerStats scorer)
        {
            foreach (var bot in team == Team.Home ? m_Home : m_Away)
            {
                bot.GrinUntil = Time.time + 2.5f;
                if (bot.Stats == scorer && !bot.HangPoint.HasValue)
                    bot.BeginAction(MatchBot.BotAction.Celebrate);
            }
        }

        /// <summary>How loud the crowd cheers a basket (any team): 0.7 for a two, 1 for a three, a dunk or a buzzer beater.</summary>
        public static float CrowdRoar(int points, bool buzzerBeater, bool dunk) => points >= 3 || buzzerBeater || dunk ? 1f : 0.7f;

        /// <summary>A shot released beyond this distance from the rim (flat, metres) counts as a 3PT attempt.</summary>
        public const float ThreePointRadius = 6.7f;

        bool IsDunk(Ball ball) => m_Dunk != null && m_Dunk.IsDunk(ball);

        // ---------- Fouls and free throws ----------

        void ResolveFouledMiss()
        {
            // A fouled shot that missed: free throws once it is clearly not going in.
            if (m_PendingFoul.HasValue && m_ShotLive && Time.time - m_ReleaseTime > 2.5f)
            {
                m_ShotLive = false;
                AwardFoul(false);
            }
        }

        void AwardFoul(bool made)
        {
            var foul = m_PendingFoul.Value;
            m_PendingFoul = null;
            m_State.ShootingFoul(foul.fouler, foul.shooter, foul.value, made);
            m_Phase = Phase.FreeThrows;
            m_PhaseTime = Time.time;
            m_FreeThrowInAir = false;
            var shooterBot = FindBot(foul.shooter);
            var spot = FreeThrowSpot(foul.shooter.team);
            if (shooterBot != null)
            {
                if (shooterBot.HasBall) shooterBot.LoseBall();
                shooterBot.transform.position = spot;
            }
            else
            {
                PlacePlayer(spot - Flat(RimFor(foul.shooter.team) - spot).normalized * 0.3f, Flat(RimFor(foul.shooter.team) - spot));
            }
            HoldBallAt(spot + Vector3.up * 1.2f);
            m_Game?.Announce(Loc.Format("match.freeThrows", m_State.FreeThrowsLeft), new Color(1f, 0.85f, 0.3f), 2f);
        }

        MatchBot FindBot(PlayerStats stats)
        {
            foreach (var bot in m_Bots)
            {
                if (bot.Stats == stats)
                    return bot;
            }
            return null;
        }

        Vector3 FreeThrowSpot(Team shooterTeam)
        {
            var rim = Flat(RimFor(shooterTeam));
            var toCentre = -Mathf.Sign(rim.z);
            return rim + new Vector3(0f, 0f, toCentre * 4.6f);
        }

        void UpdateFreeThrows()
        {
            var shooter = m_State.FreeThrowShooter;
            if (shooter == null)
                return;
            var bot = FindBot(shooter);
            var wait = Time.time - m_PhaseTime;
            if (!m_FreeThrowInAir)
            {
                if (bot != null)
                {
                    bot.Target = FreeThrowSpot(shooter.team);
                    bot.LookAt = Flat(RimFor(shooter.team));
                    if (!bot.HasBall && wait > 0.8f)
                        bot.TakeBall(m_Ball);
                    if (bot.HasBall && wait > 2f)
                    {
                        m_FreeThrowInAir = true;
                        m_FreeThrowReleased = Time.time;
                        m_LastReleaseBy = bot.Stats;
                        if (m_State.FreeThrowsLeft == 1)
                            m_ShotLive = true;
                        StartShot(bot, BotBrain.Finish.JumpShot, Mathf.Lerp(0.55f, 0.85f, bot.Skill), false, true);
                    }
                }
                else if (wait > 1.2f && !PlayerHolding && Holder == null && m_Ball.Body.isKinematic)
                {
                    // Your shot: the ball is handed to you.
                    GiveBallToPlayer();
                }
            }
            else if (Time.time - m_FreeThrowReleased > 2.4f)
            {
                ResolveFreeThrow(false);
            }
        }

        void ResolveFreeThrow(bool made)
        {
            m_FreeThrowInAir = false;
            var last = m_State.FreeThrowsLeft == 1;
            var team = m_State.FreeThrowShooter != null ? m_State.FreeThrowShooter.team : Team.Home;
            m_State.FreeThrow(made);
            Play(made ? null : m_Whistle);
            if (m_Presentation != null && made)
                m_Presentation.Show(Loc.Get("match.freeThrowMade"), team == Team.Home ? HomeColour : AwayColour, 1f, 0.5f);
            if (!last)
            {
                m_PhaseTime = Time.time;
                HoldBallAt(FreeThrowSpot(team) + Vector3.up * 1.2f);
                return;
            }
            m_ShotLive = !made;
            if (made)
                StartInbound(MatchState.Other(team), BaselineSpot(MatchState.Other(team)), 1.2f);
            else
            {
                // Missed last free throw: live rebound.
                m_Phase = Phase.Live;
                m_ReleaseTime = Time.time - 1f;
                m_LastReleaseWasShot = true;
                m_State.SetLive(true);
            }
        }

        // ---------- Inbounds, out of bounds, violations ----------

        Vector3 BaselineSpot(Team inboundTeam)
        {
            // Under the hoop the inbounding team defends.
            var defended = Flat(RimFor(MatchState.Other(inboundTeam)));
            return new Vector3(0.8f, 0f, Mathf.Sign(defended.z) * (m_CourtHalf.y + 0.4f));
        }

        void StartInbound(Team team, Vector3 spot, float delay)
        {
            m_Phase = Phase.Inbound;
            m_PhaseTime = Time.time + delay;
            m_InboundTeam = team;
            m_InboundSpot = spot;
            m_ShotLive = false;
            m_State.SetLive(false);
            if (m_State.Possession != team)
                m_State.SetPossession(team, PossessionChange.OutOfBounds);
            var holder = Holder;
            if (holder != null)
                holder.LoseBall();
            if (PlayerHolding)
                m_Ball.GetComponent<BasketballGrabInteractable>()?.ForceRelease();
            m_Inbounder = Nearest(team == Team.Home ? m_Home : m_Away, spot);
            HoldBallAt(spot + Vector3.up * 0.6f);
        }

        void UpdateInbound()
        {
            if (Time.time < m_PhaseTime)
                return;
            if (m_Inbounder == null)
            {
                // No HOME bots (1vs1): check ball, it's yours.
                if (!PlayerHolding)
                    GiveBallToPlayer();
                if (Time.time - m_PhaseTime > 1.2f)
                    GoLive();
                return;
            }
            m_Inbounder.Target = m_InboundSpot;
            m_Inbounder.LookAt = Vector3.zero;
            if (!m_Inbounder.HasBall && (m_Inbounder.Position - m_InboundSpot).magnitude < 0.8f)
                m_Inbounder.TakeBall(m_Ball);
            if (m_Inbounder.HasBall && Time.time - m_Inbounder.HeldSince > 0.7f)
            {
                var receiver = BestReceiver(m_Inbounder, true);
                if (receiver.HasValue)
                    Pass(m_Inbounder, receiver.Value.position, receiver.Value.stats);
                GoLive();
            }
        }

        void GoLive()
        {
            m_Phase = Phase.Live;
            m_State.SetLive(true);
        }

        void GiveBallToPlayer()
        {
            if (m_Recall == null || m_Ball == null)
                return;
            m_Ball.Body.isKinematic = false;
            var grab = m_Ball.GetComponent<BasketballGrabInteractable>();
            if (grab != null)
                grab.enabled = true;
            m_Recall.Recall(1);
        }

        void CheckOutOfBounds()
        {
            if (!BallLoose || m_Ball.Body.isKinematic)
                return;
            var p = m_Ball.Body.position;
            var outX = Mathf.Abs(p.x) > m_CourtHalf.x + 0.12f;
            var outZ = Mathf.Abs(p.z) > m_CourtHalf.y + 0.12f;
            if ((!outX && !outZ) || p.y > 2.6f)
                return;
            if (m_PendingFoul.HasValue && m_ShotLive)
            {
                m_ShotLive = false;
                AwardFoul(false);
                return;
            }
            Play(m_Whistle);
            m_Game?.Announce(Loc.Get("match.outOfBounds"), Color.white, 1.4f);
            var team = MatchState.Other(m_LastTouch);
            m_State.OutOfBounds(m_LastTouch);
            var spot = outZ
                ? new Vector3(Mathf.Clamp(p.x, -m_CourtHalf.x + 1f, m_CourtHalf.x - 1f), 0f, Mathf.Sign(p.z) * (m_CourtHalf.y + 0.4f))
                : new Vector3(Mathf.Sign(p.x) * (m_CourtHalf.x + 0.4f), 0f, Mathf.Clamp(p.z, -m_CourtHalf.y + 1f, m_CourtHalf.y - 1f));
            StartInbound(team, spot, 1f);
        }

        void OnShotClockViolation()
        {
            Play(m_Buzzer);
            m_Game?.Announce(Loc.Get("msg.shotClock"), new Color(1f, 0.35f, 0.3f), 1.6f);
            m_Presentation?.PlayHorn();
            m_ShotLive = false;
            StartInbound(m_State.Possession ?? Team.Home, BaselineSpot(m_State.Possession ?? Team.Home), 1f);
        }

        void OnQuarterEnded()
        {
            Play(m_Buzzer);
            m_Presentation?.PlayHorn();
            if (!m_State.IsFinal)
            {
                // Tied: overtime from a tip-off.
                m_Game?.Announce(Loc.Get("match.overtime"), new Color(1f, 0.85f, 0.3f), 2.5f);
                StartTipOff();
            }
        }

        void OnFinal()
        {
            m_Phase = Phase.Final;
            m_FinalAt = Time.time;
            m_Game?.EndZone(); // ZONE lasts until the final buzzer
            // A shot already in the air still counts for a moment.
            m_State.BuzzerGrace = m_ShotLive;
            var win = m_State.Winner == Team.Home;
            m_Presentation?.Show(Loc.Get(win ? "match.win" : "match.lose"), win ? new Color(1f, 0.82f, 0.2f) : new Color(0.6f, 0.7f, 0.9f), 4f, win ? 1f : 0f, win ? 600 : 0);
            m_Game?.Announce(Loc.Get(win ? "match.win" : "match.lose") + $"\n<size=60%>{Loc.Get("match.rematch")}</size>",
                win ? new Color(1f, 0.82f, 0.2f) : Color.white, 8f);
            // The results panel pops up in front of you a moment after the buzzer (a buzzer beater can still count).
            Invoke(nameof(ShowResults), 2.5f);
        }

        /// <summary>The finished match as the results panel shows it. Public for tests.</summary>
        public UI.MatchResult Results() => new UI.MatchResult
        {
            home = m_State.Score(Team.Home), away = m_State.Score(Team.Away), win = m_State.Winner == Team.Home,
            overtime = m_State.Overtime, you = m_PlayerStats, mvp = m_State.Mvp(), zoneUses = m_Game != null ? m_Game.ZoneUses : 0,
            players = new List<PlayerStats>(m_State.Players),
        };

        void ShowResults()
        {
            if (UI.ResultsPanel.Instance != null)
                UI.ResultsPanel.Instance.ShowMatch(Results());
        }

        // ---------- Bots ----------

        MatchBot Nearest(List<MatchBot> bots, Vector3 point)
        {
            MatchBot best = null;
            var bestDistance = float.MaxValue;
            foreach (var bot in bots)
            {
                var d = (bot.Position - point).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = bot;
                }
            }
            return best;
        }

        /// <summary>Every member of a team as (position, stats, bot): bots plus the player for HOME.</summary>
        IEnumerable<(Vector3 position, PlayerStats stats, MatchBot bot)> Members(Team team)
        {
            if (team == Team.Home)
                yield return (PlayerPosition, m_PlayerStats, null);
            foreach (var bot in team == Team.Home ? m_Home : m_Away)
                yield return (bot.Position, bot.Stats, bot);
        }

        float NearestOpponentDistance(Vector3 point, Team team)
        {
            var best = float.MaxValue;
            foreach (var m in Members(MatchState.Other(team)))
                best = Mathf.Min(best, (m.position - point).magnitude);
            return best;
        }

        (Vector3 position, PlayerStats stats, float open)? BestReceiver(MatchBot passer, bool inbound)
        {
            (Vector3, PlayerStats, float)? best = null;
            var bestScore = float.MinValue;
            var rim = Flat(RimFor(passer.Team));
            foreach (var m in Members(passer.Team))
            {
                if (m.bot == passer)
                    continue;
                var open = NearestOpponentDistance(m.position, passer.Team);
                var distance = (m.position - passer.Position).magnitude;
                if (distance < 2f || distance > 13f)
                    continue;
                // No passes through a defender.
                if (!inbound && !LaneOpen(passer.Position, m.position, passer.Team))
                    continue;
                var cutting = m.bot != null && Time.time < m.bot.CutUntil;
                var score = open * 1.5f - (m.position - rim).magnitude * 0.3f + (m.bot == null ? 1.5f : 0f) + (cutting ? 1.8f : 0f) + Random.Range(0f, 1f);
                if (inbound)
                    score -= Mathf.Abs(distance - 5f) * 0.3f;
                if (score > bestScore)
                {
                    bestScore = score;
                    var target = m.bot != null ? m.bot.ChestPoint : (m_Origin != null ? m_Origin.Camera.transform.position + Vector3.down * 0.35f : m.position);
                    best = (target, m.stats, open);
                }
            }
            return best;
        }

        void Pass(MatchBot passer, Vector3 target, PlayerStats to)
        {
            var from = passer.HandPoint + passer.transform.forward * 0.1f + Vector3.up * 0.25f;
            var distance = Vector3.Distance(from, target);
            var time = Mathf.Clamp(distance / 10f + 0.12f, 0.3f, 1.2f);
            var velocity = (target - from) / time - 0.5f * Physics.gravity * time;
            m_PassFrom = passer.Stats;
            m_PassTime = Time.time;
            passer.BeginAction(MatchBot.BotAction.Pass);
            BotLaunch(passer, velocity, false);
            if (to == m_PlayerStats)
            {
                m_PassToPlayerUntil = Time.time + time + 0.6f;
            }
            else
            {
                // The receiver stops, shows hands and catches it.
                m_PassTarget = FindBot(to);
                m_PassTargetUntil = Time.time + time + 0.6f;
            }
        }

        float m_PassToPlayerUntil;

        // ---------- Shots, layups and dunks ----------

        MatchBot m_ShotBot;
        float m_ShotAt;
        float m_ShotChance;
        bool m_ShotContested;
        BotBrain.Finish m_ShotFinish;
        PlayerStats m_BotDunkBy;
        float m_BotDunkTime;

        /// <summary>A bot gathers and goes up: the ball rises to the set point and leaves the hand near the top of the jump.</summary>
        void StartShot(MatchBot bot, BotBrain.Finish finish, float makeChance, bool contested, bool freeThrow = false)
        {
            m_ShotBot = bot;
            m_ShotFinish = finish;
            m_ShotChance = makeChance;
            m_ShotContested = contested;
            var rim = Flat(RimFor(bot.Team));
            var toRim = rim - bot.Position;
            switch (finish)
            {
                case BotBrain.Finish.Dunk:
                    bot.BeginShot(MatchBot.BotAction.Dunk);
                    bot.Jump(0.85f, 0.85f);
                    bot.Target = rim - toRim.normalized * 0.45f;
                    bot.SpeedScale = 1.1f;
                    m_ShotAt = Time.time + 0.36f;
                    break;
                case BotBrain.Finish.Layup:
                    bot.BeginShot(MatchBot.BotAction.Layup);
                    bot.Jump(0.65f, 0.75f);
                    bot.Target = rim - toRim.normalized * 0.7f;
                    m_ShotAt = Time.time + 0.33f;
                    break;
                default:
                    bot.BeginShot(MatchBot.BotAction.Shoot);
                    if (freeThrow)
                        bot.Jump(0.1f, 0.5f);
                    else
                        bot.Jump(0.5f, 0.75f);
                    m_ShotAt = Time.time + (freeThrow ? 0.45f : 0.36f);
                    break;
            }
        }

        void ReleaseShot()
        {
            var bot = m_ShotBot;
            m_ShotBot = null;
            if (bot == null || !bot.HasBall)
                return;
            if (m_ShotFinish != BotBrain.Finish.Dunk)
            {
                BotShoot(bot, m_ShotChance, m_ShotContested);
                return;
            }
            // A dunk: the ball goes down through the ring from just above it, and the bot hangs on the rim.
            var hoop = HoopFor(bot.Team);
            var centre = hoop.CentrePoint(0f);
            var fromBot = Flat(bot.Position - centre);
            fromBot = fromBot.sqrMagnitude > 1e-4f ? fromBot.normalized : Vector3.back;
            var made = Random.value < m_ShotChance;
            // A missed dunk is stuffed off the front of the rim.
            var from = centre + Vector3.up * 0.3f + (made ? Vector3.zero : fromBot * 0.24f);
            var velocity = made ? Vector3.down * 3.5f : Vector3.down * 2.5f + fromBot * 1.5f;
            m_BotDunkBy = bot.Stats;
            m_BotDunkTime = Time.time;
            m_BotLaunching = true;
            try
            {
                m_LastReleaseBy = bot.Stats;
                m_LastReleaseWasShot = true;
                bot.Launch(velocity, Vector3.zero, from);
            }
            finally
            {
                m_BotLaunching = false;
            }
            bot.Hang(centre + fromBot * 0.24f, 0.55f);
        }

        void BotShoot(MatchBot bot, float makeChance, bool contested)
        {
            var hoop = HoopFor(bot.Team);
            var from = bot.HandPoint + bot.transform.forward * 0.1f + Vector3.up * 0.25f;
            var damping = m_Ball.PhysicsSettings != null ? m_Ball.PhysicsSettings.linearDamping : 0f;
            if (!ThrowAssist.TrySolveGodMode(from, hoop.CentrePoint, Physics.gravity, out var velocity, out _, Time.fixedDeltaTime, damping))
                velocity = (hoop.Rim.position - from) + Vector3.up * 5f;
            if (Random.value > makeChance * (contested ? 0.7f : 1f))
            {
                // A miss: a little long or short and to the side, so it rims out for a real rebound.
                var error = Random.Range(0.035f, 0.07f) * (Random.value < 0.5f ? -1f : 1f);
                velocity *= 1f + error;
                velocity = Quaternion.AngleAxis(Random.Range(-2.5f, 2.5f), Vector3.up) * velocity;
            }
            BotLaunch(bot, velocity, true);
        }

        /// <summary>True when the basket just scored was a bot's dunk.</summary>
        bool IsBotDunk(PlayerStats scorer) => scorer != null && scorer == m_BotDunkBy && Time.time - m_BotDunkTime < 1.5f;

        // ---------- Bots ----------

        Team? m_LastOffence;
        float m_BreakUntil;
        float m_NextScreenAt;

        /// <summary>The flat direction from a rim toward half court.</summary>
        static Vector3 ToCentre(Vector3 rim) => new Vector3(0f, 0f, -Mathf.Sign(rim.z == 0f ? 1f : rim.z));

        Vector3 ClampToCourt(Vector3 spot)
        {
            spot.x = Mathf.Clamp(spot.x, -m_CourtHalf.x + 0.5f, m_CourtHalf.x - 0.5f);
            spot.z = Mathf.Clamp(spot.z, -m_CourtHalf.y + 0.5f, m_CourtHalf.y - 0.5f);
            return spot;
        }

        /// <summary>The defender (bot) guarding <paramref name="stats"/>, or null.</summary>
        MatchBot DefenderOf(PlayerStats stats)
        {
            if (stats == null)
                return null;
            foreach (var bot in stats.team == Team.Home ? m_Away : m_Home)
            {
                if (Assignment(bot).stats == stats)
                    return bot;
            }
            return null;
        }

        void UpdateBots(float dt)
        {
            var now = Time.time;
            var offence = m_State.Possession;
            var holder = Holder;
            var loose = BallLoose && m_Phase == Phase.Live;
            var ballPos = m_Ball != null ? Flat(m_Ball.Body.position) : Vector3.zero;
            var ballY = m_Ball != null ? m_Ball.Body.position.y : 0f;
            var ballVy = m_Ball != null && !m_Ball.Body.isKinematic ? m_Ball.Body.linearVelocity.y : 0f;
            var d = Difficulty01;

            // A gathered shot leaves the hand at the top of the jump.
            if (m_ShotBot != null && !m_ShotBot.HasBall)
                m_ShotBot = null;
            if (m_ShotBot != null && now >= m_ShotAt)
                ReleaseShot();

            // A change of possession in live play (rebound, steal) starts a fast break.
            if (offence != m_LastOffence)
            {
                if (m_Phase == Phase.Live && m_LastOffence.HasValue && offence.HasValue)
                    m_BreakUntil = now + 3.2f;
                m_LastOffence = offence;
                m_NextScreenAt = now + Random.Range(3f, 6f);
            }
            var fastBreak = now < m_BreakUntil && m_Phase == Phase.Live;

            // The handler: a bot or you.
            var handlerPos = holder != null ? holder.Position : PlayerHolding ? PlayerPosition : (Vector3?)null;
            var handlerStats = holder != null ? holder.Stats : PlayerHolding ? m_PlayerStats : null;

            // Loose ball: the nearest bot of each team goes for it, once a shot is coming down.
            var shotInAir = loose && m_ShotLive && now - m_ReleaseTime < 3f;
            var chasers = new HashSet<MatchBot>();
            if (loose && now - m_ReleaseTime > 0.2f && (!shotInAir || BotBrain.GoForRebound(ballY, ballVy, 0f)))
            {
                var homeChaser = Nearest(m_Home, ballPos);
                var awayChaser = Nearest(m_Away, ballPos);
                if (homeChaser != null && (PlayerPosition - ballPos).magnitude > (homeChaser.Position - ballPos).magnitude - 0.5f)
                    chasers.Add(homeChaser);
                if (awayChaser != null)
                    chasers.Add(awayChaser);
            }

            if (m_Phase == Phase.Live && now > m_BotDecisionAt)
            {
                m_BotDecisionAt = now + BotBrain.DecisionInterval(d) * Random.Range(0.8f, 1.25f);
                if (holder != null)
                    DecideWithBall(holder);
                DecideOffBall(offence, now);
            }

            // Pick and roll: now and then the nearest teammate comes to screen for the handler (you included).
            if (m_Phase == Phase.Live && offence.HasValue && handlerStats != null && handlerStats.team == offence && !fastBreak && now > m_NextScreenAt)
            {
                m_NextScreenAt = now + Random.Range(6f, 10f);
                MatchBot screener = null;
                var best = float.MaxValue;
                foreach (var mate in offence == Team.Home ? m_Home : m_Away)
                {
                    if (mate == holder || now < mate.CutUntil)
                        continue;
                    var dist = (mate.Position - handlerPos.Value).magnitude;
                    if (dist < best && dist < 9f)
                    {
                        best = dist;
                        screener = mate;
                    }
                }
                if (screener != null)
                    screener.ScreenUntil = now + 3f;
            }

            // Help defence: when a driver beats the man near the rim, the closest other defender steps in.
            MatchBot helper = null;
            var helpSpot = Vector3.zero;
            if (m_Phase == Phase.Live && handlerPos.HasValue && handlerStats != null && !m_ShotLive)
            {
                var defendedRim = Flat(RimFor(handlerStats.team));
                var driverToRim = (handlerPos.Value - defendedRim).magnitude;
                var own = DefenderOf(handlerStats);
                var ownGap = own != null ? (own.Position - handlerPos.Value).magnitude : 99f;
                helpSpot = BotBrain.HelpSpot(handlerPos.Value, defendedRim);
                var bestHelp = float.MaxValue;
                foreach (var candidate in handlerStats.team == Team.Home ? m_Away : m_Home)
                {
                    if (candidate == own)
                        continue;
                    var toDriver = (candidate.Position - handlerPos.Value).magnitude;
                    if (BotBrain.ShouldHelp(driverToRim, ownGap, toDriver) && toDriver < bestHelp)
                    {
                        bestHelp = toDriver;
                        helper = candidate;
                    }
                }
            }

            // Spots for the off-ball attackers: the five spots around the arc, leaving the handler's spot free.
            var spots = new Dictionary<MatchBot, Vector3>();
            if (offence.HasValue)
            {
                var team = offence == Team.Home ? m_Home : m_Away;
                var offBall = new List<MatchBot>();
                foreach (var bot in team)
                    if (bot != holder)
                        offBall.Add(bot);
                var attackRim = Flat(RimFor(offence.Value));
                var slots = BotBrain.AssignSlots(offBall.Count, handlerPos ?? ballPos, attackRim, ToCentre(attackRim));
                for (var i = 0; i < offBall.Count; i++)
                    spots[offBall[i]] = ClampToCourt(BotBrain.Spot(slots[i], attackRim, ToCentre(attackRim)));
            }

            for (var i = 0; i < m_Bots.Count; i++)
            {
                var bot = m_Bots[i];
                var attacking = offence == bot.Team;
                var ownRim = Flat(RimFor(MatchState.Other(bot.Team)));
                var attackRim = Flat(RimFor(bot.Team));
                bot.Contesting = false;
                bot.CallingForBall = false;
                bot.Defending = false;
                bot.BoxingOut = false;
                bot.CatchReady = false;
                bot.Reaction = 0f;
                if (!bot.Shooting)
                    bot.SpeedScale = 1f;

                if (m_Phase == Phase.TipOff || m_Phase == Phase.Final)
                {
                    bot.LookAt = m_Phase == Phase.Final ? PlayerPosition : Vector3.zero;
                }
                else if (m_Phase == Phase.FreeThrows)
                {
                    if (m_State.FreeThrowShooter != bot.Stats)
                    {
                        var shooterTeam = m_State.FreeThrowShooter != null ? m_State.FreeThrowShooter.team : Team.Home;
                        var rim = Flat(RimFor(shooterTeam));
                        var side = (i % 2 == 0 ? 1f : -1f) * 2.1f;
                        var depth = 1.2f + (i / 2) * 1.1f;
                        bot.Target = rim + new Vector3(side, 0f, -Mathf.Sign(rim.z) * depth);
                        bot.LookAt = rim;
                        bot.BoxingOut = m_FreeThrowInAir;
                    }
                }
                else if (m_Phase == Phase.Inbound && bot == m_Inbounder)
                {
                    // Handled in UpdateInbound.
                }
                else if (bot == PassTarget && BallLoose)
                {
                    // A pass is coming: stop, face it, hands up and catch it.
                    bot.Target = bot.Position;
                    bot.LookAt = Flat(m_Ball.Body.position);
                    bot.CatchReady = true;
                    if ((m_Ball.Body.position - bot.ChestPoint).magnitude < 0.9f)
                    {
                        m_PassTargetUntil = 0f;
                        bot.TakeBall(m_Ball);
                        OnCaught(bot.Stats);
                    }
                }
                else if (chasers.Contains(bot))
                {
                    bot.Target = ballPos;
                    bot.LookAt = ballPos;
                    bot.SpeedScale = 1.15f;
                    if (ballY > 2.2f && (bot.Position - ballPos).magnitude < 1.2f && !bot.Airborne)
                        bot.Jump(0.55f, 0.6f); // go up for the rebound
                    TryCatch(bot);
                }
                else if (bot.HasBall)
                {
                    bot.LookAt = attackRim;
                    if (!bot.Shooting)
                        bot.SpeedScale = fastBreak ? 1.1f : 0.92f;
                }
                else if (attacking)
                {
                    OffBall(bot, attackRim, ownRim, spots, handlerPos, handlerStats, holder, shotInAir, fastBreak, ballPos, now);
                    if (BallLoose)
                        TryCatch(bot);
                }
                else
                {
                    Defend(bot, ownRim, bot == helper, helpSpot, handlerPos, shotInAir, ballPos, d);
                    if (BallLoose)
                        TryCatch(bot);
                }

                // Far from where it has to be: sprint.
                if (!bot.HasBall && (bot.Target - bot.Position).magnitude > 6f)
                    bot.SpeedScale = Mathf.Max(bot.SpeedScale, 1.2f);
                bot.Move(dt, Separation(bot));
            }

            // A pass to you is caught for you when it gets near (VR catching is hard).
            if (Time.time < m_PassToPlayerUntil && BallLoose && m_Origin != null)
            {
                var head = m_Origin.Camera.transform.position;
                if ((m_Ball.Body.position - (head + Vector3.down * 0.4f)).magnitude < 1.1f)
                {
                    m_PassToPlayerUntil = 0f;
                    GiveBallToPlayer();
                }
            }
        }

        /// <summary>Off the ball on offence: fill a spot, cut, screen and roll, run the break, crash the glass.</summary>
        void OffBall(MatchBot bot, Vector3 attackRim, Vector3 ownRim, Dictionary<MatchBot, Vector3> spots, Vector3? handlerPos,
            PlayerStats handlerStats, MatchBot holder, bool shotInAir, bool fastBreak, Vector3 ballPos, float now)
        {
            var toCentre = ToCentre(attackRim);
            var team = bot.Team == Team.Home ? m_Home : m_Away;
            var index = team.IndexOf(bot);
            bot.LookAt = handlerPos ?? ballPos;

            if (shotInAir)
            {
                // The two nearest the rim crash the boards, the others get back.
                bot.Target = index % 2 == 0 ? BotBrain.CutSpot(bot.Position, attackRim, toCentre) : ClampToCourt(ownRim + (attackRim - ownRim) * 0.55f);
                bot.LookAt = ballPos;
                return;
            }
            if (fastBreak)
            {
                bot.Target = ClampToCourt(BotBrain.FastBreakSpot(index, attackRim, toCentre));
                bot.SpeedScale = 1.25f;
                return;
            }
            if (now < bot.ScreenUntil && handlerPos.HasValue)
            {
                var screenTime = bot.ScreenUntil - now;
                if (screenTime > 1.3f)
                {
                    // Set the screen beside the handler's defender and hold it.
                    var defender = DefenderOf(handlerStats);
                    var defenderPos = defender != null ? defender.Position : handlerPos.Value + (attackRim - handlerPos.Value).normalized;
                    bot.Target = ClampToCourt(BotBrain.ScreenSpot(handlerPos.Value, defenderPos, attackRim));
                    bot.LookAt = defenderPos;
                    bot.BoxingOut = (bot.Position - bot.Target).magnitude < 0.4f; // wide, solid stance
                }
                else
                {
                    // Roll to the rim.
                    bot.Target = BotBrain.CutSpot(bot.Position, attackRim, toCentre);
                    bot.CutUntil = bot.ScreenUntil;
                    bot.SpeedScale = 1.15f;
                }
                return;
            }
            if (now < bot.CutUntil)
            {
                bot.Target = BotBrain.CutSpot(bot.Position, attackRim, toCentre);
                bot.SpeedScale = 1.25f;
                if (bot.Team == Team.Home && PlayerHolding)
                    bot.CallingForBall = MatchPassing.IsOpen(NearestOpponentDistance(bot.Position, bot.Team));
                return;
            }
            var spot = spots.TryGetValue(bot, out var s) ? s : bot.Position;
            if ((bot.Target - spot).sqrMagnitude > 0.5f)
                bot.SpotSince = now;
            bot.Target = spot;
            // Open teammates call for the ball while you hold it: hand up and "HERE!".
            bot.CallingForBall = bot.Team == Team.Home && PlayerHolding && m_Phase == Phase.Live &&
                                 MatchPassing.IsOpen(NearestOpponentDistance(bot.Position, bot.Team));
        }

        /// <summary>Cuts are decided on the decision tick (not every frame), so they come now and then.</summary>
        void DecideOffBall(Team? offence, float now)
        {
            if (!offence.HasValue || now < m_BreakUntil)
                return;
            foreach (var bot in offence == Team.Home ? m_Home : m_Away)
            {
                if (bot.HasBall || now < bot.CutUntil || now < bot.ScreenUntil)
                    continue;
                if ((bot.Position - bot.Target).magnitude > 1f)
                    continue;
                var defender = DefenderOf(bot.Stats);
                var gap = defender != null ? (defender.Position - bot.Position).magnitude : 99f;
                if (BotBrain.ShouldCut(gap, now - bot.SpotSince, Random.value))
                {
                    bot.CutUntil = now + 1.7f;
                    bot.SpotSince = now + 1.7f;
                }
            }
        }

        /// <summary>On defence: guard your man (tight on the ball, sagging off it), help, close out, contest, box out.</summary>
        void Defend(MatchBot bot, Vector3 ownRim, bool helping, Vector3 helpSpot, Vector3? handlerPos, bool shotInAir, Vector3 ballPos, float difficulty)
        {
            var man = Assignment(bot);
            var manHasBall = man.bot != null ? man.bot.HasBall : man.stats == m_PlayerStats && PlayerHolding;
            var gap = (bot.Position - man.position).magnitude;
            bot.Reaction = BotBrain.ReactionTime(difficulty, bot.Skill);

            if (shotInAir)
            {
                bot.Target = BotBrain.BoxOutSpot(man.position, ownRim);
                bot.LookAt = man.position;
                bot.BoxingOut = gap < 2f;
                bot.Reaction = 0f;
                return;
            }
            if (helping)
            {
                bot.Target = helpSpot;
                bot.LookAt = handlerPos ?? ballPos;
                bot.Defending = true;
                bot.SpeedScale = 1.2f;
                return;
            }
            var ball = handlerPos ?? ballPos;
            bot.Target = BotBrain.GuardSpot(man.position, ownRim, ball, manHasBall);
            bot.LookAt = manHasBall ? man.position : Vector3.Lerp(man.position, ball, 0.4f);
            bot.Defending = gap < 3.5f;
            if (manHasBall)
                bot.SpeedScale = BotBrain.CloseOutSpeed(gap, bot.Speed) / Mathf.Max(0.1f, bot.Speed);
            // Hands up on a shot: a bot gathering, or you lifting the ball over your head.
            var shooting = man.bot != null ? man.bot.Shooting : manHasBall && m_Origin != null && m_Origin.Camera != null &&
                           m_Ball.Body.position.y > m_Origin.Camera.transform.position.y - 0.15f;
            bot.Contesting = manHasBall && gap < 1.6f && shooting;
        }

        (Vector3 position, PlayerStats stats, MatchBot bot) Assignment(MatchBot defender)
        {
            var defenders = defender.Team == Team.Home ? m_Home : m_Away;
            var index = defenders.IndexOf(defender);
            var opponents = new List<(Vector3, PlayerStats, MatchBot)>(Members(MatchState.Other(defender.Team)));
            return opponents[Mathf.Clamp(index, 0, opponents.Count - 1)];
        }

        Vector3 Separation(MatchBot bot)
        {
            var push = Vector3.zero;
            foreach (var other in m_Bots)
            {
                if (other == bot)
                    continue;
                var away = bot.Position - other.Position;
                var d = away.magnitude;
                if (d < 0.75f && d > 1e-3f)
                    push += away / d * (0.75f - d) * 6f;
            }
            var fromPlayer = bot.Position - PlayerPosition;
            var dp = fromPlayer.magnitude;
            if (dp < 0.7f && dp > 1e-3f)
                push += fromPlayer / dp * (0.7f - dp) * 8f;
            return push;
        }

        void TryCatch(MatchBot bot)
        {
            if (!BallLoose || m_Ball.Body.isKinematic || Time.time - m_ReleaseTime < 0.25f)
                return;
            // Don't catch your own shot or pass straight back.
            if (m_LastReleaseBy == bot.Stats && Time.time - m_ReleaseTime < 0.8f)
                return;
            var p = m_Ball.Body.position;
            var reach = (bot.Position - Flat(p)).magnitude;
            // Reach goes up with the jump.
            var top = 2.5f + (bot.Airborne ? bot.transform.position.y : 0f);
            if (reach < 0.7f && p.y < top && p.y > 0.05f)
            {
                bot.TakeBall(m_Ball);
                OnCaught(bot.Stats);
            }
        }

        void DecideWithBall(MatchBot bot)
        {
            if (bot.Shooting)
                return;
            var rim = Flat(RimFor(bot.Team));
            var toRim = rim - bot.Position;
            var distance = toRim.magnitude;
            var open = NearestOpponentDistance(bot.Position, bot.Team);
            var held = Time.time - bot.HeldSince;
            var clockLow = (!m_State.ShotClockOff && m_State.ShotClock < 3.5f) || m_State.GameClock < 3.5f;
            var fastBreak = Time.time < m_BreakUntil;

            // Protect the ball: dribble with the hand away from the nearest defender (a crossover when they switch sides).
            var nearest = Vector3.zero;
            var nearestDistance = float.MaxValue;
            foreach (var m in Members(MatchState.Other(bot.Team)))
            {
                var dist = (m.position - bot.Position).magnitude;
                if (dist < nearestDistance) { nearestDistance = dist; nearest = m.position; }
            }
            if (nearestDistance < 3f)
                bot.BallSide = BotBrain.BallSide(bot.transform.right, nearest - bot.Position, bot.BallSide);

            // The player called for the ball: pass soon, unless it's a layup or a defender is in the lane.
            if (bot.Team == Team.Home && m_Origin != null && m_Origin.Camera != null &&
                MatchPassing.ShouldPassToCaller(PlayerCalling, distance, (PlayerPosition - bot.Position).magnitude, LaneOpen(bot.Position, PlayerPosition, bot.Team)))
            {
                m_PlayerCallUntil = 0f;
                Pass(bot, m_Origin.Camera.transform.position + Vector3.down * 0.35f, m_PlayerStats);
                return;
            }

            if (BotBrain.ShouldShoot(distance, open, bot.Skill, held, clockLow))
            {
                var finish = BotBrain.ChooseFinish(distance, bot.Skill, fastBreak, Random.value);
                StartShot(bot, finish, BotBrain.ShotChance(bot.Skill, distance, open, finish), open < BotBrain.ContestDistance);
                return;
            }

            var receiver = BestReceiver(bot, false);
            var driving = Vector3.Dot(bot.Velocity, toRim.normalized) > 1.5f;
            // Drive and kick: the help came, the open man gets it.
            if (receiver.HasValue && BotBrain.ShouldKickOut(distance, open, driving, receiver.Value.open))
            {
                Pass(bot, receiver.Value.position, receiver.Value.stats);
                return;
            }
            if (receiver.HasValue && held > 0.5f && receiver.Value.open > open && Random.value < (fastBreak ? 0.45f : 0.3f))
            {
                Pass(bot, receiver.Value.position, receiver.Value.stats);
                return;
            }

            // Use a screen: go around the side of the screener, toward the rim.
            MatchBot screener = null;
            var defender = DefenderOf(bot.Stats);
            foreach (var mate in bot.Team == Team.Home ? m_Home : m_Away)
            {
                if (mate != bot && Time.time < mate.ScreenUntil && defender != null && (mate.Position - defender.Position).magnitude < 1.2f)
                    screener = mate;
            }
            if (screener != null)
            {
                var side = Flat(screener.Position - defender.Position);
                bot.Target = ClampToCourt(screener.Position + (side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.right) * 1.1f + toRim.normalized * 1.6f);
                return;
            }
            // Drive when the lane is open, push on a break, else probe on the perimeter.
            var range = BotBrain.Range(bot.Skill);
            if (fastBreak || LaneOpen(bot.Position, rim, bot.Team) || distance > range + 1f)
                bot.Target = rim - toRim.normalized * 1.0f;
            else
                bot.Target = ClampToCourt(rim - toRim.normalized * 5.5f + Vector3.Cross(Vector3.up, toRim.normalized) * Random.Range(-2.5f, 2.5f));
        }

        // ---------- Player placement and boards ----------

        void PlacePlayer(Vector3 floorSpot, Vector3 facing)
        {
            if (m_Origin == null || m_Origin.Camera == null)
                return;
            m_Origin.MatchOriginUpCameraForward(Vector3.up, Flat(facing).normalized);
            var head = m_Origin.Camera.transform.position;
            m_Origin.MoveCameraToWorldLocation(new Vector3(floorSpot.x, head.y, floorSpot.z));
        }

        /// <summary>A referee whistle: a trilled 2.8 kHz tone (used when the project has no whistle sound).</summary>
        static AudioClip MakeWhistle()
        {
            const int rate = 44100;
            const float length = 0.45f;
            var samples = new float[(int)(rate * length)];
            var phase = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = i / (float)rate;
                var freq = 2800f + Mathf.Sin(t * 2f * Mathf.PI * 32f) * 140f;
                phase += 2f * Mathf.PI * freq / rate;
                var env = Mathf.Clamp01(t / 0.015f) * Mathf.Clamp01((length - t) / 0.06f);
                samples[i] = Mathf.Sin(phase) * 0.35f * env;
            }
            var clip = AudioClip.Create("Whistle", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void Play(AudioClip clip)
        {
            if (clip != null && m_Audio != null)
                m_Audio.PlayOneShot(clip, 0.9f);
        }

        string JumboText()
        {
            var s = m_State;
            var clock = $"{(s.GameClock <= 10f ? "<color=#FF5A4A>" : "<color=#FFD54A>")}{MatchState.FormatClock(s.GameClock)}</color>";
            var period = Period();
            var poss = s.Possession == Team.Home ? "<color=#FFD54A><noparse>></noparse></color> " : "  ";
            var possAway = s.Possession == Team.Away ? " <color=#FFD54A><noparse><</noparse></color>" : "  ";
            if (m_Phase == Phase.Final)
            {
                var mvp = s.Mvp();
                return $"<size=90%><color=#FFD54A>{Loc.Get("match.final")}</color></size>\n" +
                       $"<size=150%><b><color=#FF8A3A>{s.Score(Team.Home)}</color> - <color=#5A9BFF>{s.Score(Team.Away)}</color></b></size>\n" +
                       $"<size=60%>{Loc.Get("match.mvp")} {mvp?.name}  {Line(mvp)}</size>\n" +
                       $"<size=55%>{Loc.Get("match.you")}: {Line(m_PlayerStats)}</size>";
            }
            return $"<size=70%>{Loc.Get("match.home")}  {period}  {Loc.Get("match.away")}</size>\n" +
                   $"<size=170%><b>{poss}<color=#FF8A3A>{s.Score(Team.Home)}</color>  <color=#5A9BFF>{s.Score(Team.Away)}</color>{possAway}</b></size>\n" +
                   $"<size=90%>{clock}</size>\n" +
                   $"<size=50%>{Loc.Get("match.fouls")} {s.TeamFouls(Team.Home)} - {s.TeamFouls(Team.Away)}   {m_Game?.ZoneText()}</size>";
        }

        string Period() => m_State.Quarter > m_State.settings.quarters ? Loc.Get("match.ot") : Loc.Format("match.quarter", m_State.Quarter);

        static string Line(PlayerStats p) => p == null ? "" :
            $"{p.points} {Loc.Get("match.pts")}  {p.rebounds} {Loc.Get("match.reb")}  {p.assists} {Loc.Get("match.ast")}";

        string BoardText()
        {
            var s = m_State;
            var shot = s.ShotClockOff || s.Possession == null ? "" : $"   {Loc.Get("match.shot")} {Mathf.CeilToInt(s.ShotClock - 1e-4f)}";
            return $"<color=#FFD54A>{Period()}  {MatchState.FormatClock(s.GameClock)}</color>{shot}\n" +
                   $"<size=150%><color=#FF8A3A>{Loc.Get("match.home")} {s.Score(Team.Home)}</color>  <color=#5A9BFF>{s.Score(Team.Away)} {Loc.Get("match.away")}</color></size>\n" +
                   $"<size=70%>{Loc.Get("match.you")}: {Line(m_PlayerStats)}   {m_Game?.ZoneText()}</size>";
        }
    }
}
