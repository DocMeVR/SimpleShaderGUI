using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DocMe
{
    /// <summary>
    /// <c>[CopyFaceLight]</c> on the first setting of an eye shader's Face Lighting section draws a button above it that
    /// takes the light settings of a lilToon or Poiyomi material on the avatar over into the shader's <c>_FL_</c>
    /// properties. The menu lists the avatar's face material first.
    /// </summary>
    public class CopyFaceLightDecorator : MaterialPropertyDrawer
    {
        public override float GetPropertyHeight(MaterialProperty prop, string label, MaterialEditor editor) => 24f;

        public override void OnGUI(Rect position, MaterialProperty prop, string label, MaterialEditor editor)
        {
            var texts = ShaderTexts.For(null);
            var r = new Rect(position.x, position.y + 2f, position.width, 20f);
            var content = new GUIContent(texts.Ui("ui.face", "Copy From Face"),
                texts.Ui("ui.face.tooltip", "Takes the light and shadow settings from a lilToon or Poiyomi material on your avatar, so the eye gets as bright and dark as the skin around it."));
            if (!GUI.Button(r, content))
                return;

            var eyes = editor.targets.OfType<Material>().ToArray();
            var found = FaceLight.Find(eyes);
            var menu = new GenericMenu();
            if (found.Count == 0)
                menu.AddDisabledItem(new GUIContent(texts.Ui("ui.face.none", "No lilToon or Poiyomi avatar in the scene")));
            foreach (var avatar in found)
            {
                string path = found.Count > 1 ? MenuName(avatar.name) + "/" : "";
                menu.AddItem(new GUIContent(path + MenuName(avatar.materials[0].name)), false, () => FaceLight.Copy(avatar.materials[0], eyes));
                if (avatar.materials.Count > 1)
                    menu.AddSeparator(path);
                foreach (var material in avatar.materials.Skip(1).OrderBy(m => m.name))
                    menu.AddItem(new GUIContent(path + MenuName(material.name)), false, () => FaceLight.Copy(material, eyes));
            }
            menu.DropDown(r);
        }

        // a slash would open a submenu
        static string MenuName(string name) => name.Replace('/', ' ');
    }

    public static class FaceLight
    {
        /// <summary>One avatar and its lilToon and Poiyomi materials, the face's first.</summary>
        public class Avatar
        {
            public string name;
            public List<Material> materials;
        }

        static bool IsLilToon(Material m) => m.HasProperty("_LightMinLimit") && m.HasProperty("_AsUnlit");
        static bool IsPoiyomi(Material m) => m.HasProperty("_LightingMinLightBrightness");
        public static bool CanRead(Material m) => m != null && (IsLilToon(m) || IsPoiyomi(m));

        /// <summary>The avatars in the open scene or prefab that wear one of these eyes, or all of them when none does.</summary>
        public static List<Avatar> Find(Material[] eyes)
        {
            var wearing = new List<Avatar>();
            var others = new List<Avatar>();
            foreach (var root in Roots())
            {
                var renderers = root.GetComponentsInChildren<Renderer>(true);
                var materials = renderers.SelectMany(r => r.sharedMaterials).Where(CanRead).Distinct().ToList();
                if (materials.Count == 0)
                    continue;
                var face = FaceMaterial(FaceMesh(root));
                if (face != null)
                {
                    materials.Remove(face);
                    materials.Insert(0, face);
                }
                bool wears = renderers.Any(r => r.sharedMaterials.Any(m => m != null && eyes.Contains(m)));
                (wears ? wearing : others).Add(new Avatar { name = root.name, materials = materials });
            }
            return wearing.Count > 0 ? wearing : others;
        }

        static IEnumerable<GameObject> Roots()
        {
            var stage = StageUtility.GetCurrentStageHandle();
#if DOCME_VRCSDK3A
            return stage.FindComponentsOfType<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>().Select(d => d.gameObject);
#else
            return stage.FindComponentsOfType<Animator>().Where(a => a.isHuman).Select(a => a.gameObject);
#endif
        }

        /// <summary>The mesh that talks, else the one with the most blendshapes.</summary>
        static SkinnedMeshRenderer FaceMesh(GameObject root)
        {
#if DOCME_VRCSDK3A
            var descriptor = root.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            if (descriptor != null && descriptor.VisemeSkinnedMesh != null)
                return descriptor.VisemeSkinnedMesh;
#endif
            return root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null)
                .OrderByDescending(r => r.sharedMesh.blendShapeCount).FirstOrDefault();
        }

        /// <summary>The skin: the material that covers the most triangles of the face mesh.</summary>
        internal static Material FaceMaterial(SkinnedMeshRenderer face)
        {
            if (face == null || face.sharedMesh == null)
                return null;
            var materials = face.sharedMaterials;
            return Enumerable.Range(0, Mathf.Min(materials.Length, face.sharedMesh.subMeshCount))
                .Where(i => CanRead(materials[i]))
                .GroupBy(i => materials[i])
                .OrderByDescending(g => g.Sum(i => (long)face.sharedMesh.GetIndexCount(i)))
                .Select(g => g.Key).FirstOrDefault();
        }

        public static void Copy(Material face, Material[] eyes)
        {
            Undo.RecordObjects(eyes, ShaderTexts.For(null).Ui("ui.face", "Copy From Face"));
            foreach (var eye in eyes)
            {
                if (IsLilToon(face))
                    CopyLilToon(face, eye);
                else
                    CopyPoiyomi(face, eye);
                eye.SetFloat("_FL_On", 1f);
                EditorUtility.SetDirty(eye);
            }
        }

        static void CopyLilToon(Material face, Material eye)
        {
            eye.SetFloat("_FL_Min", face.GetFloat("_LightMinLimit"));
            eye.SetFloat("_FL_Max", Read(face, "_LightMaxLimit", 1f));
            eye.SetFloat("_FL_Mono", Read(face, "_MonochromeLighting", 0f));
            eye.SetFloat("_FL_Unlit", face.GetFloat("_AsUnlit"));
            if (Read(face, "_UseShadow", 0f) > 0.5f)
                CopyShadow(face, eye, "_ShadowReceive");
            else
                eye.SetFloat("_FL_Shadow", 0f);
        }

        static void CopyPoiyomi(Material face, Material eye)
        {
            const int multilayer = 1, flat = 5;      // Lighting Type
            eye.SetFloat("_FL_Min", face.GetFloat("_LightingMinLightBrightness"));
            eye.SetFloat("_FL_Max", Read(face, "_LightingCapEnabled", 1f) > 0.5f ? Read(face, "_LightingCap", 1f) : 10f);
            eye.SetFloat("_FL_Mono", Read(face, "_LightingMonochromatic", 0f));
            eye.SetFloat("_FL_Unlit", 0f);
            int mode = Mathf.RoundToInt(Read(face, "_LightingMode", flat));
            if (Read(face, "_ShadingEnabled", 0f) < 0.5f || mode == flat)
                eye.SetFloat("_FL_Shadow", 0f);
            else if (mode == multilayer)             // the same maths and names as lilToon's shadow
                CopyShadow(face, eye, "_LightingCastedShadows");
            else
            {
                eye.SetFloat("_FL_Shadow", Read(face, "_ShadowStrength", 1f));
                if (face.HasProperty("_LightingShadowColor"))
                    eye.SetColor("_FL_ShadowColor", face.GetColor("_LightingShadowColor"));
            }
        }

        static void CopyShadow(Material face, Material eye, string receive)
        {
            eye.SetFloat("_FL_Shadow", Read(face, "_ShadowStrength", 1f));
            if (face.HasProperty("_ShadowColor"))
                eye.SetColor("_FL_ShadowColor", face.GetColor("_ShadowColor"));
            eye.SetFloat("_FL_ShadowBorder", Read(face, "_ShadowBorder", 0.5f));
            // one shade covers the whole eye: a hard border would switch it on and off as the eye looks around
            eye.SetFloat("_FL_ShadowBlur", Mathf.Max(Read(face, "_ShadowBlur", 0.1f), 0.3f));
            if (eye.HasProperty("_FL_ShadowReceive"))
                eye.SetFloat("_FL_ShadowReceive", Read(face, receive, 0f));
        }

        static float Read(Material m, string property, float otherwise) => m.HasProperty(property) ? m.GetFloat(property) : otherwise;
    }
}
