using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DocMe
{
    /// <summary>
    /// The text of a [TextInput] property. A material holds no strings, so the letters are packed into Vector properties
    /// the shader can read: the characters 32 to 95 of ASCII (capital letters, digits and marks, with a heart in the place
    /// of ^) as numbers from 0 to 63, three to a component with the first one lowest, and the length in the last component.
    /// </summary>
    internal static class ShaderPackedText
    {
        public const char Heart = (char)0x2665;
        const char HeavyHeart = (char)0x2764;
        const int PerComponent = 3;

        public static int MaxLength(int vectors) => (vectors * 4 - 1) * PerComponent;

        /// <summary>The text as the shader can draw it: capitals, accents and full width forms reduced, everything else left out.</summary>
        public static string Clean(string text, int max)
        {
            var plain = new string((text ?? "").Where(c => !char.IsSurrogate(c)).ToArray());
            var clean = new StringBuilder();
            foreach (char raw in plain.Normalize(NormalizationForm.FormKD).ToUpperInvariant())
            {
                char c = raw == HeavyHeart || raw == '^' ? Heart : raw;
                if (clean.Length < max && (c == Heart || c >= ' ' && c <= '_'))
                    clean.Append(c);
            }
            return clean.ToString();
        }

        public static Vector4[] Pack(string text, int vectors)
        {
            text = Clean(text, MaxLength(vectors));
            var packed = new Vector4[vectors];
            for (int i = 0; i < text.Length; i++)
            {
                int code = (text[i] == Heart ? '^' : text[i]) - ' ';
                int component = i / PerComponent;
                packed[component / 4][component % 4] += code << (6 * (i % PerComponent));
            }
            packed[vectors - 1].w = text.Length;
            return packed;
        }

        public static string Unpack(Vector4[] packed)
        {
            int length = Mathf.Clamp(Mathf.RoundToInt(packed[packed.Length - 1].w), 0, MaxLength(packed.Length));
            var text = new StringBuilder();
            for (int i = 0; i < length; i++)
            {
                int component = i / PerComponent;
                int code = (Mathf.RoundToInt(packed[component / 4][component % 4]) >> (6 * (i % PerComponent))) & 63;
                char c = (char)(code + ' ');
                text.Append(c == '^' ? Heart : c);
            }
            return text.ToString();
        }

        public static ShaderValue DefaultOf(Shader shader, string[] names)
            => ValueOf(Unpack(names.Select(n => (Vector4)shader.GetPropertyDefaultVectorValue(shader.FindPropertyIndex(n))).ToArray()));

        /// <summary>The first selected material's text.</summary>
        public static ShaderValue Read(MaterialProperty first, string[] names) => ValueOf(TextOf(first.targets[0], names));

        public static bool Mixed(MaterialProperty first, string[] names)
        {
            string text = TextOf(first.targets[0], names);
            return first.targets.Any(t => TextOf(t, names) != text);
        }

        public static void Write(MaterialProperty first, string[] names, string text)
        {
            var packed = Pack(text, names.Length);
            first.vectorValue = packed[0];
            for (int i = 1; i < names.Length; i++)
                MaterialEditor.GetMaterialProperty(first.targets, names[i]).vectorValue = packed[i];
        }

        static string TextOf(Object material, string[] names) => Unpack(names.Select(((Material)material).GetVector).ToArray());

        static ShaderValue ValueOf(string text) => new ShaderValue { type = ShaderPropertyType.Vector, text = text };
    }
}
