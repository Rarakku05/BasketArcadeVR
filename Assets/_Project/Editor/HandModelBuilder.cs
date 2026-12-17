using System.Collections.Generic;
using System.Linq;
using BasketArcade.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using static BasketArcade.EditorTools.AssetBuilder;

namespace BasketArcade.EditorTools
{
    /// <summary>
    /// Replaces the controller models on the rig with jointed hands (palm, wrist, 4 fingers and a thumb, 3 joints each)
    /// driven by <see cref="HandPose"/>: GRIP closes the hand, TRIGGER curls the index finger, holding a ball cups it.
    /// Visual only: no colliders, the grab sphere and attach points stay as they were.
    /// </summary>
    public static class HandModelBuilder
    {
        public const string SkinMaterialPath = "Assets/_Project/Art/Materials/M_HandSkin.mat";
        public const string HandName = "Hand";

        static readonly Color k_Skin = new Color(0.93f, 0.76f, 0.64f);

        public static Material SkinMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SkinMaterialPath);
            if (material != null)
                return material;
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(SkinMaterialPath));
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_HandSkin" };
            material.SetColor("_BaseColor", k_Skin);
            material.SetFloat("_Smoothness", 0.35f);
            material.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(material, SkinMaterialPath);
            return material;
        }

        /// <summary>
        /// Swaps the controller "Model" on both hands of the rig prefab for a posed hand. Keeps every other object and
        /// setting. Returns true if the prefab changed.
        /// </summary>
        public static bool EnsureRigHands()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPaths.RigPrefab) == null)
                return false;
            var root = PrefabUtility.LoadPrefabContents(ProjectPaths.RigPrefab);
            try
            {
                var changed = false;
                foreach (var side in new[] { "Left", "Right" })
                {
                    var controller = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == $"{side} Controller");
                    if (controller == null)
                        continue;
                    if (controller.Find(HandName) != null && controller.Find("Model") == null)
                    {
                        var pose = controller.Find(HandName).GetComponent<HandPose>();
                        if (pose != null && new SerializedObject(pose).FindProperty("m_Trigger").objectReferenceValue != null)
                            continue;
                    }
                    var oldModel = controller.Find("Model");
                    if (oldModel != null)
                        Object.DestroyImmediate(oldModel.gameObject);
                    var oldHand = controller.Find(HandName);
                    if (oldHand != null)
                        Object.DestroyImmediate(oldHand.gameObject);
                    Build(controller, side);
                    changed = true;
                }
                if (changed)
                    PrefabUtility.SaveAsPrefabAsset(root, ProjectPaths.RigPrefab);
                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Builds one hand under a controller. Hand space: +Z along the fingers, -Y out of the palm.</summary>
        public static HandPose Build(Transform controller, string side)
        {
            var right = side == "Right";
            var skin = SkinMaterial();
            // The palm faces the other hand; the controller origin is the centre of the closed fist.
            var hand = new GameObject(HandName).transform;
            hand.SetParent(controller, false);
            hand.localPosition = new Vector3(right ? 0.03f : -0.03f, 0f, -0.045f);
            hand.localRotation = Quaternion.Euler(0f, 0f, right ? -90f : 90f);
            var thumbSide = right ? -1f : 1f; // local X of the thumb

            Part(PrimitiveType.Sphere, "Palm", hand, new Vector3(0f, 0f, 0f), Quaternion.identity, new Vector3(0.088f, 0.03f, 0.1f), skin);
            Part(PrimitiveType.Capsule, "Wrist", hand, new Vector3(0f, 0f, -0.055f), Quaternion.Euler(90f, 0f, 0f), new Vector3(0.058f, 0.03f, 0.036f), skin);

            var joints = new List<Transform>();
            // Index, middle, ring, little: across the knuckles from the thumb side.
            var fingers = new[]
            {
                (name: "Index", x: 0.03f, lengths: new[] { 0.040f, 0.025f, 0.021f }, radius: 0.0095f),
                (name: "Middle", x: 0.01f, lengths: new[] { 0.045f, 0.028f, 0.022f }, radius: 0.0098f),
                (name: "Ring", x: -0.01f, lengths: new[] { 0.042f, 0.026f, 0.021f }, radius: 0.0092f),
                (name: "Little", x: -0.03f, lengths: new[] { 0.032f, 0.020f, 0.018f }, radius: 0.0082f),
            };
            foreach (var finger in fingers)
                joints.AddRange(Finger(hand, finger.name, new Vector3(finger.x * thumbSide, 0f, 0.042f),
                    Quaternion.Euler(4f, finger.x * thumbSide * 120f, 0f), finger.lengths, finger.radius, skin));
            joints.AddRange(Finger(hand, "Thumb", new Vector3(0.036f * thumbSide, -0.006f, -0.018f),
                Quaternion.Euler(12f, 38f * thumbSide, -55f * thumbSide), new[] { 0.036f, 0.030f, 0.026f }, 0.011f, skin));

            var pose = hand.gameObject.AddComponent<HandPose>();
            var map = side + "Hand";
            SetField(pose, "m_Grip", ActionRef($"{map}/SelectValue"));
            SetField(pose, "m_Trigger", ActionRef($"{map}/TriggerValue"));
            SetField(pose, "m_Interactor", controller.GetComponentInChildren<XRDirectInteractor>(true));
            SetArray(pose, "m_Joints", joints.Cast<Object>().ToArray());
            return pose;
        }

        static IEnumerable<Transform> Finger(Transform hand, string name, Vector3 knuckle, Quaternion direction, float[] lengths,
            float radius, Material skin)
        {
            var parent = hand;
            var position = knuckle;
            var rotation = direction;
            for (var i = 0; i < lengths.Length; i++)
            {
                var joint = new GameObject($"{name} {i + 1}").transform;
                joint.SetParent(parent, false);
                joint.localPosition = position;
                joint.localRotation = rotation;
                var r = radius * (1f - 0.08f * i);
                // A capsule is 2 units tall along Y: turn it along +Z and size it to the bone plus its round ends.
                Part(PrimitiveType.Capsule, "Bone", joint, new Vector3(0f, 0f, lengths[i] * 0.5f), Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(r * 2f, (lengths[i] + r * 2f) * 0.5f, r * 2f), skin);
                yield return joint;
                parent = joint;
                position = new Vector3(0f, 0f, lengths[i]);
                rotation = Quaternion.identity;
            }
        }

        static void Part(PrimitiveType type, string name, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale,
            Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
