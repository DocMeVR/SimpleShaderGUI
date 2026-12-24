using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DocMe
{
    /// <summary>What a lock did to one avatar.</summary>
    internal sealed class ShaderLockReport
    {
        public int materials;
        public readonly HashSet<string> adjustable = new HashSet<string>();
        public readonly List<string> problems = new List<string>();
    }

    /// <summary>
    /// Gives an avatar's materials a copy of their shader in which the switches, choices and other whole numbers that never
    /// change are written in, so the compiler drops what is switched off. Colors and sliders in between stay settings: they
    /// save little, and changing one would compile the shader again for the next upload. Only shaders with the SubShader tag
    /// "DocMeLock"="True" take part. It works on the copy of the avatar an upload makes and leaves the creator's materials alone.
    /// </summary>
    internal static class ShaderLocker
    {
        public const string Tag = "DocMeLock";
        public const string AnimatedSuffix = "Animated";
        const string NamePrefix = "Hidden/DocMe Locked/";
        const string MaterialPrefix = "Upload ";
        const string UncheckedPrefix = "Unchecked ";
        const int KeepDays = 30;

        /// <summary>Where the locked shaders are kept between uploads. Tests use a folder of their own.</summary>
        internal static string Folder = "Assets/DocMe Generated/Locked Shaders";

        /// <summary>The file with the material copies of the upload that is running.</summary>
        static string container;

        /// <summary>Texts whose locked shader has an error. Only a restart or a changed text tries them again.</summary>
        static readonly Dictionary<string, string> failed = new Dictionary<string, string>();

        /// <summary>Whether the shader's author allows locking.</summary>
        public static bool Allows(Shader shader)
        {
            if (shader == null)
                return false;
            var tag = new ShaderTagId(Tag);
            for (int i = 0; i < shader.subshaderCount; i++)
                if (IsTrue(shader.FindSubshaderTagValue(i, tag).name))
                    return true;
            return false;
        }

        /// <summary>Whether the creator left the lock on for this material. The material's own tag comes before the shader's.</summary>
        public static bool IsOn(Material material) => Allows(material.shader) && IsTrue(material.GetTag(Tag, false, ""));

        public static void SetOn(Material material, bool on) => material.SetOverrideTag(Tag, on ? "" : "False");

        /// <summary>Whether the creator marked a setting to stay adjustable. Poiyomi's inspector writes the same tag.</summary>
        public static bool IsKept(Material material, string property)
        {
            string tag = material.GetTag(property + AnimatedSuffix, false, "");
            return tag.Length > 0 && tag != "0";
        }

        public static void SetKept(Material material, string property, bool keep) => material.SetOverrideTag(property + AnimatedSuffix, keep ? "1" : "");

        static bool IsTrue(string value) => string.Equals(value, "True", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Every material setting an animation of the avatar moves, whichever object it is on. Names that match too much only
        /// keep a setting adjustable; a missed one would freeze it.
        /// </summary>
        public static HashSet<string> AnimatedSettings(GameObject avatar)
        {
            var names = new HashSet<string>();
            foreach (var clip in EditorUtility.CollectDependencies(new Object[] { avatar }).OfType<AnimationClip>())
            {
                foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                {
                    const string start = "material.";
                    if (!binding.propertyName.StartsWith(start, StringComparison.Ordinal))
                        continue;
                    string name = binding.propertyName.Substring(start.Length);
                    int dot = name.IndexOf('.');
                    names.Add(dot < 0 ? name : name.Substring(0, dot));
                }
            }
            return names;
        }

        /// <summary>
        /// Gives the renderers below <paramref name="avatar"/> locked copies of their materials. <paramref name="compiling"/>
        /// hears the name of every material whose shader has to be compiled first, and how far the list is.
        /// </summary>
        public static ShaderLockReport Lock(GameObject avatar, Action<string, float> compiling = null)
        {
            var report = new ShaderLockReport();
            var renderers = avatar.GetComponentsInChildren<Renderer>(true);
            var wanted = renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().Where(CanLock).ToList();
            if (wanted.Count == 0)
                return report;

            Clean();
            container = null;
            var animated = AnimatedSettings(avatar);
            var sources = new Dictionary<string, string>();
            var copies = new Dictionary<Material, Material>();
            foreach (var material in wanted)
            {
                try
                {
                    var shader = LockedShader(material, animated, sources, report, () => compiling?.Invoke(material.name, wanted.IndexOf(material) / (float)wanted.Count));
                    if (shader == null)
                        continue;
                    var copy = CopyWith(material, shader);
                    // The SDK drops a material that is in no file.
                    if (container == null)
                    {
                        container = Folder + "/" + MaterialPrefix + Guid.NewGuid().ToString("N").Substring(0, 12) + ".mat";
                        AssetDatabase.CreateAsset(copy, container);
                        copy.name = material.name;
                    }
                    else
                    {
                        AssetDatabase.AddObjectToAsset(copy, container);
                    }
                    copies.Add(material, copy);
                }
                catch (Exception e)
                {
                    report.problems.Add(material.name + " keeps its normal shader: " + e.Message);
                }
            }
            if (copies.Count == 0)
                return report;

            AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(container));
            foreach (var renderer in renderers)
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !copies.TryGetValue(materials[i], out var copy))
                        continue;
                    materials[i] = copy;
                    changed = true;
                }
                if (changed)
                    renderer.sharedMaterials = materials;
            }
            report.materials = copies.Count;
            return report;
        }

        static bool CanLock(Material material)
        {
            var shader = material.shader;
            // A shader another tool made for this upload is that tool's to finish.
            if (shader == null || shader.name.StartsWith(NamePrefix, StringComparison.Ordinal) || shader.name.StartsWith("d4rkpl4y3r/", StringComparison.Ordinal))
                return false;
            return IsOn(material) && AssetDatabase.GetAssetPath(shader).EndsWith(".shader", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The settings of a material that may become numbers, as the shader would get them.</summary>
        internal static Dictionary<string, ShaderLockValue> FixedValues(Material material, ICollection<string> animated, ICollection<string> adjustable)
        {
            var values = new Dictionary<string, ShaderLockValue>();
            var shader = material.shader;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                string name = shader.GetPropertyName(i);
                var type = shader.GetPropertyType(i);
                var flags = shader.GetPropertyFlags(i);
                // VRChat writes its contacts and its own values into the material while the avatar is worn.
                if (type == ShaderPropertyType.Texture || name.StartsWith("_VRChat", StringComparison.Ordinal) || name.StartsWith("unity_", StringComparison.Ordinal)
                    || (flags & (ShaderPropertyFlags.PerRendererData | ShaderPropertyFlags.Gamma)) != 0)
                    continue;
                if (animated.Contains(name) || IsKept(material, name))
                {
                    adjustable?.Add(name);
                    continue;
                }
                switch (type)
                {
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        values[name] = new ShaderLockValue(material.GetFloat(name));
                        break;
                    case ShaderPropertyType.Int:
                        values[name] = new ShaderLockValue(material.GetInteger(name));
                        break;
                    case ShaderPropertyType.Vector:
                        var v = material.GetVector(name);
                        values[name] = new ShaderLockValue(v.x, v.y, v.z, v.w);
                        break;
                    case ShaderPropertyType.Color:
                        var c = material.GetColor(name);
                        // Unity hands an ordinary color over in linear light and an HDR one as it is.
                        if ((flags & ShaderPropertyFlags.HDR) == 0)
                            c = c.linear;
                        values[name] = new ShaderLockValue(c.r, c.g, c.b, c.a);
                        break;
                }
            }
            foreach (string name in values.Where(v => !v.Value.Whole).Select(v => v.Key).ToList())
                values.Remove(name);
            return values;
        }

        static Shader LockedShader(Material material, ICollection<string> animated, IDictionary<string, string> sources, ShaderLockReport report, Action compiling)
        {
            string path = AssetDatabase.GetAssetPath(material.shader);
            if (!sources.TryGetValue(path, out string source))
                sources[path] = source = ShaderLockSource.Flatten(path);

            var values = FixedValues(material, animated, report.adjustable);
            const string placeholder = NamePrefix + "0";
            string text = ShaderLockSource.Lock(source, placeholder, values, material.shaderKeywords);
            string hash = Hash(Application.unityVersion + "\n" + text);
            if (failed.TryGetValue(hash, out string reason))
            {
                report.problems.Add(material.name + " keeps its normal shader: " + reason);
                return null;
            }

            string title = FileName(material.shader.name);
            text = text.Replace("\"" + placeholder + "\"", "\"" + NamePrefix + title + "/" + hash + "\"");
            string file = Folder + "/" + title + " " + hash + ".shader";
            string full = FileUtil.GetPhysicalPath(file);
            if (File.Exists(full))
            {
                var known = File.ReadAllText(full) == text ? AssetDatabase.LoadAssetAtPath<Shader>(file) : null;
                if (known != null)
                {
                    // The date says when an upload last used the file; the text and so the import stay the same.
                    File.SetLastWriteTimeUtc(full, DateTime.UtcNow);
                    return known;
                }
                // Unity only deletes files it has seen.
                if (!AssetDatabase.DeleteAsset(file))
                    File.Delete(full);
            }

            compiling();
            Directory.CreateDirectory(FileUtil.GetPhysicalPath(Folder));
            // The file gets its name only once it compiles, so a Unity that closes in between leaves nothing the next upload trusts.
            string draft = Folder + "/" + UncheckedPrefix + title + " " + hash + ".shader";
            File.WriteAllText(FileUtil.GetPhysicalPath(draft), text, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(draft, ImportAssetOptions.ForceSynchronousImport);
            string error = Check(AssetDatabase.LoadAssetAtPath<Shader>(draft), material, out bool lasting);
            if (error == null)
                error = AssetDatabase.MoveAsset(draft, file);
            if (string.IsNullOrEmpty(error))
                return AssetDatabase.LoadAssetAtPath<Shader>(file);

            AssetDatabase.DeleteAsset(draft);
            if (lasting)
                failed[hash] = error;
            report.problems.Add(material.name + " keeps its normal shader: " + error);
            return null;
        }

        /// <summary>
        /// Compiles the fullest variant of each pass with these keywords and gives the first error, or null. Importing a
        /// shader compiles nothing, and an error found by the upload itself would be a pink material in VRChat. Unity keeps
        /// the result, so the upload does not compile this variant again. <paramref name="lasting"/> tells an error in the
        /// shader's text, which names a line, from a compiler that stopped or ran out of memory and may work the next time.
        /// </summary>
        static string Check(Shader shader, Material keywords, out bool lasting)
        {
            lasting = false;
            if (shader == null)
                return "the locked shader could not be imported";
            var data = ShaderUtil.GetShaderData(shader);
            int index = data.ActiveSubshaderIndex;
            string first = FirstError(ShaderUtil.GetShaderMessages(shader), ref lasting);
            if (first != null || index < 0 || index >= data.SubshaderCount)
                return first ?? "the locked shader has no usable SubShader";
            var on = new HashSet<string>(keywords.shaderKeywords);
            var subshader = data.GetSubshader(index);
            for (int p = 0; p < subshader.PassCount; p++)
            {
                var pass = subshader.GetPass(p);
                var declared = ShaderUtil.GetPassKeywords(shader, new PassIdentifier((uint)index, (uint)p)).Select(k => k.name).ToArray();
                var set = declared.Where(on.Contains).Concat(LightKeywords(declared)).ToArray();
                foreach (var stage in new[] { ShaderType.Vertex, ShaderType.Fragment, ShaderType.Geometry, ShaderType.Hull, ShaderType.Domain })
                {
                    if (!pass.HasShaderStage(stage))
                        continue;
                    var result = pass.CompileVariant(stage, set, ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                    if (!result.Success)
                        return FirstError(result.Messages, ref lasting) ?? "the locked shader does not compile";
                }
            }
            return null;
        }

        /// <summary>
        /// The keywords Unity sets for a lit scene. A pass always gets one kind of light, and Unity's light macros do not exist
        /// without it.
        /// </summary>
        static IEnumerable<string> LightKeywords(string[] declared)
        {
            foreach (var group in new[] { new[] { "POINT", "DIRECTIONAL" }, new[] { "SHADOWS_DEPTH", "SHADOWS_SCREEN" }, new[] { "LIGHTPROBE_SH" }, new[] { "VERTEXLIGHT_ON" } })
            {
                string first = group.FirstOrDefault(declared.Contains);
                if (first != null)
                    yield return first;
            }
        }

        static string FirstError(IEnumerable<ShaderMessage> messages, ref bool lasting)
        {
            foreach (var m in messages ?? Enumerable.Empty<ShaderMessage>())
            {
                if (m.severity != ShaderCompilerMessageSeverity.Error)
                    continue;
                lasting = m.line > 0;
                return m.message + " (line " + m.line + ")";
            }
            return null;
        }

        /// <summary>
        /// The same material with another shader. Assigning Material.shader would reset the render queue and the material's
        /// own tags, so the shader is swapped in the stored data.
        /// </summary>
        internal static Material CopyWith(Material source, Shader shader)
        {
            var copy = new Material(source) { name = source.name };
            // A variant takes its shader back from its parent as soon as it is drawn. Without a parent it keeps every value it had.
            if (copy.isVariant)
                copy.parent = null;
            using (var stored = new SerializedObject(copy))
            {
                stored.FindProperty("m_Shader").objectReferenceValue = shader;
                stored.ApplyModifiedPropertiesWithoutUndo();
            }
            copy.shaderKeywords = source.shaderKeywords;
            return copy;
        }

        /// <summary>Deletes the material copies of the upload that just ended. The locked shaders stay for the next one.</summary>
        public static void Finish()
        {
            if (container != null)
                AssetDatabase.DeleteAsset(container);
            container = null;
        }

        /// <summary>Deletes locked shaders no upload used for a month, and what an upload that broke off left behind.</summary>
        static void Clean()
        {
            string folder = FileUtil.GetPhysicalPath(Folder);
            if (!Directory.Exists(folder))
                return;
            var old = new List<string>();
            foreach (string file in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(file);
                double days = (DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalDays;
                if (name.StartsWith(UncheckedPrefix, StringComparison.Ordinal) && name.EndsWith(".shader", StringComparison.Ordinal)
                    || name.StartsWith(MaterialPrefix, StringComparison.Ordinal) && name.EndsWith(".mat", StringComparison.Ordinal) && days > 1
                    || name.EndsWith(".shader", StringComparison.Ordinal) && days > KeepDays)
                    old.Add(Folder + "/" + name);
            }
            if (old.Count > 0)
                AssetDatabase.DeleteAssets(old.ToArray(), new List<string>());
        }

        static string FileName(string shaderName)
        {
            string name = shaderName.Substring(shaderName.LastIndexOf('/') + 1);
            return new string(name.Select(c => char.IsLetterOrDigit(c) && c < 128 || c == '_' || c == '-' ? c : '_').ToArray());
        }

        internal static string Hash(string text)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text)).Take(8).Select(b => b.ToString("x2")));
        }
    }
}
