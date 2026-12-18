using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.Match
{
    /// <summary>
    /// The basketball sense of the bots, as plain functions (no scene needed, so it is tested): where to stand on
    /// offence (five spots around the arc), when to cut, screen, drive, kick out or shoot, how to finish at the rim, and
    /// on defence when to help, close out and box out. <see cref="MatchDirector"/> asks it and moves the bots.
    /// </summary>
    public static class BotBrain
    {
        public enum Finish { JumpShot, Layup, Dunk }

        /// <summary>Closer than this to the rim (flat metres) a bot can dunk.</summary>
        public const float DunkDistance = 1.7f;
        /// <summary>Closer than this a bot lays it up.</summary>
        public const float LayupDistance = 3.0f;
        /// <summary>A defender nearer than this makes a shot contested.</summary>
        public const float ContestDistance = 1.2f;
        /// <summary>Open: the nearest defender is at least this far.</summary>
        public const float OpenDistance = 1.8f;

        // ---------- Offence ----------

        /// <summary>
        /// The five offensive spots, in slot order: top of the key, left and right wing, left and right corner (all
        /// just outside the 3PT line), relative to the rim attacked. <paramref name="toCentre"/> is the flat direction
        /// from that rim toward half court.
        /// </summary>
        public static Vector3 Spot(int slot, Vector3 rim, Vector3 toCentre, float threeRadius = MatchDirector.ThreePointRadius)
        {
            toCentre.y = 0f;
            toCentre = toCentre.sqrMagnitude > 1e-4f ? toCentre.normalized : Vector3.forward;
            float angle, radius;
            switch (((slot % 5) + 5) % 5)
            {
                case 0: angle = 0f; radius = threeRadius + 0.6f; break;
                case 1: angle = -52f; radius = threeRadius + 0.5f; break;
                case 2: angle = 52f; radius = threeRadius + 0.5f; break;
                case 3: angle = -86f; radius = threeRadius + 0.2f; break;
                default: angle = 86f; radius = threeRadius + 0.2f; break;
            }
            var flatRim = new Vector3(rim.x, 0f, rim.z);
            return flatRim + Quaternion.AngleAxis(angle, Vector3.up) * toCentre * radius;
        }

        /// <summary>
        /// Which spots a team of <paramref name="count"/> off-ball players fills, best first: with few players the wings
        /// and corners (spacing the floor), then the top.
        /// </summary>
        public static int[] SlotsFor(int count)
        {
            switch (count)
            {
                case 0: return new int[0];
                case 1: return new[] { 1 };
                case 2: return new[] { 1, 4 };
                case 3: return new[] { 1, 2, 3 };
                default: return new[] { 1, 2, 3, 4, 0 };
            }
        }

        /// <summary>
        /// Spot assignment that keeps everybody away from the ball: the slot nearest the ball handler is left empty
        /// (no two players in one spot). Returns one slot per off-ball player, in their order.
        /// </summary>
        public static int[] AssignSlots(int count, Vector3 ball, Vector3 rim, Vector3 toCentre)
        {
            var result = new int[count];
            if (count == 0)
                return result;
            // The handler "owns" the nearest spot; the others fill the rest, wings and corners first.
            var taken = new HashSet<int>();
            var nearest = 0;
            var best = float.MaxValue;
            for (var s = 0; s < 5; s++)
            {
                var d = (Spot(s, rim, toCentre) - new Vector3(ball.x, 0f, ball.z)).sqrMagnitude;
                if (d < best) { best = d; nearest = s; }
            }
            taken.Add(nearest);
            var order = new List<int> { 1, 2, 3, 4, 0 };
            var next = 0;
            for (var i = 0; i < count; i++)
            {
                while (next < order.Count && taken.Contains(order[next]))
                    next++;
                result[i] = next < order.Count ? order[next] : order[i % order.Count];
                if (next < order.Count)
                    taken.Add(order[next]);
            }
            return result;
        }

        /// <summary>
        /// An off-ball cut: a backdoor cut to the rim when the defender plays too close (overplays the pass), or
        /// on a timer now and then, so the offence keeps moving.
        /// </summary>
        public static bool ShouldCut(float defenderDistance, float secondsOnSpot, float random01) =>
            (defenderDistance < 1.0f && secondsOnSpot > 1.2f) || (secondsOnSpot > 4.5f && random01 < 0.35f);

        /// <summary>Where a cutter goes: just in front of the rim, on their side.</summary>
        public static Vector3 CutSpot(Vector3 from, Vector3 rim, Vector3 toCentre)
        {
            var flatRim = new Vector3(rim.x, 0f, rim.z);
            toCentre.y = 0f;
            toCentre.Normalize();
            var side = Mathf.Sign(Vector3.Dot(from - flatRim, Vector3.Cross(Vector3.up, toCentre)));
            return flatRim + toCentre * 1.2f + Vector3.Cross(Vector3.up, toCentre) * side * 0.6f;
        }

        /// <summary>
        /// The screen for a pick and roll: the screener stands beside the ball handler's defender, on the side the
        /// handler will drive past (toward the middle of the floor).
        /// </summary>
        public static Vector3 ScreenSpot(Vector3 handler, Vector3 defender, Vector3 rim)
        {
            var flatRim = new Vector3(rim.x, 0f, rim.z);
            var toRim = flatRim - handler;
            toRim.y = 0f;
            var middle = -Mathf.Sign(handler.x == 0f ? 1f : handler.x);
            var side = Vector3.Cross(Vector3.up, toRim.normalized);
            if (Vector3.Dot(side, Vector3.right * middle) < 0f)
                side = -side;
            return new Vector3(defender.x, 0f, defender.z) + side * 0.55f - toRim.normalized * 0.1f;
        }

        /// <summary>How good a shot is (0..1): skill, minus distance and a contest.</summary>
        public static float ShotChance(float skill, float distance, float nearestDefender, Finish finish)
        {
            var chance = skill;
            switch (finish)
            {
                case Finish.Dunk: chance = Mathf.Lerp(0.88f, 0.97f, skill); break;
                case Finish.Layup: chance = Mathf.Clamp01(skill + 0.22f); break;
                default: chance -= Mathf.Max(0f, distance - 4f) * 0.045f; break;
            }
            if (nearestDefender < ContestDistance)
                chance *= finish == Finish.Dunk ? 0.85f : 0.68f;
            else if (nearestDefender < OpenDistance)
                chance *= 0.88f;
            return Mathf.Clamp01(chance);
        }

        /// <summary>How a bot finishes from <paramref name="distance"/>: dunks only for the better players (and on a break).</summary>
        public static Finish ChooseFinish(float distance, float skill, bool fastBreak, float random01)
        {
            if (distance < DunkDistance && (skill > 0.45f || fastBreak) && random01 < (fastBreak ? 0.95f : 0.4f + skill))
                return Finish.Dunk;
            if (distance < LayupDistance)
                return Finish.Layup;
            return Finish.JumpShot;
        }

        /// <summary>The bot's shooting range (flat metres): good shooters step out to the 3PT line and beyond.</summary>
        public static float Range(float skill) => 5.2f + skill * 3.2f;

        /// <summary>
        /// Should the ball handler shoot now? Open inside its range after a short gather, at the rim, or when either
        /// clock is nearly out. Contested jump shots only when the clock forces it.
        /// </summary>
        public static bool ShouldShoot(float distance, float nearestDefender, float skill, float held, bool clockLow)
        {
            if (clockLow || distance < DunkDistance)
                return true;
            if (distance < LayupDistance && nearestDefender > 0.8f)
                return true;
            return held > 0.45f && distance < Range(skill) && nearestDefender > OpenDistance - skill * 0.4f;
        }

        /// <summary>Drive and kick: a driving handler whose lane is closed by a helper passes out to the open shooter.</summary>
        public static bool ShouldKickOut(float distance, float nearestDefender, bool driving, float bestReceiverOpen) =>
            driving && distance < 4.5f && nearestDefender < 1.1f && bestReceiverOpen > OpenDistance;

        /// <summary>Protect the ball: dribble with the hand away from the nearest defender (-1 left, +1 right).</summary>
        public static int BallSide(Vector3 right, Vector3 toDefender, int current)
        {
            var dot = Vector3.Dot(right, toDefender);
            if (Mathf.Abs(dot) < 0.25f)
                return current;
            return dot > 0f ? -1 : 1;
        }

        // ---------- Defence ----------

        /// <summary>
        /// Where a man defender stands: between the man and the rim, tight on the ball, sagging off the ball
        /// (more the further the man is from the ball).
        /// </summary>
        public static Vector3 GuardSpot(Vector3 man, Vector3 rim, Vector3 ball, bool manHasBall)
        {
            var flatRim = new Vector3(rim.x, 0f, rim.z);
            var toRim = flatRim - man;
            toRim.y = 0f;
            var dir = toRim.sqrMagnitude > 1e-4f ? toRim.normalized : Vector3.zero;
            if (manHasBall)
                return man + dir * Mathf.Min(0.9f, toRim.magnitude * 0.5f);
            // Off the ball: one step toward the rim and toward the ball (help side).
            var sag = Mathf.Clamp((man - ball).magnitude * 0.18f, 1.2f, 2.6f);
            var spot = man + dir * Mathf.Min(sag, toRim.magnitude * 0.6f);
            var toBall = ball - spot;
            toBall.y = 0f;
            return spot + Vector3.ClampMagnitude(toBall, 0.8f) * 0.5f;
        }

        /// <summary>A help defender rotates when a driver gets this close to the rim and beats the man.</summary>
        public static bool ShouldHelp(float driverToRim, float driverToOwnDefender, float helperToDriver) =>
            driverToRim < 4.2f && driverToOwnDefender > 1.0f && helperToDriver < 5.5f;

        /// <summary>Where a help defender stops the drive: in the driver's path, a metre toward the rim.</summary>
        public static Vector3 HelpSpot(Vector3 driver, Vector3 rim)
        {
            var flatRim = new Vector3(rim.x, 0f, rim.z);
            var toRim = flatRim - driver;
            return driver + toRim.normalized * Mathf.Min(1.0f, toRim.magnitude * 0.5f);
        }

        /// <summary>A close-out: sprint at the shooter, then chop steps (slow down) the last couple of metres.</summary>
        public static float CloseOutSpeed(float distanceToMan, float speed) =>
            distanceToMan > 2.2f ? speed * 1.25f : Mathf.Lerp(speed * 0.55f, speed * 1.25f, Mathf.Clamp01((distanceToMan - 0.9f) / 1.3f));

        /// <summary>Box out: put your back into your man, between them and the rim.</summary>
        public static Vector3 BoxOutSpot(Vector3 man, Vector3 rim)
        {
            var flatRim = new Vector3(rim.x, 0f, rim.z);
            var toRim = flatRim - man;
            toRim.y = 0f;
            return man + (toRim.sqrMagnitude > 1e-4f ? toRim.normalized : Vector3.zero) * 0.6f;
        }

        /// <summary>Is a rebound coming down near enough to go for it? (ball height, its fall and flat distance)</summary>
        public static bool GoForRebound(float ballHeight, float verticalSpeed, float flatDistance) =>
            flatDistance < 4.5f && (ballHeight < 3.4f || verticalSpeed < -1f);

        // ---------- Transition and reactions ----------

        /// <summary>The fast-break lanes: the two wings sprint wide, the trailer fills the middle.</summary>
        public static Vector3 FastBreakSpot(int lane, Vector3 rim, Vector3 toCentre)
        {
            var flatRim = new Vector3(rim.x, 0f, rim.z);
            toCentre.y = 0f;
            toCentre.Normalize();
            var side = Vector3.Cross(Vector3.up, toCentre);
            switch (lane % 3)
            {
                case 0: return flatRim + toCentre * 2.2f + side * 3.4f;
                case 1: return flatRim + toCentre * 2.2f - side * 3.4f;
                default: return flatRim + toCentre * 5.8f;
            }
        }

        /// <summary>How long a bot takes to react (seconds): slower on Easy.</summary>
        public static float ReactionTime(float difficulty01, float skill) =>
            Mathf.Lerp(0.42f, 0.16f, difficulty01) * Mathf.Lerp(1.2f, 0.85f, skill);

        /// <summary>How long to hold the ball before a decision (seconds).</summary>
        public static float DecisionInterval(float difficulty01) => Mathf.Lerp(0.55f, 0.32f, difficulty01);
    }
}
