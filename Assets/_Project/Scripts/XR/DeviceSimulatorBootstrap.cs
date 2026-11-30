using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace BasketArcade.XR
{
    /// <summary>
    /// In the Editor only: if no headset starts within a short time, spawns the XRI Device Simulator so the scene
    /// can be tried with mouse and keyboard. With a headset connected (Quest Link / Air Link) it does nothing.
    /// Never active in player builds.
    /// </summary>
    public sealed class DeviceSimulatorBootstrap : MonoBehaviour
    {
        [SerializeField] GameObject m_SimulatorPrefab;
        [SerializeField, Range(0.1f, 5f)] float m_WaitForHeadset = 1.0f;

        static readonly List<XRDisplaySubsystem> s_Displays = new List<XRDisplaySubsystem>();

        public static bool IsHeadsetRunning()
        {
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var display in s_Displays)
            {
                if (display.running)
                    return true;
            }

            return false;
        }

#if UNITY_EDITOR
        IEnumerator Start()
        {
            // No keyboard/mouse in batch mode (automated tests): the simulator UI throws there.
            if (m_SimulatorPrefab == null || Application.isBatchMode)
                yield break;

            var giveUpAt = Time.realtimeSinceStartup + m_WaitForHeadset;
            while (Time.realtimeSinceStartup < giveUpAt)
            {
                if (IsHeadsetRunning())
                    yield break;
                yield return null;
            }

            if (IsHeadsetRunning())
                yield break;

            Debug.Log("No XR headset detected: starting the XR Device Simulator (Editor only).");
            Instantiate(m_SimulatorPrefab);
        }
#endif
    }
}
