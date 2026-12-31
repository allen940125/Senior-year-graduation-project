using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public class LocalColorFillNPRShaderGUI : ShaderGUI
{
    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
    {
        EditorGUI.BeginChangeCheck();
        base.OnGUI(materialEditor, properties);
        if (!EditorGUI.EndChangeCheck()) return;

        foreach (Object obj in materialEditor.targets)
        {
            if (obj is not Material mat) continue;

            bool isTransparent = mat.GetFloat("_Transparent") > 0.5f;
            if (isTransparent)
            {
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_TRANSPARENT_ON");
            }
            else
            {
                mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                mat.SetFloat("_ZWrite", 1f);
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)RenderQueue.Geometry;
                mat.DisableKeyword("_TRANSPARENT_ON");
            }
        }
    }
}