using System;
using System.Collections;
using BasketArcade.Basketball;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BasketArcade.Utilities
{
    /// <summary>
    /// Physics test helper: launches pooled balls from a fixed point with preset speeds and angles, so ball flight,
    /// rim and backboard collisions can be checked in the Editor without a headset.
    /// Number keys 1-6 fire one preset; 0 fires them all in sequence. Every launch is logged to the Console.
    /// </summary>
    public sealed class ThrowTestLauncher : MonoBehaviour
    {
        [Serializable]
        public struct LaunchPreset
        {
            public string label;
            [Range(0.5f, 20f)] public float speed;
            [Range(-30f, 85f)] public float angle;
            [Range(0f, 5f)] public float backspinRps;
        }

        [SerializeField] BasketballPool m_Pool;
        [Tooltip("Launch position and direction (forward = horizontal aim).")]
        [SerializeField] Transform m_LaunchPoint;
        [SerializeField] LaunchPreset[] m_Presets =
        {
            new LaunchPreset { label = "Soft lob", speed = 5.5f, angle = 60f, backspinRps = 2f },
            new LaunchPreset { label = "Arc shot", speed = 6.5f, angle = 52f, backspinRps = 2.5f },
            new LaunchPreset { label = "Flat shot", speed = 7.0f, angle = 35f, backspinRps = 2f },
            new LaunchPreset { label = "Line drive (backboard)", speed = 10f, angle = 18f, backspinRps = 1f },
            new LaunchPreset { label = "Fast straight (tunnelling check)", speed = 18f, angle = 8f, backspinRps = 0f },
            new LaunchPreset { label = "Short drop", speed = 2f, angle = 30f, backspinRps = 0f },
        };
        [SerializeField, Range(0.2f, 5f)] float m_SequenceInterval = 2.5f;

        public LaunchPreset[] Presets => m_Presets;

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.digit0Key.wasPressedThisFrame)
                StartCoroutine(FireAll());

            for (var i = 0; i < m_Presets.Length && i < 9; i++)
            {
                if (keyboard[Key.Digit1 + i].wasPressedThisFrame)
                    Fire(i);
            }
        }

        IEnumerator FireAll()
        {
            for (var i = 0; i < m_Presets.Length; i++)
            {
                Fire(i);
                yield return new WaitForSeconds(m_SequenceInterval);
            }
        }

        /// <summary>Launch velocity for a preset from the launch point's horizontal forward.</summary>
        public static Vector3 VelocityFor(Transform launchPoint, float speed, float angleDegrees)
        {
            var forward = Vector3.ProjectOnPlane(launchPoint.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
                forward = Vector3.forward;
            forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);
            return Quaternion.AngleAxis(-angleDegrees, right) * forward * speed;
        }

        public Basketball.Basketball Fire(int index)
        {
            if (m_Pool == null || m_LaunchPoint == null || index < 0 || index >= m_Presets.Length)
                return null;

            if (!m_Pool.TryTake(m_LaunchPoint.position, Quaternion.identity, out var ball))
            {
                Debug.LogWarning("ThrowTestLauncher: every pooled ball is in use. Reset the rack (Backspace) and try again.");
                return null;
            }

            var preset = m_Presets[index];
            var velocity = VelocityFor(m_LaunchPoint, preset.speed, preset.angle);
            var spin = ThrowCalculator.BackspinAxis(velocity) * (preset.backspinRps * 2f * Mathf.PI);
            ball.ApplyRelease(new ReleaseResult(velocity, spin, preset.speed, false, false, true));
            Debug.Log($"ThrowTestLauncher: '{preset.label}' {preset.speed:F1} m/s at {preset.angle:F0} deg, {preset.backspinRps:F1} rev/s backspin.");
            return ball;
        }
    }
}
