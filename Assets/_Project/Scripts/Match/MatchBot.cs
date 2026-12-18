using BasketArcade.Basketball;
using BasketArcade.Game;
using TMPro;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Match
{
    /// <summary>
    /// One AI player: a simple capsule body in team colours with a number, that runs, dribbles, passes, shoots,
    /// catches, rebounds and contests. The <see cref="MatchDirector"/> tells it where to go and what to do; the bot does
    /// the movement and ball handling. A held ball is kinematic in the bot's hand, so it can never be lost.
    /// </summary>
    public sealed class MatchBot : MonoBehaviour
    {
        public const float Height = 1.95f;
        public const float BodyRadius = 0.3f;
        static readonly Vector3 k_HandLocal = new Vector3(0.28f, 1.05f, 0.38f);

        public Team Team { get; private set; }
        public PlayerStats Stats { get; private set; }
        public float Speed { get; set; } = 4f;
        public float Skill { get; set; } = 0.5f;
        public Ball Ball { get; private set; }
        public bool HasBall => Ball != null;
        public Vector3 Target { get; set; }
        /// <summary>Where the bot looks (its man or the ball).</summary>
        public Vector3 LookAt { get; set; }
        /// <summary>Hands up to contest a shot.</summary>
        public bool Contesting { get; set; }
        /// <summary>Open and asking for the ball: right hand up and "HERE!" over the head.</summary>
        public bool CallingForBall { get; set; }

        TextMeshPro m_CallLabel;
        public float HeldSince { get; private set; }

        Transform m_LeftHand, m_RightHand;
        float m_DribblePhase;
        float m_JumpTime = -10f;
        Vector3 m_Velocity;

        public Vector3 Position => new Vector3(transform.position.x, 0f, transform.position.z);
        public Vector3 HandPoint => transform.TransformPoint(k_HandLocal) + Vector3.up * JumpOffset;
        public Vector3 ChestPoint => transform.position + Vector3.up * (1.25f + JumpOffset);
        float JumpOffset => Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01((Time.time - m_JumpTime) / 0.7f) * Mathf.PI)) * 0.6f;

        /// <summary>Builds a bot body: capsule, head, hands and a number on the back and front.</summary>
        public static MatchBot Create(Transform parent, Team team, int number, PlayerStats stats, Color colour, Material material)
        {
            var root = new GameObject($"Bot {team} #{number}");
            root.transform.SetParent(parent, false);
            var bot = root.AddComponent<MatchBot>();
            bot.Team = team;
            bot.Stats = stats;

            var body = Part(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0f, 0.92f, 0f), new Vector3(0.6f, 0.82f, 0.45f), material, colour);
            body.GetComponent<Collider>().enabled = true;
            Part(PrimitiveType.Sphere, "Head", root.transform, new Vector3(0f, 1.78f, 0f), Vector3.one * 0.26f, material, new Color(0.92f, 0.75f, 0.6f));
            bot.m_LeftHand = Part(PrimitiveType.Sphere, "Left Hand", root.transform, new Vector3(-0.32f, 1.0f, 0.2f), Vector3.one * 0.1f, material, new Color(0.92f, 0.75f, 0.6f)).transform;
            bot.m_RightHand = Part(PrimitiveType.Sphere, "Right Hand", root.transform, new Vector3(0.32f, 1.0f, 0.2f), Vector3.one * 0.1f, material, new Color(0.92f, 0.75f, 0.6f)).transform;
            if (Model != null)
                bot.UseModel(colour);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            foreach (var back in new[] { true, false })
            {
                var label = new GameObject(back ? "Number (back)" : "Number (front)").AddComponent<TextMeshPro>();
                label.transform.SetParent(root.transform, false);
                // TMP reads correctly when its forward points away from the viewer.
                label.transform.localPosition = new Vector3(0f, 1.2f, back ? -0.24f : 0.24f);
                label.transform.localRotation = back ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
                label.text = number.ToString();
                label.fontSize = 3f;
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.Center;
                label.color = Color.white;
                label.rectTransform.sizeDelta = new Vector2(0.5f, 0.4f);
            }
            return bot;
        }

        /// <summary>
        /// Ace's player model (Art/Characters/Bot/Player_Bot), set by the match director. When it is there the bots use
        /// it instead of the capsule: same size (scaled to <see cref="Height"/>), the jersey / shorts / team materials
        /// tinted in the team colour, and an Animator (if any) gets "Speed", "HasBall", "Contesting" and "Jump".
        /// </summary>
        public static GameObject Model;

        Animator m_Animator;
        GameObject m_ModelInstance;

        /// <summary>Material names that take the team colour.</summary>
        public static bool IsTeamMaterial(string name)
        {
            name = (name ?? "").ToLowerInvariant();
            return name.Contains("jersey") || name.Contains("shorts") || name.Contains("team") || name.Contains("uniform");
        }

        void UseModel(Color colour)
        {
            m_ModelInstance = Instantiate(Model, transform, false);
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
            var block = new MaterialPropertyBlock();
            foreach (var r in renderers)
            {
                var materials = r.sharedMaterials;
                for (var i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !IsTeamMaterial(materials[i].name))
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
        }

        void LateUpdate()
        {
            if (m_Animator == null || m_Animator.runtimeAnimatorController == null)
                return;
            SetIfPresent("Speed", m_Velocity.magnitude);
            SetIfPresent("HasBall", HasBall);
            SetIfPresent("Contesting", Contesting);
            SetIfPresent("Jump", JumpOffset > 0.02f);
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

        public void Jump() => m_JumpTime = Time.time;

        /// <summary>Moves toward <see cref="Target"/> at <see cref="Speed"/>, kept apart from <paramref name="avoid"/>.</summary>
        public void Move(float deltaTime, Vector3 separation)
        {
            var to = Target - Position;
            to.y = 0f;
            var desired = to.magnitude > 0.15f ? to.normalized * Mathf.Min(Speed, to.magnitude * 3f) : Vector3.zero;
            desired += separation;
            m_Velocity = Vector3.MoveTowards(m_Velocity, desired, 14f * deltaTime);
            var position = transform.position + m_Velocity * deltaTime;
            position.y = JumpOffset;
            transform.position = position;

            var look = LookAt - Position;
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f)
                look = m_Velocity;
            if (look.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 540f * deltaTime);

            // Hands up to contest, down to play.
            var up = Contesting ? 1f : 0f;
            if (m_LeftHand != null)
                m_LeftHand.localPosition = Vector3.Lerp(new Vector3(-0.32f, 1.0f, 0.2f), new Vector3(-0.28f, 2.25f, 0.15f), up);
            var rightUp = Contesting || CallingForBall ? 1f : 0f;
            if (m_RightHand != null && !HasBall)
                m_RightHand.localPosition = Vector3.Lerp(new Vector3(0.32f, 1.0f, 0.2f), new Vector3(0.28f, 2.25f, 0.15f), rightUp);
            UpdateCallLabel();

            if (HasBall)
                CarryBall(deltaTime);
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
                PlaceCallLabel(m_CallLabel, transform.position + Vector3.up * (Height + 0.45f + JumpOffset));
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
            HeldSince = Time.time;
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
        public void Launch(Vector3 velocity, Vector3 spin)
        {
            var ball = Ball;
            if (ball == null)
                return;
            Ball = null;
            var visual = ball.transform.Find("Visual");
            if (visual != null)
                visual.localPosition = Vector3.zero;
            var from = HandPoint + transform.forward * 0.1f + Vector3.up * 0.25f;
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
            if (visual != null)
            {
                if (speed > DribbleMath.MinSpeed || Time.time - HeldSince > 0.8f)
                {
                    m_DribblePhase = Mathf.Repeat(m_DribblePhase + DribbleMath.Frequency(Mathf.Max(1f, speed)) * deltaTime, 1f);
                    var lead = DribbleMath.Lead(hand, m_Velocity, transform.right);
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
