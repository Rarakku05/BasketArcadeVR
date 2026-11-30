using System.Collections;
using System.Collections.Generic;
using BasketArcade.Basketball;
using UnityEngine;
using Ball = BasketArcade.Basketball.Basketball;

namespace BasketArcade.Tests.PlayMode
{
    /// <summary>Shared helpers: loads project prefabs and builds small physics fixtures that tests clean up.</summary>
    public sealed class TestWorld
    {
        public const string BallPrefabPath = "Assets/_Project/Prefabs/Basketball/Basketball.prefab";
        public const string ThrowSettingsPath = "Assets/_Project/ScriptableObjects/Basketball/BasketballThrowSettings.asset";

        readonly List<Object> m_Created = new List<Object>();

        public T Track<T>(T obj) where T : Object
        {
            m_Created.Add(obj);
            return obj;
        }

        public static T LoadAsset<T>(string path) where T : Object
        {
#if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
                throw new System.InvalidOperationException($"Asset not found: {path}");
            return asset;
#else
            throw new System.NotSupportedException("Play mode tests load project assets through the Editor.");
#endif
        }

        public Ball SpawnBall(Vector3 position)
        {
            var prefab = LoadAsset<GameObject>(BallPrefabPath);
            var go = Track(Object.Instantiate(prefab, position, Quaternion.identity));
            return go.GetComponent<Ball>();
        }

        public GameObject Box(string name, Vector3 centre, Vector3 size)
        {
            var go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            go.name = name;
            go.transform.position = centre;
            go.transform.localScale = size;
            return go;
        }

        /// <summary>Floor with its top surface at y = 0.</summary>
        public GameObject Floor() => Box("Test Floor", new Vector3(0f, -0.25f, 0f), new Vector3(40f, 0.5f, 40f));

        /// <summary>Ring of capsules matching the test scene rim (inner diameter 0.45 m, 1 cm tube).</summary>
        public GameObject Rim(Vector3 centre, float ringRadius = 0.235f, float tubeRadius = 0.01f, int segments = 24)
        {
            var rim = Track(new GameObject("Test Rim"));
            rim.transform.position = centre;
            var length = 2f * Mathf.PI * ringRadius / segments;
            for (var i = 0; i < segments; i++)
            {
                var angle = (i + 0.5f) / segments * Mathf.PI * 2f;
                var segment = new GameObject($"Segment {i}");
                segment.transform.SetParent(rim.transform, false);
                segment.transform.localPosition = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ringRadius;
                segment.transform.localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)));
                var capsule = segment.AddComponent<CapsuleCollider>();
                capsule.direction = 2;
                capsule.radius = tubeRadius;
                capsule.height = length + tubeRadius * 2f;
            }
            return rim;
        }

        public void Cleanup()
        {
            // Balls spawned without a manager make XRI create one automatically; remove it so the next test starts clean.
            foreach (var manager in Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>(FindObjectsSortMode.None))
                Object.Destroy(manager.gameObject);

            foreach (var obj in m_Created)
            {
                if (obj != null)
                    Object.Destroy(obj);
            }
            m_Created.Clear();
        }

        public static IEnumerator FixedSteps(int count)
        {
            for (var i = 0; i < count; i++)
                yield return new WaitForFixedUpdate();
        }

        public static ReleaseResult Launch(Vector3 velocity, Vector3 spin = default) =>
            new ReleaseResult(velocity, spin, velocity.magnitude, false, false, true);
    }
}
