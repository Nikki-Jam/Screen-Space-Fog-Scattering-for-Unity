using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Effect = NikkiJam.SSVLS.ScreenSpaceVolumetricLightScattering;

namespace NikkiJam.SSVLS.Editor
{
    internal static class SSVLSProject
    {
        internal enum Registration { Unavailable, Missing, Ready }
        const string Menu = "Tools/Nikki Jam/Screen Space Volumetric Light Scattering/";
        const string Manual = "Project Settings → Graphics → HDRP → Custom Post Process Order → Before Post Process → + → ScreenSpaceVolumetricLightScattering";

        static SerializedProperty FindOrder(SerializedObject settings)
        {
            var list = settings.FindProperty("m_Settings.m_SettingsList.m_List");
            if (list == null || !list.isArray) return null;
            for (int i = 0; i < list.arraySize; ++i)
            {
                var entry = list.GetArrayElementAtIndex(i);
                if (entry.propertyType != SerializedPropertyType.ManagedReference ||
                    !entry.managedReferenceFullTypename.EndsWith(".CustomPostProcessOrdersSettings", System.StringComparison.Ordinal))
                    continue;
                return entry.FindPropertyRelative("m_BeforePostProcessCustomPostProcesses.m_CustomPostProcessTypesAsString");
            }
            return null;
        }

        internal static Registration GetRegistration(bool addIfMissing = false)
        {
            var asset = GraphicsSettings.GetSettingsForRenderPipeline<HDRenderPipeline>();
            if (!asset) return Registration.Unavailable;
            using var settings = new SerializedObject(asset);
            var order = FindOrder(settings);
            if (order == null || !order.isArray) return Registration.Unavailable;
            string name = typeof(Effect).AssemblyQualifiedName;
            for (int i = 0; i < order.arraySize; ++i)
                if (order.GetArrayElementAtIndex(i).stringValue == name) return Registration.Ready;

            if (!addIfMissing) return Registration.Missing;
            int index = order.arraySize;
            order.InsertArrayElementAtIndex(index);
            order.GetArrayElementAtIndex(index).stringValue = name;
            if (!settings.ApplyModifiedProperties()) return Registration.Unavailable;
            AssetDatabase.SaveAssetIfDirty(asset);
            return Registration.Ready;
        }

        [MenuItem(Menu + "Register in HDRP")]
        internal static void Register()
        {
            if (GetRegistration(true) == Registration.Ready)
            {
                Debug.Log("Nikki Jam SSVLS: Registered under Before Post Process. Add the effect via Volume → Add Override → Nikki Jam → Screen Space Volumetric Light Scattering.");
                SceneView.RepaintAll();
            }
            else Debug.LogWarning("Nikki Jam SSVLS: Register the effect manually under " + Manual);
        }

        [MenuItem(Menu + "Validate Shader and Setup")]
        static void Validate()
        {
            if (!(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset))
                Debug.LogError("Nikki Jam SSVLS: Set the active render pipeline to HDRP.");
            if (GetRegistration() != Registration.Ready)
                Debug.LogWarning("Nikki Jam SSVLS: " + Manual);

            var shader = Resources.Load<Shader>(Effect.ShaderResource);
            if (!shader || !shader.isSupported)
            {
                Debug.LogError("Nikki Jam SSVLS: The shader is missing or unsupported on this graphics device.");
                return;
            }
            if (!Effect.SupportsRGBA16F)
            {
                Debug.LogError("Nikki Jam SSVLS: The active graphics device must support rendering, sampling and linear filtering with RGBA16F.");
                return;
            }
            string[] passes = Effect.PassNames;
            var material = CoreUtils.CreateEngineMaterial(shader);
            try
            {
                for (int i = 0; i < passes.Length; ++i)
                {
                    if (material.FindPass(passes[i]) != i)
                    {
                        Debug.LogError("Nikki Jam SSVLS: Missing or out-of-order shader pass: " + passes[i], shader);
                        return;
                    }
                    // Inspect imported shader only; do not force synchronous GPU compilation.
                }
                if (ShaderUtil.ShaderHasError(shader))
                {
                    foreach (var message in ShaderUtil.GetShaderMessages(shader))
                        Debug.LogError($"SSVLS: {message.file}:{message.line} {message.message}", shader);
                    return;
                }
                Debug.Log($"Nikki Jam SSVLS: Inspected {passes.Length} imported shader passes (no forced compilation) on {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}).", shader);
            }
            finally { CoreUtils.Destroy(material); }
        }
    }
}
