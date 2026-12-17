using UnityEngine;

namespace BasketArcade.Game
{
    /// <summary>
    /// The ZONE skill: a 60-second cooldown that made baskets cut short (each basket takes 10 s off). When it is
    /// READY the player activates it: the ball catches fire and every shot is perfect for as long as the ZONE music
    /// plays once (or until the game ends, if that comes first). Then the full cooldown starts again. The game starts
    /// part-way charged so it has to be earned.
    /// </summary>
    public sealed class ZoneSkill
    {
        public const float Cooldown = 60f;
        public const float ChargePerBasket = 10f;
        public const float StartRemaining = 30f;

        public enum State { Charging, Ready, Active }

        public State Current { get; private set; }
        /// <summary>Seconds of cooldown left (0 when ready or active).</summary>
        public float Remaining { get; private set; }
        /// <summary>Length of this ZONE in seconds (0 = until the game ends).</summary>
        public float ActiveDuration { get; private set; }
        /// <summary>Seconds of ZONE left while active (0 when untimed).</summary>
        public float ActiveRemaining { get; private set; }

        /// <summary>0 (just used) to 1 (ready). While active: the ZONE time left, draining from 1 to 0.</summary>
        public float Charge => Current == State.Charging ? 1f - Remaining / Cooldown
            : Current == State.Active && ActiveDuration > 0f ? ActiveRemaining / ActiveDuration : 1f;
        public bool IsReady => Current == State.Ready;
        public bool IsActive => Current == State.Active;

        public ZoneSkill(float startRemaining = StartRemaining) => Restart(startRemaining);

        public void Restart(float remaining = StartRemaining)
        {
            Remaining = Mathf.Clamp(remaining, 0f, Cooldown);
            Current = Remaining > 0f ? State.Charging : State.Ready;
            ActiveDuration = ActiveRemaining = 0f;
        }

        /// <summary>Runs the cooldown. Returns true on the step it becomes READY.</summary>
        public bool Tick(float deltaTime) => Reduce(deltaTime);

        /// <summary>A made basket (not the ZONE one) charges the skill. Returns true if that made it READY.</summary>
        public bool OnBasket() => Reduce(ChargePerBasket);

        bool Reduce(float seconds)
        {
            if (Current != State.Charging || seconds <= 0f)
                return false;
            Remaining = Mathf.Max(0f, Remaining - seconds);
            if (Remaining > 0f)
                return false;
            Current = State.Ready;
            return true;
        }

        /// <summary>Turns ZONE on if it is READY, for <paramref name="duration"/> seconds (0 = until the game ends).</summary>
        public bool Activate(float duration = 0f)
        {
            if (Current != State.Ready)
                return false;
            Current = State.Active;
            ActiveDuration = ActiveRemaining = Mathf.Max(0f, duration);
            return true;
        }

        /// <summary>Runs the ZONE time. Returns true on the step it runs out (the caller then ends ZONE).</summary>
        public bool TickActive(float deltaTime)
        {
            if (Current != State.Active || ActiveDuration <= 0f || ActiveRemaining <= 0f || deltaTime <= 0f)
                return false;
            ActiveRemaining = Mathf.Max(0f, ActiveRemaining - deltaTime);
            return ActiveRemaining <= 0f;
        }

        /// <summary>ZONE is over (its music ended, or the game did): the ball goes back to normal and the full cooldown starts.</summary>
        public void Consume()
        {
            if (Current != State.Active)
                return;
            Current = State.Charging;
            Remaining = Cooldown;
            ActiveDuration = ActiveRemaining = 0f;
        }
    }
}
