#if DOCME_VRCSDK3A
using System;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

namespace DocMe
{
    /// <summary>
    /// Locks an avatar's materials on the copy an upload makes. It runs after the tools that add animations or change
    /// materials (NDMF, VRCFury, d4rkAvatarOptimizer) and before Poiyomi and lilToon lock their own at 100.
    /// </summary>
    internal sealed class LockBeforeUpload : IVRCSDKPreprocessAvatarCallback, IVRCSDKPostprocessAvatarCallback
    {
        const string Log = "[DocMe Shader UI] ";

        public int callbackOrder => -10;

        /// <summary>Always true: a material that cannot be locked uploads with its normal shader.</summary>
        public bool OnPreprocessAvatar(GameObject avatar)
        {
            // Play mode shows the avatar, and phones and headsets without a PC cannot draw these shaders anyway.
            if (EditorApplication.isPlayingOrWillChangePlaymode || PlayerSettings.colorSpace != ColorSpace.Linear
                || EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64 && EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows)
                return true;
            bool shown = false;
            try
            {
                var texts = ShaderTexts.For(null);
                var report = ShaderLocker.Lock(avatar, (name, done) =>
                {
                    shown = true;
                    EditorUtility.DisplayProgressBar("DocMe Shader UI", texts.UiFormat("ui.lock.progress", "Locking {0}. The first time takes a while.", name), done);
                });
                foreach (string problem in report.problems)
                    Debug.LogWarning(Log + problem);
                if (report.materials > 0)
                    Debug.Log(Log + "Locked " + Count(report.materials, "material") + " for this upload. "
                        + Count(report.adjustable.Count, "setting") + (report.adjustable.Count == 1 ? " stays" : " stay") + " animatable.");
            }
            catch (Exception e)
            {
                Debug.LogWarning(Log + "The materials were not locked, they upload with their normal shaders. " + e);
            }
            finally
            {
                if (shown)
                    EditorUtility.ClearProgressBar();
            }
            return true;
        }

        public void OnPostprocessAvatar()
        {
            try
            {
                ShaderLocker.Finish();
            }
            catch (Exception e)
            {
                Debug.LogWarning(Log + "Could not tidy " + ShaderLocker.Folder + ". " + e.Message);
            }
        }

        static string Count(int n, string word) => n + " " + word + (n == 1 ? "" : "s");
    }
}
#endif
