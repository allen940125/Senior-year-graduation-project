using UnityEngine;

[ExecuteAlways]
public class FakeSunDebugManager : MonoBehaviour
{
    public enum DebugViewMode
    {
        Final = 0,
        BaseColor = 1,
        Emission = 2,
        Shadow = 3,
        LitMask = 4,
        NdotL = 5,
        Normal = 6,
        Rim = 7,
        Attenuation = 8
    }

    [Header("Global Debug View")]
    public DebugViewMode viewMode = DebugViewMode.Final;

    private static readonly int DebugModeId = Shader.PropertyToID("_FakeSunDebugMode");

    private void OnEnable()
    {
        ApplyDebugMode();
    }

    private void Update()
    {
        ApplyDebugMode();
    }

    private void OnValidate()
    {
        ApplyDebugMode();
    }

    private void OnDisable()
    {
        // Reset back to Final when disabled so the scene doesn't stay stuck in debug view
        Shader.SetGlobalFloat(DebugModeId, 0f);
    }

    private void ApplyDebugMode()
    {
        Shader.SetGlobalFloat(DebugModeId, (float)viewMode);
    }
}