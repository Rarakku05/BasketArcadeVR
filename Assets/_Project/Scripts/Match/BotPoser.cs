using UnityEngine;

namespace BasketArcade.Match
{
    /// <summary>
    /// Procedural animation for Ace's player models: it poses the 21 bones every frame from what the bot is doing, so
    /// the bots run, dribble, shoot, dunk and defend without any animation clips. Legs: a speed-synced stride with
    /// two-bone IK to the feet (side steps when they slide on defence). Arms: two-bone IK to hand targets (the ball
    /// while dribbling, the set point when shooting, the rim on a dunk, hands up to contest or call for the ball).
    /// Spine leans with speed, hips drop in a defensive stance, the head looks at the bot's target.
    /// When the model's Animator has a controller (clips Ace adds later), this steps aside.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BotPoser : MonoBehaviour
    {
        sealed class Bone
        {
            public Transform t;
            public Quaternion restRel;  // rotation relative to the bot root, in the bind (T) pose
            public Vector3 restPos;     // position in the bot root's space, in the bind pose
        }

        public MatchBot Bot { get; private set; }
        public bool Ready { get; private set; }

        Transform m_Root;
        Animator m_Animator;
        BotLooks m_Looks;
        Bone m_Hips, m_Spine, m_Chest, m_Neck, m_Head;
        readonly Bone[] m_Shoulder = new Bone[2], m_Upper = new Bone[2], m_Lower = new Bone[2], m_Hand = new Bone[2];
        readonly Bone[] m_Thigh = new Bone[2], m_Shin = new Bone[2], m_Foot = new Bone[2], m_Toes = new Bone[2];
        readonly Vector3[] m_HandTarget = new Vector3[2];
        float m_Phase, m_MoveWeight, m_Crouch;
        Quaternion m_HeadLook = Quaternion.identity;
        bool m_HandsInit;

        /// <summary>Side index: 0 left, 1 right; sign: -1 left, +1 right.</summary>
        static float Sign(int side) => side == 0 ? -1f : 1f;

        // Blender bone names of Ace's rig, and the humanoid bones they map to.
        static readonly (string name, HumanBodyBones bone)[] k_Map =
        {
            ("Hips", HumanBodyBones.Hips), ("Spine", HumanBodyBones.Spine), ("Chest", HumanBodyBones.Chest),
            ("Neck", HumanBodyBones.Neck), ("Head", HumanBodyBones.Head),
            ("Shoulder.L", HumanBodyBones.LeftShoulder), ("UpperArm.L", HumanBodyBones.LeftUpperArm),
            ("LowerArm.L", HumanBodyBones.LeftLowerArm), ("Hand.L", HumanBodyBones.LeftHand),
            ("Shoulder.R", HumanBodyBones.RightShoulder), ("UpperArm.R", HumanBodyBones.RightUpperArm),
            ("LowerArm.R", HumanBodyBones.RightLowerArm), ("Hand.R", HumanBodyBones.RightHand),
            ("UpperLeg.L", HumanBodyBones.LeftUpperLeg), ("LowerLeg.L", HumanBodyBones.LeftLowerLeg),
            ("Foot.L", HumanBodyBones.LeftFoot), ("Toes.L", HumanBodyBones.LeftToes),
            ("UpperLeg.R", HumanBodyBones.RightUpperLeg), ("LowerLeg.R", HumanBodyBones.RightLowerLeg),
            ("Foot.R", HumanBodyBones.RightFoot), ("Toes.R", HumanBodyBones.RightToes),
        };

        /// <summary>Finds a bone of the rig by its Blender name ("UpperArm.L", also "UpperArm_L"), else through the humanoid avatar.</summary>
        public static Transform FindBone(Transform model, string name, Animator animator = null)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name || t.name.Replace('_', '.') == name)
                    return t;
            }
            if (animator != null && animator.isHuman)
            {
                foreach (var (n, bone) in k_Map)
                    if (n == name)
                        return animator.GetBoneTransform(bone);
            }
            return null;
        }

        /// <summary>Adds the poser to a bot's model (in its bind pose). Null when the rig is not one it knows.</summary>
        public static BotPoser Attach(MatchBot bot, GameObject model)
        {
            var poser = model.AddComponent<BotPoser>();
            poser.Init(bot);
            if (poser.Ready)
                return poser;
            DestroyImmediate(poser);
            return null;
        }

        void Init(MatchBot bot)
        {
            Bot = bot;
            m_Root = bot.transform;
            m_Animator = GetComponentInChildren<Animator>();
            m_Looks = GetComponentInChildren<BotLooks>();
            Bone Get(string name)
            {
                var t = FindBone(transform, name, m_Animator);
                return t == null ? null : new Bone
                {
                    t = t,
                    restRel = Quaternion.Inverse(m_Root.rotation) * t.rotation,
                    restPos = m_Root.InverseTransformPoint(t.position),
                };
            }
            m_Hips = Get("Hips"); m_Spine = Get("Spine"); m_Chest = Get("Chest"); m_Neck = Get("Neck"); m_Head = Get("Head");
            var sides = new[] { "L", "R" };
            for (var s = 0; s < 2; s++)
            {
                m_Shoulder[s] = Get("Shoulder." + sides[s]); m_Upper[s] = Get("UpperArm." + sides[s]);
                m_Lower[s] = Get("LowerArm." + sides[s]); m_Hand[s] = Get("Hand." + sides[s]);
                m_Thigh[s] = Get("UpperLeg." + sides[s]); m_Shin[s] = Get("LowerLeg." + sides[s]);
                m_Foot[s] = Get("Foot." + sides[s]); m_Toes[s] = Get("Toes." + sides[s]);
            }
            Ready = m_Hips != null && m_Spine != null && m_Chest != null && m_Head != null &&
                    m_Upper[0] != null && m_Lower[0] != null && m_Hand[0] != null && m_Upper[1] != null && m_Lower[1] != null && m_Hand[1] != null &&
                    m_Thigh[0] != null && m_Shin[0] != null && m_Foot[0] != null && m_Thigh[1] != null && m_Shin[1] != null && m_Foot[1] != null;
        }

        /// <summary>The bone transform of a humanoid bone of this rig (tests and the number labels).</summary>
        public Transform Chest => m_Chest?.t;
        public Transform HandBone(int side) => m_Hand[side]?.t;
        public Transform FootBone(int side) => m_Foot[side]?.t;
        public Transform HeadBone => m_Head?.t;

        /// <summary>Rest heights (bot space, metres): shoulders and head top.</summary>
        float ShoulderY => m_Upper[1].restPos.y;
        float HeadY => m_Head.restPos.y;
        /// <summary>How high the hands reach straight up (bot space, standing).</summary>
        public float Reach => ShoulderY + ArmLength(1);
        float ArmLength(int s) => (m_Lower[s].restPos - m_Upper[s].restPos).magnitude + (m_Hand[s].restPos - m_Lower[s].restPos).magnitude;

        void LateUpdate()
        {
            if (!Ready || Bot == null)
                return;
            if (m_Animator != null && m_Animator.runtimeAnimatorController != null)
                return; // Ace's clips drive the model
            Pose(Time.deltaTime);
        }

        /// <summary>Poses the bones for this frame. Public so edit-mode snapshots and tests can pose a bot.</summary>
        public void Pose(float dt)
        {
            if (!Ready || Bot == null)
                return;
            var rootRot = m_Root.rotation;
            var now = MatchBot.Clock();
            var velocity = Bot.Velocity;
            velocity.y = 0f;
            var local = Quaternion.Inverse(rootRot) * velocity;
            var speed = local.magnitude;
            var airborne = Bot.Airborne;
            var hanging = Bot.HangPoint.HasValue;
            var action = Bot.Action;
            var actionTime = Bot.ActionTime;
            var smooth = 1f - Mathf.Exp(-dt * 14f);

            // ---------- Gait ----------
            var stepLength = 0.42f + 0.11f * speed;
            if (!airborne)
                m_Phase = Mathf.Repeat(m_Phase + speed * dt / (2f * stepLength), 1f);
            m_MoveWeight = Mathf.MoveTowards(m_MoveWeight, Mathf.Clamp01(speed / 1.2f), dt * 5f);
            var moveDir = speed > 0.05f ? local / speed : Vector3.forward;

            var crouch = Bot.Defending ? 0.17f : Bot.BoxingOut ? 0.2f : Bot.HasBall ? 0.08f : 0.04f;
            crouch += m_MoveWeight * 0.05f;
            if (Bot.Gathering)
                crouch = 0.16f; // dip before the jump
            if (airborne)
                crouch = 0.02f;
            m_Crouch = Mathf.MoveTowards(m_Crouch, crouch, dt * 1.2f);
            var bob = (airborne ? 0f : (Mathf.Abs(Mathf.Cos(m_Phase * Mathf.PI * 2f)) - 0.5f) * 0.05f * m_MoveWeight) +
                      Mathf.Sin(now * 1.7f + Bot.GetInstanceID()) * 0.006f; // breathing

            // ---------- Hips and spine ----------
            var leanAngle = m_MoveWeight * (4f + speed * 2.6f) + (Bot.Defending ? 14f : 0f) + (Bot.BoxingOut ? 18f : 0f) +
                            (Bot.HasBall && !Bot.Shooting ? 6f : 0f) - (Bot.Shooting || hanging ? 6f : 0f);
            var leanAxis = Vector3.Cross(Vector3.up, Bot.Defending || speed < 0.3f ? Vector3.forward : moveDir);
            if (leanAxis.sqrMagnitude < 1e-4f)
                leanAxis = Vector3.right;
            var lean = Quaternion.AngleAxis(leanAngle, leanAxis.normalized);
            var swing = Mathf.Sin(m_Phase * Mathf.PI * 2f) * m_MoveWeight;
            var hipYaw = swing * 9f;

            m_Hips.t.position = m_Root.TransformPoint(m_Hips.restPos + Vector3.down * m_Crouch + Vector3.up * bob);
            var wHips = Char(rootRot, Quaternion.AngleAxis(leanAngle * 0.35f, leanAxis.normalized) * Quaternion.Euler(0f, hipYaw, 0f));
            Set(m_Hips, wHips, rootRot);
            var wSpine = Char(rootRot, Quaternion.Slerp(Quaternion.identity, lean, 0.7f) * Quaternion.Euler(0f, hipYaw * 0.2f, 0f));
            Set(m_Spine, wSpine, rootRot);
            var chestTwist = -swing * 11f + (Bot.Shooting ? -8f * Bot.BallSide : 0f);
            var wChest = Char(rootRot, lean * Quaternion.Euler(0f, chestTwist, 0f));
            Set(m_Chest, wChest, rootRot);

            // ---------- Head ----------
            var eye = m_Head.t.position;
            var lookPoint = Bot.LookPoint;
            var toLook = Quaternion.Inverse(rootRot) * (lookPoint - eye);
            var yaw = Mathf.Clamp(Mathf.Atan2(toLook.x, toLook.z) * Mathf.Rad2Deg, -75f, 75f);
            var flat = new Vector2(toLook.x, toLook.z).magnitude;
            var pitch = Mathf.Clamp(Mathf.Atan2(-toLook.y, Mathf.Max(0.05f, flat)) * Mathf.Rad2Deg, -40f, 35f);
            m_HeadLook = Quaternion.Slerp(m_HeadLook, Quaternion.Euler(pitch, yaw, 0f), smooth);
            if (m_Neck != null)
                Set(m_Neck, Char(rootRot, Quaternion.Slerp(lean, m_HeadLook, 0.4f)), rootRot);
            Set(m_Head, Char(rootRot, m_HeadLook), rootRot);

            // ---------- Legs ----------
            var ankleY = m_Foot[1].restPos.y;
            for (var s = 0; s < 2; s++)
            {
                var sign = Sign(s);
                Vector3 foot;
                var footPitch = 0f;
                if (hanging || airborne)
                {
                    // Knees up a little in the air; legs hang when on the rim.
                    var tuck = hanging ? 0.02f : 0.16f;
                    foot = new Vector3(sign * 0.12f, ankleY + tuck + (s == 1 ? 0.06f : 0f), hanging ? 0.02f : -0.05f);
                    footPitch = 25f;
                }
                else
                {
                    var p = Mathf.Repeat(m_Phase + (s == 1 ? 0.5f : 0f), 1f);
                    float along, lift;
                    if (p < 0.5f)
                    {
                        along = Mathf.Lerp(0.5f, -0.5f, p / 0.5f);
                        lift = 0f;
                    }
                    else
                    {
                        var q = (p - 0.5f) / 0.5f;
                        along = Mathf.Lerp(-0.5f, 0.5f, q * q * (3f - 2f * q));
                        lift = Mathf.Sin(q * Mathf.PI) * (0.06f + 0.025f * speed);
                    }
                    var width = Bot.Defending ? 0.27f : Bot.BoxingOut ? 0.25f : 0.13f;
                    var idle = new Vector3(sign * width, ankleY, (Bot.Defending ? -0.06f : 0.03f) * sign);
                    var walking = new Vector3(sign * 0.11f, ankleY, 0f) + moveDir * (along * stepLength) + Vector3.up * lift;
                    foot = Vector3.Lerp(idle, walking, m_MoveWeight);
                    footPitch = -lift * 120f;
                }
                var target = m_Root.TransformPoint(foot);
                var hip = m_Thigh[s].t.position;
                var pole = hip + rootRot * new Vector3(sign * 0.25f, 0f, 1f);
                var wThigh = Limb(m_Thigh[s], m_Shin[s], m_Foot[s], hip, target, pole, wHips, rootRot, out var wShin);
                Set(m_Thigh[s], wThigh, rootRot);
                Set(m_Shin[s], wShin, rootRot);
                var footYaw = Quaternion.Euler(footPitch, sign * 6f, 0f);
                var wFoot = Char(rootRot, footYaw);
                Set(m_Foot[s], wFoot, rootRot);
                if (m_Toes[s] != null)
                    Set(m_Toes[s], wFoot, rootRot);
            }

            // ---------- Arms ----------
            var direct = PickHandTargets(dt, now, action, actionTime, swing, hanging, out var poleOut, out var poleDown);
            for (var s = 0; s < 2; s++)
            {
                var sign = Sign(s);
                var raise = Mathf.Clamp01((m_HandTarget[s].y - ShoulderY) / 0.5f);
                var wShoulder = wChest * Quaternion.AngleAxis(-sign * 18f * raise, rootRot * Vector3.forward);
                if (m_Shoulder[s] != null)
                    Set(m_Shoulder[s], wShoulder, rootRot);
                var shoulder = m_Upper[s].t.position;
                var target = direct[s] ?? m_Root.TransformPoint(m_HandTarget[s]);
                var pole = shoulder + rootRot * new Vector3(sign * poleOut, -poleDown, -0.45f);
                var wUpper = Limb(m_Upper[s], m_Lower[s], m_Hand[s], shoulder, target, pole, wShoulder, rootRot, out var wLower);
                Set(m_Upper[s], wUpper, rootRot);
                Set(m_Lower[s], wLower, rootRot);
                Set(m_Hand[s], wLower, rootRot);
            }

            // ---------- Face ----------
            if (m_Looks != null)
                m_Looks.SetExpression(Expression(now, action, actionTime));
        }

        /// <summary>The face for what the bot is doing: grin after a basket, determined with the ball, focused on defence.</summary>
        BotLooks.Expression Expression(float now, MatchBot.BotAction action, float actionTime)
        {
            if ((action == MatchBot.BotAction.Celebrate && actionTime < 2f) || now < Bot.GrinUntil)
                return BotLooks.Expression.Grin;
            if (Bot.HasBall || Bot.Shooting || ((action == MatchBot.BotAction.Dunk || action == MatchBot.BotAction.Layup) && actionTime < 1f))
                return BotLooks.Expression.Determined;
            if (Bot.Defending || Bot.Contesting || Bot.BoxingOut)
                return BotLooks.Expression.Focus;
            return BotLooks.Expression.Neutral;
        }

        /// <summary>
        /// Sets <see cref="m_HandTarget"/> (bot space, smoothed) for this frame; hands that follow something in the world
        /// (the ball, the rim) come back as world points instead.
        /// </summary>
        Vector3?[] PickHandTargets(float dt, float now, MatchBot.BotAction action, float actionTime, float swing, bool hanging,
            out float poleOut, out float poleDown)
        {
            var direct = new Vector3?[2];
            var desired = new Vector3[2];
            var sy = ShoulderY;
            var hy = HeadY;
            var side = Bot.BallSide; // the ball hand: -1 left, +1 right
            var ball = side > 0 ? 1 : 0;
            var other = 1 - ball;
            poleOut = 0.55f;
            poleDown = 0.6f;
            var instant = false;

            if (hanging)
            {
                var rim = Bot.HangPoint.Value;
                var right = m_Root.right;
                direct[0] = rim - right * 0.2f;
                direct[1] = rim + right * 0.2f;
                poleOut = 0.8f; poleDown = -0.2f;
            }
            else if (Bot.HasBall)
            {
                var ballPos = Bot.BallVisualPosition;
                if (Bot.Shooting)
                {
                    // Set point: shooting hand under the ball, guide hand on its side.
                    direct[ball] = ballPos + Vector3.down * 0.11f - m_Root.forward * 0.04f;
                    direct[other] = ballPos - m_Root.right * side * 0.13f;
                    poleOut = 0.35f; poleDown = 0.5f;
                }
                else if (Bot.Dribbling)
                {
                    direct[ball] = ballPos + Vector3.up * 0.14f;
                    desired[other] = new Vector3(-side * 0.33f, sy - 0.3f, 0.34f); // arm bar to protect the ball
                }
                else
                {
                    direct[0] = ballPos - m_Root.right * 0.14f;
                    direct[1] = ballPos + m_Root.right * 0.14f;
                    poleOut = 0.45f;
                }
            }
            else if ((action == MatchBot.BotAction.Shoot || action == MatchBot.BotAction.Layup || action == MatchBot.BotAction.Dunk) && actionTime < 0.75f)
            {
                // Follow-through: the shooting arm stays up, wrist toward the rim.
                if (action == MatchBot.BotAction.Layup)
                {
                    desired[ball] = new Vector3(side * 0.16f, hy + 0.62f, 0.32f);
                    desired[other] = new Vector3(-side * 0.3f, sy - 0.2f, 0.25f);
                }
                else if (action == MatchBot.BotAction.Dunk)
                {
                    desired[0] = new Vector3(-0.2f, hy + 0.55f, 0.4f);
                    desired[1] = new Vector3(0.2f, hy + 0.55f, 0.4f);
                }
                else
                {
                    desired[ball] = new Vector3(side * 0.1f, hy + 0.5f, 0.36f);
                    desired[other] = new Vector3(-side * 0.16f, hy + 0.28f, 0.26f);
                }
                poleOut = 0.4f; poleDown = 0.2f;
            }
            else if (action == MatchBot.BotAction.Pass && actionTime < 0.4f)
            {
                var reach = Mathf.Clamp01(actionTime / 0.12f);
                desired[0] = new Vector3(-0.16f, sy - 0.12f, Mathf.Lerp(0.3f, 0.66f, reach));
                desired[1] = new Vector3(0.16f, sy - 0.12f, Mathf.Lerp(0.3f, 0.66f, reach));
                instant = true;
            }
            else if (action == MatchBot.BotAction.Celebrate && actionTime < 1.8f)
            {
                var pump = Mathf.Abs(Mathf.Sin(actionTime * 9f)) * 0.12f;
                desired[1] = new Vector3(0.22f, hy + 0.28f + pump, 0.08f);
                desired[0] = Bot.Stats != null && Bot.Stats.points % 2 == 0
                    ? new Vector3(-0.22f, hy + 0.28f + pump, 0.08f)
                    : new Vector3(-0.26f, sy - 0.35f, 0.2f);
                poleOut = 0.7f; poleDown = 0.1f;
            }
            else if (Bot.Contesting)
            {
                desired[0] = new Vector3(-0.16f, hy + 0.6f, 0.2f);
                desired[1] = new Vector3(0.16f, hy + 0.6f, 0.2f);
                poleOut = 0.6f; poleDown = 0f;
            }
            else if (Bot.CatchReady)
            {
                desired[0] = new Vector3(-0.17f, sy - 0.12f, 0.42f);
                desired[1] = new Vector3(0.17f, sy - 0.12f, 0.42f);
            }
            else if (Bot.BoxingOut)
            {
                desired[0] = new Vector3(-0.52f, sy - 0.1f, -0.05f);
                desired[1] = new Vector3(0.52f, sy - 0.1f, -0.05f);
                poleOut = 0.3f; poleDown = 0.6f;
            }
            else if (Bot.Defending)
            {
                // Active hands: one up toward the ball, one low in the passing lane, swapping as they slide.
                var mirror = Mathf.Sin(now * 2.3f + Bot.GetInstanceID() * 0.37f) * 0.06f;
                desired[1] = new Vector3(0.45f, sy - 0.05f + mirror, 0.32f);
                desired[0] = new Vector3(-0.5f, sy - 0.45f - mirror, 0.26f);
                poleOut = 0.7f; poleDown = 0.4f;
            }
            else if (m_MoveWeight > 0.05f)
            {
                // Running: arms swing against the legs, elbows bent ~90°.
                for (var s = 0; s < 2; s++)
                {
                    var phase = (s == 0 ? 1f : -1f) * swing;
                    desired[s] = Vector3.Lerp(new Vector3(Sign(s) * 0.25f, sy - 0.68f, 0.04f),
                        new Vector3(Sign(s) * 0.22f, sy - 0.5f + Mathf.Max(0f, phase) * 0.16f, phase * 0.3f + 0.06f), m_MoveWeight);
                }
                poleDown = 0.3f;
            }
            else
            {
                desired[0] = new Vector3(-0.26f, sy - 0.66f, 0.05f);
                desired[1] = new Vector3(0.26f, sy - 0.66f, 0.05f);
                poleOut = 0.4f; poleDown = 0.7f;
            }

            // Calling for the ball keeps the right hand high whatever the rest is doing.
            if (Bot.CallingForBall && !Bot.HasBall && !hanging)
            {
                desired[1] = new Vector3(0.24f, hy + 0.55f, 0.12f);
                direct[1] = null;
            }

            var t = instant || !m_HandsInit ? 1f : 1f - Mathf.Exp(-dt * 16f);
            for (var s = 0; s < 2; s++)
            {
                if (direct[s].HasValue)
                {
                    m_HandTarget[s] = m_Root.InverseTransformPoint(direct[s].Value);
                    continue;
                }
                m_HandTarget[s] = Vector3.Lerp(m_HandTarget[s], desired[s], t);
            }
            m_HandsInit = true;
            return direct;
        }

        /// <summary>World delta for a rotation given in bot space.</summary>
        static Quaternion Char(Quaternion rootRot, Quaternion local) => rootRot * local * Quaternion.Inverse(rootRot);

        /// <summary>Applies a world delta to a bone's bind pose.</summary>
        static void Set(Bone bone, Quaternion worldDelta, Quaternion rootRot)
        {
            if (bone != null)
                bone.t.rotation = worldDelta * rootRot * bone.restRel;
        }

        /// <summary>
        /// Two-bone IK: the world deltas for the upper bone (returned) and the lower bone (out), so the end of the chain
        /// reaches <paramref name="target"/> with the middle joint toward <paramref name="pole"/>. Each bone swings from
        /// its parent's current orientation, so the joint bends like a hinge and the skin does not twist.
        /// </summary>
        static Quaternion Limb(Bone upper, Bone lower, Bone end, Vector3 start, Vector3 target, Vector3 pole,
            Quaternion parentDelta, Quaternion rootRot, out Quaternion lowerDelta)
        {
            var l1 = (lower.restPos - upper.restPos).magnitude;
            var l2 = (end.restPos - lower.restPos).magnitude;
            Solve(start, target, pole, l1, l2, out var joint, out var tip);
            var restUpper = rootRot * (lower.restPos - upper.restPos);
            var restLower = rootRot * (end.restPos - lower.restPos);
            var upperDelta = Quaternion.FromToRotation(parentDelta * restUpper, joint - start) * parentDelta;
            lowerDelta = Quaternion.FromToRotation(upperDelta * restLower, tip - joint) * upperDelta;
            return upperDelta;
        }

        /// <summary>
        /// Two-bone IK in world space: the middle joint and the end point for bone lengths
        /// <paramref name="l1"/> and <paramref name="l2"/>. Out of reach, the chain points straight at the target.
        /// </summary>
        public static void Solve(Vector3 start, Vector3 target, Vector3 pole, float l1, float l2, out Vector3 joint, out Vector3 tip)
        {
            var toTarget = target - start;
            var d = toTarget.magnitude;
            var dir = d > 1e-5f ? toTarget / d : Vector3.down;
            d = Mathf.Clamp(d, Mathf.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-4f);
            var x = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
            var h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - x * x));
            var bend = Vector3.ProjectOnPlane(pole - start, dir);
            if (bend.sqrMagnitude < 1e-6f)
                bend = Vector3.ProjectOnPlane(Vector3.forward, dir);
            if (bend.sqrMagnitude < 1e-6f)
                bend = Vector3.ProjectOnPlane(Vector3.right, dir);
            bend.Normalize();
            joint = start + dir * x + bend * h;
            tip = start + dir * d;
        }
    }
}
