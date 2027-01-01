using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Effect = NikkiJam.SSVLS.ScreenSpaceVolumetricLightScattering;

namespace NikkiJam.SSVLS.Editor
{
    [CustomEditor(typeof(Effect)), CanEditMultipleObjects]
    public sealed class ScreenSpaceVolumetricLightScatteringEditor : VolumeComponentEditor
    {
        const string OptionalLogo = "Assets/NikkiJam/Editor/SSFSLogo.png";
        Texture2D logo;
        GUIStyle brand, title, version;
        bool showGPU;
        public override void OnEnable()
        {
            base.OnEnable();
            logo = AssetDatabase.LoadAssetAtPath<Texture2D>(OptionalLogo);
        }
        static GUIStyle Centered(int size, FontStyle weight)
        {
            var style = new GUIStyle(EditorStyles.label)
            {
                alignment = TextAnchor.MiddleCenter, fontSize = size, fontStyle = weight,
                clipping = TextClipping.Clip, padding = new RectOffset()
            };
            style.normal.textColor = new Color32(194, 194, 194, 255);
            return style;
        }

        void Banner()
        {
            Rect r = GUILayoutUtility.GetRect(1, 86, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            if (logo)
            {
                GUI.DrawTexture(r, logo, ScaleMode.ScaleToFit, true);
                return;
            }

            brand ??= Centered(16, FontStyle.Bold);
            title ??= Centered(12, FontStyle.Bold);
            version ??= Centered(11, FontStyle.Normal);
            title.fontSize = Mathf.Clamp(Mathf.FloorToInt(r.width / 27f), 8, 12);
            EditorGUI.DrawRect(r, new Color32(32, 32, 32, 255));
            r = new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2);
            EditorGUI.DrawRect(r, new Color32(63, 63, 63, 255));
            GUI.Label(new Rect(r.x, r.y + 9, r.width, 23), "NIKKI JAM", brand);
            GUI.Label(new Rect(r.x, r.y + 34, r.width, 20), "SCREEN SPACE VOLUMETRIC LIGHT SCATTERING", title);
            GUI.Label(new Rect(r.x, r.y + 56, r.width, 18), "Version 1.0", version);
        }


        public override void OnInspectorGUI()
        {
            Banner();
            EditorGUILayout.Space();
            if (SSVLSProject.GetRegistration() != SSVLSProject.Registration.Ready)
            {
                EditorGUILayout.HelpBox("Register the effect in HDRP Before Post Process.", MessageType.Warning);
                if (GUILayout.Button("Register in HDRP")) SSVLSProject.Register();
            }
            if (GUILayout.Button("Graphics Settings")) SettingsService.OpenProjectSettings("Project/Graphics");
            base.OnInspectorGUI();
            var effect = (Effect)target;
            if (!effect.intensity.overrideState || effect.intensity.value <= 0f)
                EditorGUILayout.HelpBox("Override Intensity and start with 1 to enable the effect.", MessageType.Info);
            EditorGUILayout.HelpBox("Requires HDRP Fog with Volumetric Fog enabled, camera Volumetrics and Custom Post-process, and lights with a nonzero Volumetric Dimmer. The source is HDRP's integrated volumetric light, including its shadows and light colors.", MessageType.Info);
            if (effect.spread.value <= 0f && effect.debugView.value == ScatteringView.Final)
                EditorGUILayout.HelpBox("Spread is zero: Final view bypasses the effect exactly.", MessageType.Info);
            if (effect.maxDistance.value <= effect.startDistance.value)
                EditorGUILayout.HelpBox("Max Distance must exceed Start Distance to extract any light.", MessageType.Warning);
            if (effect.redistribution.value < 1f)
                EditorGUILayout.HelpBox("Redistribution below 1 adds light energy. Use 1 to replace the selected volumetric light segment with its scattered result.", MessageType.Info);
            // HDRP evaluates a separate Volume stack per camera. The global
            // VolumeManager stack may report disabled fog while Scene/Game
            // camera volumetrics are active; availability is checked in Render.
            showGPU = EditorGUILayout.Foldout(showGPU, "GPU Information", true);
            if (showGPU)
            {
                EditorGUILayout.LabelField("GPU", SystemInfo.graphicsDeviceName);
                EditorGUILayout.LabelField("Graphics API", SystemInfo.graphicsDeviceType.ToString());
                EditorGUILayout.LabelField("RGBA16F", Effect.SupportsRGBA16F ? "Supported" : "Unavailable");
                EditorGUILayout.HelpBox("Two RGBA16F buffers capped by Max Buffer Size. Circular scattering (32-96 samples per working pixel), two smoothing passes, then composite. Original-light preview uses one draw.", MessageType.Info);
            }
        }
    }
}
