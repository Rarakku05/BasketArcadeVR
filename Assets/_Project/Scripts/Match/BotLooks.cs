using System.Collections.Generic;
using UnityEngine;

namespace BasketArcade.Match
{
    /// <summary>
    /// Sits on Ace's player prefabs (Player_Bot_A/B/C): the face textures for the expressions. At run time it puts the
    /// team colour on the jersey and shorts (materials that use the tint mask) and swaps faces on the bot's own face
    /// material. Team materials are shared per team and variant, so the bots still batch.
    /// </summary>
    public sealed class BotLooks : MonoBehaviour
    {
        public enum Expression { Neutral, Focus, Determined, Grin }

        [Tooltip("Faces in Expression order: neutral, focus, determined, grin.")]
        public Texture2D[] Faces = new Texture2D[4];

        static readonly int k_TeamColor = Shader.PropertyToID("_TeamColor");
        static readonly int k_TrimColor = Shader.PropertyToID("_TrimColor");
        static readonly int k_UseMask = Shader.PropertyToID("_UseMask");
        static readonly int k_BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly Dictionary<(Material, Color), Material> s_TeamMaterials = new Dictionary<(Material, Color), Material>();

        Material m_Face;
        Expression m_Current = (Expression)(-1);

        public Expression Current => m_Current;
        public Material FaceMaterial => m_Face;

        /// <summary>True for a material that takes the team colour through the tint mask.</summary>
        public static bool UsesTintMask(Material material) =>
            material != null && material.HasProperty(k_UseMask) && material.HasProperty(k_TeamColor) && material.GetFloat(k_UseMask) > 0.5f;

        /// <summary>The trim colour that goes with a team colour (a light tint of it).</summary>
        public static Color TrimFor(Color team) => Color.Lerp(team, Color.white, 0.82f);

        /// <summary>The shared jersey material of <paramref name="source"/> in <paramref name="team"/> colours.</summary>
        public static Material TeamMaterial(Material source, Color team)
        {
            if (s_TeamMaterials.TryGetValue((source, team), out var material) && material != null)
                return material;
            material = new Material(source) { name = $"{source.name} ({ColorUtility.ToHtmlStringRGB(team)})" };
            material.SetColor(k_TeamColor, team);
            material.SetColor(k_TrimColor, TrimFor(team));
            s_TeamMaterials[(source, team)] = material;
            return material;
        }

        /// <summary>Team colours on the jersey, and a face material of this bot's own.</summary>
        public void Apply(Color team)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var materials = r.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (UsesTintMask(m))
                    {
                        materials[i] = TeamMaterial(m, team);
                        changed = true;
                    }
                    else if (m != null && m.name.Contains("Face") && m_Face == null)
                    {
                        m_Face = new Material(m) { name = m.name + " (bot)" };
                        materials[i] = m_Face;
                        changed = true;
                    }
                }
                if (changed)
                    r.sharedMaterials = materials;
            }
            SetExpression(Expression.Neutral);
        }

        public void SetExpression(Expression expression)
        {
            if (expression == m_Current || m_Face == null)
                return;
            m_Current = expression;
            var index = (int)expression;
            if (Faces != null && index < Faces.Length && Faces[index] != null)
                m_Face.SetTexture(k_BaseMap, Faces[index]);
        }

        void OnDestroy()
        {
            if (m_Face == null)
                return;
            if (Application.isPlaying)
                Destroy(m_Face);
            else
                DestroyImmediate(m_Face);
        }
    }
}
