using System;
using BasketArcade.Basketball;
using BasketArcade.Game;
using TMPro;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;
using Object = UnityEngine.Object;

namespace BasketArcade.Match
{
    /// <summary>
    /// One AI player: Ace's player model (or a capsule body when there is none) in team colours with a number, that
    /// runs, dribbles, passes, shoots, lays up, dunks, catches, rebounds, boxes out and contests. The
    /// <see cref="MatchDirector"/> tells it where to go and what to do; the bot does the movement and ball handling and
    /// <see cref="BotPoser"/> animates the body. A held ball is kinematic in the bot's hand, so it can never be lost.
    /// </summary>
    public sealed class MatchBot : MonoBehaviour
    {
        public enum BotAction { None, Shoot, Layup, Dunk, Pass, Celebrate }

        public const float Height = 1.95f;
        public const float BodyRadius = 0.3f;
        static readonly Vector3 k_HandLocal = new Vector3(0.28f, 1.05f, 0.38f);

        /// <summary>The clock the bots and their animation use (snapshots and tests can set it).</summary>
        public static Func<float> Clock = () => Time.time;

        public Team Team { get; private set; }
        public PlayerStats Stats { get; private set; }
        public int Number { get; private set; }
        public float Speed { get; set; } = 4f;
        /// <summary>Multiplies <see cref="Speed"/> for a moment (sprints, close-outs, chop steps).</summary>
        public float SpeedScale { get; set; } = 1f;
        public float Skill { get; set; } = 0.5f;
        /// <summary>Seconds it takes to react to a new target (defence); 0 follows it at once.</summary>
        public float Reaction { get; set; }
        public Ball Ball { get; private set; }
        public bool HasBall => Ball != null;
        public Vector3 Target { get; set; }
        /// <summary>Where the bot looks (its man or the ball).</summary>
        public Vector3 LookAt { get; set; }
        /// <summary>Hands up to contest a shot.</summary>
        public bool Contesting { get; set; }
        /// <summary>Open and asking for the ball: right hand up and "HERE!" over the head.</summary>
        public bool CallingForBall { get; set; }
        /// <summary>In a defensive stance: low, wide, sliding, hands active.</summary>
        public bool Defending { get; set; }
        /// <summary>Back into the man, arms wide, waiting for the rebound.</summary>
        public bool BoxingOut { get; set; }
        /// <summary>A pass is coming: hands up in front of the chest.</summary>
        public bool CatchReady { get; set; }
        /// <summary>The dribbling hand: -1 left, +1 right (switches to protect the ball).</summary>
        public int BallSide { get; set; } = 1;

        /// <summary>Gathering for a shot, layup or dunk: the ball goes up to the set point, the release follows.</summary>
        public bool Shooting => m_ShotWindup && HasBall;
        /// <summary>The dip before the jump.</summary>
        public bool Gathering => Shooting && Clock() - m_ActionStart < 0.18f;
        public bool Dribbling { get; private set; }
        public BotAction Action { get; private set; }
        public float ActionTime => Clock() - m_ActionStart;
        /// <summary>Grins until then (after the team scores).</summary>
        public float GrinUntil { get; set; }
        /// <summary>The rim point the bot hangs on after a dunk, or null.</summary>
        public Vector3? HangPoint => Clock() < m_HangUntil ? m_HangPoint : (Vector3?)null;
        public bool Airborne => transform.position.y > 0.03f;
        public Vector3 Velocity => m_Velocity;
        public BotPoser Poser => m_Poser;
        public BotLooks Looks => m_Looks;
        /// <summary>Which of Ace's models (A, B, C as 0, 1, 2) the bot wears, or -1 for the capsule.</summary>
        public int Variant { get; private set; } = -1;

        // Off-ball memory, kept for the director.
        public float SpotSince { get; set; }
        public int Slot { get; set; } = -1;
        public float CutUntil { get; set; }
        public float ScreenUntil { get; set; }

        TextMeshPro m_CallLabel;
        public float HeldSince { get; private set; }

        Transform m_LeftHand, m_RightHand;
        float m_DribblePhase;
        float m_JumpTime = -10f, m_JumpHeight = 0.6f, m_JumpDuration = 0.7f;
        float m_HangUntil = -10f;
        Vector3 m_HangPoint;
        float m_ActionStart = -10f;
        bool m_ShotWindup;
        Vector3 m_Velocity;
        Vector3 m_ReactTarget;
        bool m_ReactInit;
        Vector3 m_HoldLocal = k_HandLocal;
        BotPoser m_Poser;
        BotLooks m_Looks;

        public Vector3 Position => new Vector3(transform.position.x, 0f, transform.position.z);
        public Vector3 HandPoint => transform.TransformPoint(m_HoldLocal);
        public Vector3 ChestPoint => transform.position + Vector3.up * 1.25f;
        /// <summary>The ball as you see it (bouncing while dribbling), or the hand point.</summary>
        public Vector3 BallVisualPosition
        {
            get
            {
                if (Ball == null)
                    return HandPoint;
                var visual = Ball.transform.Find("Visual");
                return visual != null ? visual.position : Ball.transform.position;
            }
        }
        /// <summary>What the head looks at: the look target at eye height (the rim when shooting).</summary>
        public Vector3 LookPoint { get; private set; }

        float JumpOffset
        {
            get
            {
                var now = Clock();
                if (now < m_HangUntil)
                    return m_JumpHeight;
                return Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01((now - m_JumpTime) / m_JumpDuration) * Mathf.PI)) * m_JumpHeight;
            }
        }

        /// <summary>
        /// Ace's player models (Art/Characters/Bot/Player_Bot_A/B/C), set by the match director. The bots wear them
        /// mixed across the teams instead of the capsule: same height, jersey and shorts in the team colour.
        /// </summary>
        public static GameObject[] Models;

        /// <summary>One model for every bot (older setups: Player_Bot.prefab). <see cref="Models"/> wins when set.</summary>
        public static GameObject Model;

        /// <summary>Which model a player wears, mixed so a team has different faces.</summary>
        public static int VariantFor(Team team, int number, int count) =>
            count <= 0 ? -1 : (number / 3 + (team == Team.Away ? 1 : 0)) % count;

        /// <summary>Builds a bot: Ace's model (or capsule, head and hands) and a number on the back and front.</summary>
        public static MatchBot Create(Transform parent, Team team, int number, PlayerStats stats, Color colour, Material material)
        {
            var root = new GameObject($"Bot {team} #{number}");
            root.transform.SetParent(parent, false);
            var bot = root.AddComponent<MatchBot>();
            bot.Team = team;
            bot.Stats = stats;
            bot.Number = number;

            var body = Part(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0f, 0.92f, 0f), new Vector3(0.6f, 0.82f, 0.45f), material, colour);
            body.GetComponent<Collider>().enabled = true;
            Part(PrimitiveType.Sphere, "Head", root.transform, new Vector3(0f, 1.78f, 0f), Vector3.one * 0.26f, material, new Color(0.92f, 0.75f, 0.6f));
            bot.m_LeftHand = Part(PrimitiveType.Sphere, "Left Hand", root.transform, new Vector3(-0.32f, 1.0f, 0.2f), Vector3.one * 0.1f, material, new Color(0.92f, 0.75f, 0.6f)).transform;
            bot.m_RightHand = Part(PrimitiveType.Sphere, "Right Hand", root.transform, new Vector3(0.32f, 1.0f, 0.2f), Vector3.one * 0.1f, material, new Color(0.92f, 0.75f, 0.6f)).transform;
            var models = Models != null && Models.Length > 0 ? Models : Model != null ? new[] { Model } : null;
            if (models != null)
            {
                var variant = VariantFor(team, number, models.Length);
                if (models[variant] != null)
                    bot.UseModel(models[variant], variant, colour);
            }
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            var chest = bot.m_Poser != null ? bot.m_Poser.Chest : null;
            foreach (var back in new[] { true, false })
            {
                var label = new GameObject(back ? "Number (back)" : "Number (front)").AddComponent<TextMeshPro>();
                label.transform.SetParent(root.transform, false);
                // TMP reads correctly when its forward points away from the viewer.
                label.transform.localRotation = back ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                label.text = number.ToString();
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.Center;
                label.color = Color.white;
                if (chest != null)
                {
                    // On the jersey, riding the chest bone so it moves with the body.
                    var y = root.transform.InverseTransformPoint(chest.position).y - 0.02f;
                    label.transform.localPosition = new Vector3(0f, y, back ? -0.155f : 0.165f);
                    label.fontSize = back ? 2.2f : 1.5f;
                    label.rectTransform.sizeDelta = new Vector2(0.34f, 0.3f);
                    label.transform.SetParent(chest, true);
                }
                else
                {
                    label.transform.localPosition = new Vector3(0f, 1.2f, back ? -0.24f : 0.24f);
                    label.fontSize = 3f;
                    label.rectTransform.sizeDelta = new Vector2(0.5f, 0.4f);
                }
            }
            return bot;
        }

        Animator m_Animator;
        GameObject m_ModelInstance;

        /// <summary>Material names that take the team colour (models without the tint mask).</summary>
        public static bool IsTeamMaterial(string name)
        {
            name = (name ?? "").ToLowerInvariant();
            return name.Contains("jersey") || name.Contains("shorts") || name.Contains("team") || name.Contains("uniform");
        }

        void UseModel(GameObject model, int variant, Color colour)
        {
            Variant = variant;
            m_ModelInstance = Instantiate(model, transform, false);
            m_ModelInstance.name = "Model";
            m_ModelInstance.transform.localPosition = Vector3.zero;
            m_ModelInstance.transform.localRotation = Quaternion.identity;
            var renderers = m_ModelInstance.GetComponentsInChildren<Renderer>(true);
            var bounds = new Bounds();
            var first = true;
            foreach (var r in renderers)
            {
                if (first) { bounds = r.bounds; first = false; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!first && bounds.size.y > 0.1f)
                m_ModelInstance.transform.localScale *= Height / bounds.size.y;

            m_Looks = m_ModelInstance.GetComponentInChildren<BotLooks>();
            if (m_Looks != null)
                m_Looks.Apply(colour);
            var block = new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                var materials = r.sharedMaterials;
                for (var i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || BotLooks.UsesTintMask(materials[i]) || !IsTeamMaterial(materials[i].name))
                        continue;
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_BaseColor", colour);
                    block.SetColor("_Color", colour);
                    r.SetPropertyBlock(block, i);
                }
                foreach (var c in r.GetComponents<Collider>())
                    c.enabled = false;
            }
            // The capsule stays as the (invisible) collider; head and hand spheres are hidden.
            foreach (var part in new[] { "Body", "Head", "Left Hand", "Right Hand" })
            {
                var t = transform.Find(part);
                if (t != null && t.TryGetComponent<Renderer>(out var renderer))
                    renderer.enabled = false;
            }
            m_Animator = m_ModelInstance.GetComponentInChildren<Animator>();
            if (m_Animator != null)
                m_Animator.applyRootMotion = false;
            m_Poser = BotPoser.Attach(this, m_ModelInstance);
        }

        void LateUpdate()
        {
            if (m_Animator == null || m_Animator.runtimeAnimatorController == null)
                return;
            SetIfPresent("Speed", m_Velocity.magnitude);
            SetIfPresent("HasBall", HasBall);
            SetIfPresent("Contesting", Contesting);
            SetIfPresent("Defending", Defending);
            SetIfPresent("Jump", JumpOffset > 0.02f);
            SetIfPresent("Shooting", Shooting);
            SetIfPresent("Hanging", HangPoint.HasValue);
        }

        void SetIfPresent(string name, float value)
        {
            foreach (var p in m_Animator.parameters)
                if (p.name == name && p.type == AnimatorControllerParameterType.Float) { m_Animator.SetFloat(name, value); return; }
        }

        void SetIfPresent(string name, bool value)
        {
            foreach (var p in m_Animator.parameters)
                if (p.name == name && p.type == AnimatorControllerParameterType.Bool) { m_Animator.SetBool(name, value); return; }
        }

        void Trigger(string name)
        {
            if (m_Animator == null || m_Animator.runtimeAnimatorController == null)
                return;
            foreach (var p in m_Animator.parameters)
                if (p.name == name && p.type == AnimatorControllerParameterType.Trigger) { m_Animator.SetTrigger(name); return; }
        }

        static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material, Color colour)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
                collider.enabled = false;
            var renderer = go.GetComponent<Renderer>();
            if (material != null)
            {
                renderer.sharedMaterial = material;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", colour);
                renderer.SetPropertyBlock(block);
            }
            return go;
        }

        /// <summary>Jumps <paramref name="height"/> metres for <paramref name="duration"/> seconds (contests, shots, dunks).</summary>
        public void Jump(float height = 0.6f, float duration = 0.7f)
        {
            if (HangPoint.HasValue)
                return;
            m_JumpTime = Clock();
            m_JumpHeight = height;
            m_JumpDuration = duration;
            Trigger("JumpTrigger");
        }

        /// <summary>Hangs on the rim at <paramref name="rimPoint"/> for a moment, then drops (after a dunk).</summary>
        public void Hang(Vector3 rimPoint, float seconds)
        {
            var now = Clock();
            m_HangPoint = rimPoint;
            m_HangUntil = now + seconds;
            // Hanging height: hands on the rim. The drop afterwards follows the second half of a jump.
            var reach = m_Poser != null ? m_Poser.Reach - 0.05f : Height + 0.3f;
            m_JumpHeight = Mathf.Clamp(rimPoint.y - reach, 0.3f, 1.2f);
            m_JumpDuration = 0.8f;
            m_JumpTime = m_HangUntil - m_JumpDuration * 0.5f;
        }

        /// <summary>Starts an animated action (the poser and an Animator, if any, play it).</summary>
        public void BeginAction(BotAction action)
        {
            Action = action;
            m_ActionStart = Clock();
            m_ShotWindup = false;
            Trigger(action.ToString());
        }

        /// <summary>Gathers for a shot, layup or dunk: the ball goes up to the set point while the jump starts.</summary>
        public void BeginShot(BotAction kind)
        {
            BeginAction(kind);
            m_ShotWindup = true;
        }

        /// <summary>Where the ball sits in the hands, in the bot's space, for what it is doing.</summary>
        Vector3 HoldLocal()
        {
            var side = BallSide >= 0 ? 1f : -1f;
            if (m_ShotWindup)
            {
                var t = Mathf.Clamp01(ActionTime / 0.3f);
                switch (Action)
                {
                    case BotAction.Dunk: return Vector3.Lerp(new Vector3(0f, 1.25f, 0.3f), new Vector3(0f, 2.35f, 0.42f), t);
                    case BotAction.Layup: return Vector3.Lerp(new Vector3(side * 0.15f, 1.3f, 0.3f), new Vector3(side * 0.2f, 2.25f, 0.38f), t);
                    default: return Vector3.Lerp(new Vector3(side * 0.1f, 1.3f, 0.32f), new Vector3(side * 0.1f, 2.0f, 0.2f), t);
                }
            }
            return new Vector3(k_HandLocal.x * side, k_HandLocal.y, k_HandLocal.z);
        }

        /// <summary>Moves toward <see cref="Target"/> at <see cref="Speed"/>, kept apart from others by <paramref name="separation"/>.</summary>
        public void Move(float deltaTime, Vector3 separation)
        {
            if (!m_ReactInit || Reaction <= 0f)
            {
                m_ReactTarget = Target;
                m_ReactInit = true;
            }
            else
            {
                m_ReactTarget = Vector3.Lerp(m_ReactTarget, Target, 1f - Mathf.Exp(-deltaTime / Reaction));
            }
            var hanging = HangPoint.HasValue;
            var to = m_ReactTarget - Position;
            to.y = 0f;
            var speed = Speed * Mathf.Max(0.1f, SpeedScale);
            var desired = to.magnitude > 0.15f ? to.normalized * Mathf.Min(speed, to.magnitude * 3f) : Vector3.zero;
            if (Shooting && Action == BotAction.Shoot)
                desired = Vector3.zero; // a set jump shot goes straight up
            if (hanging)
                desired = Vector3.zero;
            else
                desired += separation;
            // In the air you keep your momentum.
            var accel = Airborne ? 2f : 14f;
            m_Velocity = Vector3.MoveTowards(m_Velocity, desired, accel * deltaTime);
            var position = transform.position + m_Velocity * deltaTime;
            position.y = JumpOffset;
            transform.position = position;

            var look = LookAt - Position;
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f)
                look = m_Velocity;
            if (look.sqrMagnitude > 0.01f && !hanging)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 540f * deltaTime);
            LookPoint = new Vector3(LookAt.x, Shooting || HangPoint.HasValue ? 3.05f : 1.55f, LookAt.z);


            // Hands up to contest, down to play (capsule bots; Ace's models are posed by the BotPoser).
            var up = Contesting ? 1f : 0f;
            if (m_LeftHand != null)
                m_LeftHand.localPosition = Vector3.Lerp(new Vector3(-0.32f, 1.0f, 0.2f), new Vector3(-0.28f, 2.25f, 0.15f), up);
            var rightUp = Contesting || CallingForBall ? 1f : 0f;
            if (m_RightHand != null && !HasBall)
                m_RightHand.localPosition = Vector3.Lerp(new Vector3(0.32f, 1.0f, 0.2f), new Vector3(0.28f, 2.25f, 0.15f), rightUp);
            UpdateCallLabel();

            m_HoldLocal = HasBall ? Vector3.MoveTowards(m_HoldLocal, HoldLocal(), 9f * deltaTime) : HoldLocal();
            if (HasBall)
                CarryBall(deltaTime);
            else
                Dribbling = false;
        }

        public float MoveSpeed => m_Velocity.magnitude;

        void UpdateCallLabel()
        {
            var show = CallingForBall && !HasBall;
            if (show && m_CallLabel == null)
                m_CallLabel = MakeCallLabel(transform, "Call (HERE!)");
            if (m_CallLabel == null)
                return;
            m_CallLabel.enabled = show;
            if (show)
                PlaceCallLabel(m_CallLabel, transform.position + Vector3.up * (Height + 0.45f));
        }

        /// <summary>The "HERE!" bubble used by the bots and the player: bold, yellow, faces the camera.</summary>
        public static TextMeshPro MakeCallLabel(Transform parent, string name)
        {
            var label = new GameObject(name).AddComponent<TextMeshPro>();
            label.transform.SetParent(parent, false);
            label.fontSize = 3.2f;
            label.fontStyle = FontStyles.Bold | FontStyles.Italic;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color(1f, 0.86f, 0.2f);
            label.rectTransform.sizeDelta = new Vector2(1.6f, 0.5f);
            label.enabled = false;
            return label;
        }

        /// <summary>Puts a call bubble at <paramref name="position"/> facing the camera, with a little bounce.</summary>
        public static void PlaceCallLabel(TextMeshPro label, Vector3 position)
        {
            var text = UI.Loc.Get("match.here");
            if (label.text != text)
            {
                label.text = text;
                UI.JapaneseFont.Apply(label.gameObject);
            }
            var bounce = Mathf.Abs(Mathf.Sin(Time.time * 7f)) * 0.06f;
            label.transform.position = position + Vector3.up * bounce;
            var cam = Camera.main;
            if (cam != null)
                label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position, Vector3.up);
        }

        /// <summary>Takes the ball: kinematic in the hand, not grabbable by the player (no reach-in steals).</summary>
        public void TakeBall(Ball ball)
        {
            if (ball == null)
                return;
            Ball = ball;
            HeldSince = Clock();
            m_ShotWindup = false;
            m_HoldLocal = HoldLocal();
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            if (grab != null)
            {
                grab.ForceRelease();
                grab.enabled = false;
            }
            if (!ball.Body.isKinematic)
            {
                ball.Body.linearVelocity = Vector3.zero;
                ball.Body.angularVelocity = Vector3.zero;
            }
            ball.Body.isKinematic = true;
            CarryBall(0f);
        }

        /// <summary>Lets go of the ball with a velocity (shot or pass) and makes it grabbable again.</summary>
        public void Launch(Vector3 velocity, Vector3 spin) => Launch(velocity, spin, HandPoint + transform.forward * 0.1f + Vector3.up * 0.25f);

        /// <summary>Lets go of the ball from <paramref name="from"/> (a dunk puts it over the rim).</summary>
        public void Launch(Vector3 velocity, Vector3 spin, Vector3 from)
        {
            var ball = Ball;
            if (ball == null)
                return;
            Ball = null;
            Dribbling = false;
            m_ShotWindup = false;
            var visual = ball.transform.Find("Visual");
            if (visual != null)
                visual.localPosition = Vector3.zero;
            ball.Body.isKinematic = false;
            ball.Body.position = from;
            ball.transform.position = from;
            var grab = ball.GetComponent<BasketballGrabInteractable>();
            if (grab != null)
                grab.enabled = true;
            ball.ApplyRelease(new ReleaseResult(velocity, spin, velocity.magnitude, false, false, true));
            if (m_RightHand != null)
                m_RightHand.localPosition = new Vector3(0.32f, 1.0f, 0.2f);
        }

        /// <summary>Drops the ball where it is (out of bounds, violations).</summary>
        public void LoseBall() => Launch(Vector3.down * 0.5f, Vector3.zero);

        void CarryBall(float deltaTime)
        {
            var ball = Ball;
            var hand = HandPoint;
            ball.Body.position = hand;
            ball.transform.position = hand;
            // Auto dribble like the player: the look bounces, the real ball stays in the hand.
            var visual = ball.transform.Find("Visual");
            var speed = m_Velocity.magnitude;
            Dribbling = false;
            if (visual != null)
            {
                if (!m_ShotWindup && (speed > DribbleMath.MinSpeed || Clock() - HeldSince > 0.8f))
                {
                    Dribbling = true;
                    m_DribblePhase = Mathf.Repeat(m_DribblePhase + DribbleMath.Frequency(Mathf.Max(1f, speed)) * deltaTime, 1f);
                    var lead = DribbleMath.Lead(hand, m_Velocity, transform.right * (BallSide >= 0 ? 1f : -1f));
                    var radius = ball.Collider != null ? ball.Collider.radius : 0.12f;
                    visual.position = new Vector3(lead.x, DribbleMath.Height(m_DribblePhase, hand.y, 0f, radius), lead.z);
                }
                else
                {
                    visual.localPosition = Vector3.zero;
                }
            }
            if (m_RightHand != null)
                m_RightHand.position = (visual != null ? visual.position : hand) + Vector3.up * 0.13f;
        }
    }
}
